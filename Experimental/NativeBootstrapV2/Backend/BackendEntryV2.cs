using System;
using System.IO;
using System.Linq;
using System.Threading;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    public sealed class BackendEntryV2 : BootstrapEntryPointV2
    {
        private int entered;
        public override BootstrapResultV2 Run(LauncherBridgeV2 bridge) {
            if (Interlocked.Exchange(ref entered, 1) != 0) throw new InvalidOperationException("Selected bootstrap entry is consumed.");
            var selected = bridge.GetSelection(); selected.Validate();
            var result = new BootstrapCoordinatorV2().Run(selected.Context, new AdmittedBackendV2(selected, bridge));
            if (!NativeLifecycleDiagnostics.FlushBootstrap()) Console.Error.WriteLine("Bootstrap v2 diagnostic flush is unconfirmed; retain original evidence.");
            Console.Error.WriteLine("Bootstrap v2 managed completion: disposition=" + result.Disposition + "; hostDispatchEntered=" + result.HostDispatchEntered + "; ownClaimFinalized=" + result.OwnClaimFinalized + "; observedTerminal=UNKNOWN");
            return result;
        }
    }
    internal sealed class AdmittedBackendV2 : IBootstrapHostV2
    {
        private readonly SelectedBootstrapV2 selected;
        private readonly LauncherBridgeV2 bridge;
        private bool lifetimeStarted;
        internal static bool HostDisposed;
        internal AdmittedBackendV2(SelectedBootstrapV2 selected, LauncherBridgeV2 bridge) { this.selected = selected; this.bridge = bridge; }
        public IBootstrapLifetimeV2 BeginDiscoveryLifetime(BootstrapContextV2 context) {
            if (lifetimeStarted) throw new InvalidOperationException("Discovery lifetime already consumed."); lifetimeStarted = true;
            var current = IndexOwner.Current();
            if (current.Pid != context.Root.Pid || current.CreationFileTime != context.Root.CreationFileTime || !NativeIndexWindows.SameImage(current.Image, context.Root.Image)) throw new InvalidDataException("Original backend actor mismatch.");
            var initial = new SafeguardStore(Path.Combine(context.PhysicalRoot, "settings", "safeguards.json")).Current();
            if (initial.MaxMetadataFrontends != context.MetadataConnections || Math.Min(initial.MetadataJobMemoryMiB, initial.MaxOwnedJobMemoryMiB) != context.MetadataMemoryMiB) throw new IOException("Selected discovery policy mismatch.");
            OwnedWorkerJob.Install(1, context.MetadataMemoryMiB);
            NativeHostLifetime.Install(context.MetadataConnections, initial.StdioDrainTimeoutSeconds);
            var input = new BootstrapInputV2();
            try {
                NativeLifecycleDiagnostics.Start();
                NativeLifecycleDiagnostics.Record("metadata-lifetime-installed", NativeHostLifetime.Identity);
                NativeReferenceFence.Configure(context.MetadataConnections);
                NativeWorkAdmission.Configure(initial.MaxMcpFrontends, initial.MaxProcessTreeSize, initial.MaxOwnedJobMemoryMiB, context.MetadataMemoryMiB);
                ResourceOwnership.Initialize(initial.MaxOwnedResources);
                return new Lifetime(context, input);
            } catch { input.Dispose(); throw; }
        }
        public RecoveryResultV2 RecoverBeforeOwnClaim(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime) {
            var result = ExistingRecoveryV2.Run(context, lifetime); NativeLifecycleDiagnostics.Record("bootstrap-recovery-returned"); return result;
        }
        public IOwnClaimTicketV2? TryAcquireOwnClaim(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime) {
            lifetime.Stopping.ThrowIfCancellationRequested(); NativeLifecycleDiagnostics.Record("bootstrap-claim-requested"); var token = bridge.AcquireOwnClaim();
            NativeLifecycleDiagnostics.Record(token == null ? "bootstrap-claim-refused" : "bootstrap-claim-acquired");
            return token == null ? null : new RemoteTicket(bridge, token);
        }
        public int RunMcp(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim) {
            HostDisposed = false;
            string[] args = { "--tia-version=" + selected.TiaVersion, "--settings-file=" + Path.Combine(context.PhysicalRoot, "settings", "safeguards.json"),
                "--artifact-root=" + Path.Combine(context.PhysicalRoot, "state", "sessions"), "--extensions-root=" + Path.Combine(context.PhysicalRoot, "extensions") };
            if (selected.AllowWrites) args = args.Concat(new[] { "--allow-writes" }).ToArray();
            if (!(lifetime is Lifetime own) || !context.Root.Same(own.Root)) throw new InvalidOperationException("Original local lifetime required for SDK handoff.");
            return own.RunSdkOnce(() => {
                NativeLifecycleDiagnostics.Record("bootstrap-observer-drained"); lifetime.Stopping.ThrowIfCancellationRequested();
                NativeLifecycleDiagnostics.Record("bootstrap-sdk-dispatch");
                return SiemensMCPServer.Mcp.Program.RunAsync(args).GetAwaiter().GetResult();
            });
        }
        public bool ConfirmOriginalPrivateDrain(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim) {
            if (!HostDisposed || !context.Root.Same(claim.Root)) return false;
            if (!OwnedWorkerJob.TryMetadataBudget(context.MetadataMemoryMiB, out bool gone) || !gone) return false;
            // Job membership alone cannot clear worker/attachment evidence.
            // Reuse the exact existing typed resource reader and generation lock.
            return ResourceOwnership.Current.ConfirmOwnBootstrapDrain();
        }
        private sealed class Lifetime : IBootstrapLifetimeV2
        {
            private readonly BootstrapObserverHandoffV2 handoff;
            private readonly BootstrapContextV2 context;
            internal Lifetime(BootstrapContextV2 context, BootstrapInputV2 input) { this.context = context; handoff = new BootstrapObserverHandoffV2(input); }
            public OriginalActorV2 Root => context.Root;
            public int ProcessLimit => 1;
            public int MemoryMiB => context.MetadataMemoryMiB;
            public int MetadataConnections => context.MetadataConnections;
            public bool DiscoveryChargeHeld => NativeHostLifetime.Identity != null;
            public CancellationToken Stopping => NativeHostLifetime.Stopping;
            internal int RunSdkOnce(Func<int> dispatch) => handoff.RunSdkOnce(dispatch);
            public void Dispose() => handoff.Dispose(); // Job and discovery charge stay until OS teardown.
        }
        private sealed class RemoteTicket : IOwnClaimTicketV2
        {
            private readonly LauncherBridgeV2 bridge;
            private readonly ClaimTokenV2 token;
            internal RemoteTicket(LauncherBridgeV2 bridge, ClaimTokenV2 token) { token.Validate(); this.bridge = bridge; this.token = token; }
            public OriginalActorV2 Root => token.Root;
            public string Generation => token.Generation;
            public void RecordManagedReturn(int code) => bridge.RecordManagedReturn(token, code);
            public void FinalizeOwnClaimAfterConfirmedDrain() => bridge.RetireOwnClaim(token);
            public void RetainUnknown() => bridge.RetainOwnClaimUnknown(token);
            public void Dispose() { }
        }
    }
}
