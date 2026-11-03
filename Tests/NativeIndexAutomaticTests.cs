using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SiemensMCPServer.Mcp;
using Xunit;

public class NativeIndexAutomaticTests
{
    // Retained synthetic files and unique fixture mutexes only. No MCP process,
    // production admission name, worker, engineering API or TIA instance.
    private sealed class Fixture
    {
        internal readonly string Root;
        internal readonly NativeReferenceFence Fence;
        internal readonly string[] Names;
        internal readonly IndexClaim Live;
        internal Fixture()
        {
            Root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "Automatic-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "state", "active"));
            Directory.CreateDirectory(Path.Combine(Root, "state", "sessions"));
            Directory.CreateDirectory(Path.Combine(Root, "state", "launcher-stages"));
            Fence = new NativeReferenceFence(Root);
            Names = Enumerable.Range(0, 16).Select(i => "Local\\SiemensAutomaticControl-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(Root)) + "-" + i).ToArray();
            for (int i = 1; i <= 97; i++) Add(i);
            Live = Add(98, IndexOwner.Current());
        }
        internal IndexClaim Add(int index, IndexOwner? owner = null)
        {
            var claim = new IndexClaim { SchemaVersion = 1, Generation = index.ToString("x32"), SnapshotSha256 = new string('a', 64), Version = "sanitized-automatic-control", State = "active", ExitCode = null, NativeOutcome = "Original native outcome remains UNKNOWN",
                Owner = owner ?? new IndexOwner { Pid = int.MaxValue - index, CreationFileTime = (134000000000000000L + index).ToString(System.Globalization.CultureInfo.InvariantCulture), Image = Path.Combine(Root, "SiemensMCPServer.NativeLauncher.exe") } };
            NativeIndexMaintenance.WriteNew(ClaimPath(claim.Generation), claim); return claim;
        }
        internal string ClaimPath(string id) => Path.Combine(Root, "state", "active", id + ".json");
        internal string[] Batches() => Directory.Exists(Path.Combine(Root, "state", "retained-inactive")) ? Directory.GetDirectories(Path.Combine(Root, "state", "retained-inactive")) : Array.Empty<string>();
        internal string Run(Func<IndexClaim, bool>? covered = null, NativeIndexTrace? trace = null) => NativeIndexMaintenance.Automatic(Fence, 32, Names, covered ?? (_ => true), trace);
        internal void NoMoves() { Assert.Empty(Batches()); Assert.Equal(98, Directory.GetFiles(Path.Combine(Root, "state", "active"), "*.json").Length); }
    }
    private static void AssertExcluded(Fixture f, ref int dispatched)
    {
        // The only synthetic dispatch marker is beyond the production writer
        // gate. A denial must leave it untouched; all sixteen old leases concur.
        int attempts = 0;
        var contender = Task.Run(() => { Assert.Throws<IOException>(() => { using var lease = f.Fence.Writer(); Interlocked.Increment(ref attempts); }); });
        Assert.True(contender.Wait(3000)); Assert.Equal(0, attempts);
        Assert.Equal(0, NativeLegacyAdmissionTests.Contender(f.Names));
        dispatched += attempts;
    }
    private static byte[] Lifecycle(Fixture f, int milliseconds) => JsonSerializer.SerializeToUtf8Bytes(new {
        format = "siemens-native-stage-v1", utc = "2026-11-03T12:00:00Z", identity = new { pid = 123, creationFileTime = "134000000000000123", image = Path.Combine(f.Root, "SiemensMCPServer.NativeLauncher.exe") }, stage = "index-maintenance",
        details = new { mode = "automatic", phase = "coalesce", outcome = "coalesced", error = "none", hresult = (int?)null, elapsedMilliseconds = milliseconds, phases = new { coalesce = milliseconds } }, observedTerminal = "UNKNOWN", nativeOutcome = "Inspect native journals separately; this is lifecycle metadata."
    });

