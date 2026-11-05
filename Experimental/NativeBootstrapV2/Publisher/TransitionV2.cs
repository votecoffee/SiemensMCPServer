using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using SiemensMCPServer.Mcp;
using SiemensMCPServer.NativeLauncher;

namespace SiemensMCPServer.Experimental.NativeBootstrapV2.Publisher
{
    internal static class TransitionV2
    {
        internal static readonly string[] SharedNames = { "Microsoft.Bcl.AsyncInterfaces.dll", "System.Buffers.dll", "System.IO.Pipelines.dll", "System.Memory.dll", "System.Numerics.Vectors.dll", "System.Runtime.CompilerServices.Unsafe.dll", "System.Text.Encodings.Web.dll", "System.Text.Json.dll", "System.Threading.Tasks.Extensions.dll" };
        internal static readonly string[] NewNames = { BootstrapWireV2.LauncherName, BootstrapWireV2.LauncherName + ".config", BootstrapWireV2.ContractName };
        internal static readonly string[] FrozenNames = SharedNames.Concat(new[] { "SiemensMCPServer.NativeLauncher.exe", "SiemensMCPServer.NativeLauncher.exe.config", "SiemensMCPServer.NativeLauncher.pdb" }).ToArray();
        internal static byte[] Encode(object value) => JsonSerializer.SerializeToUtf8Bytes(value, Selection.Json);
        internal static byte[] Read(string path, int maximum, out NativeIndexWindows.Snapshot metadata) { using var file = new NativeIndexWindows.FileLease(path, true); return file.Read(maximum, out metadata); }
        internal static string HashFile(string path, int maximum) => Selection.Hash(Read(path, maximum, out _));
        internal static void WriteNew(string path, byte[] raw) {
            Selection.NoLinks(path); using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read); stream.Write(raw, 0, raw.Length); stream.Flush(true);
        }
        private static string PathIn(string root, string relative) => Selection.Safe(root, relative);
        private static string V2Path(string root) => PathIn(root, BootstrapWireV2.SelectorRelative);
        private static string Journal(TransitionPlanV2 plan) => PathIn(plan.Root, "state/bootstrap-v2-staging/" + plan.Id);
        internal static string CanonicalRoot(string root) {
            string value = Path.GetFullPath(root).TrimEnd('\\', '/'); Selection.NoLinks(value);
            using var identity = new NativeIndexWindows.FileLease(PathIn(value, "SiemensMCPServer.NativeLauncher.exe"), true);
            string actual = Path.GetDirectoryName(identity.PhysicalPath())!;
            if (!value.Equals(actual, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use the exact physical installed root; no second accounting namespace."); return actual;
        }
        internal static void External(string path, string root) {
            Selection.NoLinks(path); if (Path.GetFullPath(path).StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Keep package/review/plan outside the managed root.");
        }
        // The caller holds the shared publication lock and the reference writer lease.
        internal static void ReplaceV2Selector(string root, string journal, string previousHash, byte[] next, byte[] intent,
            Action prepareReplacement, NativeIndexWindows.Snapshot? expected = null) {
            string pointer = V2Path(root);
            string temporary = PathIn(root, "launcher/.bootstrap-v2-backend-" + Path.GetFileName(journal) + ".json");
            string backup = Path.Combine(journal, "previous-selector.json");
            NativeIndexWindows.Snapshot preimage;
            // ReplaceFileW needs write access after the strict lease closes.
            // Keep the sharing observation handle to prove the original reaches backup.
            using var original = new NativeIndexWindows.FileLease(pointer);
            using (var strict = new NativeIndexWindows.FileLease(pointer, true)) {
                strict.Read(4096, out preimage);
                original.Read(4096, out var observed);
                if (preimage.Sha256 != previousHash || !ApprovalSame(preimage, observed) || (expected != null && !ApprovalSame(preimage, expected)))
                    throw new IOException("Selector CAS observation/preimage differs.");
                WriteNew(Path.Combine(journal, "publish-intent.json"), intent);
                WriteNew(temporary, next);
                prepareReplacement();
                strict.Read(4096, out var latest);
                original.Read(4096, out observed);
                if (!ApprovalSame(preimage, latest) || !ApprovalSame(latest, observed) || !strict.PhysicalPath().Equals(pointer, StringComparison.OrdinalIgnoreCase) || !original.PhysicalPath().Equals(pointer, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Original selector changed before releasing strict preimage lease.");
                preimage = latest;
            }
            if (!original.PhysicalPath().Equals(pointer, StringComparison.OrdinalIgnoreCase)) throw new IOException("Original selector moved before CAS.");
            File.Replace(temporary, pointer, backup);
            Read(backup, 4096, out var prior);
            if (!original.PhysicalPath().Equals(backup, StringComparison.OrdinalIgnoreCase) || prior.Sha256 != previousHash || prior.FileId != preimage.FileId || prior.Volume != preimage.Volume || HashFile(pointer, 4096) != Selection.Hash(next))
                throw new IOException("Selector CAS readback uncertain; retain intent and backup without replay.");
        }
        internal static bool ApprovalSame(NativeIndexWindows.Snapshot a, NativeIndexWindows.Snapshot b) => a.Volume == b.Volume && a.FileId == b.FileId && a.Bytes == b.Bytes && a.Sha256 == b.Sha256 && a.Created == b.Created && a.Written == b.Written && a.Attributes == b.Attributes && a.OwnerGroupDacl == b.OwnerGroupDacl;
        internal static void NoIncompleteAttempt(string root) {
            string[] histories = { "state/bootstrap-v2-staging", "state/bootstrap-v2-backend-updates" };
            string[] attempts = histories.Select(h => PathIn(root, h)).Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories).Take(257).ToArray(); if (attempts.Length > 256) throw new IOException("Staging history bound reached; retain evidence.");
            foreach (string attempt in attempts) {
                Selection.NoLinks(attempt);
                if (File.Exists(Path.Combine(attempt, "stage-intent.json")) && !File.Exists(Path.Combine(attempt, "stage-complete.json")) || File.Exists(Path.Combine(attempt, "publish-intent.json")) && !File.Exists(Path.Combine(attempt, "published.json"))) throw new IOException("Unsettled staging/publication attempt; no replay or adoption.");
            }
        }
        internal static TransitionPlanV2 Prepare(string root, string packagePath, string packageHash) {
            root = CanonicalRoot(root); packagePath = Path.GetFullPath(packagePath); External(packagePath, root); NoIncompleteAttempt(root);
            if (File.Exists(V2Path(root)) || NewNames.Any(n => File.Exists(PathIn(root, n)))) throw new IOException("Initial V2 migration requires absent new assets and selector; review existing evidence separately.");
            using var old = new Selection(root); using var package = new PackageV2(packagePath, packageHash);
            if (old.Data.TiaVersion != package.TiaVersion) throw new InvalidDataException("Candidate API must match the selected engineering version.");
            var frozen = FrozenNames.Select(name => { Read(PathIn(root, name), 4 * 1024 * 1024, out var metadata); return new FrozenAssetV2 { Name = name, Metadata = metadata }; }).ToArray();
            foreach (string name in SharedNames) if (package.Assets.Single(a => a.Path == name).Sha256 != frozen.Single(a => a.Name == name).Metadata.Sha256) throw new InvalidDataException("A shared approved dependency differs; V2 staging cannot replace it.");
            var snapshot = new Snapshot { SchemaVersion = 1, Profile = "direct-native", Version = package.Version, PackageSha256 = package.Sha256, Runtime = "r/" + package.Sha256.Substring(0, 16), TiaVersion = package.TiaVersion, AllowWrites = false, Files = package.Runtime };
            if (Directory.Exists(PathIn(root, snapshot.Runtime))) throw new IOException("Runtime already exists; this initial migration cannot adopt prior staging.");
            var selector = new SelectorV2 { Format = "siemens-bootstrap-v2-selector-v1", Abi = 2, SnapshotSha256 = Selection.Hash(Encode(snapshot)), LauncherSha256 = package.Assets.Single(a => a.Path == BootstrapWireV2.LauncherName).Sha256, ContractSha256 = package.Assets.Single(a => a.Path == BootstrapWireV2.ContractName).Sha256, ClockContract = BootstrapWireV2.ClockContract };
            return new TransitionPlanV2 { Id = Guid.NewGuid().ToString("N"), Root = root, Package = packagePath, PackageSha256 = package.Sha256, V1PointerSha256 = HashFile(PathIn(root, "launcher/current.json"), 4096), PolicySha256 = HashFile(PathIn(root, "settings/safeguards.json"), 1048576), FrozenV1Assets = frozen, Snapshot = snapshot, Selector = selector, SelectorSha256 = Selection.Hash(Encode(selector)) };
        }
        private static void ValidatePlan(TransitionPlanV2 plan, PackageV2 package) {
            if (plan.Format != "siemens-bootstrap-v2-transition-plan-v1" || !BootstrapWireV2.Hex(plan.Id, 32) || plan.ExpectedV2Selector != "absent" || plan.PackageSha256 != package.Sha256 || !Selection.Digest(plan.V1PointerSha256) || !Selection.Digest(plan.PolicySha256)) throw new InvalidDataException("Invalid initial transition plan.");
            plan.Selector.Validate();
            if (plan.FrozenV1Assets.Length != 12 || !plan.FrozenV1Assets.Select(a => a.Name).OrderBy(n => n).SequenceEqual(FrozenNames.OrderBy(n => n))) throw new InvalidDataException("Exact twelve frozen assets required.");
            var s = plan.Snapshot;
            if (s.SchemaVersion != 1 || s.Profile != "direct-native" || s.AllowWrites || s.PackageSha256 != package.Sha256 || s.Runtime != "r/" + package.Sha256.Substring(0, 16) || s.Version != package.Version || s.TiaVersion != package.TiaVersion || !Encode(s.Files).SequenceEqual(Encode(package.Runtime)) || plan.Selector.SnapshotSha256 != Selection.Hash(Encode(s)) || plan.SelectorSha256 != Selection.Hash(Encode(plan.Selector))) throw new InvalidDataException("Snapshot/selector substitution refused.");
            if (plan.Selector.LauncherSha256 != package.Assets.Single(a => a.Path == BootstrapWireV2.LauncherName).Sha256 || plan.Selector.ContractSha256 != package.Assets.Single(a => a.Path == BootstrapWireV2.ContractName).Sha256) throw new InvalidDataException("Pinned V2 identity differs.");
            foreach (string name in SharedNames) if (plan.FrozenV1Assets.Single(a => a.Name == name).Metadata.Sha256 != package.Assets.Single(a => a.Path == name).Sha256) throw new InvalidDataException("Shared dependency replacement refused.");
        }
        private static void CheckBase(TransitionPlanV2 plan) {
            if (!CanonicalRoot(plan.Root).Equals(plan.Root, StringComparison.OrdinalIgnoreCase) || HashFile(PathIn(plan.Root, "launcher/current.json"), 4096) != plan.V1PointerSha256 || HashFile(PathIn(plan.Root, "settings/safeguards.json"), 1048576) != plan.PolicySha256) throw new IOException("V1 pointer/root/policy preimage changed; no transition.");
            foreach (var row in plan.FrozenV1Assets) { Read(PathIn(plan.Root, row.Name), 4 * 1024 * 1024, out var now); if (!ApprovalSame(now, row.Metadata)) throw new IOException("Approved V1 asset preimage changed; no timestamp restoration."); }
            if (File.Exists(V2Path(plan.Root))) throw new IOException("V2 selector CAS expected absent; no overwrite.");
        }
        private static TransitionPlanV2 Reviewed(string planPath, string planHash, string reviewPath, string reviewHash, out byte[] raw) {
            raw = Read(planPath, 262144, out _); if (!Selection.Digest(planHash) || Selection.Hash(raw) != planHash) throw new InvalidDataException("Exact plan hash differs.");
            var plan = Selection.Decode<TransitionPlanV2>(raw); External(planPath, plan.Root); External(reviewPath, plan.Root); External(plan.Package, plan.Root);
            byte[] reviewRaw = Read(reviewPath, 32768, out _); if (!Selection.Digest(reviewHash) || Selection.Hash(reviewRaw) != reviewHash) throw new InvalidDataException("Exact operator review hash differs.");
            var review = Selection.Decode<TransitionReviewV2>(reviewRaw);
            if (review.Format != "siemens-bootstrap-v2-transition-review-v1" || review.Status != "stage-and-v2-selector-only-approved" || review.PlanSha256 != planHash || review.PackageSha256 != plan.PackageSha256 || review.SelectorSha256 != plan.SelectorSha256) throw new InvalidDataException("Independent concrete transition review required; no native/route approval implied."); return plan;
        }
        internal static FileStream PublicationLock(string root) {
            string path = PathIn(root, "publication.lock"); var file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try { if (!Path.GetDirectoryName(NativeIndexWindows.PhysicalPath(file.SafeFileHandle))!.Equals(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("Publication lock physical root differs."); return file; } catch { file.Dispose(); throw; }
        }
        internal static object Stage(string planPath, string planHash, string reviewPath, string reviewHash) {
            var plan = Reviewed(planPath, planHash, reviewPath, reviewHash, out _); using var package = new PackageV2(plan.Package, plan.PackageSha256); ValidatePlan(plan, package);
            using var publication = PublicationLock(plan.Root); CheckBase(plan); NoIncompleteAttempt(plan.Root);
            if (Directory.Exists(Journal(plan)) || Directory.Exists(PathIn(plan.Root, plan.Snapshot.Runtime)) || NewNames.Any(n => File.Exists(PathIn(plan.Root, n)))) throw new IOException("Staging attempt is consumed or assets exist; no retry/adoption.");
            using var writer = new PublicationReferenceWriterV2(plan.Root);
            string journal = Journal(plan); Directory.CreateDirectory(journal); WriteNew(Path.Combine(journal, "stage-intent.json"), Encode(new { format = "siemens-bootstrap-v2-stage-intent-v1", planSha256 = planHash, reviewSha256 = reviewHash, nativeOutcome = "UNKNOWN", nativeUncertaintyCleared = false }));
            string staged = PathIn(plan.Root, "r/.bootstrap-v2-" + plan.Id); Directory.CreateDirectory(staged);
            foreach (var row in package.Runtime) { string path = Selection.Safe(staged, row.Path); Directory.CreateDirectory(Path.GetDirectoryName(path)!); WriteNew(path, package.Read("server/" + row.Path, 64 * 1024 * 1024)); }
            CheckRuntime(staged, package.Runtime); Directory.Move(staged, PathIn(plan.Root, plan.Snapshot.Runtime));
            // Exactly three CreateNew calls. Nine shared dependencies are read
            // for proof only; no copy, replacement, touch or timestamp replay.
            foreach (string name in NewNames) WriteNew(PathIn(plan.Root, name), package.Read("launcher-v2-assets/" + name, 4 * 1024 * 1024));
            string snapshot = PathIn(plan.Root, "launcher/snapshots/" + plan.Selector.SnapshotSha256 + ".json");
            if (File.Exists(snapshot)) { if (HashFile(snapshot, 262144) != plan.Selector.SnapshotSha256) throw new IOException("Existing immutable snapshot differs."); }
            else WriteNew(snapshot, Encode(plan.Snapshot));
            CheckBase(plan); CheckStaged(plan, package);
            var identity = NewNames.Select(name => { Read(PathIn(plan.Root, name), 4 * 1024 * 1024, out var pin); return new FrozenAssetV2 { Name = name, Metadata = pin }; }).ToArray();
            WriteNew(Path.Combine(journal, "stage-complete.json"), Encode(new { format = "siemens-bootstrap-v2-stage-complete-v1", planSha256 = planHash, reviewSha256 = reviewHash, selectorSha256 = plan.SelectorSha256, createdAssets = NewNames, stagedIdentity = identity, skippedSharedAssets = SharedNames, snapshotSha256 = plan.Selector.SnapshotSha256, installedV1Changed = false, codexSettingsChanged = false, nativeApproved = false }));
            return new { state = "staged-v2-selector-not-published", journal, planSha256 = planHash, createdAssets = 3, skippedSharedAssets = 9, selectorPublished = false, nativeApproved = false };
        }
        internal static void CheckRuntime(string root, Payload[] files) {
            int count = 0;
            void Walk(string directory) { foreach (string path in Directory.EnumerateFileSystemEntries(directory)) { Selection.NoLinks(path); if (Directory.Exists(path)) Walk(path); else { count++; string name = path.Substring(root.Length + 1).Replace('\\', '/'); var row = files.SingleOrDefault(f => f.Path == name) ?? throw new IOException("Unlisted staged runtime file."); Read(path, 64 * 1024 * 1024, out var pin); if (pin.Bytes != row.Bytes || pin.Sha256 != row.Sha256) throw new IOException("Staged runtime changed."); } } }
            Walk(root); if (count != files.Length) throw new IOException("Staged runtime inventory incomplete.");
        }
        private static void CheckStaged(TransitionPlanV2 plan, PackageV2 package) {
            CheckRuntime(PathIn(plan.Root, plan.Snapshot.Runtime), package.Runtime);
            foreach (string name in NewNames) if (HashFile(PathIn(plan.Root, name), 4 * 1024 * 1024) != package.Assets.Single(a => a.Path == name).Sha256) throw new IOException("Staged V2 identity changed.");
            if (HashFile(PathIn(plan.Root, "launcher/snapshots/" + plan.Selector.SnapshotSha256 + ".json"), 262144) != plan.Selector.SnapshotSha256) throw new IOException("Staged snapshot changed.");
        }
        internal static object PublishSelector(string planPath, string planHash, string reviewPath, string reviewHash) {
            var plan = Reviewed(planPath, planHash, reviewPath, reviewHash, out _); using var package = new PackageV2(plan.Package, plan.PackageSha256); ValidatePlan(plan, package);
            using var publication = PublicationLock(plan.Root); CheckBase(plan); NoIncompleteAttempt(plan.Root);
            string journal = Journal(plan); var complete = Selection.Decode<JsonElement>(Read(Path.Combine(journal, "stage-complete.json"), 32768, out _));
            var intent = Selection.Decode<JsonElement>(Read(Path.Combine(journal, "stage-intent.json"), 32768, out _));
            if (intent.GetProperty("format").GetString() != "siemens-bootstrap-v2-stage-intent-v1" || intent.GetProperty("planSha256").GetString() != planHash || intent.GetProperty("reviewSha256").GetString() != reviewHash || intent.GetProperty("nativeOutcome").GetString() != "UNKNOWN" || intent.GetProperty("nativeUncertaintyCleared").GetBoolean()) throw new IOException("Original stage intent/review binding differs.");
            if (complete.GetProperty("format").GetString() != "siemens-bootstrap-v2-stage-complete-v1" || complete.GetProperty("planSha256").GetString() != planHash || complete.GetProperty("reviewSha256").GetString() != reviewHash || complete.GetProperty("selectorSha256").GetString() != plan.SelectorSha256 || complete.GetProperty("nativeApproved").GetBoolean() || complete.GetProperty("installedV1Changed").GetBoolean() || complete.GetProperty("codexSettingsChanged").GetBoolean() || File.Exists(Path.Combine(journal, "publish-intent.json"))) throw new IOException("Stage evidence differs or publication is consumed.");
            var identities = Selection.Decode<FrozenAssetV2[]>(Encoding.UTF8.GetBytes(complete.GetProperty("stagedIdentity").GetRawText()));
            if (identities.Length != 3 || !identities.Select(a => a.Name).OrderBy(n => n).SequenceEqual(NewNames.OrderBy(n => n))) throw new IOException("Staged identity inventory differs.");
            foreach (var asset in identities) { Read(PathIn(plan.Root, asset.Name), 4 * 1024 * 1024, out var pin); if (!ApprovalSame(pin, asset.Metadata)) throw new IOException("Final-path V2 identity changed after staging; no timestamp restoration."); }
            CheckStaged(plan, package); using var writer = new PublicationReferenceWriterV2(plan.Root);
            WriteNew(Path.Combine(journal, "publish-intent.json"), Encode(new { format = "siemens-bootstrap-v2-publish-intent-v1", planSha256 = planHash, reviewSha256 = reviewHash, expectedSelector = "absent", selectorSha256 = plan.SelectorSha256, nativeOutcome = "UNKNOWN" }));
            string temporary = PathIn(plan.Root, "launcher/.bootstrap-v2-" + plan.Id + ".json"); WriteNew(temporary, Encode(plan.Selector));
            CheckBase(plan); File.Move(temporary, V2Path(plan.Root)); // absent -> new is an atomic no-overwrite CAS
            if (HashFile(V2Path(plan.Root), 4096) != plan.SelectorSha256) throw new IOException("Published V2 selector readback differs; preserve uncertainty.");
            if (HashFile(PathIn(plan.Root, "launcher/current.json"), 4096) != plan.V1PointerSha256 || HashFile(PathIn(plan.Root, "settings/safeguards.json"), 1048576) != plan.PolicySha256) throw new IOException("V1 selector/policy changed during publication.");
            foreach (var asset in plan.FrozenV1Assets) { Read(PathIn(plan.Root, asset.Name), 4 * 1024 * 1024, out var now); if (!ApprovalSame(now, asset.Metadata)) throw new IOException("Frozen V1 identity drift; retain evidence."); }
            using var selected = new SelectionV2(plan.Root);
            WriteNew(Path.Combine(journal, "published.json"), Encode(new { format = "siemens-bootstrap-v2-selector-published-v1", planSha256 = planHash, selectorSha256 = selected.SelectorHash, snapshotSha256 = selected.SnapshotHash, oldV1PointerSha256 = plan.V1PointerSha256, normalRouteChanged = false, codexSettingsChanged = false, nativeApproved = false }));
            return new { state = "v2-selector-only-published", selectorSha256 = selected.SelectorHash, v1PointerUnchanged = true, normalRouteChanged = false, nativeApproved = false, journal };
        }
    }
    // Same execution-reference writer protocol as NativeReferenceFence.Writer:
    // retained shared lease plus epoch advance under the exact root mutex.
    // No metadata/workspace admission namespace or second resource ledger.
    internal sealed class PublicationReferenceWriterV2 : IDisposable
    {
        private readonly FileStream lease;
        internal PublicationReferenceWriterV2(string root) {
            string state = Selection.Safe(root, "state"); Directory.CreateDirectory(state);
            using var mutex = new Mutex(false, "Local\\SiemensIndexReference-" + Selection.Hash(Encoding.UTF8.GetBytes(root.ToUpperInvariant())));
            bool entered; try { entered = mutex.WaitOne(0); } catch (AbandonedMutexException) { entered = true; }
            if (!entered) throw new IOException("Index reference fence is busy; no staging dispatched.");
            try {
                string path = Selection.Safe(root, "state/index-reference.lock");
                if (!File.Exists(path)) { using var create = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
                lease = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                try {
                    string epoch = Selection.Safe(root, "state/index-reference.epoch"); long prior = 0;
                    if (File.Exists(epoch)) { byte[] raw = TransitionV2.Read(epoch, 8, out _); if (raw.Length != 8 || (prior = BitConverter.ToInt64(raw, 0)) < 0) throw new IOException("Invalid original reference epoch."); }
                    byte[] next = BitConverter.GetBytes(checked(prior + 1)); using var output = new FileStream(epoch, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None); output.Write(next, 0, next.Length); output.SetLength(8); output.Flush(true);
                } catch { lease.Dispose(); throw; }
            } finally { mutex.ReleaseMutex(); }
        }
        public void Dispose() => lease.Dispose();
    }
}
