using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    [Serializable]
    public sealed class OriginalActorV2
    {
        public int Pid { get; }
        public string CreationFileTime { get; }
        public string Image { get; }
        public OriginalActorV2(int pid, string creationFileTime, string image) {
            if (pid < 1 || !long.TryParse(creationFileTime, out long birth) || birth <= 0 || !Path.IsPathRooted(image)) throw new ArgumentException("Original actor identity required.");
            Pid = pid; CreationFileTime = creationFileTime; Image = Path.GetFullPath(image);
        }
        public bool Same(OriginalActorV2 other) => other != null && Pid == other.Pid && CreationFileTime == other.CreationFileTime && Image.Equals(other.Image, StringComparison.OrdinalIgnoreCase);
    }
    [Serializable]
    public sealed class BootstrapContextV2
    {
        public const int Abi = 2;
        public const int ActiveClaimLimit = 128;
        public OriginalActorV2 Root { get; }
        public string PhysicalRoot { get; }
        public string SnapshotSha256 { get; }
        public string PolicySha256 { get; }
        public int MetadataConnections { get; }
        public int MetadataMemoryMiB { get; }
        public BootstrapContextV2(OriginalActorV2 root, string physicalRoot, string snapshotSha256, string policySha256, int metadataConnections, int metadataMemoryMiB) {
            bool Digest(string value) => value != null && value.Length == 64 && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
            if (root == null || !Path.IsPathRooted(physicalRoot) || !Digest(snapshotSha256) || !Digest(policySha256) || metadataConnections < 1 || metadataConnections > 64 || metadataMemoryMiB < 64 || metadataMemoryMiB > 16384) throw new ArgumentException("Verified selection and existing discovery policy required.");
            Root = root; PhysicalRoot = Path.GetFullPath(physicalRoot); SnapshotSha256 = snapshotSha256; PolicySha256 = policySha256; MetadataConnections = metadataConnections; MetadataMemoryMiB = metadataMemoryMiB;
        }
    }
    public enum RecoveryDispositionV2 { ReadyWithoutWrites, RetainedEligibleUnknown, CapacityRefused, FailedOrUncertain }
    [Serializable]
    public sealed class RecoveryResultV2
    {
        public RecoveryDispositionV2 Disposition { get; }
        public int ObservedActive { get; }
        public bool CompleteProof { get; }
        public bool WritesStarted { get; }
        public string OriginalOutcome => "UNKNOWN";
        public bool NativeUncertaintyCleared => false;
        public RecoveryResultV2(RecoveryDispositionV2 disposition, int observedActive, bool completeProof, bool writesStarted) {
            if (!Enum.IsDefined(typeof(RecoveryDispositionV2), disposition) || observedActive < 0 || observedActive > BootstrapContextV2.ActiveClaimLimit) throw new ArgumentOutOfRangeException();
            if ((disposition == RecoveryDispositionV2.ReadyWithoutWrites || disposition == RecoveryDispositionV2.RetainedEligibleUnknown) && !completeProof) throw new ArgumentException("Complete current proof is required before admission.");
            if (disposition == RecoveryDispositionV2.ReadyWithoutWrites && writesStarted || disposition == RecoveryDispositionV2.RetainedEligibleUnknown && !writesStarted || disposition == RecoveryDispositionV2.CapacityRefused && writesStarted) throw new ArgumentException("Started writes cannot be relabeled as a clean capacity refusal.");
            Disposition = disposition; ObservedActive = observedActive; CompleteProof = completeProof; WritesStarted = writesStarted;
        }
    }
    // Implementations remain domain-local. A future launcher bridge transports
    // only verified DTOs/claim tokens; CancellationToken is not an AppDomain wire ABI.
    public interface IBootstrapLifetimeV2 : IDisposable
    {
        OriginalActorV2 Root { get; }
        int ProcessLimit { get; }
        int MemoryMiB { get; }
        int MetadataConnections { get; }
        bool DiscoveryChargeHeld { get; }
        CancellationToken Stopping { get; }
        // Dispose releases managed observers only. It must not close a kill-on-
        // close Job containing this still-live root or retire a peer's charge.
    }
    public interface IOwnClaimTicketV2 : IDisposable
    {
        OriginalActorV2 Root { get; }
        string Generation { get; }
        void RecordManagedReturn(int code); // never an observed OS/native exit
        void FinalizeOwnClaimAfterConfirmedDrain();
        void RetainUnknown();
        // Dispose alone never moves/clears a claim, retries an intent or asserts
        // another actor's exit. Foreign/unverified tickets are not disposed here.
    }
    public interface IBootstrapHostV2
    {
        IBootstrapLifetimeV2 BeginDiscoveryLifetime(BootstrapContextV2 context);
        RecoveryResultV2 RecoverBeforeOwnClaim(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime);
        // Must freshly recheck count under the original claim mutex; a prior
        // ObservedActive value is not a reservation. Null means no claim acquired.
        IOwnClaimTicketV2? TryAcquireOwnClaim(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime);
        int RunMcp(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim);
        bool ConfirmOriginalPrivateDrain(BootstrapContextV2 context, IBootstrapLifetimeV2 lifetime, IOwnClaimTicketV2 claim);
    }
    public enum BootstrapDispositionV2 { ManagedReturn, CapacityRefused, Cancelled, FailedOrUncertain }
    [Serializable]
    public sealed class BootstrapResultV2
    {
        public BootstrapDispositionV2 Disposition { get; }
        public int? ManagedReturnCode { get; }
        public bool HostDispatchEntered { get; }
        public bool OwnClaimFinalized { get; }
        public bool UnverifiedOwnershipRetained { get; }
        public bool CleanupFailed { get; }
        public string ObservedTerminal => "UNKNOWN";
        public bool NativeUncertaintyCleared => false;
        internal BootstrapResultV2(BootstrapDispositionV2 disposition, int? code, bool hostEntered, bool finalized, bool unverified, bool cleanupFailed) {
            Disposition = disposition; ManagedReturnCode = code; HostDispatchEntered = hostEntered; OwnClaimFinalized = finalized; UnverifiedOwnershipRetained = unverified; CleanupFailed = cleanupFailed;
        }
    }
}
