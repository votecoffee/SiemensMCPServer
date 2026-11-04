using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class BackendUpdatePlanV2
    {
        [JsonRequired] public string Format { get; set; } = "siemens-bootstrap-v2-backend-update-plan-v1";
        [JsonRequired] public string Id { get; set; } = "";
        [JsonRequired] public string Root { get; set; } = "";
        [JsonRequired] public string Package { get; set; } = "";
        [JsonRequired] public string PackageSha256 { get; set; } = "";
        [JsonRequired] public string V1PointerSha256 { get; set; } = "";
        [JsonRequired] public string PolicySha256 { get; set; } = "";
        [JsonRequired] public string PreviousSelectorSha256 { get; set; } = "";
        [JsonRequired] public SelectorV2 PreviousSelector { get; set; } = new SelectorV2();
        [JsonRequired] public FrozenAssetV2[] FrozenAssets { get; set; } = Array.Empty<FrozenAssetV2>();
        [JsonRequired] public Snapshot Snapshot { get; set; } = new Snapshot();
        [JsonRequired] public SelectorV2 Selector { get; set; } = new SelectorV2();
        [JsonRequired] public string SelectorSha256 { get; set; } = "";
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class BackendUpdateReviewV2
    {
        [JsonRequired] public string Format { get; set; } = "";
        [JsonRequired] public string Status { get; set; } = "";
        [JsonRequired] public string PlanSha256 { get; set; } = "";
        [JsonRequired] public string PackageSha256 { get; set; } = "";
        [JsonRequired] public string PreviousSelectorSha256 { get; set; } = "";
        [JsonRequired] public string SelectorSha256 { get; set; } = "";
    }
    internal static class BackendUpdateV2
    {
        private static readonly string[] FrozenNames = TransitionV2.FrozenNames.Concat(TransitionV2.NewNames).ToArray();
        private static string At(string root, string relative) => Selection.Safe(root, relative);
        private static string Pointer(string root) => At(root, BootstrapWireV2.SelectorRelative);
        private static string Journal(BackendUpdatePlanV2 plan) => At(plan.Root, "state/bootstrap-v2-backend-updates/" + plan.Id);
        private static string Digest(string path, int maximum = 262144) => TransitionV2.HashFile(path, maximum);
        private static byte[] Encode(object value) => TransitionV2.Encode(value);
        private static JsonElement Evidence(string path) => Selection.Decode<JsonElement>(TransitionV2.Read(path, 32768, out _));

        internal static BackendUpdatePlanV2 Prepare(string root, string packagePath, string packageHash) {
            root = TransitionV2.CanonicalRoot(root); packagePath = Path.GetFullPath(packagePath);
            TransitionV2.External(packagePath, root); TransitionV2.NoIncompleteAttempt(root);
            using var selected = new SelectionV2(root); using var package = new PackageV2(packagePath, packageHash);
            if (selected.Data.TiaVersion != package.TiaVersion) throw new InvalidDataException("Backend API cannot change in this transition.");
            var assets = FrozenNames.Select(name => { TransitionV2.Read(At(root, name), 4194304, out var metadata); return new FrozenAssetV2 { Name = name, Metadata = metadata }; }).ToArray();
            SameAssets(package, assets);
            var snapshot = new Snapshot { SchemaVersion = 1, Profile = "direct-native", Version = package.Version, PackageSha256 = package.Sha256, Runtime = "r/" + package.Sha256.Substring(0, 16), TiaVersion = package.TiaVersion, AllowWrites = selected.Data.AllowWrites, Files = package.Runtime };
            if (Directory.Exists(At(root, snapshot.Runtime))) throw new IOException("New backend runtime must be absent; no adoption or replay.");
            var selector = new SelectorV2 { Format = selected.Selector.Format, Abi = selected.Selector.Abi, SnapshotSha256 = Selection.Hash(Encode(snapshot)), LauncherSha256 = selected.Selector.LauncherSha256, ContractSha256 = selected.Selector.ContractSha256, ClockContract = selected.Selector.ClockContract };
            return new BackendUpdatePlanV2 { Id = Guid.NewGuid().ToString("N"), Root = root, Package = packagePath, PackageSha256 = package.Sha256, V1PointerSha256 = Digest(At(root, "launcher/current.json"), 4096), PolicySha256 = Digest(At(root, "settings/safeguards.json"), 1048576), PreviousSelectorSha256 = selected.SelectorHash, PreviousSelector = selected.Selector, FrozenAssets = assets, Snapshot = snapshot, Selector = selector, SelectorSha256 = Selection.Hash(Encode(selector)) };
        }
        private static void SameAssets(PackageV2 package, FrozenAssetV2[] assets) {
            if (assets.Length != 15 || !assets.Select(a => a.Name).OrderBy(n => n).SequenceEqual(FrozenNames.OrderBy(n => n))) throw new InvalidDataException("All fifteen fixed v1/v2 assets must be frozen.");
            foreach (var row in package.Assets) {
                var frozen = assets.Single(a => a.Name == row.Path).Metadata;
                if (row.Bytes != frozen.Bytes || row.Sha256 != frozen.Sha256) throw new InvalidDataException("Backend-only update cannot replace any launcher asset or ABI contract.");
            }
        }
        private static BackendUpdatePlanV2 Reviewed(string planPath, string planHash, string reviewPath, string reviewHash, PackageV2 package) {
            byte[] raw = TransitionV2.Read(planPath, 262144, out _);
            if (!Selection.Digest(planHash) || Selection.Hash(raw) != planHash) throw new InvalidDataException("Backend plan hash differs.");
            var p = Selection.Decode<BackendUpdatePlanV2>(raw);
            TransitionV2.External(planPath, p.Root); TransitionV2.External(reviewPath, p.Root); TransitionV2.External(p.Package, p.Root);
            byte[] approval = TransitionV2.Read(reviewPath, 32768, out _);
            if (!Selection.Digest(reviewHash) || Selection.Hash(approval) != reviewHash) throw new InvalidDataException("Backend operator review hash differs.");
            var review = Selection.Decode<BackendUpdateReviewV2>(approval);
            if (review.Format != "siemens-bootstrap-v2-backend-update-review-v1" || review.Status != "backend-stage-and-selector-only-approved" || review.PlanSha256 != planHash || review.PackageSha256 != p.PackageSha256 || review.PreviousSelectorSha256 != p.PreviousSelectorSha256 || review.SelectorSha256 != p.SelectorSha256) throw new InvalidDataException("Independent exact backend-only review required.");
            p.PreviousSelector.Validate(); p.Selector.Validate(); SameAssets(package, p.FrozenAssets);
            if (p.Format != "siemens-bootstrap-v2-backend-update-plan-v1" || !BootstrapWireV2.Hex(p.Id, 32) || !Selection.Digest(p.PreviousSelectorSha256) || !Selection.Digest(p.V1PointerSha256) || !Selection.Digest(p.PolicySha256) || p.PackageSha256 != package.Sha256 || p.SelectorSha256 != Selection.Hash(Encode(p.Selector))) throw new InvalidDataException("Invalid backend transition binding.");
            var s = p.Snapshot;
            if (s.SchemaVersion != 1 || s.Profile != "direct-native" || s.PackageSha256 != package.Sha256 || s.Runtime != "r/" + package.Sha256.Substring(0, 16) || s.Version != package.Version || s.TiaVersion != package.TiaVersion || !Encode(s.Files).SequenceEqual(Encode(package.Runtime)) || p.Selector.SnapshotSha256 != Selection.Hash(Encode(s)) || p.Selector.LauncherSha256 != p.PreviousSelector.LauncherSha256 || p.Selector.ContractSha256 != p.PreviousSelector.ContractSha256 || p.Selector.ClockContract != p.PreviousSelector.ClockContract) throw new InvalidDataException("Backend snapshot, clock or immutable identity substitution refused.");
            if (p.Selector.LauncherSha256 != p.FrozenAssets.Single(a => a.Name == BootstrapWireV2.LauncherName).Metadata.Sha256 || p.Selector.ContractSha256 != p.FrozenAssets.Single(a => a.Name == BootstrapWireV2.ContractName).Metadata.Sha256) throw new InvalidDataException("Selector does not bind the frozen v2 identity.");
            return p;
        }
        private static PackageV2 OpenPackage(string planPath, string planHash) {
            byte[] raw = TransitionV2.Read(planPath, 262144, out _);
            if (!Selection.Digest(planHash) || Selection.Hash(raw) != planHash) throw new InvalidDataException("Backend plan hash differs.");
            var p = Selection.Decode<BackendUpdatePlanV2>(raw); return new PackageV2(p.Package, p.PackageSha256);
        }
        private static void CheckBase(BackendUpdatePlanV2 p) {
            if (!TransitionV2.CanonicalRoot(p.Root).Equals(p.Root, StringComparison.OrdinalIgnoreCase) || Digest(At(p.Root, "launcher/current.json"), 4096) != p.V1PointerSha256 || Digest(At(p.Root, "settings/safeguards.json"), 1048576) != p.PolicySha256 || Digest(Pointer(p.Root), 4096) != p.PreviousSelectorSha256) throw new IOException("Backend CAS/root/v1/policy preimage changed.");
            CheckAssets(p);
            using var selected = new SelectionV2(p.Root);
            if (selected.SelectorHash != p.PreviousSelectorSha256 || !Encode(selected.Selector).SequenceEqual(Encode(p.PreviousSelector)) || selected.Data.TiaVersion != p.Snapshot.TiaVersion || selected.Data.AllowWrites != p.Snapshot.AllowWrites) throw new IOException("Prior backend selection or write policy changed.");
        }
        private static void CheckAssets(BackendUpdatePlanV2 p) {
            foreach (var row in p.FrozenAssets) { TransitionV2.Read(At(p.Root, row.Name), 4194304, out var now); if (!TransitionV2.ApprovalSame(now, row.Metadata)) throw new IOException("Frozen identity changed; no replacement or timestamp restoration."); }
        }
        private static void CheckStaged(BackendUpdatePlanV2 p) {
            TransitionV2.CheckRuntime(At(p.Root, p.Snapshot.Runtime), p.Snapshot.Files);
            if (Digest(At(p.Root, "launcher/snapshots/" + p.Selector.SnapshotSha256 + ".json")) != p.Selector.SnapshotSha256) throw new IOException("Staged backend snapshot changed.");
        }
        internal static object Stage(string planPath, string planHash, string reviewPath, string reviewHash) {
            using var package = OpenPackage(planPath, planHash); var p = Reviewed(planPath, planHash, reviewPath, reviewHash, package);
            using var publication = TransitionV2.PublicationLock(p.Root); TransitionV2.NoIncompleteAttempt(p.Root); CheckBase(p);
            if (Directory.Exists(Journal(p)) || Directory.Exists(At(p.Root, p.Snapshot.Runtime)) || Directory.Exists(At(p.Root, "r/.bootstrap-v2-backend-" + p.Id))) throw new IOException("Backend attempt or runtime exists; no replay/adoption.");
            using var writer = new PublicationReferenceWriterV2(p.Root);
            string journal = Journal(p); Directory.CreateDirectory(journal);
            TransitionV2.WriteNew(Path.Combine(journal, "stage-intent.json"), Encode(new { format = "siemens-bootstrap-v2-backend-stage-intent-v1", planSha256 = planHash, reviewSha256 = reviewHash, nativeOutcome = "UNKNOWN", nativeUncertaintyCleared = false }));
            string temporary = At(p.Root, "r/.bootstrap-v2-backend-" + p.Id); Directory.CreateDirectory(temporary);
            foreach (var row in package.Runtime) { string path = Selection.Safe(temporary, row.Path); Directory.CreateDirectory(Path.GetDirectoryName(path)!); TransitionV2.WriteNew(path, package.Read("server/" + row.Path, 67108864)); }
            TransitionV2.CheckRuntime(temporary, package.Runtime); Directory.Move(temporary, At(p.Root, p.Snapshot.Runtime));
            string snapshot = At(p.Root, "launcher/snapshots/" + p.Selector.SnapshotSha256 + ".json");
            if (File.Exists(snapshot)) { if (Digest(snapshot) != p.Selector.SnapshotSha256) throw new IOException("Immutable snapshot collision."); }
            else TransitionV2.WriteNew(snapshot, Encode(p.Snapshot));
            CheckBase(p); CheckStaged(p);
            TransitionV2.WriteNew(Path.Combine(journal, "stage-complete.json"), Encode(new { format = "siemens-bootstrap-v2-backend-stage-complete-v1", planSha256 = planHash, reviewSha256 = reviewHash, previousSelectorSha256 = p.PreviousSelectorSha256, selectorSha256 = p.SelectorSha256, frozenAssets = FrozenNames, assetWrites = 0, normalRouteChanged = false, nativeApproved = false }));
            return new { state = "backend-staged-selector-unchanged", assetWrites = 0, frozenAssets = 15, journal, nativeApproved = false };
        }
        internal static object PublishSelector(string planPath, string planHash, string reviewPath, string reviewHash) {
            using var package = OpenPackage(planPath, planHash); var p = Reviewed(planPath, planHash, reviewPath, reviewHash, package);
            using var publication = TransitionV2.PublicationLock(p.Root); TransitionV2.NoIncompleteAttempt(p.Root); CheckBase(p); CheckStaged(p);
            string journal = Journal(p); var stage = Evidence(Path.Combine(journal, "stage-complete.json")); var intent = Evidence(Path.Combine(journal, "stage-intent.json"));
            if (intent.GetProperty("format").GetString() != "siemens-bootstrap-v2-backend-stage-intent-v1" || intent.GetProperty("planSha256").GetString() != planHash || intent.GetProperty("reviewSha256").GetString() != reviewHash || intent.GetProperty("nativeOutcome").GetString() != "UNKNOWN" || intent.GetProperty("nativeUncertaintyCleared").GetBoolean()) throw new IOException("Backend stage intent differs.");
            if (stage.GetProperty("format").GetString() != "siemens-bootstrap-v2-backend-stage-complete-v1" || stage.GetProperty("planSha256").GetString() != planHash || stage.GetProperty("reviewSha256").GetString() != reviewHash || stage.GetProperty("previousSelectorSha256").GetString() != p.PreviousSelectorSha256 || stage.GetProperty("selectorSha256").GetString() != p.SelectorSha256 || stage.GetProperty("assetWrites").GetInt32() != 0 || stage.GetProperty("nativeApproved").GetBoolean() || stage.GetProperty("normalRouteChanged").GetBoolean() || File.Exists(Path.Combine(journal, "publish-intent.json"))) throw new IOException("Backend stage binding differs or attempt consumed.");
            using var writer = new PublicationReferenceWriterV2(p.Root);
            string temporary = At(p.Root, "launcher/.bootstrap-v2-backend-" + p.Id + ".json"), backup = Path.Combine(journal, "previous-selector.json");
            NativeIndexWindows.Snapshot preimage;
            // This observation handle allows read/write/delete sharing. The
            // strict preimage handle is closed before ReplaceFileW needs write
            // access; an open read/delete-only destination can cause ERROR 32.
            using var original = new NativeIndexWindows.FileLease(Pointer(p.Root));
            using (var strict = new NativeIndexWindows.FileLease(Pointer(p.Root), true)) {
                strict.Read(4096, out preimage); original.Read(4096, out var observed);
                if (preimage.Sha256 != p.PreviousSelectorSha256 || !TransitionV2.ApprovalSame(preimage, observed)) throw new IOException("Backend CAS selector observation/preimage differs.");
                TransitionV2.WriteNew(Path.Combine(journal, "publish-intent.json"), Encode(new { format = "siemens-bootstrap-v2-backend-publish-intent-v1", planSha256 = planHash, reviewSha256 = reviewHash, previousSelectorSha256 = p.PreviousSelectorSha256, selectorSha256 = p.SelectorSha256, nativeOutcome = "UNKNOWN", nativeUncertaintyCleared = false }));
                TransitionV2.WriteNew(temporary, Encode(p.Selector)); CheckBase(p);
                strict.Read(4096, out var latest); original.Read(4096, out observed);
                // Selection's ordinary read can advance access time. Identity,
                // bytes/hash, creation/write times, attributes and ACL stay exact.
                if (!TransitionV2.ApprovalSame(preimage, latest) || !TransitionV2.ApprovalSame(latest, observed) || !strict.PhysicalPath().Equals(Pointer(p.Root), StringComparison.OrdinalIgnoreCase) || !original.PhysicalPath().Equals(Pointer(p.Root), StringComparison.OrdinalIgnoreCase)) throw new IOException("Original selector changed before releasing strict preimage lease.");
                preimage = latest;
            }
            // CAS under the existing cooperating-publisher lock. Retain the
            // original selector handle and prove which file reached backup.
            if (!original.PhysicalPath().Equals(Pointer(p.Root), StringComparison.OrdinalIgnoreCase)) throw new IOException("Original selector moved before CAS.");
            File.Replace(temporary, Pointer(p.Root), backup);
            TransitionV2.Read(backup, 4096, out var prior);
            if (!original.PhysicalPath().Equals(backup, StringComparison.OrdinalIgnoreCase) || prior.Sha256 != p.PreviousSelectorSha256 || prior.FileId != preimage.FileId || prior.Volume != preimage.Volume || Digest(Pointer(p.Root), 4096) != p.SelectorSha256) throw new IOException("Backend CAS readback uncertain; retain intent and backup without replay.");
            CheckAssets(p); using var selected = new SelectionV2(p.Root);
            if (selected.SelectorHash != p.SelectorSha256 || Digest(At(p.Root, "launcher/current.json"), 4096) != p.V1PointerSha256 || Digest(At(p.Root, "settings/safeguards.json"), 1048576) != p.PolicySha256) throw new IOException("Post-publication selection/v1/policy differs.");
            TransitionV2.WriteNew(Path.Combine(journal, "published.json"), Encode(new { format = "siemens-bootstrap-v2-backend-selector-published-v1", planSha256 = planHash, reviewSha256 = reviewHash, previousSelectorSha256 = p.PreviousSelectorSha256, selectorSha256 = selected.SelectorHash, snapshotSha256 = selected.SnapshotHash, frozenAssets = 15, assetWrites = 0, normalRouteChanged = false, nativeApproved = false }));
            return new { state = "backend-selector-cas-published", selectorSha256 = selected.SelectorHash, assetWrites = 0, frozenAssets = 15, normalRouteChanged = false, nativeApproved = false, journal };
        }
    }
}
