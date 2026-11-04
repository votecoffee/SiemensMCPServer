using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;
using Xunit;

public sealed class SelectorCoexistenceV2Tests
{
    internal sealed class Fixture
    {
        internal readonly string Root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "SelectorsV2-" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
        internal Fixture() {
            Directory.CreateDirectory(Root); Directory.CreateDirectory(Path.Combine(Root, "launcher", "snapshots"));
            File.WriteAllBytes(Path.Combine(Root, BootstrapWireV2.LauncherName), new byte[] { 1, 2, 3 });
            File.WriteAllBytes(Path.Combine(Root, BootstrapWireV2.ContractName), new byte[] { 4, 5, 6 });
        }
        internal string Snapshot(char fill, bool v2) {
            string package = new string(fill, 64), runtime = "r/" + package.Substring(0, 16); string directory = Selection.Safe(Root, runtime); Directory.CreateDirectory(directory);
            var names = new List<string> { "SiemensMCPServer.Mcp.exe", "SiemensMCPServer.Mcp.exe.config", "dependency.dll", "guide.json" };
            if (v2) names.AddRange(new[] { BootstrapWireV2.ContractName, "bootstrap-v2.json" });
            foreach (string name in names) File.WriteAllBytes(Path.Combine(directory, name), name == BootstrapWireV2.ContractName ? File.ReadAllBytes(Path.Combine(Root, name)) : System.Text.Encoding.UTF8.GetBytes(name + fill));
            var files = names.Select(name => { byte[] raw = File.ReadAllBytes(Path.Combine(directory, name)); return new { path = name, bytes = raw.Length, sha256 = Selection.Hash(raw) }; }).ToArray();
            byte[] snapshot = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, profile = "direct-native", version = "sanitized-selector-" + fill, packageSha256 = package, runtime, tiaVersion = "V15.1", allowWrites = false, files });
            string hash = Selection.Hash(snapshot); File.WriteAllBytes(Path.Combine(Root, "launcher", "snapshots", hash + ".json"), snapshot); return hash;
        }
        internal void V1(string hash) => File.WriteAllBytes(Path.Combine(Root, "launcher", "current.json"), JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, snapshotSha256 = hash }));
        internal void V2(string hash, string? launcherHash = null) => File.WriteAllBytes(Selection.Safe(Root, BootstrapWireV2.SelectorRelative), JsonSerializer.SerializeToUtf8Bytes(new SelectorV2 { Format = "siemens-bootstrap-v2-selector-v1", Abi = 2, SnapshotSha256 = hash, LauncherSha256 = launcherHash ?? Selection.Hash(File.ReadAllBytes(Path.Combine(Root, BootstrapWireV2.LauncherName))), ContractSha256 = Selection.Hash(File.ReadAllBytes(Path.Combine(Root, BootstrapWireV2.ContractName))), ClockContract = BootstrapWireV2.ClockContract }, Selection.Json));
    }
    [Fact]
    public void IndependentSelectorsRetainOldLeasesAndBothWritersUseTheSame128Bound() {
        var f = new Fixture(); string oldHash = f.Snapshot('a', false), nextHash = f.Snapshot('b', true); f.V1(oldHash); f.V2(nextHash);
        byte[] oldPointer = File.ReadAllBytes(Path.Combine(f.Root, "launcher", "current.json"));
        using var old = new Selection(f.Root); using var next = new SelectionV2(f.Root);
        Assert.Equal(oldHash, old.SnapshotHash); Assert.Equal(nextHash, next.SnapshotHash); Assert.Equal(old.Root, next.Root);
        string thirdHash = f.Snapshot('c', true); f.V2(thirdHash); using var newer = new SelectionV2(f.Root); using var anotherOld = new Selection(f.Root);
        Assert.Equal(nextHash, next.SnapshotHash); Assert.Equal(thirdHash, newer.SnapshotHash); Assert.Equal(oldHash, anotherOld.SnapshotHash);
        Assert.Equal(oldPointer, File.ReadAllBytes(Path.Combine(f.Root, "launcher", "current.json")));
        Assert.Throws<IOException>(() => File.WriteAllText(Path.Combine(next.Runtime, "dependency.dll"), "changed"));
        string active = Path.Combine(f.Root, "state", "active"); Directory.CreateDirectory(active);
        var before = new Dictionary<string, NativeIndexWindows.Snapshot>();
        for (int n = 1; n <= 127; n++) {
            string path = Path.Combine(active, n.ToString("x32") + ".json");
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(new IndexClaim { SchemaVersion = 1, Generation = n.ToString("x32"), Owner = new IndexOwner { Pid = int.MaxValue - n, CreationFileTime = (134000000000000000L + n).ToString(), Image = Path.Combine(f.Root, "SiemensMCPServer.NativeLauncher.exe") }, SnapshotSha256 = oldHash, Version = "sanitized-old", State = "active", NativeOutcome = "UNKNOWN; sanitized selector/writer control" }, Selection.Json));
            using var file = new NativeIndexWindows.FileLease(path, true); file.Read(32768, out var meta); before.Add(path, meta);
        }
        var actual = IndexOwner.Current(); var actor = new OriginalActorV2(actual.Pid, actual.CreationFileTime, actual.Image);
        using (var legacy = new Generation(old)) {
            Assert.Equal(128, Directory.GetFiles(active).Length); Assert.Null(OwnGenerationV2.TryAcquire(f.Root, actor, newer.SnapshotHash, "fixture-v2")); legacy.Complete(0);
        }
        using (var own = OwnGenerationV2.TryAcquire(f.Root, actor, newer.SnapshotHash, "fixture-v2")) {
            Assert.NotNull(own); Assert.Equal(128, Directory.GetFiles(active).Length); Assert.Throws<InvalidDataException>(() => new Generation(anotherOld));
            own!.RecordManagedReturn(0); own.FinalizeOwnClaimAfterConfirmedDrain();
        }
        Assert.Equal(127, Directory.GetFiles(active).Length);
        foreach (var row in before) { using var file = new NativeIndexWindows.FileLease(row.Key, true); file.Read(32768, out var after); Assert.True(after.Same(row.Value)); }
        Assert.Equal(oldPointer, File.ReadAllBytes(Path.Combine(f.Root, "launcher", "current.json")));
    }
    [Fact]
    public void V2NeverFallsBackToV1AndRefusesAnUnpinnedLauncher() {
        var f = new Fixture(); string hash = f.Snapshot('a', false); f.V1(hash);
        Assert.Throws<FileNotFoundException>(() => new SelectionV2(f.Root));
        File.WriteAllBytes(Selection.Safe(f.Root, BootstrapWireV2.SelectorRelative), File.ReadAllBytes(Path.Combine(f.Root, "launcher", "current.json")));
        Assert.Throws<JsonException>(() => new SelectionV2(f.Root));
        f.V2(f.Snapshot('b', true), new string('0', 64)); Assert.Throws<InvalidDataException>(() => new SelectionV2(f.Root));
        using var old = new Selection(f.Root); Assert.Equal(hash, old.SnapshotHash);
    }
}
