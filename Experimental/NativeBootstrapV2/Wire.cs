using System;
using System.IO;
using System.Linq;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2
{
    // The only cross-AppDomain ABI. Lifetime objects and cancellation tokens
    // remain in the selected backend. No caller supplies actor/snapshot authority.
    public static class BootstrapWireV2
    {
        public const string LauncherName = "SiemensMCPServer.NativeLauncherV2.exe";
        public const string BackendType = "SiemensMCPServer.Experimental.NativeBootstrapV2.BackendEntryV2";
        public const string ContractName = "SiemensMCPServer.NativeBootstrapV2.dll";
        public const string SelectorRelative = "launcher/bootstrap-v2-current.json";
        public const string ClockContract = "bootstrap-v2-scan10000-preflight2000-moves3000-v1";
        public static bool Hex(string value, int size) => value != null && value.Length == size && value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
    }
    [Serializable]
    public sealed class SelectedBootstrapV2
    {
        public int Abi { get; }
        public BootstrapContextV2 Context { get; }
        public string TiaVersion { get; }
        public bool AllowWrites { get; }
        public SelectedBootstrapV2(BootstrapContextV2 context, string tiaVersion, bool allowWrites) {
            Abi = BootstrapContextV2.Abi; Context = context; TiaVersion = tiaVersion; AllowWrites = allowWrites; Validate();
        }
        public void Validate() {
            if (Abi != 2 || Context == null || Context.Root == null || !new[] { "V15.1", "V16", "V17", "V18", "V19", "V20", "V21" }.Contains(TiaVersion)) throw new InvalidDataException("Unsupported bootstrap selection.");
            // Repeat constructor validation after deserialization across a domain.
            var actor = new OriginalActorV2(Context.Root.Pid, Context.Root.CreationFileTime, Context.Root.Image);
            new BootstrapContextV2(actor, Context.PhysicalRoot, Context.SnapshotSha256, Context.PolicySha256, Context.MetadataConnections, Context.MetadataMemoryMiB);
            if (!actor.Image.Equals(Path.Combine(Context.PhysicalRoot, BootstrapWireV2.LauncherName), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("V2 requires its exact original physical executable.");
        }
    }
    [Serializable]
    public sealed class ClaimTokenV2
    {
        public OriginalActorV2 Root { get; }
        public string Generation { get; }
        public string Nonce { get; }
        public ClaimTokenV2(OriginalActorV2 root, string generation, string nonce) {
            Root = root; Generation = generation; Nonce = nonce; Validate();
        }
        public void Validate() {
            if (Root == null || !BootstrapWireV2.Hex(Generation, 32) || !BootstrapWireV2.Hex(Nonce, 64)) throw new InvalidDataException("Invalid one-use claim token.");
            new OriginalActorV2(Root.Pid, Root.CreationFileTime, Root.Image);
        }
    }
    public abstract class LauncherBridgeV2 : MarshalByRefObject
    {
        public abstract SelectedBootstrapV2 GetSelection();
        public abstract ClaimTokenV2? AcquireOwnClaim();
        public abstract void RecordManagedReturn(ClaimTokenV2 token, int code);
        // Called only by the hash-pinned backend after its own local drain proof.
        // There is deliberately no caller-supplied 'drained' or 'allow' boolean.
        public abstract void RetireOwnClaim(ClaimTokenV2 token);
        public abstract void RetainOwnClaimUnknown(ClaimTokenV2 token);
#if NETFRAMEWORK
        public override object InitializeLifetimeService() => null!;
#endif
    }
    public abstract class BootstrapEntryPointV2 : MarshalByRefObject
    {
        public abstract BootstrapResultV2 Run(LauncherBridgeV2 bridge);
#if NETFRAMEWORK
        public override object InitializeLifetimeService() => null!;
#endif
    }
}
