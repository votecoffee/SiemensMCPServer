using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    // Separate sanitized fixture executable. No SDK, engineering API or MCP
    // dispatch is linked. It cannot stand in for the staged full backend.
    internal static class FixtureMain
    {
        public static int Main() { Console.Error.WriteLine("Use the isolated fixture's ABI-v2 launcher."); return 1; }
    }
    public sealed class BackendEntryV2 : BootstrapEntryPointV2
    {
        private int entered;
        public override BootstrapResultV2 Run(LauncherBridgeV2 bridge) {
            if (Interlocked.Exchange(ref entered, 1) != 0) throw new InvalidOperationException("Fixture entry consumed.");
            var selected = bridge.GetSelection(); selected.Validate(); var context = selected.Context;
            string marker = Path.Combine(context.PhysicalRoot, "isolated-fixture.json");
            if (File.ReadAllText(marker) != "siemens-bootstrap-v2-isolated-source-fixture\n") throw new InvalidDataException("Explicit isolated fixture marker missing.");
            var host = new FixtureHost(context, bridge); var result = new BootstrapCoordinatorV2().Run(context, host);
            File.WriteAllBytes(Path.Combine(context.PhysicalRoot, "fixture-result.json"), JsonSerializer.SerializeToUtf8Bytes(new {
                format = "siemens-bootstrap-v2-isolated-source-fixture", root = context.Root, result.Disposition, result.ManagedReturnCode, result.HostDispatchEntered, result.OwnClaimFinalized,
                result.ObservedTerminal, result.NativeUncertaintyCleared, events = host.Events, counts = host.Counts,
                sameOriginalOsProcess = IndexOwner.Current().Pid == context.Root.Pid, actualMcpConnections = 0, nativeCalls = 0,
                clockContract = BootstrapWireV2.ClockContract, scanMilliseconds = NativeIndexScanBudget.BootstrapMilliseconds, preflightMilliseconds = NativeIndexCommitBudget.BootstrapPreflightMilliseconds, moveMilliseconds = NativeIndexCommitBudget.BootstrapMoveMilliseconds,
                loadedEngineeringOrMcpSdk = AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name!.StartsWith("Siemens.Engineering", StringComparison.Ordinal) || a.GetName().Name!.StartsWith("ModelContextProtocol", StringComparison.Ordinal)) }));
            return result;
        }
    }
    internal sealed class FixtureHost : IBootstrapHostV2
    {
        internal readonly List<string> Events = new List<string>();
        internal readonly List<int> Counts = new List<int>();
        private readonly BootstrapContextV2 context;
        private readonly LauncherBridgeV2 bridge;
        internal FixtureHost(BootstrapContextV2 context, LauncherBridgeV2 bridge) { this.context = context; this.bridge = bridge; }
        private void Stage(string value) { Events.Add(value); Counts.Add(Directory.GetFiles(Path.Combine(context.PhysicalRoot, "state", "active"), "*.json").Length); }
        public IBootstrapLifetimeV2 BeginDiscoveryLifetime(BootstrapContextV2 ignored) {
            OwnedWorkerJob.Install(1, context.MetadataMemoryMiB);
            string prefix = "Local\\SiemensBootstrapV2Fixture-" + NativeIndexWindows.Hash(System.Text.Encoding.UTF8.GetBytes(context.PhysicalRoot)) + "-metadata-";
            NativeHostLifetime.Install(context.MetadataConnections, 15, prefix);
            var input = new BootstrapInputV2();
            NativeLifecycleDiagnostics.Start(); NativeLifecycleDiagnostics.Record("metadata-lifetime-installed", NativeHostLifetime.Identity);
            NativeReferenceFence.Configure(context.MetadataConnections); Stage("existing-lifetime-once");
            return new FixtureLifetime(context, input);
        }
        public RecoveryResultV2 RecoverBeforeOwnClaim(BootstrapContextV2 ignored, IBootstrapLifetimeV2 lifetime) {
            Stage("recovery-before-claim");
            string prefix = "Local\\SiemensBootstrapV2Fixture-" + NativeIndexWindows.Hash(System.Text.Encoding.UTF8.GetBytes(context.PhysicalRoot)) + "-legacy-";
            var result = ExistingRecoveryV2.RunCore(NativeReferenceFence.Current!, context.MetadataConnections, lifetime.Stopping, Enumerable.Range(0, 16).Select(n => prefix + n).ToArray(), _ => false);
            Stage("recovery-complete"); return result;
        }
        public IOwnClaimTicketV2? TryAcquireOwnClaim(BootstrapContextV2 ignored, IBootstrapLifetimeV2 lifetime) {
            Stage("fresh-original-bridge-claim"); var token = bridge.AcquireOwnClaim(); Stage("own-claim-acquired");
            return token == null ? null : new FixtureTicket(bridge, token, () => Stage("own-claim-retired"));
        }
        public int RunMcp(BootstrapContextV2 ignored, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim) { Stage("fixture-model-dispatch-no-mcp"); return 0; }
        public bool ConfirmOriginalPrivateDrain(BootstrapContextV2 ignored, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim) {
            Stage("original-private-job-drain-check"); return OwnedWorkerJob.TryMetadataBudget(context.MetadataMemoryMiB, out bool gone) && gone;
        }
        private sealed class FixtureLifetime : IBootstrapLifetimeV2
        {
            private readonly BootstrapContextV2 context; private readonly BootstrapInputV2 input;
            internal FixtureLifetime(BootstrapContextV2 context, BootstrapInputV2 input) { this.context = context; this.input = input; }
            public OriginalActorV2 Root => context.Root;
            public int ProcessLimit => 1;
            public int MemoryMiB => context.MetadataMemoryMiB;
            public int MetadataConnections => context.MetadataConnections;
            public bool DiscoveryChargeHeld => NativeHostLifetime.Identity != null;
            public CancellationToken Stopping => NativeHostLifetime.Stopping;
            public void Dispose() => input.Dispose();
        }
        private sealed class FixtureTicket : IOwnClaimTicketV2
        {
            private readonly LauncherBridgeV2 bridge; private readonly ClaimTokenV2 token; private readonly Action retired;
            internal FixtureTicket(LauncherBridgeV2 bridge, ClaimTokenV2 token, Action retired) { token.Validate(); this.bridge = bridge; this.token = token; this.retired = retired; }
            public OriginalActorV2 Root => token.Root;
            public string Generation => token.Generation;
            public void RecordManagedReturn(int code) => bridge.RecordManagedReturn(token, code);
            public void FinalizeOwnClaimAfterConfirmedDrain() { bridge.RetireOwnClaim(token); retired(); }
            public void RetainUnknown() => bridge.RetainOwnClaimUnknown(token);
            public void Dispose() { }
        }
    }
}
