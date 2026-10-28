using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace SiemensMCPServer.Mcp
{
    // Data-only installer validation. No Main, SDK, worker, TIA or ledger entry.
    // V1 deliberately supports one reviewed migration, not arbitrary native changes.
    public static class NativeMaintenanceAcceptance
    {
        internal const string Format = "siemens-native-maintenance-acceptance-v1";
        internal const string BaselinePackage = "cf868c53821e1e469c1cda8e95d44f62bcbdc2f4e7b28493afab1a464efdb0fb";
        internal const string NativePackage = "427d13e207db258d6a4a72bb6db32e0e55349b95be7302259363e6c9c14ef2dd";
        internal const string LifetimePackage = "8a0f8ca322194581381282410a3ca7a091e3ce32e56a83b451d4a7f48c0aa596";
        internal const string RetentionPackage = "c2eaa07323063311e14a5baeddff4cad3577d71432fa5ea5d3db9e7032e64f05";
        internal const string BaselineSnapshot = "9b11f3bde4fc0967505dbcf1fae2c6fb42588570e9c06251fdaed109f2897636";
        internal static readonly string[] Roles = { "metadata", "scope", "worker-lifetime", "retention" };
        // Exact already-reviewed 124155 runtime source. New native changes need
        // the original full gate; a receipt cannot enlarge this set or its hashes.
        internal static readonly Dictionary<string, string> Runtime = new Dictionary<string, string>(StringComparer.Ordinal) {
            ["Mcp/NativeGuidanceTools.cs"] = "d634f4bfc0ec954e9cd7e65b65126a47c2647656db3cc1e15e13c2508b0cf816",
            ["Mcp/NativeHostLifetime.cs"] = "5d4ace9a3cab15c5768f6d73d583fdcab17a96d4203715a618a2371ff99703e2",
            ["Mcp/NativeIndexCommand.cs"] = "08b1545b83c546396d1831ffd0b285060c57a46bd9d7cebdf7415aba6a40a818",
            ["Mcp/NativeIndexMaintenance.cs"] = "974c7a6a4d441bda245106cf46e0f36e75f2230db1f7d402da1ea63c03e1cb19",
            ["Mcp/NativeIndexWindows.cs"] = "2c36f90eee021aa8e6d054ad35f63601c46de5bf548630662453f67c095f6b12",
            ["Mcp/NativeLegacyAdmissionFence.cs"] = "65dbdca0dd9f6edaa3fefd39382c0fa8d90185066cde6c953ea80ea07c7d5061",
            ["Mcp/NativeLegacyWriterScope.cs"] = "c30c2880c5a87d70dd6f9d8cdc2a022ab387f12c2dc5333d63855e58d66e98a0",
            ["Mcp/NativeLifecycleDiagnostics.cs"] = "79ae0f7794a113a60617f28cd57269fcdc7217f8a8b095ed41cb43456d6316ca",
            ["Mcp/NativeReferenceFence.cs"] = "ac2e1d3a0a6de944536594c6e308821ae6c7505e3e8c727e4aa0c3543a905fa4",
            ["Mcp/NativeWorkAdmission.cs"] = "e86b9aa47050d38c00ce63834dc973b77b27681802f703fc2b036290ba52e7e1",
            ["Mcp/Program.cs"] = "795f893f23d833029a823fa70dce105788483d129cf6d17cd88d9d624e03b50c",
            ["Mcp/SiemensMCPServer.Mcp.csproj"] = "62816beefab910ad01faec3b7d0132fffe84de436a5715a308e09b0f4288f409"
        };
        internal static readonly Dictionary<string, string> VersionTemplates = new Dictionary<string, string>(StringComparer.Ordinal) {
            ["build/AppVersion.props"] = "0d08749dd3806ef5aa4daf5e87438278bb45fc845752871a06b3c9e94af969a6",
            ["Shared/ReleaseStamp.cs"] = "2d081c3197c077eb44107d38c219bf5f56fd14f35097af8fee9457d1e92b34db",
            ["Properties/ReleaseVersionInfo.cs"] = "172b1afc9082d69cfa7e24ff6e6e46a86ef1fbc4be55664ca36fe0ff2a27ab25",
            ["plugin/app-version.json"] = "fa6cdf7b104f2477141496a2b28ff5ca256cad33205c276f062b2be057dbe555"
        };
        internal sealed class Package {
            internal string Hash = "", Commit = "", Version = "", Api = "", SourceHash = "", BackendHash = "";
            internal Dictionary<string, string> Sources = new Dictionary<string, string>(StringComparer.Ordinal);
            internal Dictionary<string, string> Assets = new Dictionary<string, string>(StringComparer.Ordinal);
            internal Dictionary<string, string> VersionInputs = new Dictionary<string, string>(StringComparer.Ordinal);
        }
        internal sealed class Model {
            internal JsonElement Receipt, Review, Delta, NativeReceipt, Bridge;
            internal Package Candidate = new Package(), Baseline = new Package();
            internal Dictionary<string, Package> ProofPackages = new Dictionary<string, Package>(StringComparer.Ordinal);
            internal Dictionary<string, JsonElement> Proofs = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            internal string Selection = "", Snapshot = "", Policy = "", NativeReceiptHash = "", DeltaHash = "";
            internal bool AllowWrites, OverrideAbsent;
            internal Dictionary<string, Tuple<string, string>> Assets = new Dictionary<string, Tuple<string, string>>(StringComparer.Ordinal);
        }
        public sealed class Lease : IDisposable {
            private readonly List<IDisposable> files = new List<IDisposable>();
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetFileTime(SafeFileHandle handle, IntPtr created, ref long accessed, IntPtr written);
            public string ReportJson { get; internal set; } = "";
            internal byte[] Read(string path, int maximum, bool replaceable = false) {
                if (!Path.IsPathRooted(path)) throw new InvalidDataException("Acceptance paths must be absolute.");
                for (string? p = Path.GetFullPath(path); p != null; p = Path.GetDirectoryName(p))
                    if ((File.Exists(p) || Directory.Exists(p)) && (File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Linked acceptance input.");
                // WRITE_ATTRIBUTES is used solely for documented access-time
                // suppression; it never restores or changes a persisted time.
                string full = Path.GetFullPath(path);
                string extended = full.StartsWith(@"\\?\", StringComparison.Ordinal) ? full : full.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + full.Substring(2) : @"\\?\" + full;
                var handle = CreateFile(extended, 0x80000100, replaceable ? 5u : 1u, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
                if (handle.IsInvalid) { handle.Dispose(); throw new System.ComponentModel.Win32Exception(); }
                long suppress = -1;
                if (!SetFileTime(handle, IntPtr.Zero, ref suppress, IntPtr.Zero)) { handle.Dispose(); throw new System.ComponentModel.Win32Exception(); }
                var stream = new FileStream(handle, FileAccess.Read); files.Add(stream);
                if (stream.Length > maximum) throw new InvalidDataException("Acceptance input exceeds bound.");
                using var memory = new MemoryStream(); stream.CopyTo(memory); return memory.ToArray();
            }
            public void Dispose() { for (int i = files.Count - 1; i >= 0; i--) files[i].Dispose(); files.Clear(); }
        }
        private static void Need(bool condition, string reason) { if (!condition) throw new InvalidDataException(reason); }
        private static bool Add<T>(Dictionary<string, T> data, string name, T value) { if (data.ContainsKey(name)) return false; data.Add(name, value); return true; }
        internal static string Hash(byte[] raw) { using var s = SHA256.Create(); return BitConverter.ToString(s.ComputeHash(raw)).Replace("-", "").ToLowerInvariant(); }
        internal static JsonElement Json(byte[] raw) {
            using var doc = JsonDocument.Parse(raw); Check(doc.RootElement); return doc.RootElement.Clone();
            void Check(JsonElement e) {
                if (e.ValueKind == JsonValueKind.Object) { var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var p in e.EnumerateObject()) { Need(keys.Add(p.Name), "Duplicate acceptance key."); Check(p.Value); } }
                else if (e.ValueKind == JsonValueKind.Array) foreach (var item in e.EnumerateArray()) Check(item);
            }
        }
        private static string Text(JsonElement e, string key) => e.GetProperty(key).GetString() ?? throw new InvalidDataException("Missing string.");
        private static string Digest(JsonElement e, string key) { string s = Text(e, key); Need(Regex.IsMatch(s, "\\A[0-9a-f]{64}\\z"), "Invalid acceptance digest."); return s; }
        private static void Keys(JsonElement e, params string[] names) => Need(e.ValueKind == JsonValueKind.Object && e.EnumerateObject().Select(p => p.Name).OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(names.OrderBy(x => x, StringComparer.Ordinal)), "Unknown or missing acceptance field.");
        private static void Yes(JsonElement e, string key) => Need(e.GetProperty(key).ValueKind == JsonValueKind.True, "Required evidence is not true: " + key);
        private static void No(JsonElement e, string key) => Need(e.GetProperty(key).ValueKind == JsonValueKind.False, "Evidence must remain false: " + key);
        private static void Number(JsonElement e, string key, int expected) => Need(e.GetProperty(key).GetInt32() == expected, "Unexpected evidence count: " + key);
        private static byte[] Ref(Lease lease, JsonElement e, int maximum = 2 * 1024 * 1024) {
            Keys(e, "path", "sha256"); byte[] raw = lease.Read(Text(e, "path"), maximum); Need(Hash(raw) == Digest(e, "sha256"), "Acceptance evidence hash mismatch."); return raw;
        }
        private static string Relative(string path) {
            Need(!string.IsNullOrEmpty(path) && !path.Contains('\\') && !path.Contains(':') && path.Split('/').All(p => p != "" && p != "." && p != ".."), "Invalid package/source path."); return path;
        }
        private static Package ReadPackage(Lease lease, string path, string expected, string? prepared = null) {
            byte[] zip = lease.Read(path, 64 * 1024 * 1024); Need(Hash(zip) == expected, "Acceptance package hash mismatch.");
            using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
            Need(archive.Entries.Count <= 256, "Acceptance package member bound.");
            var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in archive.Entries) Need(Add(entries, Relative(item.FullName), item), "Duplicate package member.");
            byte[] Member(string name) {
                var item = entries[name]; Need(item.Length <= 64 * 1024 * 1024, "Package member bound.");
                using var input = item.Open(); using var memory = new MemoryStream(); byte[] buffer = new byte[8192]; int n;
                while ((n = input.Read(buffer, 0, buffer.Length)) > 0) { Need(memory.Length + n <= item.Length, "Package decoded member exceeds declared bound."); memory.Write(buffer, 0, n); }
                Need(memory.Length == item.Length, "Package member length."); return memory.ToArray();
            }
            var manifest = Json(Member("manifest.json")); long total = 0; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in manifest.EnumerateArray()) {
                string name = Relative(Text(row, "path")); Need(seen.Add(name), "Duplicate package manifest member."); byte[] raw = Member(name);
                total += raw.Length; Need(total <= 128 * 1024 * 1024 && raw.Length == row.GetProperty("bytes").GetInt64() && Hash(raw) == Digest(row, "sha256"), "Package manifest mismatch.");
                if (prepared != null) Need(Hash(lease.Read(Path.Combine(prepared, name.Replace('/', Path.DirectorySeparatorChar)), raw.Length)) == Hash(raw), "Prepared package differs.");
            }
            Need(seen.Count + 1 == entries.Count, "Unmanifested package member.");
            var build = Json(Member("build-info.json")); Need(Text(build, "profile") == "native-direct-candidate", "Native candidate profile required."); No(build, "sourceHasLocalChanges");
            var result = new Package { Hash = expected, Commit = Text(build, "sourceCommit"), Version = Text(build, "displayVersion"), Api = Text(build, "tiaPortalApi"), SourceHash = Hash(Member("source-manifest.json")), BackendHash = Hash(Member("server/SiemensMCPServer.Mcp.exe")) };
            var sourceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in Json(Member("source-manifest.json")).EnumerateArray()) { string name = Relative(Text(row, "path")); Need(sourceNames.Add(name) && Add(result.Sources, name, Digest(row, "sha256")), "Duplicate source input."); }
            foreach (var name in seen.Where(n => n.StartsWith("native-launcher-assets/", StringComparison.Ordinal))) result.Assets.Add(name.Substring(23), Hash(Member(name)));
            if (entries.ContainsKey("maintenance-version-inputs.json")) {
                var v = Json(Member("maintenance-version-inputs.json")); Keys(v, "format", "files"); Need(Text(v, "format") == "siemens-maintenance-version-inputs-v1", "Version input format.");
                foreach (var row in v.GetProperty("files").EnumerateArray()) { Keys(row, "path", "text"); Need(Add(result.VersionInputs, Text(row, "path"), Text(row, "text")), "Duplicate version input."); }
            }
            return result;
        }
        public static Lease Validate(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites) {
            var lease = new Lease();
            try {
                var receipt = Json(lease.Read(receiptPath, 2 * 1024 * 1024)); Header(receipt);
                var model = new Model { Receipt = receipt, AllowWrites = allowWrites };
                model.Candidate = ReadPackage(lease, packagePath, Digest(receipt, "candidateZipSha256"), preparedSource);
                var b = receipt.GetProperty("baseline"); Keys(b, "package", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var p = b.GetProperty("package"); Keys(p, "path", "sha256"); model.Baseline = ReadPackage(lease, Text(p, "path"), Digest(p, "sha256"));
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
                byte[] pointer = lease.Read(Path.Combine(root, "launcher", "current.json"), 4096, true); model.Selection = Hash(pointer);
                Need(model.Selection == expectedSelection && expectedSelection != "", "Maintenance requires exact normal CAS preimage.");
                var pointerData = Json(pointer); Keys(pointerData, "schemaVersion", "snapshotSha256"); Number(pointerData, "schemaVersion", 1); model.Snapshot = Digest(pointerData, "snapshotSha256");
                byte[] snapshot = lease.Read(Path.Combine(root, "launcher", "snapshots", model.Snapshot + ".json"), 1024 * 1024); Need(Hash(snapshot) == model.Snapshot, "Baseline snapshot hash.");
                var data = Json(snapshot); Need(Text(data, "packageSha256") == BaselinePackage && Text(data, "version") == "26.1026.092143" && Text(data, "tiaVersion") == model.Candidate.Api && data.GetProperty("allowWrites").GetBoolean() == allowWrites, "Installed baseline changed.");
                string runtime = Relative(Text(data, "runtime")); Need(runtime == "r/" + BaselinePackage.Substring(0, 16), "Baseline runtime differs.");
                foreach (var item in data.GetProperty("files").EnumerateArray()) { string name = Relative(Text(item, "path")); Need(Hash(lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024)) == Digest(item, "sha256"), "Installed baseline runtime changed."); }
                model.Policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); model.OverrideAbsent = !File.Exists(Path.Combine(root, "extensions", "active.json"));
                foreach (var asset in model.Baseline.Assets) { string file = Path.Combine(root, asset.Key); model.Assets.Add(asset.Key, Tuple.Create(Hash(lease.Read(file, 1024 * 1024)), File.GetLastWriteTimeUtc(file).ToFileTimeUtc().ToString(CultureInfo.InvariantCulture))); }
                model.NativeReceiptHash = Digest(receipt, "nativeBaselineReceiptSha256");
                byte[] native = lease.Read(Path.Combine(root, "acceptance", model.NativeReceiptHash + ".json"), 2 * 1024 * 1024); Need(Hash(native) == model.NativeReceiptHash, "Retained native baseline receipt differs."); model.NativeReceipt = Json(native);
                model.Bridge = Json(Ref(lease, receipt.GetProperty("baselineBridge")));
                byte[] delta = Ref(lease, receipt.GetProperty("delta")); model.Delta = Json(delta); model.DeltaHash = Hash(delta);
                model.Review = Json(Ref(lease, receipt.GetProperty("review")));
                foreach (var e in receipt.GetProperty("proofs").EnumerateArray()) {
                    Keys(e, "role", "package", "receipt"); string role = Text(e, "role"); Need(Roles.Contains(role) && !model.Proofs.ContainsKey(role), "Unknown/duplicate proof role.");
                    var package = e.GetProperty("package"); Keys(package, "path", "sha256"); model.ProofPackages.Add(role, ReadPackage(lease, Text(package, "path"), Digest(package, "sha256")));
                    model.Proofs.Add(role, Json(Ref(lease, e.GetProperty("receipt"))));
                }
                lease.ReportJson = Check(model); return lease;
            } catch { lease.Dispose(); throw; }
        }
        private static void Header(JsonElement r) {
            Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "nativeBaselineReceiptSha256", "baselineBridge", "delta", "proofs", "review", "newNativeSemanticsTested");
            Need(Text(r, "format") == Format, "Maintenance receipt format."); No(r, "newNativeSemanticsTested");
        }
        internal static string Check(Model m) {
            var r = m.Receipt; Header(r); var b = r.GetProperty("baseline");
            Need(m.Candidate.Hash == Digest(r, "candidateZipSha256") && m.Candidate.Commit == Text(r, "candidateSourceCommit"), "Candidate binding differs.");
            Need(m.Baseline.Hash == BaselinePackage && m.Baseline.Hash == Digest(b.GetProperty("package"), "sha256") && m.Baseline.Commit == "163dee0d80c61c8497794927c673a8ad9d726e1b" && m.Candidate.Api == m.Baseline.Api, "Unsupported native maintenance baseline.");
            Need(m.Selection == Digest(b, "selectionSha256") && m.Snapshot == BaselineSnapshot && m.Snapshot == Digest(b, "snapshotSha256") && m.Policy == Digest(b, "policySha256") && m.AllowWrites == b.GetProperty("allowWrites").GetBoolean() && m.OverrideAbsent, "Normal policy/selection/permission preimage changed.");
            Need(m.Candidate.Assets.Count == 12 && m.Baseline.Assets.Count == 12 && m.Assets.Count == 12, "Approved launcher asset inventory differs.");
            var assets = b.GetProperty("assets").EnumerateArray().ToArray(); Need(assets.Length == 12 && assets.Select(e => Text(e, "name")).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 12, "Asset preimages differ.");
            foreach (var e in assets) { Keys(e, "name", "sha256", "lastWriteFileTime"); string n = Text(e, "name"); Need(m.Assets.ContainsKey(n) && m.Candidate.Assets[n] == m.Baseline.Assets[n] && m.Assets[n].Item1 == Digest(e, "sha256") && m.Assets[n].Item1 == m.Candidate.Assets[n] && m.Assets[n].Item2 == Text(e, "lastWriteFileTime"), "Approved launcher identity changed."); }
            var native = m.NativeReceipt; Need(Text(native, "candidateZipSha256") == NativePackage && Text(native, "sourceCommit") == "a78b8e394b80544e3da9e732c526018585f38159", "Historical native baseline differs.");
            foreach (string name in new[] { "metadataPassed", "pureWorkersPassed", "nativeEditReadback", "compileSucceeded", "restoreVerified", "saveReopenVerified", "disposableTargetsOnly" }) Yes(native, name); No(native, "uncertaintyOutstanding");
            Need(m.NativeReceiptHash == Digest(r, "nativeBaselineReceiptSha256"), "Native receipt binding differs.");
            Yes(m.Bridge, "accepted"); Need(Text(m.Bridge, "package_sha256") == BaselinePackage && Text(m.Bridge, "snapshot_sha256") == BaselineSnapshot, "Installed native bridge differs."); Yes(m.Bridge, "actual_native_attach_read_detach"); Yes(m.Bridge, "not_new_PLC_Unified_controller_or_all_native_operations_acceptance");
            Need(Digest(native, "baselineFingerprint") == Digest(m.Bridge, "one_native_screen_read_fingerprint"), "Historical native baseline/bridge readback differs.");
            CheckSources(m); CheckDelta(m);
            Need(m.Proofs.Count == Roles.Length && Roles.All(m.Proofs.ContainsKey), "Missing changed-mechanism proof.");
            foreach (string role in Roles) {
                var package = m.ProofPackages[role]; Need(package.Hash == (role == "retention" ? RetentionPackage : LifetimePackage) && package.Hash == Digest(r.GetProperty("proofs").EnumerateArray().Single(e => Text(e, "role") == role).GetProperty("package"), "sha256"), "Unreviewed proof package.");
                foreach (var source in Runtime.Where(x => x.Key != "Mcp/NativeIndexMaintenance.cs" || role == "retention")) Need(package.Sources.ContainsKey(source.Key) && package.Sources[source.Key] == source.Value, "Proof does not cover current mechanism source.");
                CheckProof(role, m.Proofs[role], package);
            }
            var review = m.Review; Keys(review, "format", "approved", "candidateZipSha256", "baselineSnapshotSha256", "nativeBaselineReceiptSha256", "baselineBridgeSha256", "deltaSha256", "proofs");
            Need(Text(review, "format") == "siemens-native-maintenance-review-v1", "Maintenance review format."); Yes(review, "approved");
            Need(Digest(review, "candidateZipSha256") == m.Candidate.Hash && Digest(review, "baselineSnapshotSha256") == m.Snapshot && Digest(review, "nativeBaselineReceiptSha256") == m.NativeReceiptHash && Digest(review, "baselineBridgeSha256") == Digest(r.GetProperty("baselineBridge"), "sha256") && Digest(review, "deltaSha256") == m.DeltaHash, "Independent review binding differs.");
            var rp = review.GetProperty("proofs").EnumerateArray().ToArray(); Need(rp.Length == Roles.Length && rp.Select(e => Text(e, "role")).Distinct().Count() == Roles.Length, "Reviewed proof inventory differs.");
            foreach (var e in r.GetProperty("proofs").EnumerateArray()) { string role = Text(e, "role"); var pin = rp.Single(p => Text(p, "role") == role); Keys(pin, "role", "packageSha256", "receiptSha256"); Need(Digest(pin, "packageSha256") == m.ProofPackages[role].Hash && Digest(pin, "receiptSha256") == Digest(e.GetProperty("receipt"), "sha256"), "Reviewed proof hash differs."); }
            return JsonSerializer.Serialize(new { kind = Format, candidateZipSha256 = m.Candidate.Hash, historicalNativePackageSha256 = NativePackage,
                installedBaselinePackageSha256 = BaselinePackage, inheritedNativeScope = Text(native, "scope"), newNativeSemanticsTested = false,
                changedMechanismProofs = Roles, publication = "Requires installer CAS; this validation does not activate a chat or attest new native edits." });
        }
        private static void CheckSources(Model m) {
            Need(m.Candidate.VersionInputs.Count == VersionTemplates.Count, "Unexpected version input inventory.");
            Need(m.Candidate.Sources.ContainsKey("Mcp/NativeMaintenanceAcceptance.cs"), "Validator source input missing.");
            foreach (var item in VersionTemplates) {
                Need(m.Candidate.VersionInputs.ContainsKey(item.Key), "Missing exact version input."); string text = m.Candidate.VersionInputs[item.Key];
                Need(m.Candidate.Sources[item.Key] == Hash(Encoding.UTF8.GetBytes(text)), "Version source hash mismatch.");
                string canonical = Regex.Replace(text.Replace("\r\n", "\n"), @"\b\d{1,2}\.\d{1,4}\.\d{1,4}\.\d{1,2}\b|\b\d{1,2}\.\d{1,4}\.\d{1,6}\b", "@VERSION@");
                canonical = Regex.Replace(canonical, @"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z", "@UTC@"); Need(Hash(Encoding.UTF8.GetBytes(canonical)) == item.Value, "Version input contains a semantic change.");
            }
            Need(Text(Json(Encoding.UTF8.GetBytes(m.Candidate.VersionInputs["plugin/app-version.json"])), "display_version") == m.Candidate.Version, "Candidate/source version differs.");
            foreach (var name in m.Baseline.Sources.Keys.Union(m.Candidate.Sources.Keys, StringComparer.Ordinal)) {
                m.Baseline.Sources.TryGetValue(name, out string old); m.Candidate.Sources.TryGetValue(name, out string current);
                if (old == current) continue;
                if (Runtime.TryGetValue(name, out string expected)) { Need(current == expected, "Changed maintenance source is not reviewed: " + name); continue; }
                if (name == "Mcp/NativeMaintenanceAcceptance.cs" || VersionTemplates.ContainsKey(name)) continue;
                bool dataOnly = name.StartsWith("Tests/", StringComparison.Ordinal) || name.StartsWith("docs/", StringComparison.Ordinal) || name.StartsWith("scripts/", StringComparison.Ordinal) || name.StartsWith("build/", StringComparison.Ordinal) || name == "README.md" || name == "plugin/plugin.json" || name == "plugin/.codex-plugin/plugin.json";
                Need(dataOnly && !name.EndsWith("packages.lock.json", StringComparison.Ordinal) && !name.EndsWith("requirements-lock.txt", StringComparison.Ordinal), "Native/worker/build dependency semantic change needs full acceptance: " + name);
            }
            foreach (var e in Runtime) Need(m.Candidate.Sources.ContainsKey(e.Key) && m.Candidate.Sources[e.Key] == e.Value, "Missing reviewed maintenance implementation.");
        }
        private static void CheckDelta(Model m) {
            var d = m.Delta; Keys(d, "format", "baselineSourceManifestSha256", "candidateSourceManifestSha256", "changes");
            Need(Text(d, "format") == "siemens-native-maintenance-delta-v1" && Digest(d, "baselineSourceManifestSha256") == m.Baseline.SourceHash && Digest(d, "candidateSourceManifestSha256") == m.Candidate.SourceHash, "Source delta manifest binding differs.");
            var changes = d.GetProperty("changes").EnumerateArray().ToArray(); var expected = m.Baseline.Sources.Keys.Union(m.Candidate.Sources.Keys).Where(p => !m.Baseline.Sources.TryGetValue(p, out var a) || !m.Candidate.Sources.TryGetValue(p, out var b) || a != b).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            Need(changes.Select(e => Text(e, "path")).SequenceEqual(expected), "Omitted, extra or unordered source delta.");
            foreach (var e in changes) { Keys(e, "path", "beforeSha256", "afterSha256"); string n = Text(e, "path"); m.Baseline.Sources.TryGetValue(n, out string a); m.Candidate.Sources.TryGetValue(n, out string b); Need(e.GetProperty("beforeSha256").GetString() == a && e.GetProperty("afterSha256").GetString() == b, "Source delta preimage differs."); }
        }
        private static void Terminal(JsonElement e) { Yes(e, "signaled"); Number(e, "actualExitCode", 0); }
        private static void EmptyJob(JsonElement e) => Need(e.GetProperty("members").GetArrayLength() == 0, "Evidence cleanup stopped live members.");
        private static void CheckProof(string role, JsonElement e, Package package) {
            if (role == "scope") {
                Need(Text(e, "state") == "scope-provider-runtime-component-passed", "Scope proof failed."); No(e, "mcpMainCalled"); No(e, "nativeApiCalled");
                Need(e.GetProperty("observations").GetArrayLength() >= 3, "Incomplete scope observations."); foreach (var row in e.GetProperty("observations").EnumerateArray()) { Yes(row, "covered"); Yes(row.GetProperty("observed"), "Complete"); }
                Need(e.GetProperty("controls").GetArrayLength() > 0, "Scope negative controls missing."); foreach (var row in e.GetProperty("controls").EnumerateArray()) { Yes(row, "sameOriginalWrongSessionRefused"); Yes(row, "sameOriginalWrongSidRefused"); } return;
            }
            if (role == "retention") {
                Need(Text(e, "state") == "actual-fresh-synthetic-cli-passed" && Text(e, "backendSha256") == package.BackendHash, "Retention code/result mismatch."); Yes(e, "syntheticOnly"); No(e, "mcpStarted"); No(e, "nativeApiCalled"); Number(e, "moved", 32); Number(e, "remainingActive", 96); Number(e, "originalRecords", 128); Yes(e, "all128OriginalMetadataPreserved"); Number(e, "secondPrepareSelected", 0); Yes(e, "secondPrepareMovedNothing"); Need(Text(e, "originalExit") == "UNKNOWN", "Synthetic outcomes were relabeled."); No(e, "nativeUncertaintyCleared");
                var calls = e.GetProperty("commands").EnumerateArray().ToArray(); Need(calls.Length == 3 && calls.Select(x => Text(x, "action")).SequenceEqual(new[] { "prepare", "apply", "prepare" }), "Retention CLI sequence differs.");
                foreach (var call in calls) { Terminal(call.GetProperty("originalTerminalBeforeBoundClose")); EmptyJob(call.GetProperty("originalJobBeforeBoundClose")); No(call, "closedBoundWithMembers"); } return;
            }
            Terminal(e.GetProperty("rootTerminal")); Terminal(e.GetProperty("originalTerminalBeforeBoundClose")); EmptyJob(e.GetProperty("outerJobBeforeBoundClose"));
            if (role == "metadata") { Need(Text(e, "state") == "private-metadata-passed" && Text(e, "version") == package.Version && Text(e, "schemaSha256") == "c27272608f03dcc552f0ccca69b6dbfc7641d6c4a5dd5799c345f7c13e264623", "Metadata proof differs."); Number(e, "toolCount", 56); Yes(e, "guideHashVerified"); No(e, "executionActive"); No(e, "outerBoundClosedWithObservedMembers"); }
            else {
                Need(Text(e, "state") == "local-worker-lifetime-passed" && Text(e, "operation") == "comfort.inspect_references", "Worker proof failed."); Yes(e, "syntheticOnly"); No(e, "nativeApiCalled"); No(e, "tiaStartedOrAttached"); Yes(e, "executionReleased"); Yes(e, "referenceLeaseExcludedMaintenanceWhileActive");
                int count = e.GetProperty("workerCount").GetInt32(); Need(count > 0 && e.GetProperty("workerTerminals").GetArrayLength() == count, "Incomplete actual worker drainage."); Number(e, "indirectHelperCount", 0); No(e, "boundClosedWithMembers"); foreach (var row in e.GetProperty("workerTerminals").EnumerateArray()) Terminal(row.GetProperty("terminal"));
            }
        }
    }
}
