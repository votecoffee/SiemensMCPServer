using System;
using System.Threading;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    // The frozen coordinator needs a one-use ticket before starting the SDK.
    // This ticket binds the admitted original in memory. Only the launcher
    // bridge can promote it to a durable claim, before execution dispatch.
    internal sealed class DeferredBootstrapClaim : IOwnClaimTicketV2
    {
        private readonly object sync = new object();
        private readonly LauncherBridgeV2 bridge;
        private ClaimTokenV2? token;
        private bool attempted, uncertain, returned, settled;

        public OriginalActorV2 Root { get; }
        public string Generation { get; } = Guid.NewGuid().ToString("N"); // In-memory coordinator ticket only.
        internal bool HasDurableClaim { get { lock (sync) return token != null; } }

        internal DeferredBootstrapClaim(OriginalActorV2 root, LauncherBridgeV2 bridge)
        {
            Root = root;
            this.bridge = bridge;
        }

        internal void RequireBeforeWork(CancellationToken stopping)
        {
            lock (sync) {
                stopping.ThrowIfCancellationRequested();
                if (returned || settled) throw new InvalidOperationException("Original claim ticket has ended.");
                if (token != null) return;
                if (attempted) throw new InvalidOperationException("Original claim acquisition was already attempted. No work dispatched.");
                attempted = true;
                NativeLifecycleDiagnostics.Record("bootstrap-claim-requested");
                try {
                    var acquired = bridge.AcquireOwnClaim();
                    if (acquired != null) {
                        acquired.Validate();
                        if (!Root.Same(acquired.Root)) throw new InvalidOperationException("Foreign execution claim must remain untouched.");
                        token = acquired;
                    }
                } catch { uncertain = true; throw; }
                NativeLifecycleDiagnostics.Record(token == null ? "bootstrap-claim-refused" : "bootstrap-claim-acquired");
                if (token == null) throw new InvalidOperationException("Native generation capacity unavailable. No work dispatched.");
                stopping.ThrowIfCancellationRequested();
            }
        }

        public void RecordManagedReturn(int code)
        {
            lock (sync) {
                if (returned || settled || uncertain) throw new InvalidOperationException("Original claim return is consumed or unconfirmed.");
                returned = true;
                if (token != null) bridge.RecordManagedReturn(token, code);
            }
        }

        public void FinalizeOwnClaimAfterConfirmedDrain()
        {
            lock (sync) {
                if (!returned || settled) throw new InvalidOperationException("Original claim ticket cannot be settled.");
                settled = true;
                if (token != null) bridge.RetireOwnClaim(token);
            }
        }

        public void RetainUnknown()
        {
            lock (sync) {
                if (settled) return;
                settled = true;
                if (token != null) bridge.RetainOwnClaimUnknown(token);
            }
        }

        public void Dispose() { } // The launcher still owns any durable claim and its policy lease.
    }
}
