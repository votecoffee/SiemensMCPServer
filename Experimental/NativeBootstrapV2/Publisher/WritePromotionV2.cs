using System;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class WritePromotionPlanV2
    {
        [JsonRequired] public string Format { get; set; } = WritePromotionV2.PlanFormat;
        [JsonRequired] public string Id { get; set; } = "";
        [JsonRequired] public string Root { get; set; } = "";
        [JsonRequired] public NativeIndexWindows.Snapshot V1Pointer { get; set; } = new NativeIndexWindows.Snapshot();
        [JsonRequired] public NativeIndexWindows.Snapshot Policy { get; set; } = new NativeIndexWindows.Snapshot();
        [JsonRequired] public NativeIndexWindows.Snapshot PreviousSelector { get; set; } = new NativeIndexWindows.Snapshot();
        [JsonRequired] public string V1SnapshotSha256 { get; set; } = "";
        [JsonRequired] public string PreviousSnapshotSha256 { get; set; } = "";
        [JsonRequired] public FrozenAssetV2[] FrozenAssets { get; set; } = Array.Empty<FrozenAssetV2>();
        [JsonRequired] public Snapshot Snapshot { get; set; } = new Snapshot();
        [JsonRequired] public SelectorV2 Selector { get; set; } = new SelectorV2();
        [JsonRequired] public string SelectorSha256 { get; set; } = "";
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class WritePromotionReviewV2
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public string Status { get; set; } = "";
        [JsonRequired] public string PlanSha256 { get; set; } = "";
        [JsonRequired] public string PreviousSelectorSha256 { get; set; } = "";
        [JsonRequired] public string SelectorSha256 { get; set; } = "";
    }

    internal static class WritePromotionV2
    {
        internal const string PlanFormat = "siemens-bootstrap-v2-write-promotion-plan-v1";
        internal const string ReviewFormat = "siemens-bootstrap-v2-write-promotion-review-v1";
        internal const string ReviewStatus = "v2-write-capability-selector-only-approved";
        private const string V1Pointer = "launcher/current.json", Policy = "settings/safeguards.json";
        private static string At(string root, string relative) => Selection.Safe(root, relative);
        private static string SnapshotPath(string root, string hash) => At(root, "launcher/snapshots/" + hash + ".json");
        private static byte[] Encode(object value) => TransitionV2.Encode(value);

        // Prevent content and name changes to the V1 pointer, policy and old
        // snapshots while selecting and replacing the independent V2 pointer.
        private static FileStream Hold(string path) {
            var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try {
                if (!NativeIndexWindows.PhysicalPath(file.SafeFileHandle).Equals(path, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Write promotion input moved or is aliased.");
                return file;
            } catch { file.Dispose(); throw; }
        }

        private static (Snapshot snapshot, SelectorV2 selector) Candidate(Selection v1, SelectionV2 v2) {
            if (!v1.Data.AllowWrites || v2.Data.AllowWrites || v1.Data.TiaVersion != v2.Data.TiaVersion)
                throw new InvalidDataException("Promotion requires write-capable V1 and read-only V2 selections of the same TIA version.");
            var marker = Selection.Decode<BootstrapMarkerV2>(Selection.Read(At(v2.Runtime, "bootstrap-v2.json"), 4096));
            if (marker.Format != "siemens-bootstrap-v2" || marker.Abi != v2.Selector.Abi || marker.Launcher != BootstrapWireV2.LauncherName
                || marker.BackendType != BootstrapWireV2.BackendType || marker.ContractSha256 != v2.Selector.ContractSha256
                || marker.ClockContract != v2.Selector.ClockContract || marker.SelectorRelative != BootstrapWireV2.SelectorRelative)
                throw new InvalidDataException("Selected V2 runtime marker differs from its frozen ABI.");
            var snapshot = Selection.Decode<Snapshot>(Encode(v2.Data));
            snapshot.AllowWrites = true;
            var selector = Selection.Decode<SelectorV2>(Encode(v2.Selector));
            selector.SnapshotSha256 = Selection.Hash(Encode(snapshot));
            return (snapshot, selector);
        }

        internal static WritePromotionPlanV2 Prepare(string root) {
            root = TransitionV2.CanonicalRoot(root);
            TransitionV2.NoIncompleteAttempt(root);
            using var v1Gate = Hold(At(root, V1Pointer));
            using var policyGate = Hold(At(root, Policy));
            using var v2Gate = Hold(At(root, BootstrapWireV2.SelectorRelative));
            using var v1 = new Selection(root);
            using var v2 = new SelectionV2(root);
            var candidate = Candidate(v1, v2);
            TransitionV2.Read(At(root, V1Pointer), 4096, out var v1Pointer);
            TransitionV2.Read(At(root, Policy), 1048576, out var policy);
            TransitionV2.Read(At(root, BootstrapWireV2.SelectorRelative), 4096, out var previous);
            return new WritePromotionPlanV2 {
                Id = Guid.NewGuid().ToString("N"), Root = root, V1Pointer = v1Pointer, Policy = policy,
                PreviousSelector = previous, V1SnapshotSha256 = v1.SnapshotHash, PreviousSnapshotSha256 = v2.SnapshotHash,
                FrozenAssets = BackendUpdateV2.CaptureAssets(root), Snapshot = candidate.snapshot, Selector = candidate.selector,
                SelectorSha256 = Selection.Hash(Encode(candidate.selector))
            };
        }

        private static void CheckFile(string path, int maximum, NativeIndexWindows.Snapshot expected) {
            TransitionV2.Read(path, maximum, out var actual);
            if (!TransitionV2.ApprovalSame(actual, expected)) throw new IOException("Write promotion preimage changed: " + Path.GetFileName(path));
        }

        internal static object Publish(string planPath, string planHash, string reviewPath, string reviewHash) {
            byte[] raw = TransitionV2.Read(planPath, 262144, out _);
            if (!Selection.Digest(planHash) || Selection.Hash(raw) != planHash) throw new InvalidDataException("Write promotion plan hash differs.");
            var plan = Selection.Decode<WritePromotionPlanV2>(raw);
            if (plan.Format != PlanFormat || !BootstrapWireV2.Hex(plan.Id, 32) || !Selection.Digest(plan.V1SnapshotSha256)
                || !Selection.Digest(plan.PreviousSnapshotSha256) || !Selection.Digest(plan.SelectorSha256))
                throw new InvalidDataException("Invalid write promotion binding.");
            string root = TransitionV2.CanonicalRoot(plan.Root);
            if (!root.Equals(plan.Root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Write promotion root differs.");
            TransitionV2.External(planPath, root);
            TransitionV2.External(reviewPath, root);
            byte[] approval = TransitionV2.Read(reviewPath, 32768, out _);
            if (!Selection.Digest(reviewHash) || Selection.Hash(approval) != reviewHash) throw new InvalidDataException("Write promotion review hash differs.");
            var review = Selection.Decode<WritePromotionReviewV2>(approval);
            if (review.Format != ReviewFormat || review.Status != ReviewStatus || review.PlanSha256 != planHash
                || review.PreviousSelectorSha256 != plan.PreviousSelector.Sha256 || review.SelectorSha256 != plan.SelectorSha256)
                throw new InvalidDataException("Exact write promotion review required.");

            using var publication = TransitionV2.PublicationLock(root);
            TransitionV2.NoIncompleteAttempt(root);
            using var v1Gate = Hold(At(root, V1Pointer));
            using var policyGate = Hold(At(root, Policy));
            using var v1SnapshotGate = Hold(SnapshotPath(root, plan.V1SnapshotSha256));
            using var v2SnapshotGate = Hold(SnapshotPath(root, plan.PreviousSnapshotSha256));
            void CheckProtected() {
                CheckFile(At(root, V1Pointer), 4096, plan.V1Pointer);
                CheckFile(At(root, Policy), 1048576, plan.Policy);
                BackendUpdateV2.CheckAssets(root, plan.FrozenAssets);
            }
            CheckProtected();
            CheckFile(At(root, BootstrapWireV2.SelectorRelative), 4096, plan.PreviousSelector);
            using var v1 = new Selection(root);
            using var v2 = new SelectionV2(root);
            var candidate = Candidate(v1, v2);
            byte[] selector = Encode(candidate.selector), snapshot = Encode(candidate.snapshot);
            if (v1.SnapshotHash != plan.V1SnapshotSha256 || v2.SnapshotHash != plan.PreviousSnapshotSha256
                || v2.SelectorHash != plan.PreviousSelector.Sha256 || Selection.Hash(selector) != plan.SelectorSha256
                || !selector.SequenceEqual(Encode(plan.Selector)) || !snapshot.SequenceEqual(Encode(plan.Snapshot)))
                throw new InvalidDataException("Only the selected V2 snapshot's write flag may change.");

            // Use the existing history so older publishers also refuse an
            // interrupted promotion. Format and review are specific to promotion.
            string journal = At(root, "state/bootstrap-v2-backend-updates/" + plan.Id);
            if (Directory.Exists(journal)) throw new IOException("Write promotion attempt already exists.");
            using var writer = new PublicationReferenceWriterV2(root);
            Directory.CreateDirectory(journal);
            string snapshotPath = SnapshotPath(root, candidate.selector.SnapshotSha256);
            byte[] intent = Encode(new { format = "siemens-bootstrap-v2-write-promotion-intent-v1", planSha256 = planHash, reviewSha256 = reviewHash, previousSelectorSha256 = plan.PreviousSelector.Sha256, selectorSha256 = plan.SelectorSha256, nativeOutcome = "UNKNOWN", nativeUncertaintyCleared = false });
            FileStream? candidateGate = null;
            try {
                TransitionV2.ReplaceV2Selector(root, journal, plan.PreviousSelector.Sha256, selector, intent, () => {
                    CheckProtected();
                    if (!File.Exists(snapshotPath)) TransitionV2.WriteNew(snapshotPath, snapshot);
                    candidateGate = Hold(snapshotPath);
                    if (TransitionV2.HashFile(snapshotPath, 262144) != candidate.selector.SnapshotSha256)
                        throw new IOException("Immutable write promotion snapshot collision.");
                }, plan.PreviousSelector);

                using var selected = new SelectionV2(root);
                if (selected.SelectorHash != plan.SelectorSha256 || !selected.Data.AllowWrites)
                    throw new IOException("Write promotion readback differs; retain evidence.");
                CheckProtected();
                TransitionV2.WriteNew(Path.Combine(journal, "published.json"), Encode(new { format = "siemens-bootstrap-v2-write-promotion-published-v1", planSha256 = planHash, reviewSha256 = reviewHash, selectorSha256 = selected.SelectorHash, snapshotSha256 = selected.SnapshotHash, allowWrites = true, assetWrites = 0, nativeApproved = false, normalRouteChanged = false }));
                return new { state = "v2-write-capability-selector-published", selectorSha256 = selected.SelectorHash, snapshotSha256 = selected.SnapshotHash, allowWrites = true, nativeApproved = false, normalRouteChanged = false, journal };
            } finally { candidateGate?.Dispose(); }
        }
    }
}