    [Fact]
    public void SingleFencedPreparationHashesAllReferencesAndExcludesDispatchThroughFinalAudit()
    {
        var f = new Fixture();
        string log = Path.Combine(f.Root, "state", "launcher-stages", "123-134000000000000123.jsonl");
        File.WriteAllBytes(log, Lifecycle(f, 1));
        string native = Path.Combine(f.Root, "state", "sessions", "reference.json");
        byte[] nativeBytes = Encoding.UTF8.GetBytes("{\"generation\":\"" + 1.ToString("x32") + "\"}"); File.WriteAllBytes(native, nativeBytes);
        var before = NativeIndexMaintenance.Prepare(f.Fence, 32, _ => true);
        object? evidence = null; var trace = new NativeIndexTrace("automatic", value => evidence = value);
        int checks = 0, dispatched = 0;
        Assert.Equal("headroom-restored-unknown-outcomes-retained", f.Run(_ => {
            Assert.Null(evidence); AssertExcluded(f, ref dispatched);
            if (++checks == 2) File.AppendAllText(log, "\n" + Encoding.UTF8.GetString(Lifecycle(f, 2)), new UTF8Encoding(false));
            return true;
        }, trace));
        // Exactly one eligibility pass plus the independent immutable-owner audit.
        Assert.Equal(2, checks); Assert.Equal(0, dispatched);
        trace.Finish("applied"); using var detail = JsonDocument.Parse(JsonSerializer.Serialize(evidence)); Assert.True(NativeIndexTrace.Valid(detail.RootElement));
        long denied = detail.RootElement.GetProperty("phases").GetProperty("execution-exclusion").GetInt64();
        Assert.InRange(denied, 1, 10000);
        string batch = Assert.Single(f.Batches()); var plan = NativeIndexMaintenance.Decode<IndexPlan>(File.ReadAllBytes(Path.Combine(batch, "plan.json")));
        Assert.Equal(before.ReferenceInventorySha256, plan.ReferenceInventorySha256); Assert.Equal(before.ReferenceFiles, plan.ReferenceFiles); Assert.Equal(before.ReferenceBytes, plan.ReferenceBytes);
        Assert.DoesNotContain(plan.Selected, e => e.Claim.Generation == 1.ToString("x32") || e.Claim.Generation == f.Live.Generation);
        foreach (var e in plan.Selected) { using var file = new NativeIndexWindows.FileLease(Path.Combine(batch, e.Claim.Generation + ".json")); file.Read(32768, out var after); Assert.True(after.Same(e.Preimage)); }
        Assert.Equal(nativeBytes, File.ReadAllBytes(native)); Assert.Equal(96, Directory.GetFiles(Path.Combine(f.Root, "state", "active"), "*.json").Length);
        Assert.Equal(16, NativeLegacyAdmissionTests.Contender(f.Names)); using (f.Fence.Writer()) dispatched++;
        Assert.Equal(1, dispatched);
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, deniedMilliseconds = denied, dispatchesDuringExclusion = 0, dispatchesAfterRelease = dispatched, completeReferenceSha256 = plan.ReferenceInventorySha256, originalExit = plan.OriginalExit, plan.NativeUncertaintyCleared }));
    }

    [Fact]
    public void AnArrivingUnregisteredRootInvalidatesTheFinalIndexBeforeIntent()
    {
        var f = new Fixture(); int checks = 0, dispatched = 0;
        var peer = new NativeReferenceFence(f.Root);
        // Supply an exact synthetic instance identity without changing static
        // Current or configuring a native host/execution budget in the testhost.
        typeof(NativeReferenceFence).GetField("owner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(peer, IndexOwner.Current());
        typeof(NativeReferenceFence).GetField("reserve", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(peer, 32);
        var error = Assert.Throws<IOException>(() => f.Run(_ => {
            if (++checks == 2) {
                var claim = f.Add(99, IndexOwner.Current()); Assert.True(File.Exists(f.ClaimPath(claim.Generation)));
                Assert.Throws<IOException>(() => { using var writer = peer.Writer(); dispatched++; });
                Assert.False(Directory.Exists(Path.Combine(f.Root, "state", "index-participants")));
            }
            return true;
        }));
        Assert.Equal("Active index changed; no replay or implicit restore.", error.Message); Assert.Empty(f.Batches());
        Assert.Equal(0, dispatched); Assert.Equal(99, Directory.GetFiles(Path.Combine(f.Root, "state", "active"), "*.json").Length);
        using (peer.Writer()) dispatched++;
        Assert.Equal(1, dispatched); Assert.Single(Directory.GetFiles(Path.Combine(f.Root, "state", "index-participants")));
    }

    [Fact]
    public void AnExistingUnregisteredRootBlocksInsteadOfBeingAssumedSafe()
    {
        var f = new Fixture(); Assert.Equal("retained-blocked:legacy-or-unverifiable-writer:" + f.Live.Generation, f.Run(_ => false)); f.NoMoves();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EpochOrSelectedPreimageDriftRefusesBeforeIntent(bool epoch)
    {
        var f = new Fixture(); int checks = 0;
        var error = Assert.Throws<IOException>(() => f.Run(_ => {
            if (++checks == 2) {
                if (epoch) File.WriteAllBytes(Path.Combine(f.Root, "state", "index-reference.epoch"), BitConverter.GetBytes(1L));
                else File.AppendAllText(f.ClaimPath(1.ToString("x32")), "\n", new UTF8Encoding(false));
            }
            return true;
        }));
        Assert.Equal(epoch ? "Reference writer epoch changed; prepare a new plan." : "Claim preimage changed; preserved.", error.Message); f.NoMoves();
    }

    [Fact]
    public void ACurrentWriterRefusesWithoutAReprepareOrAnAppliedReceipt()
    {
        var f = new Fixture(); object? evidence = null; var trace = new NativeIndexTrace("automatic", value => evidence = value);
        var clock = Stopwatch.StartNew();
        using (f.Fence.Writer()) { var error = Assert.Throws<IOException>(() => f.Run(trace: trace)); trace.Finish("refused", error); }
        Assert.True(clock.ElapsedMilliseconds < 1000); f.NoMoves();
        using var detail = JsonDocument.Parse(JsonSerializer.Serialize(evidence)); Assert.True(NativeIndexTrace.Valid(detail.RootElement)); Assert.Equal("refused", detail.RootElement.GetProperty("outcome").GetString());
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, kind = "current-writer-busy", elapsedMilliseconds = clock.ElapsedMilliseconds, outcome = "refused", diagnostic = detail.RootElement }));
    }

    [Fact]
    public void ACurrentLegacyLeaseRefusesAndReleasesAllPartialExclusions()
    {
        var f = new Fixture(); using var ready = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
        var owner = new Thread(() => { using var mutex = new Mutex(false, f.Names[7]); mutex.WaitOne(); ready.Set(); release.Wait(); mutex.ReleaseMutex(); });
        owner.Start(); Assert.True(ready.Wait(3000));
        object? evidence = null; var trace = new NativeIndexTrace("automatic", value => evidence = value);
        try {
            var clock = Stopwatch.StartNew(); var error = Assert.Throws<IOException>(() => f.Run(trace: trace)); trace.Finish("refused", error);
            Assert.True(clock.ElapsedMilliseconds < 1000); Assert.Equal(15, NativeLegacyAdmissionTests.Contender(f.Names)); f.NoMoves();
            using var writer = f.Fence.Writer(); // the partially acquired reference exclusion was released
        } finally { release.Set(); Assert.True(owner.Join(3000)); }
        Assert.Equal(16, NativeLegacyAdmissionTests.Contender(f.Names));
        using var detail = JsonDocument.Parse(JsonSerializer.Serialize(evidence)); Assert.True(NativeIndexTrace.Valid(detail.RootElement)); Assert.Equal("legacy-busy", detail.RootElement.GetProperty("error").GetString());
        Assert.True(detail.RootElement.GetProperty("phases").TryGetProperty("execution-exclusion", out _));
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, kind = "legacy-writer-busy", outcome = "refused", diagnostic = detail.RootElement }));
    }

    [Fact]
    public void APartialBatchRemainsAnUncertainWriteBarrier()
    {
        var f = new Fixture(); var plan = NativeIndexMaintenance.Prepare(f.Fence, 32, _ => true);
        string batch = Path.Combine(f.Root, "state", "retained-inactive", plan.Batch); Directory.CreateDirectory(batch); NativeIndexMaintenance.WriteNew(Path.Combine(batch, "plan.json"), plan);
        string intent = Path.Combine(batch, plan.Selected[0].Claim.Generation + ".move-intent.json"); byte[] raw = Encoding.UTF8.GetBytes("{\"originalExit\":\"UNKNOWN\"}"); File.WriteAllBytes(intent, raw);
        Assert.Equal("retained-blocked:incomplete-retention-batch:" + plan.Batch, f.Run()); Assert.Single(f.Batches()); Assert.Equal(raw, File.ReadAllBytes(intent)); Assert.Equal(98, Directory.GetFiles(Path.Combine(f.Root, "state", "active"), "*.json").Length);
        Assert.False(NativeIndexMaintenance.ScheduledAttempt(f.Fence, 32, CancellationToken.None, f.Names, _ => true));
    }

    [Fact]
    public async Task OneExistingMetadataRootRecoversAfterAnArrivalWithoutAnotherLaunchOrRequest()
    {
        var f = new Fixture(); int attempts = 0, checks = 0, delays = 0;
        var peer = new NativeReferenceFence(f.Root);
        typeof(NativeReferenceFence).GetField("owner", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(peer, IndexOwner.Current());
        typeof(NativeReferenceFence).GetField("reserve", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(peer, 32);
        var receipts = new System.Collections.Generic.List<JsonElement>();
        var lane = new NativeIndexWakeup(_ => {
            delays++; Assert.Empty(f.Batches()); Assert.Equal(99, Directory.GetFiles(Path.Combine(f.Root, "state", "active")).Length);
            // The burst is quiescent; this already-running peer registers only
            // after the first scan releases its exclusion. No client body retry.
            using var writer = peer.Writer(); return Task.CompletedTask;
        });
        Assert.True(lane.Request(() => {
            attempts++;
            var trace = new NativeIndexTrace("automatic", value => { using var doc = JsonDocument.Parse(JsonSerializer.Serialize(value)); receipts.Add(doc.RootElement.Clone()); });
            return NativeIndexMaintenance.ScheduledAttempt(f.Fence, 32, CancellationToken.None, f.Names, _ => {
                if (++checks == 2) f.Add(99, IndexOwner.Current());
                return true;
            }, trace);
        }, CancellationToken.None, () => { }));
        await lane.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(2, attempts); Assert.Equal(1, delays); Assert.Equal(2, receipts.Count);
        Assert.Equal("refused", receipts[0].GetProperty("outcome").GetString()); Assert.Equal("stale-snapshot", receipts[0].GetProperty("error").GetString());
        Assert.Equal("applied", receipts[1].GetProperty("outcome").GetString());
        Assert.All(receipts, r => { Assert.True(NativeIndexTrace.Valid(r)); Assert.True(r.GetProperty("phases").TryGetProperty("execution-exclusion", out _)); });
        Assert.Single(f.Batches()); Assert.Equal(96, Directory.GetFiles(Path.Combine(f.Root, "state", "active")).Length);
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, attempts, delays, actualProductionDelaySeconds = 60, firstOutcome = "refused-before-intent", secondOutcome = "applied-fresh-plan-after-quiescence", receipts }));
    }

    [Fact]
    public void HostStopDuringTheAuditRefusesBeforeIntentAndCannotScheduleAnotherAttempt()
    {
        var f = new Fixture(); using var stopping = new CancellationTokenSource(); int checks = 0;
        object? evidence = null; var trace = new NativeIndexTrace("automatic", value => evidence = value);
        Assert.False(NativeIndexMaintenance.ScheduledAttempt(f.Fence, 32, stopping.Token, f.Names, _ => { if (++checks == 2) stopping.Cancel(); return true; }, trace));
        f.NoMoves(); using var detail = JsonDocument.Parse(JsonSerializer.Serialize(evidence)); Assert.Equal("refused", detail.RootElement.GetProperty("outcome").GetString());
        Assert.Equal(16, NativeLegacyAdmissionTests.Contender(f.Names)); using var released = f.Fence.Writer();
    }

    [Fact]
    public async Task ShutdownJoinsAPreIntentScanBeforeItCanReportCleanCompletion()
    {
        var f = new Fixture(); using var stopping = new CancellationTokenSource(); using var release = new ManualResetEventSlim();
        var scanning = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); int checks = 0, attempts = 0, delays = 0; bool clean = false;
        var lane = new NativeIndexWakeup(_ => { delays++; return Task.CompletedTask; });
        Assert.True(lane.Request(() => { attempts++; return NativeIndexMaintenance.ScheduledAttempt(f.Fence, 32, stopping.Token, f.Names, _ => { if (++checks == 2) { scanning.SetResult(true); Assert.True(release.Wait(3000)); } return true; }); }, stopping.Token, () => { }));
        try {
            await scanning.Task.WaitAsync(TimeSpan.FromSeconds(3)); stopping.Cancel();
            async Task Report() { await lane.DrainAsync(); clean = true; }
            Task joined = Report(); Assert.False(joined.IsCompleted); Assert.False(clean);
            release.Set(); await joined.WaitAsync(TimeSpan.FromSeconds(3)); Assert.True(clean); f.NoMoves();
        } finally { release.Set(); }
        Assert.Equal(1, attempts); Assert.Equal(0, delays);
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, stage = "pre-intent", awaitedCurrentAttempt = true, noCleanReturnWhileUnfinished = true, cleanAfterCancelledScan = clean, attempts, delays }));
    }

    [Fact]
    public async Task ARealPostIntentMoveFailureIsJoinedAndNeverBecomesCleanOrRetried()
    {
        var f = new Fixture(); using var stopping = new CancellationTokenSource(); using var release = new ManualResetEventSlim();
        var failedIntent = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously); var state = new NativeIndexMaintenance.AutomaticAttempt();
        FileStream? obstruction = null; int checks = 0, attempts = 0, delays = 0; bool clean = false;
        var lane = new NativeIndexWakeup(_ => { delays++; return Task.CompletedTask; });
        Assert.True(lane.Request(() => {
            attempts++;
            try {
                bool retry = NativeIndexMaintenance.ScheduledAttempt(f.Fence, 32, stopping.Token, f.Names, _ => {
                    // Share reads, deny DELETE: claim validation remains possible,
                    // then the real same-volume Move fails after durable intent.
                    if (++checks == 2) obstruction = new FileStream(f.ClaimPath(1.ToString("x32")), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    return true;
                }, attempt: state);
                Assert.False(retry); Assert.True(state.WritesStarted); Assert.True(state.WriteFailed);
                string batch = Assert.Single(f.Batches()); Assert.Single(Directory.GetFiles(batch, "*.move-intent.json")); Assert.False(File.Exists(Path.Combine(batch, "retained.json")));
                failedIntent.SetResult(true); Assert.True(release.Wait(3000)); return retry;
            } finally { if (state.WriteFailed) lane.PreserveWriteFailure(); }
        }, stopping.Token, () => { }));
        try {
            await failedIntent.Task.WaitAsync(TimeSpan.FromSeconds(5)); stopping.Cancel();
            async Task Report() { await lane.DrainAsync(); clean = true; }
            Task joined = Report(); Assert.False(joined.IsCompleted); Assert.False(clean);
            release.Set(); await Assert.ThrowsAsync<IOException>(async () => await joined.WaitAsync(TimeSpan.FromSeconds(3))); Assert.False(clean);
        } finally { release.Set(); obstruction?.Dispose(); }
        Assert.Equal(1, attempts); Assert.Equal(0, delays); Assert.True(File.Exists(f.ClaimPath(1.ToString("x32"))));
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, stage = "after-durable-intent", genuineMoveFailure = true, awaitedCurrentAttempt = true, clean, attempts, delays, state.WritesStarted, state.WriteFailed, originalExit = "UNKNOWN" }));
    }

    [Fact]
    public void TheExistingTenSecondAuditDeadlineStillRefusesAndRecordsAdmissionDenial()
    {
        var f = new Fixture(); int checks = 0, dispatched = 0; object? evidence = null; var trace = new NativeIndexTrace("automatic", value => evidence = value);
        var error = Assert.Throws<IOException>(() => f.Run(_ => {
            AssertExcluded(f, ref dispatched);
            if (++checks == 2) Thread.Sleep(10050);
            return true;
        }, trace));
        Assert.Equal("Bounded index scan deadline exceeded; no commit.", error.Message); trace.Finish("refused", error); f.NoMoves(); Assert.Equal(0, dispatched);
        using var detail = JsonDocument.Parse(JsonSerializer.Serialize(evidence)); Assert.True(NativeIndexTrace.Valid(detail.RootElement)); Assert.Equal("scan-deadline", detail.RootElement.GetProperty("error").GetString());
        long denied = detail.RootElement.GetProperty("phases").GetProperty("execution-exclusion").GetInt64(); Assert.True(denied >= 10050);
        Assert.Equal(16, NativeLegacyAdmissionTests.Contender(f.Names)); using var released = f.Fence.Writer();
        Console.WriteLine(JsonSerializer.Serialize(new { f.Root, deniedMilliseconds = denied, dispatched, outcome = "refused", deadlineMilliseconds = 10000, artificialBlockingAuditMilliseconds = 10050 }));
    }
}
