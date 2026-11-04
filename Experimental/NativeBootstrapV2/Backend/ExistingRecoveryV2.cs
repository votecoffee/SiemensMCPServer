using System;
using System.IO;
using System.Linq;
using System.Threading;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    internal static class ExistingRecoveryV2
    {
        internal static RecoveryResultV2 Run(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime) {
            var current = IndexOwner.Current();
            if (!context.Root.Same(lifetime.Root) || current.Pid != context.Root.Pid || current.CreationFileTime != context.Root.CreationFileTime || !NativeIndexWindows.SameImage(current.Image, context.Root.Image) || !NativeIndexWindows.SameImage(current.Image, Path.Combine(context.PhysicalRoot, BootstrapWireV2.LauncherName)) || !lifetime.DiscoveryChargeHeld) throw new InvalidDataException("Original admitted V2 process required.");
            var fence = NativeReferenceFence.Current ?? throw new InvalidDataException("Original reference participant missing.");
            // AppDomain.BaseDirectory retains a trailing separator; the fence
            // constructor trims it. Compare canonical directory spellings.
            if (!string.Equals(fence.Root, Path.GetFullPath(context.PhysicalRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Recovery must share the physical ledger.");
            using var policy = new NativeIndexWindows.FileLease(Path.Combine(context.PhysicalRoot, "settings", "safeguards.json"), true);
            policy.Read(1048576, out var pin);
            if (pin.Sha256 != context.PolicySha256) throw new IOException("Bootstrap policy changed.");
            Directory.CreateDirectory(Path.Combine(context.PhysicalRoot, "state", "active"));
            return RunCore(fence, context.MetadataConnections, lifetime.Stopping);
        }
        // Only the source fixture supplies isolated legacy names/coverage.
        // The production adapter above always uses the complete existing audit.
        internal static RecoveryResultV2 RunCore(NativeReferenceFence fence, int reserve, CancellationToken stopping, string[]? fixtureNames = null, Func<IndexClaim, bool>? fixtureCoverage = null) {
            var attempt = new NativeIndexMaintenance.AutomaticAttempt();
            var trace = new NativeIndexTrace("bootstrap-v2", details => NativeLifecycleDiagnostics.Record("index-maintenance", details));
            string outcome = "refused"; Exception? failure = null;
            int Count() {
                string active = Path.Combine(fence.Root, "state", "active");
                NativeIndexWindows.Ordinary(active);
                return Directory.EnumerateFiles(active, "*.json").Take(129).Count();
            }
            try {
                stopping.ThrowIfCancellationRequested();
                string state = NativeIndexMaintenance.BootstrapV2(fence, reserve, fixtureNames, fixtureCoverage, trace, stopping, attempt);
                int count = Count();
                if (count > 128) throw new IOException("Active index exceeds its unchanged bound.");
                if (state == "headroom-satisfied") { outcome = "headroom-satisfied"; return new RecoveryResultV2(RecoveryDispositionV2.ReadyWithoutWrites, count, true, false); }
                if (state == "headroom-restored-unknown-outcomes-retained") { outcome = "applied"; return new RecoveryResultV2(RecoveryDispositionV2.RetainedEligibleUnknown, count, true, true); }
                return new RecoveryResultV2(RecoveryDispositionV2.CapacityRefused, count, false, false);
            } catch (OperationCanceledException ex) when (!attempt.WritesStarted) { failure = ex; throw; }
            catch (Exception ex) {
                failure = ex; int count; try { count = Count(); } catch { count = 128; }
                return new RecoveryResultV2(RecoveryDispositionV2.FailedOrUncertain, Math.Min(count, 128), false, attempt.WritesStarted);
            } finally { trace.Finish(outcome, failure); }
        }
    }
}
