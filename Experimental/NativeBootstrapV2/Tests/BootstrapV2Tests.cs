using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;
using Xunit;

public sealed class BootstrapV2Tests
{
    private sealed class ClaimBridge : LauncherBridgeV2
    {
        internal readonly List<string> Events = new();
        internal Func<ClaimTokenV2?> Acquire = () => null;
        public override SelectedBootstrapV2 GetSelection() => throw new NotSupportedException();
        public override ClaimTokenV2? AcquireOwnClaim() { Events.Add("acquire"); return Acquire(); }
        public override void RecordManagedReturn(ClaimTokenV2 token, int code) => Events.Add("return:" + token.Generation);
        public override void RetireOwnClaim(ClaimTokenV2 token) => Events.Add("retire:" + token.Generation);
        public override void RetainOwnClaimUnknown(ClaimTokenV2 token) => Events.Add("retain:" + token.Generation);
    }

    [Fact]
    public void DiscoveryCanSettleWithoutCreatingALauncherClaim()
    {
        var bridge = new ClaimBridge();
        var ticket = new DeferredBootstrapClaim(Context(Path.GetTempPath()).Root, bridge);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => ticket.RequireBeforeWork(cancelled.Token));
        ticket.RecordManagedReturn(0);
        ticket.FinalizeOwnClaimAfterConfirmedDrain();
        Assert.False(ticket.HasDurableClaim);
        Assert.Empty(bridge.Events);
        Assert.Throws<InvalidOperationException>(() => ticket.RequireBeforeWork(CancellationToken.None));
    }

    [Fact]
    public void ConcurrentExecutionNeedsOneExactDurableClaimBeforeDispatch()
    {
        var root = Context(Path.GetTempPath()).Root;
        var token = new ClaimTokenV2(root, new string('c', 32), new string('d', 64));
        var bridge = new ClaimBridge { Acquire = () => token };
        var ticket = new DeferredBootstrapClaim(root, bridge);
        Parallel.For(0, 8, _ => {
            ticket.RequireBeforeWork(CancellationToken.None);
            Assert.True(ticket.HasDurableClaim);
        });
        Assert.Equal(new[] { "acquire" }, bridge.Events);
        ticket.RecordManagedReturn(0);
        ticket.FinalizeOwnClaimAfterConfirmedDrain();
        Assert.Equal(new[] { "acquire", "return:" + token.Generation, "retire:" + token.Generation }, bridge.Events);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExecutionRefusesMissingOrUncertainClaimWithoutReplay(bool uncertain)
    {
        var bridge = new ClaimBridge { Acquire = () => uncertain ? throw new IOException("fixture claim outcome unknown") : null };
        var ticket = new DeferredBootstrapClaim(Context(Path.GetTempPath()).Root, bridge);
        Assert.NotNull(Record.Exception(() => ticket.RequireBeforeWork(CancellationToken.None)));
        Assert.Throws<InvalidOperationException>(() => ticket.RequireBeforeWork(CancellationToken.None));
        Assert.False(ticket.HasDurableClaim);
        if (uncertain) Assert.Throws<InvalidOperationException>(() => ticket.RecordManagedReturn(0));
        ticket.RetainUnknown();
        Assert.Equal(new[] { "acquire" }, bridge.Events);
    }

    private sealed class Observer : IDisposable
    {
        internal int Disposals; internal bool Fail;
        public void Dispose() { Disposals++; if (Fail) throw new IOException("sanitized observer drain failure"); }
    }
    [Theory]
    [InlineData(false)][InlineData(true)]
    public void ObserverDrainsExactlyOnceBeforeSdkAndFailureNeverDispatches(bool fail) {
        var observer = new Observer { Fail = fail }; var handoff = new BootstrapObserverHandoffV2(observer); bool dispatched = false;
        int Dispatch() { Assert.False(handoff.ObserverActive); Assert.Equal(1, observer.Disposals); dispatched = true; return 0; }
        if (fail) {
            Assert.Throws<IOException>(() => handoff.RunSdkOnce(Dispatch)); Assert.False(dispatched);
            Assert.Throws<IOException>(() => handoff.Dispose()); Assert.Equal(1, observer.Disposals);
        } else {
            Assert.Equal(0, handoff.RunSdkOnce(Dispatch)); Assert.True(dispatched); handoff.Dispose(); handoff.Dispose(); Assert.Equal(1, observer.Disposals);
        }
        Assert.Throws<InvalidOperationException>(() => handoff.RunSdkOnce(Dispatch)); Assert.Equal(1, observer.Disposals);
        var cancelledObserver = new Observer(); var cancelled = new BootstrapObserverHandoffV2(cancelledObserver); cancelled.Dispose();
        Assert.Throws<InvalidOperationException>(() => cancelled.RunSdkOnce(() => throw new Exception("cancelled lifetime cannot dispatch"))); Assert.Equal(1, cancelledObserver.Disposals);
    }
    private sealed class Lifetime : IBootstrapLifetimeV2
    {
        internal readonly CancellationTokenSource Cancel = new CancellationTokenSource();
        private readonly List<string> events;
        public OriginalActorV2 Root { get; }
        internal Lifetime(OriginalActorV2 root, List<string> events) { Root = root; this.events = events; }
        public int ProcessLimit => 1;
        public int MemoryMiB => 128;
        public int MetadataConnections => 32;
        public bool DiscoveryChargeHeld => true;
        public CancellationToken Stopping => Cancel.Token;
        public void Dispose() { events.Add("lifetime-dispose"); Cancel.Dispose(); }
    }
    private sealed class Ticket : IOwnClaimTicketV2
    {
        private readonly List<string> events;
        public OriginalActorV2 Root { get; }
        public string Generation => new string('b', 32);
        internal Ticket(OriginalActorV2 root, List<string> events) { Root = root; this.events = events; }
        public void RecordManagedReturn(int code) => events.Add("managed-return:" + code);
        public void FinalizeOwnClaimAfterConfirmedDrain() => events.Add("finalize-own");
        public void RetainUnknown() => events.Add("retain-unknown");
        public void Dispose() => events.Add("ticket-dispose");
    }
    private sealed class Host : IBootstrapHostV2
    {
        internal readonly List<string> Events = new List<string>();
        internal readonly Lifetime Life;
        internal Func<RecoveryResultV2> Recovery;
        internal Func<IOwnClaimTicketV2?> Claim;
        internal bool Drained = true;
        internal Host(BootstrapContextV2 context) {
            Life = new Lifetime(context.Root, Events);
            Recovery = () => new RecoveryResultV2(RecoveryDispositionV2.ReadyWithoutWrites, 96, true, false);
            Claim = () => new Ticket(context.Root, Events);
        }
        public IBootstrapLifetimeV2 BeginDiscoveryLifetime(BootstrapContextV2 context) { Events.Add("lifetime"); return Life; }
        public RecoveryResultV2 RecoverBeforeOwnClaim(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime) { Events.Add("recovery"); return Recovery(); }
        public IOwnClaimTicketV2? TryAcquireOwnClaim(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime) { Events.Add("fresh-claim"); return Claim(); }
        public int RunMcp(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim) { Events.Add("model-dispatch"); return 0; }
        public bool ConfirmOriginalPrivateDrain(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim) { Events.Add("drain-proof"); return Drained; }
    }
    private static BootstrapContextV2 Context(string root) {
        var actual = IndexOwner.Current();
        return new BootstrapContextV2(new OriginalActorV2(actual.Pid, actual.CreationFileTime, actual.Image), root, new string('a', 64), new string('c', 64), 32, 128);
    }
    [Fact]
    public void CoordinatorOrdersRecoveryClaimDispatchAndProvenOwnRetirementOnce() {
        var context = Context(Path.Combine(Path.GetTempPath(), "unused-bootstrap-model")); var host = new Host(context); var coordinator = new BootstrapCoordinatorV2();
        var result = coordinator.Run(context, host);
        Assert.Equal(BootstrapDispositionV2.ManagedReturn, result.Disposition); Assert.True(result.OwnClaimFinalized);
        Assert.Equal(new[] { "lifetime", "recovery", "fresh-claim", "model-dispatch", "managed-return:0", "drain-proof", "finalize-own", "ticket-dispose", "lifetime-dispose" }, host.Events);
        Assert.Equal("UNKNOWN", result.ObservedTerminal); Assert.False(result.NativeUncertaintyCleared);
        Assert.Throws<InvalidOperationException>(() => coordinator.Run(context, host));
    }
    [Theory]
    [InlineData("capacity")][InlineData("uncertain")][InlineData("cancelled")][InlineData("claim-race")][InlineData("foreign-ticket")][InlineData("drain-unknown")]
    public void UnprovedOrConsumedAdmissionCannotDispatchOrRetirePeers(string mode) {
        var context = Context(Path.Combine(Path.GetTempPath(), "unused-bootstrap-model")); var host = new Host(context);
        if (mode == "capacity") host.Recovery = () => new RecoveryResultV2(RecoveryDispositionV2.CapacityRefused, 128, false, false);
        if (mode == "uncertain") host.Recovery = () => new RecoveryResultV2(RecoveryDispositionV2.FailedOrUncertain, 128, false, true);
        if (mode == "cancelled") host.Recovery = () => { host.Life.Cancel.Cancel(); return new RecoveryResultV2(RecoveryDispositionV2.ReadyWithoutWrites, 96, true, false); };
        if (mode == "claim-race") host.Claim = () => null;
        if (mode == "foreign-ticket") host.Claim = () => new Ticket(new OriginalActorV2(context.Root.Pid + 1, context.Root.CreationFileTime, context.Root.Image), host.Events);
        if (mode == "drain-unknown") host.Drained = false;
        var result = new BootstrapCoordinatorV2().Run(context, host);
        Assert.False(result.OwnClaimFinalized); Assert.DoesNotContain("finalize-own", host.Events);
        if (mode != "drain-unknown") Assert.DoesNotContain("model-dispatch", host.Events);
        else Assert.Contains("retain-unknown", host.Events);
        if (mode == "foreign-ticket") { Assert.True(result.UnverifiedOwnershipRetained); Assert.DoesNotContain("ticket-dispose", host.Events); Assert.DoesNotContain("retain-unknown", host.Events); }
        Assert.Equal("UNKNOWN", result.ObservedTerminal); Assert.False(result.NativeUncertaintyCleared);
    }
    [Fact]
    public void AvailableSlotSkipsReferenceScanButStillChecksForIncompleteRetention() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "Bootstrap97-" + Guid.NewGuid().ToString("N"));
        string active = Path.Combine(root, "state", "active");
        Directory.CreateDirectory(active);
        for (int n = 1; n <= 97; n++) {
            var claim = new IndexClaim { SchemaVersion = 1, Generation = n.ToString("x32"), Owner = new IndexOwner { Pid = int.MaxValue - n, CreationFileTime = (134000000000000000L + n).ToString(), Image = Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe") }, SnapshotSha256 = new string('a', 64), Version = "sanitized-bootstrap-fixture", State = "active", NativeOutcome = "UNKNOWN; fixture" };
            NativeIndexMaintenance.WriteNew(Path.Combine(active, claim.Generation + ".json"), claim);
        }
        // The reference scanner would reject this invalid UTF-8. No peer claim
        // needs to move for the launcher to acquire an available slot.
        File.WriteAllBytes(Path.Combine(root, "unreadable-reference.txt"), new byte[] { 0xff });
        var fence = new NativeReferenceFence(root);
        string prefix = "Local\\SiemensBootstrap97Fixture-" + Guid.NewGuid().ToString("N") + "-";
        string[] names = Enumerable.Range(0, 16).Select(n => prefix + n).ToArray();
        var recovered = ExistingRecoveryV2.RunCore(fence, 32, CancellationToken.None, names, _ => false);
        Assert.Equal(RecoveryDispositionV2.ReadyWithoutWrites, recovered.Disposition);
        Assert.Equal(97, recovered.ObservedActive);
        Assert.False(recovered.WritesStarted);
        Assert.False(Directory.Exists(Path.Combine(root, "state", "retained-inactive")));

        string incomplete = Path.Combine(root, "state", "retained-inactive", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(incomplete);
        File.WriteAllText(Path.Combine(incomplete, "plan.json"), "{}");
        var blocked = ExistingRecoveryV2.RunCore(fence, 32, CancellationToken.None, names, _ => false);
        Assert.Equal(RecoveryDispositionV2.CapacityRefused, blocked.Disposition);
        Assert.False(blocked.WritesStarted);
        Assert.Equal(97, Directory.GetFiles(active, "*.json").Length);
    }
    [Fact]
    public void ActualRecoveryAt128PrecedesFreshClaimAndRetainsAllOriginalUnknownEvidence() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "Bootstrap128-" + Guid.NewGuid().ToString("N"));
        string active = Path.Combine(root, "state", "active"); Directory.CreateDirectory(active);
        var originals = new Dictionary<string, NativeIndexWindows.Snapshot>();
        for (int n = 1; n <= 128; n++) {
            var claim = new IndexClaim { SchemaVersion = 1, Generation = n.ToString("x32"), Owner = new IndexOwner { Pid = int.MaxValue - n, CreationFileTime = (134000000000000000L + n).ToString(), Image = Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe") }, SnapshotSha256 = new string('a', 64), Version = "sanitized-bootstrap-fixture", State = "active", NativeOutcome = "UNKNOWN; fixture" };
            string path = Path.Combine(active, claim.Generation + ".json"); NativeIndexMaintenance.WriteNew(path, claim);
            using var file = new NativeIndexWindows.FileLease(path, true); file.Read(32768, out var metadata); originals.Add(claim.Generation, metadata);
        }
        string prefix = "Local\\SiemensBootstrap128Fixture-" + Guid.NewGuid().ToString("N") + "-";
        string[] names = Enumerable.Range(0, 16).Select(n => prefix + n).ToArray();
        var context = Context(root); var host = new Host(context); OwnGenerationV2? own = null;
        host.Recovery = () => {
            Assert.Equal(128, Directory.GetFiles(active, "*.json").Length);
            var recovered = ExistingRecoveryV2.RunCore(new NativeReferenceFence(root), 32, host.Life.Stopping, names, _ => false);
            Assert.Equal(RecoveryDispositionV2.RetainedEligibleUnknown, recovered.Disposition); Assert.Equal(96, recovered.ObservedActive); Assert.Equal("UNKNOWN", recovered.OriginalOutcome);
            return recovered;
        };
        host.Claim = () => {
            Assert.Equal(96, Directory.GetFiles(active, "*.json").Length);
            own = OwnGenerationV2.TryAcquire(root, context.Root, context.SnapshotSha256, "sanitized-bootstrap-fixture");
            Assert.NotNull(own); Assert.Equal(97, Directory.GetFiles(active, "*.json").Length); return own;
        };
        var result = new BootstrapCoordinatorV2().Run(context, host);
        Assert.Equal(BootstrapDispositionV2.ManagedReturn, result.Disposition); Assert.True(result.OwnClaimFinalized); Assert.NotNull(own);
        Assert.Equal(96, Directory.GetFiles(active, "*.json").Length);
        string batch = Assert.Single(Directory.GetDirectories(Path.Combine(root, "state", "retained-inactive")));
        var plan = NativeIndexMaintenance.Decode<IndexPlan>(File.ReadAllBytes(Path.Combine(batch, "plan.json"))); Assert.Equal(32, plan.Selected.Length);
        foreach (var before in originals) {
            string original = Path.Combine(active, before.Key + ".json"); if (!File.Exists(original)) original = Path.Combine(batch, before.Key + ".json");
            using var file = new NativeIndexWindows.FileLease(original, true); file.Read(32768, out var after); Assert.True(after.Same(before.Value));
        }
        using var receipt = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "state", "receipts", own!.Generation, "return-intent-v2.json")));
        Assert.Equal("UNKNOWN", receipt.RootElement.GetProperty("observedTerminal").GetString()); Assert.False(receipt.RootElement.GetProperty("nativeUncertaintyCleared").GetBoolean());
        Console.WriteLine(JsonSerializer.Serialize(new { root, state = "source-fixture-128-to-96-before-own-claim-97-to-96", originalClaims = 128, retained = 32, originalMetadataPreserved = true, mcpConnections = 0, nativeCalls = 0, jobAdmissionTested = false, appDomainBridgeTested = false }));
    }
    [Fact]
    public void PreSdkFailureDiagnosticCanDrainThroughExistingBoundedRecorder() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "BootstrapFailureDiagnostic-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(root, "trace.jsonl"); var owner = IndexOwner.Current();
        var recorder = new NativeStageRecorder(path, owner);
        var trace = new NativeIndexTrace("bootstrap-v2", details => recorder.Record("index-maintenance", details));
        trace.Phase("moves"); trace.Finish("refused", new IOException(NativeIndexCommitBudget.BootstrapMoveExceeded));
        Assert.True(recorder.Flush(250));
        using var doc = JsonDocument.Parse(File.ReadAllBytes(path)); Assert.Equal("bootstrap-v2", doc.RootElement.GetProperty("details").GetProperty("mode").GetString()); Assert.Equal("commit-deadline", doc.RootElement.GetProperty("details").GetProperty("error").GetString());
    }
    [Fact]
    public void BootstrapDiagnosticsKeepTheirOwnModeAndClassifyFixedDeadlines() {
        foreach (var sample in new[] {
            new { Mode = "bootstrap-v2", Error = NativeIndexCommitBudget.BootstrapPreflightExceeded, Code = "commit-deadline" },
            new { Mode = "bootstrap-v2", Error = NativeIndexCommitBudget.BootstrapMoveExceeded, Code = "commit-deadline" },
            new { Mode = "bootstrap-v2", Error = "Bounded index scan deadline exceeded; no commit.", Code = "scan-deadline" },
            new { Mode = "automatic", Error = "Short commit preflight deadline exceeded.", Code = "commit-deadline" } }) {
            object? captured = null; var trace = new NativeIndexTrace(sample.Mode, value => captured = value);
            trace.Phase("commit"); trace.Finish("refused", new IOException(sample.Error));
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(captured)); var detail = doc.RootElement;
            Assert.True(NativeIndexTrace.Valid(detail)); Assert.Equal(sample.Mode, detail.GetProperty("mode").GetString()); Assert.Equal(sample.Code, detail.GetProperty("error").GetString());
        }
        string root = Path.Combine(Path.GetTempPath(), "unused-bootstrap-diagnostic");
        var owner = new IndexOwner { Pid = 123, CreationFileTime = "134000000000000123", Image = Path.Combine(root, BootstrapWireV2.LauncherName) };
        byte[] raw = JsonSerializer.SerializeToUtf8Bytes(new { format = "siemens-native-stage-v1", utc = DateTimeOffset.UtcNow.ToString("o"), identity = owner,
            stage = "backend-entered", details = (object?)null, observedTerminal = "UNKNOWN", nativeOutcome = "Inspect native journals separately; this is lifecycle metadata." }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        Assert.True(NativeIndexMaintenance.LifecycleOnly(root, "state/bootstrap-v2-stages/" + owner.Pid + "-" + owner.CreationFileTime + ".jsonl", raw));
        Assert.True(NativeIndexMaintenance.LifecycleOnly(root, "state/launcher-stages/" + owner.Pid + "-" + owner.CreationFileTime + ".jsonl", raw));
    }
    [Fact]
    public void BootstrapClockIsExplicitAndKeepsAutomaticAndManualLimits() {
        Assert.Equal(10000, NativeIndexScanBudget.Milliseconds(NativeIndexScanMode.BootstrapV2));
        Assert.Equal(10000, NativeIndexScanBudget.Milliseconds(NativeIndexScanMode.Automatic)); Assert.Equal(30000, NativeIndexScanBudget.Milliseconds(NativeIndexScanMode.Manual));
        NativeIndexScanBudget.Check(10000, NativeIndexScanMode.BootstrapV2);
        Assert.Throws<IOException>(() => NativeIndexScanBudget.Check(10001, NativeIndexScanMode.BootstrapV2));
        Assert.Equal(500, NativeIndexCommitBudget.PreflightMilliseconds(NativeIndexScanMode.Automatic)); Assert.Equal(2000, NativeIndexCommitBudget.PreflightMilliseconds(NativeIndexScanMode.Manual));
        NativeIndexCommitBudget.CheckBootstrapPreflight(907); NativeIndexCommitBudget.CheckBootstrapPreflight(2000);
        Assert.Equal(NativeIndexCommitBudget.BootstrapPreflightExceeded, Assert.Throws<IOException>(() => NativeIndexCommitBudget.CheckBootstrapPreflight(2001)).Message);
        NativeIndexCommitBudget.CheckBootstrapMoves(3000);
        Assert.Equal(1000, NativeIndexCommitBudget.MoveMilliseconds); // ordinary automatic/manual unchanged
        Assert.Equal(NativeIndexCommitBudget.BootstrapMoveExceeded, Assert.Throws<IOException>(() => NativeIndexCommitBudget.CheckBootstrapMoves(3001)).Message);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => NativeIndexCommitBudget.BeginBootstrapMoves(cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => NativeIndexCommitBudget.CheckBootstrapPreflight(907, cancelled.Token));
        Assert.Throws<ArgumentException>(() => new RecoveryResultV2(RecoveryDispositionV2.CapacityRefused, 128, false, true));
    }
    [Fact]
    public void ExistingNoMoveRecoveryReportsReadyWithoutChangingClaims() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "BootstrapEmpty-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "state", "active"));
        string prefix = "Local\\SiemensBootstrapEmptyFixture-" + Guid.NewGuid().ToString("N") + "-";
        var result = ExistingRecoveryV2.RunCore(new NativeReferenceFence(root), 32, default, Enumerable.Range(0, 16).Select(n => prefix + n).ToArray(), _ => false);
        Assert.Equal(RecoveryDispositionV2.ReadyWithoutWrites, result.Disposition); Assert.Equal(0, result.ObservedActive); Assert.False(result.WritesStarted);
        Assert.False(Directory.Exists(Path.Combine(root, "state", "retained-inactive")));
    }
    [Fact]
    public void FullIndexFreshAdmissionRefusesAndDisposeNeverRetiresUncertainClaim() {
        string root = Path.Combine(Environment.GetEnvironmentVariable("SIEMENS_MCP_DIAGNOSTIC_ROOT") ?? Path.GetTempPath(), "BootstrapOwn-" + Guid.NewGuid().ToString("N"));
        string active = Path.Combine(root, "state", "active"); Directory.CreateDirectory(active); var context = Context(root);
        using var own = OwnGenerationV2.TryAcquire(root, context.Root, context.SnapshotSha256, "fixture"); Assert.NotNull(own);
        own!.RecordManagedReturn(0); own.RetainUnknown(); own.Dispose();
        Assert.True(File.Exists(Path.Combine(active, own.Generation + ".json"))); Assert.Throws<InvalidOperationException>(() => own.FinalizeOwnClaimAfterConfirmedDrain());
        for (int n = 1; n < 128; n++) File.WriteAllBytes(Path.Combine(active, n.ToString("x32") + ".json"), Array.Empty<byte>());
        Assert.Null(OwnGenerationV2.TryAcquire(root, context.Root, context.SnapshotSha256, "fixture")); Assert.Equal(128, Directory.GetFiles(active, "*.json").Length);
    }
}
