using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using SiemensMCPServer.Experimental.NativeBootstrapV2;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.NativeLauncher
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class BootstrapMarkerV2
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public int Abi { get; set; }
        [JsonRequired] public string Launcher { get; set; } = "";
        [JsonRequired] public string BackendType { get; set; } = "";
        [JsonRequired] public string ContractSha256 { get; set; } = "";
        [JsonRequired] public string ClockContract { get; set; } = "";
    }
    internal sealed class ClaimBridgeV2 : LauncherBridgeV2, IDisposable
    {
        private readonly Selection selected;
        private readonly OriginalProcessV2 original;
        private NativeIndexWindows.FileLease? policy;
        private readonly NativeIndexWindows.FileLease contract;
        private readonly SelectedBootstrapV2 dto;
        private readonly object sync = new object();
        private OwnGenerationV2? generation;
        private ClaimTokenV2? token;
        private bool attempted, settled;
        internal ClaimBridgeV2(Selection selection) {
            selected = selection; original = new OriginalProcessV2();
            try {
                string image = Path.Combine(selected.Root, BootstrapWireV2.LauncherName);
                if (!original.Actor.Image.Equals(image, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use the exact V2 launcher path.");
                using (var identity = new NativeIndexWindows.FileLease(image))
                    if (!identity.PhysicalPath().Equals(image, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("V2 cannot create another ledger through a path alias.");
                string markerPath = Selection.Safe(selected.Runtime, "bootstrap-v2.json");
                if (!selected.Data.Files.Any(f => f.Path == "bootstrap-v2.json")) throw new InvalidDataException("Selected closure has no ABI-v2 marker.");
                var marker = Selection.Decode<BootstrapMarkerV2>(Selection.Read(markerPath, 4096));
                contract = new NativeIndexWindows.FileLease(typeof(LauncherBridgeV2).Assembly.Location, true);
                contract.Read(1048576, out var contractPin);
                var runtimeContract = selected.Data.Files.Single(f => f.Path == BootstrapWireV2.ContractName);
                if (marker.Format != "siemens-bootstrap-v2" || marker.Abi != 2 || marker.Launcher != BootstrapWireV2.LauncherName || marker.BackendType != BootstrapWireV2.BackendType || marker.ClockContract != BootstrapWireV2.ClockContract || marker.ContractSha256 != contractPin.Sha256 || runtimeContract.Sha256 != contractPin.Sha256 || runtimeContract.Bytes != contractPin.Bytes) throw new InvalidDataException("ABI-v2 closure/contract mismatch.");
                policy = new NativeIndexWindows.FileLease(Selection.Safe(selected.Root, "settings/safeguards.json"), true);
                policy.Read(1048576, out var policyPin);
                var settings = new SafeguardStore(Selection.Safe(selected.Root, "settings/safeguards.json")).Current();
                dto = new SelectedBootstrapV2(new BootstrapContextV2(original.Actor, selected.Root, selected.SnapshotHash, policyPin.Sha256, settings.MaxMetadataFrontends, Math.Min(settings.MetadataJobMemoryMiB, settings.MaxOwnedJobMemoryMiB)), selected.Data.TiaVersion, selected.Data.AllowWrites);
            } catch { policy?.Dispose(); contract?.Dispose(); original.Dispose(); throw; }
        }
        public override SelectedBootstrapV2 GetSelection() { original.Check(); return dto; }
        public override ClaimTokenV2? AcquireOwnClaim() {
            lock (sync) {
                original.Check(); if (attempted) throw new InvalidOperationException("Original claim acquisition already consumed."); attempted = true;
                try { generation = OwnGenerationV2.TryAcquire(selected.Root, original.Actor, selected.SnapshotHash, selected.Data.Version); }
                finally { policy?.Dispose(); policy = null; } // GUI policy edits remain available after bootstrap.
                if (generation == null) return null;
                byte[] nonce = new byte[32]; using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
                return token = new ClaimTokenV2(original.Actor, generation.Generation, SiemensMCPServer.NativeLauncher.Selection.Hash(nonce));
            }
        }
        private OwnGenerationV2 Mine(ClaimTokenV2 supplied) {
            original.Check(); supplied.Validate();
            if (settled || token == null || generation == null || !original.Actor.Same(supplied.Root) || token.Generation != supplied.Generation || token.Nonce != supplied.Nonce) throw new InvalidOperationException("Foreign, stale or consumed own-claim token.");
            return generation;
        }
        public override void RecordManagedReturn(ClaimTokenV2 ticket, int code) { lock (sync) Mine(ticket).RecordManagedReturn(code); }
        public override void RetireOwnClaim(ClaimTokenV2 ticket) {
            lock (sync) { var own = Mine(ticket); settled = true; own.FinalizeOwnClaimAfterConfirmedDrain(); }
        }
        public override void RetainOwnClaimUnknown(ClaimTokenV2 ticket) {
            lock (sync) { var own = Mine(ticket); settled = true; own.RetainUnknown(); }
        }
        public void Dispose() { lock (sync) { generation?.Dispose(); policy?.Dispose(); contract.Dispose(); original.Dispose(); } }
    }
}
