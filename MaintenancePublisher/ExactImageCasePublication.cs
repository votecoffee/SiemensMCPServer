using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace SiemensMCPServer.Mcp
{
    public static partial class NativeMaintenanceAcceptance
    {
        public const string ImageCaseFormat = "siemens-native-maintenance-publication-image-case-v1";
        internal const string ImageCasePackage = "46e083adf8961ef882a3168c07c2f32d5dffaf675fdb676ddf7e411424275e0d";
        internal const string ImageCaseCommit = "f880de8cc4a58f42410753ab3503e8d9548da702";
        internal const string ImageCaseBackend = "d71c98e371277963ad48fcdfd6782ddeac5cd72840b99284fadd186e62580716";
        internal const string ImageCaseSelection = "413c498fc9850bb7ccbd00e961de3d9edab5d99ebc1d661e923a513abc4fb3cc";
        internal const string ImageCaseBaselineSnapshot = "b2a37520852e1b6a93cd2d2615849f4f8be3344c30faff8f0731b346b2a9f07f";
        internal const string PriorPublicationReceipt = "42072c5e0045d8d73f78b790adb0624f8cf63c47e1a4905d68532ed1e2b55b7b";
        internal const string ImageCaseDelta = "8af00955720b89c7390556052e5fd801e011db239edb7aa76129b3d68c96f89f";

        public sealed class PublicationLease : IDisposable {
            private readonly Lease current;
            private readonly IDisposable historical;
            public string ReportJson { get; }
            internal PublicationLease(Lease current, IDisposable historical, string report) { this.current = current; this.historical = historical; ReportJson = report; }
            public void Dispose() { historical.Dispose(); current.Dispose(); }
        }
        internal static void FixedImageCasePackages(Package candidate, Package baseline) {
            Need(candidate.Hash == ImageCasePackage && candidate.Commit == ImageCaseCommit && candidate.BackendHash == ImageCaseBackend && candidate.Version == "26.1103.160728", "Only the exact image-case160728 candidate is supported.");
            Need(baseline.Hash == PublicationPackage && baseline.Commit == PublicationCommit && baseline.BackendHash == PublicationBackend && baseline.Version == "26.1103.142259" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Only the settled142259 baseline is supported.");
        }
        internal static void CheckImageCaseFixture(JsonElement proof, byte[] trx) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "testReceipt", "retainedFailedTests", "fixtureResult", "newNativeSemanticsTested");
            Need(Text(proof, "format") == "siemens-image-case-fixture-proof-v1" && Digest(proof, "candidateZipSha256") == ImageCasePackage && Text(proof, "candidateSourceCommit") == ImageCaseCommit, "Fixture candidate identity differs."); No(proof, "newNativeSemanticsTested");
            Need(Hash(trx) == Digest(proof.GetProperty("testReceipt"), "sha256"), "Focused TRX hash differs.");
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 };
            using var reader = XmlReader.Create(new MemoryStream(trx), settings); var doc = XDocument.Load(reader); XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
            var summary = doc.Root!.Element(ns + "ResultSummary")!; var counts = summary.Element(ns + "Counters")!;
            Need((string?)summary.Attribute("outcome") == "Completed" && (string?)counts.Attribute("total") == "8" && (string?)counts.Attribute("executed") == "8" && (string?)counts.Attribute("passed") == "8" && (string?)counts.Attribute("failed") == "0", "Focused tests did not all pass.");
            var tests = doc.Descendants(ns + "UnitTestResult").ToArray(); Need(tests.Length == 8 && tests.All(x => (string?)x.Attribute("outcome") == "Passed") && tests.Count(x => (string?)x.Attribute("testName") == "NativeImageIdentityTests.OneRegisteredMixedCaseResourceFixtureKeepsBirthPathAndUncertaintyBarriers") == 1, "Registered-resource test missing or failed.");
            string[] rows = doc.Descendants(ns + "StdOut").SelectMany(x => x.Value.Split('\n')).Where(x => x.StartsWith("{\"root\":", StringComparison.Ordinal)).ToArray(); Need(rows.Length == 1, "Exactly one faithful resource fixture is required.");
            var result = Json(Encoding.UTF8.GetBytes(rows[0].TrimEnd('\r'))); var supplied = proof.GetProperty("fixtureResult");
            Need(result.GetRawText() == supplied.GetRawText() || JsonSerializer.Serialize(result) == JsonSerializer.Serialize(supplied), "Fixture summary differs from retained TRX.");
            Need(Text(result, "state") == "registered-mixed-case-resource-fixture-passed" && Text(result, "originalExit") == "UNKNOWN", "Fixture state/UNKNOWN changed.");
            Number(result, "resources", 5); Number(result, "terminatedModels", 4); Number(result, "releasedModels", 1); Number(result, "eligible", 2); Number(result, "applyCalls", 0); Number(result, "nativeCalls", 0); No(result, "mcpStarted"); No(result, "nativeUncertaintyCleared");
            Yes(result, "liveUncertainMemberStillBlocked"); Yes(result, "all98ClaimPreimagesUnchanged"); Yes(result, "fixtureResourceBytesRestored"); Need(result.GetProperty("refused").EnumerateArray().Select(x => x.GetString()).SequenceEqual(new[] { "birth", "pid", "path", "contract", "unregistered" }), "Identity negative controls incomplete.");
            Need(proof.GetProperty("retainedFailedTests").GetArrayLength() == 2, "Earlier failed fixture evidence must remain retained.");
        }
        internal static void CheckImageCaseReview(JsonElement review, JsonElement fixture) {
            Need(Text(review, "status") == "CASE_IDENTITY160728_EXACT_SOURCE_PACKAGE_AND_EIGHT_FOCUSED_CONTROLS_ACCEPTED" && Text(review, "source") == ImageCaseCommit && Digest(review, "zip_sha256") == ImageCasePackage && Digest(review, "focused_TRX_sha256") == Digest(fixture.GetProperty("testReceipt"), "sha256"), "Independent exact case-hotfix review is required.");
            Number(review, "focused_tests", 8); Number(review, "approved_launcher_assets_bytes_mtime_preserved", 12); Number(review, "new_actual_MCP_or_native_runs", 0); Yes(review, "normal142259_still_selected"); Yes(review, "native_transport_wakeup_shutdown_domain_sources_unchanged");
            var resource = review.GetProperty("registered_five_resource_fixture"); Yes(resource, "all98original_claims_preserved"); Yes(resource, "wrong_pid_birth_path_contract_unregistered_refused"); Yes(resource, "live_uncertain_member_barrier_preserved"); Number(resource, "apply_native_TIA_calls", 0);
        }
        public static PublicationLease ValidateExactImageCase(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof)
            => ValidateImageCaseCore(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedFixtureProof, Path.Combine(root, "launcher", "current.json"));
        // Only the next fixed publication may validate this settled historical
        // chain through its installation record's retained selection backup.
        private static PublicationLease ValidateImageCaseCore(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof, string pointerPath) {
            var lease = new Lease(); Lease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent image-case bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == ImageCaseFormat && Digest(r, "candidateZipSha256") == ImageCasePackage && Text(r, "candidateSourceCommit") == ImageCaseCommit, "Unsupported fixed image-case adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, ImageCasePackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedImageCasePackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == ImageCaseSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == ImageCaseBaselineSnapshot, "Current142259 CAS preimage differs.");
                var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == ImageCaseBaselineSnapshot, "Current142259 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", ImageCaseBaselineSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == ImageCaseBaselineSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == PublicationPackage && Text(snapshot, "version") == "26.1103.142259" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permission/API identity differs.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + PublicationPackage.Substring(0, 16), "Current runtime path differs."); var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); }
                Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Current installation record must be retained in this root."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == PublicationPackage && Digest(installation, "snapshotSha256") == ImageCaseBaselineSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == PriorPublicationReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved physical launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == PriorPublicationReceipt, "Settled142259 publication chain changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline");
                string backup = Path.GetFullPath(Text(installation, "selectionBackup")); Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal), "Historical pointer must be the retained settled-publication backup.");
                Need(Hash(lease.Read(backup, 4096)) == Digest(priorBaseline, "selectionSha256") && Digest(installation, "priorSelectionSha256") == Digest(priorBaseline, "selectionSha256") && policy == Digest(priorBaseline, "policySha256"), "Historical pointer/policy binding changed.");
                historical = ValidatePublication142259Core(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, Digest(priorBaseline, "selectionSha256"), allowWrites, PriorPublicationReceipt, "de495072cb2ae7ff8bf74b55a04aa14e9ace91f09682a1f28c2e05285fe1d6fb", "a64ee6336a55db63542b379fede71e17648bac44e08a43d49ef4b97744fc3131", backup);
                Need(b.GetProperty("assets").GetRawText() == priorBaseline.GetProperty("assets").GetRawText() || JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved12 asset evidence differs.");
                foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces an approved launcher asset."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == ImageCaseDelta, "Only the fixed complete case-maintenance source delta is accepted."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(Hash(proof) == expectedFixtureProof, "Independent fixture proof hash differs."); var fixture = Json(proof); CheckImageCaseFixture(fixture, Ref(lease, fixture.GetProperty("testReceipt")));
                foreach (var failed in fixture.GetProperty("retainedFailedTests").EnumerateArray()) { byte[] bytes = Ref(lease, failed); Need(Encoding.UTF8.GetString(bytes).Contains("outcome=\"Failed\""), "Earlier failure was relabeled."); }
                CheckImageCaseReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview), fixture);
                Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current142259 selection changed during validation.");
                string report = JsonSerializer.Serialize(new { kind = ImageCaseFormat, candidateZipSha256 = ImageCasePackage, candidateSourceCommit = ImageCaseCommit, installedBaselinePackageSha256 = PublicationPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = PriorPublicationReceipt, historical142259Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, publication = "Exact current142259 CAS/full inventory/policy/approved assets; historical proof chain revalidated through its retained backup; unchanged publication body." });
                return new PublicationLease(lease, historical, report);
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
