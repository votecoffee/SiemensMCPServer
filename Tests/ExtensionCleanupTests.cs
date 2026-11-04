using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SiemensMCPServer.Extensions;
using SiemensMCPServer.Mcp;
using Xunit;

public sealed class ExtensionCleanupTests
{
    sealed class Worker : IExtensionWorker
    {
        public ExtensionHello Hello { get; }
        public int ProcessId { get; }
        public bool Alive = true;
        public int DisposeCalls;
        public Action? Cleanup;
        public Func<JsonElement>? Work;
        public bool Healthy => Alive;
        public Worker(string module, string version, int id)
        {
            ProcessId = id;
            Hello = new ExtensionHello { Module = module, Version = version, Protocol = 1, Operations = FeatureOperations.Describe(module) };
        }
        public JsonElement Call(string operation, object input) => Work?.Invoke() ?? ExtensionWire.Json(new { ok = true });
        public void Dispose() { DisposeCalls++; Cleanup?.Invoke(); Alive = false; }
    }
    sealed class Fixture : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "tia-cleanup-" + Guid.NewGuid().ToString("N"));
        public readonly List<Worker> Workers = new();
        public Func<ExtensionBundle, Exception?>? Refuse;
        public Action<Worker>? Configure;
        public string Bundled => Path.Combine(Root, "bundled");
        public Fixture() { foreach (string module in new[] { "comfort", "unified", "plc" }) Bundle(module, "0.7.0"); }
        public void Bundle(string module, string version)
        {
            string dir = Path.Combine(Bundled, module); Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "SiemensMCPServer.ExtensionWorker.exe"), "synthetic worker " + version);
            File.WriteAllText(Path.Combine(dir, "extension.json"), JsonSerializer.Serialize(new ExtensionManifest {
                Format = "tia-extension-v1", Protocol = 1, Module = module, Version = version, EntryPoint = "SiemensMCPServer.ExtensionWorker.exe",
                Files = TransferFiles.Inventory(dir).Where(f => f.Path != "extension.json").ToArray()
            }, JsonDefaults.Options));
        }
        public ExtensionManager Manager() => new(Bundled, Path.Combine(Root, "external"), Path.Combine(Root, "cache"), bundle => {
            var error = Refuse?.Invoke(bundle); if (error != null) throw error;
            var worker = new Worker(bundle.Manifest.Module, bundle.Manifest.Version, Workers.Count + 1);
            Workers.Add(worker); Configure?.Invoke(worker); return worker;
        });
        public void Dispose() => Directory.Delete(Root, true);
    }
    static void Contains(Exception error, params Exception[] expected)
    {
        var failures = Assert.IsType<AggregateException>(error).Flatten().InnerExceptions;
        foreach (var item in expected) Assert.Contains(item, failures);
    }

    [Fact] public async Task PoolDrainsIndependentWorkersAfterTheFirstCleanupRefusalAndNeverRetriesIt()
    {
        using var entered = new CountdownEvent(2); using var release = new ManualResetEventSlim();
        var workers = new List<Worker>(); var refusal = new IOException("synthetic protected cleanup"); int cleanups = 0;
        var pool = new ExtensionWorkerPool(2, () => {
            Worker worker;
            lock (workers) { worker = new Worker("comfort", "0.7.0", workers.Count + 1); workers.Add(worker); }
            worker.Work = () => { entered.Signal(); Assert.True(release.Wait(TimeSpan.FromSeconds(5))); return ExtensionWire.Json(new { ok = true }); };
            worker.Cleanup = () => { if (Interlocked.Increment(ref cleanups) == 1) throw refusal; };
            return worker;
        });
        try {
            var calls = Enumerable.Range(0, 2).Select(_ => Task.Run(() => pool.Call("inspect_xml", new { }))).ToArray();
            Assert.True(entered.Wait(TimeSpan.FromSeconds(5))); release.Set(); await Task.WhenAll(calls).WaitAsync(TimeSpan.FromSeconds(5));
            var error = Record.Exception(pool.Dispose)!;
            Assert.Equal(2, cleanups); Contains(error, refusal);
            Assert.Single(workers, w => w.Alive); Assert.All(workers, w => Assert.Equal(1, w.DisposeCalls));
            Assert.Same(error, Record.Exception(pool.Dispose)); Assert.Equal(2, cleanups);
        } finally { release.Set(); Record.Exception(pool.Dispose); }
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void GenerationDrainContinuesAcrossModulesAndRetainsTheCleanupFailure(bool closing)
    {
        using var fixture = new Fixture(); var refusal = new IOException("synthetic protected generation"); int cleanups = 0;
        fixture.Configure = worker => worker.Cleanup = () => { if (++cleanups == 1) throw refusal; };
        var manager = fixture.Manager(); manager.Generation("comfort"); manager.Generation("unified");
        try {
            var error = Record.Exception(closing ? manager.Dispose : manager.ResetWorkers)!;
            Assert.Equal(2, cleanups); Contains(error, refusal);
            Assert.Single(fixture.Workers, w => w.Alive); Assert.All(fixture.Workers, w => Assert.Equal(1, w.DisposeCalls));
            Assert.NotNull(Record.Exception(() => manager.Generation("comfort")));
            Assert.NotNull(Record.Exception(manager.Dispose)); Assert.Equal(2, cleanups);
        } finally { Record.Exception(manager.Dispose); }
    }

    [Fact] public void LocalAndPrimaryCleanupFailuresBothSurviveWhileOtherModulesDrain()
    {
        using var fixture = new Fixture(); var local = new IOException("synthetic local refusal"); var primary = new IOException("synthetic primary refusal");
        fixture.Configure = worker => worker.Cleanup = () => {
            if (worker.Hello.Module == "comfort") throw worker.ProcessId == 1 ? primary : local;
        };
        var manager = fixture.Manager(); manager.ExecuteLocal("comfort", "inspect_xml", new { }); manager.Generation("unified");
        try {
            var error = Record.Exception(manager.ResetWorkers)!;
            Assert.All(fixture.Workers, w => Assert.Equal(1, w.DisposeCalls)); Contains(error, local, primary);
            Assert.False(fixture.Workers.Single(w => w.Hello.Module == "unified").Alive);
            Assert.NotNull(Record.Exception(manager.Dispose)); Assert.All(fixture.Workers, w => Assert.Equal(1, w.DisposeCalls));
        } finally { Record.Exception(manager.Dispose); }
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void FailedReloadPreservesItsOriginalErrorAndDrainsEveryIndependentCandidate(bool invalidationFails)
    {
        using var fixture = new Fixture(); var original = new InvalidOperationException("synthetic reload refusal"); var cleanup = new IOException("synthetic candidate cleanup refusal"); int cleanups = 0;
        var manager = fixture.Manager(); var before = new[] { "comfort", "unified", "plc" }.ToDictionary(m => m, manager.Generation);
        fixture.Configure = worker => worker.Cleanup = () => { if (++cleanups == 1) throw cleanup; };
        if (!invalidationFails) fixture.Refuse = bundle => bundle.Manifest.Module == "plc" ? original : null;
        try {
            var error = Record.Exception(() => manager.Reload("", () => { if (invalidationFails) throw original; }))!;
            int candidates = invalidationFails ? 3 : 2;
            Assert.Equal(candidates, cleanups); Contains(error, original, cleanup);
            Assert.All(fixture.Workers.Take(3), w => Assert.True(w.Alive));
            Assert.All(fixture.Workers.Skip(3), w => Assert.Equal(1, w.DisposeCalls));
            Assert.NotNull(Record.Exception(manager.Dispose));
            Assert.All(fixture.Workers, w => Assert.Equal(1, w.DisposeCalls));
        } finally { Record.Exception(manager.Dispose); }
    }

    [Fact] public void ActivatedReloadDrainsAllOldGenerationsAndLaterClosesTheNewOnesAfterARefusal()
    {
        using var fixture = new Fixture(); var refusal = new IOException("synthetic retired generation refusal"); int oldCleanups = 0;
        fixture.Configure = worker => worker.Cleanup = () => { if (++oldCleanups == 1) throw refusal; };
        var manager = fixture.Manager(); manager.Generation("comfort"); manager.Generation("unified");
        fixture.Configure = null;
        try {
            var error = Record.Exception(() => manager.Reload("", () => { }))!;
            Assert.Equal(2, oldCleanups); Contains(error, refusal);
            Assert.All(fixture.Workers.Take(2), w => Assert.Equal(1, w.DisposeCalls));
            Assert.NotNull(Record.Exception(manager.Dispose));
            Assert.All(fixture.Workers, w => Assert.Equal(1, w.DisposeCalls));
            Assert.All(fixture.Workers.Skip(2), w => Assert.False(w.Alive));
        } finally { Record.Exception(manager.Dispose); }
    }
}
