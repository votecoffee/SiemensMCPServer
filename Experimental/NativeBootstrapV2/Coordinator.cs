using System;
using System.Linq;
using System.Threading;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    // Used only by the explicitly staged ABI-v2 adapter and isolated controls.
    // The ordinary production v1 route never instantiates this class.
    public sealed class BootstrapCoordinatorV2
    {
        private int consumed;
        public BootstrapResultV2 Run(BootstrapContextV2 context, IBootstrapHostV2 host) {
            if (context == null || host == null) throw new ArgumentNullException();
            if (Interlocked.CompareExchange(ref consumed, 1, 0) != 0) throw new InvalidOperationException("This original bootstrap attempt is consumed; no replay.");
            IBootstrapLifetimeV2? lifetime = null; IOwnClaimTicketV2? ticket = null;
            bool lifetimeBound = false, ticketBound = false, finalized = false, hostEntered = false, unverified = false, cleanupFailed = false;
            int? code = null; var disposition = BootstrapDispositionV2.FailedOrUncertain;
            try {
                lifetime = host.BeginDiscoveryLifetime(context) ?? throw new InvalidOperationException("Original lifetime missing.");
                lifetimeBound = context.Root.Same(lifetime.Root);
                if (!lifetimeBound) { unverified = true; throw new InvalidOperationException("Foreign lifetime must remain untouched."); }
                if (lifetime.ProcessLimit != 1 || lifetime.MemoryMiB != context.MetadataMemoryMiB || lifetime.MetadataConnections != context.MetadataConnections || !lifetime.DiscoveryChargeHeld) throw new InvalidOperationException("Existing discovery charge must be established exactly once.");
                lifetime.Stopping.ThrowIfCancellationRequested();
                var recovery = host.RecoverBeforeOwnClaim(context, lifetime) ?? throw new InvalidOperationException("Recovery result missing.");
                if (recovery.Disposition == RecoveryDispositionV2.CapacityRefused) disposition = BootstrapDispositionV2.CapacityRefused;
                else if (recovery.Disposition != RecoveryDispositionV2.FailedOrUncertain) {
                    if (!recovery.CompleteProof || recovery.NativeUncertaintyCleared) throw new InvalidOperationException("Unproved recovery cannot admit a host.");
                    lifetime.Stopping.ThrowIfCancellationRequested();
                    ticket = host.TryAcquireOwnClaim(context, lifetime);
                    if (ticket == null) disposition = BootstrapDispositionV2.CapacityRefused;
                    else {
                        ticketBound = context.Root.Same(ticket.Root);
                        if (!ticketBound) { unverified = true; throw new InvalidOperationException("Foreign claim must remain untouched."); }
                        if (ticket.Generation == null || ticket.Generation.Length != 32 || !ticket.Generation.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) throw new InvalidOperationException("Original claim token required.");
                        lifetime.Stopping.ThrowIfCancellationRequested();
                        hostEntered = true; code = host.RunMcp(context, lifetime, ticket); ticket.RecordManagedReturn(code.Value);
                        if (host.ConfirmOriginalPrivateDrain(context, lifetime, ticket)) { ticket.FinalizeOwnClaimAfterConfirmedDrain(); finalized = true; disposition = BootstrapDispositionV2.ManagedReturn; }
                    }
                }
            } catch (OperationCanceledException) { disposition = BootstrapDispositionV2.Cancelled; }
            catch (Exception) { disposition = BootstrapDispositionV2.FailedOrUncertain; }
            finally {
                if (ticketBound && ticket != null) {
                    if (!finalized) { try { ticket.RetainUnknown(); } catch { cleanupFailed = true; } }
                    try { ticket.Dispose(); } catch { cleanupFailed = true; }
                }
                if (lifetimeBound && lifetime != null) { try { lifetime.Dispose(); } catch { cleanupFailed = true; } }
            }
            if (cleanupFailed) disposition = BootstrapDispositionV2.FailedOrUncertain;
            return new BootstrapResultV2(disposition, code, hostEntered, finalized, unverified, cleanupFailed);
        }
    }
}
