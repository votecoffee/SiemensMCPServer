using System;
using System.Collections.Generic;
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
        public const string IdleLifecycleFormat = "siemens-native-maintenance-publication-idle-lifecycle-v1";
        internal const string IdleLifecyclePackage = "1e8de29caa22631ce66c45c01ba02f125939f335e6a770049a8af227676459b2";
        internal const string IdleLifecycleCommit = "02e99a6c1a4dc728f22848848b20edd3ceff8f60";
        internal const string IdleLifecycleBackend = "7cceccc685973edfc23132bc972ebe53374c94e80fd8285e01068d1f0cee5d54";
        internal const string IdleLifecycleSelection = "5fe3a869fc414c07cb5a58ec489458dd29e72a06bc45f254bd9617bf79953dde";
        internal const string IdleLifecycleSnapshot = "503ecf439d4d6dbded5606cbe9087e8a714fbf0ca99c5be62ac120df00fbd8f3";
        internal const string IdleLifecyclePriorReceipt = "e2bc28b71c045b8a0616f463871f5fe167488d308326bde04381490b002f5b63";
        internal const string IdleLifecycleDelta = "5b047ac362d8b47d58d7151d9914f91a0e37239cfabf9d0526b9ddcd4864ecd3";
        internal const string IdleLifecycleProof = "3404c615112c1a1fdfb506fea1c13738d52532b9917308c885cfb27085552c9f";
        internal static void FixedIdleLifecyclePackages(Package candidate, Package baseline) {
            Need(candidate.Hash == IdleLifecyclePackage && candidate.Commit == IdleLifecycleCommit && candidate.BackendHash == IdleLifecycleBackend && candidate.Version == "26.1103.181203", "Only exact181203 idle lifecycle maintenance is supported.");
            Need(baseline.Hash == ReferenceReadPackage && baseline.Commit == ReferenceReadCommit && baseline.BackendHash == ReferenceReadBackend && baseline.Version == "26.1103.164025" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only the settled164025 baseline.");
        }
        private static byte[] IdleRef(Lease lease, JsonElement e) {
            Keys(e, "path", "bytes", "sha256"); byte[] raw = lease.Read(Text(e, "path"), 2 * 1024 * 1024);
            Need(raw.LongLength == e.GetProperty("bytes").GetInt64() && Hash(raw) == Digest(e, "sha256"), "Lifecycle proof member changed."); return raw;
        }
        private static void IdleTestCounts(byte[] raw, int total, int passed, int failed) {
            using var reader = XmlReader.Create(new MemoryStream(raw), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2 * 1024 * 1024 });
            var doc = XDocument.Load(reader); XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
            var counts = doc.Root!.Element(ns + "ResultSummary")!.Element(ns + "Counters")!;
            Need((string?)counts.Attribute("total") == total.ToString() && (string?)counts.Attribute("passed") == passed.ToString() && (string?)counts.Attribute("failed") == failed.ToString(), "Lifecycle test counts differ.");
        }
        private static void CheckIdleLifecycleProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "focusedTests", "retainedFailedTests", "net48Before", "net48After", "candidateActual", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-idle-lifecycle-proof-v1" && Digest(proof, "candidateZipSha256") == IdleLifecyclePackage && Text(proof, "candidateSourceCommit") == IdleLifecycleCommit, "Lifecycle proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("focusedTests")), 31, 31, 0); IdleTestCounts(IdleRef(lease, proof.GetProperty("retainedFailedTests")), 5, 2, 3);
            foreach (string name in new[] { "net48Before", "net48After" }) {
                var r = Json(IdleRef(lease, proof.GetProperty(name))); Terminal(r.GetProperty("originalTerminal")); EmptyJob(r.GetProperty("jobBeforeClose"));
                Number(r.GetProperty("jobBeforeClose"), "processLimit", 1); Number(r.GetProperty("jobBeforeClose"), "memoryBytes", 128 * 1024 * 1024);
                var m = r.GetProperty("measurement"); Number(m, "payloadBytes", 64 * 1024 * 1024); Number(m, "nativeCalls", 0); Number(m, "mcpCalls", 0); Yes(m, "subsequentCallPassed");
                if (name == "net48Before") { Yes(m, "inputAlive"); Yes(m, "responseAlive"); }
                else { No(m, "inputAlive"); No(m, "responseAlive"); Need(m.GetProperty("deltaPrivateBytes").GetInt64() < 16L * 1024 * 1024, "Idle root still retains substantial request payloads."); }
            }
            var actual = Json(IdleRef(lease, proof.GetProperty("candidateActual")));
            Need(Text(actual, "state") == "ONE_PRIVATE_CANDIDATE_USEFUL_READ_DRAIN_DISCOVERY_EOF_PASSED" && Digest(actual, "packageSha256") == IdleLifecyclePackage && Text(actual, "version") == "26.1103.181203", "Private actual candidate differs.");
            Number(actual, "nativeTiaCalls", 0); No(actual, "normalInstallationChanged"); No(actual, "closedWithMembers"); Yes(actual, "normalPointerPolicy12ApprovedAssetsBytesMtimesPreserved"); Yes(actual, "discoveryRemainsUsable");
            Need(actual.GetProperty("essentialObservationGaps").GetArrayLength() == 0 && actual.GetProperty("workersOriginalTerminal").GetArrayLength() == 5, "Candidate worker observations incomplete.");
            foreach (var worker in actual.GetProperty("workersOriginalTerminal").EnumerateArray()) Terminal(worker.GetProperty("terminal"));
            Terminal(actual.GetProperty("originalTerminalBeforeClose")); EmptyJob(actual.GetProperty("jobBeforeClose"));
            Yes(actual.GetProperty("detach"), "executionReleased"); var execution = actual.GetProperty("detach").GetProperty("execution"); No(execution, "active"); No(execution, "referenceWriterHeld"); No(execution, "memoryOnlyHold");
            Need(Text(actual.GetProperty("usefulRead").GetProperty("data"), "status") == "passed", "Useful saved data read failed.");
        }
        internal static void CheckIdleLifecycleReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-idle-lifecycle-source-review-v1" && Text(review, "status") == "IDLE181203_SOURCE_PACKAGE_AND_FOCUSED_LIFECYCLE_ACCEPTED" && Digest(review, "candidateZipSha256") == IdleLifecyclePackage && Text(review, "candidateSourceCommit") == IdleLifecycleCommit && Digest(review, "sourceDeltaSha256") == IdleLifecycleDelta && Digest(review, "proofSha256") == IdleLifecycleProof, "Independent exact lifecycle review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactIdleLifecycle(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof)
            => ValidateIdleLifecycleCore(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedFixtureProof, Path.Combine(root, "launcher", "current.json"));
        private static PublicationLease ValidateIdleLifecycleCore(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof, string pointerPath) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent idle-lifecycle bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == IdleLifecycleFormat && Digest(r, "candidateZipSha256") == IdleLifecyclePackage && Text(r, "candidateSourceCommit") == IdleLifecycleCommit, "Unsupported exact idle-lifecycle adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, IdleLifecyclePackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedIdleLifecyclePackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == IdleLifecycleSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == IdleLifecycleSnapshot, "Current164025 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == IdleLifecycleSnapshot, "Current164025 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", IdleLifecycleSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == IdleLifecycleSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == ReferenceReadPackage && Text(snapshot, "version") == "26.1103.164025" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + ReferenceReadPackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == ReferenceReadPackage && Digest(installation, "snapshotSha256") == IdleLifecycleSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == IdleLifecyclePriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == IdleLifecyclePriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == ReferenceReadSelection && Digest(installation, "priorSelectionSha256") == ReferenceReadSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateReferenceReadCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, ReferenceReadSelection, allowWrites, IdleLifecyclePriorReceipt, "20db0a4356972127133734a7a457d91786cc291e338dd0275db873026fc9a1f6", "f6cd7cc75d8d3922657cfb5efbf2165c0f63838c03cbb6bb6d9a63897f82e085", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == IdleLifecycleDelta, "Only the complete fixed idle-lifecycle source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == IdleLifecycleProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckIdleLifecycleProof(lease, fixture);
                CheckIdleLifecycleReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current164025 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = IdleLifecycleFormat, candidateZipSha256 = IdleLifecyclePackage, candidateSourceCommit = IdleLifecycleCommit, installedBaselinePackageSha256 = ReferenceReadPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = IdleLifecyclePriorReceipt, historical164025Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, publication = "Current164025 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
