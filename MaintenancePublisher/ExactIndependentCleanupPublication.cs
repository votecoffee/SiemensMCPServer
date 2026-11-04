using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace SiemensMCPServer.Mcp
{
    public static partial class NativeMaintenanceAcceptance
    {
        public const string IndependentCleanupFormat = "siemens-native-maintenance-publication-independent-worker-cleanup-v1";
        internal const string IndependentCleanupPackage = "3b2b976f55cc23e39641e2e1ebb71102dcec12964dbbb01812ac843b52b18812";
        internal const string IndependentCleanupCommit = "4485fa811358021d876baa95976a2f59450d2ff6";
        internal const string IndependentCleanupBackend = "63d3f7f0ff959b9707774bc980f2cbb6a7116517df1be61a58ce4e845a4e9f3a";
        internal const string IndependentCleanupSelection = "995b4beceae1861d5826f0819898414cd5e62c1372bf634a1f70d9918c5f23c7";
        internal const string IndependentCleanupSnapshot = "6f375ae631a94fefca5c3345bbfb261291d53f5e062b8a810710e5d3a60495fa";
        internal const string IndependentCleanupPriorReceipt = "b9de6b7b6319b62351c439ea9aa409989ee72e600132e929b36d472767e95d5c";
        internal const string IndependentCleanupDelta = "9aa452e2bc172ac1f48603a32e72de85bf6b5497645c8c1ebb4cb1aa0bfaa4b7";
        internal const string IndependentCleanupProof = "54018255806e179813e1f2239ec56d2be1a7cc3e8fce48e984fd6374f7261c1c";
        internal static void FixedIndependentCleanupPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == IndependentCleanupPackage && candidate.Commit == IndependentCleanupCommit && candidate.BackendHash == IndependentCleanupBackend && candidate.Version == "26.1103.221022", "Only exact221022 independent worker cleanup maintenance is supported.");
            Need(baseline.Hash == StageSchemaPackage && baseline.Commit == StageSchemaCommit && baseline.BackendHash == StageSchemaBackend && baseline.Version == "26.1103.200629" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only settled200629.");
        }
        private static void CheckIndependentCleanupProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "focusedTests", "retainedFailedTests", "audit", "preservation", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-independent-worker-cleanup-proof-v1" && Digest(proof, "candidateZipSha256") == IndependentCleanupPackage && Text(proof, "candidateSourceCommit") == IndependentCleanupCommit, "Cleanup proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("focusedTests")), 50, 50, 0);
            IdleTestCounts(IdleRef(lease, proof.GetProperty("retainedFailedTests")), 7, 0, 7);
            var audit = Json(IdleRef(lease, proof.GetProperty("audit")));
            Need(Text(audit, "state") == "INDEPENDENT_EXTENSION_CLEANUP_DEFECT_REPRODUCED_AND_FIXED", "Exact source audit missing.");
            Number(audit, "baselineDefects", 7); Number(audit, "focusedChecksPassed", 50); Number(audit, "nativeTiaCalls", 0);
            No(audit, "actualProcessFixtures"); No(audit, "limitsChanged"); No(audit, "uncertainCleanupRetried"); No(audit, "broadAcceptanceRepeated"); Yes(audit, "originalFailureEvidenceRetained");
            Need(audit.GetProperty("sourceFindings").GetArrayLength() == 10, "Source audit is incomplete.");
            var originals = Json(IdleRef(lease, proof.GetProperty("preservation")));
            Number(originals, "activeBefore", 95); Number(originals, "activeAfter", 95); Number(originals, "archived", 0); Yes(originals, "all95BytesFileIdsSecurityAttributesFourTimesPreserved"); No(originals, "nativeUncertaintyCleared");
        }
        internal static void CheckIndependentCleanupReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-independent-cleanup-source-review-v1" && Text(review, "status") == "INDEPENDENT_CLEANUP221022_SOURCE_AND_BOUNDED_CHECKS_ACCEPTED" && Digest(review, "candidateZipSha256") == IndependentCleanupPackage && Text(review, "candidateSourceCommit") == IndependentCleanupCommit && Digest(review, "sourceDeltaSha256") == IndependentCleanupDelta && Digest(review, "proofSha256") == IndependentCleanupProof, "Independent exact independent-cleanup review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactIndependentCleanup(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof) => ValidateIndependentCleanupCore(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedFixtureProof, null);
        private static PublicationLease ValidateIndependentCleanupCore(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof, string? selectedPointerPath) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent independent-worker-cleanup bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == IndependentCleanupFormat && Digest(r, "candidateZipSha256") == IndependentCleanupPackage && Text(r, "candidateSourceCommit") == IndependentCleanupCommit, "Unsupported exact independent-worker-cleanup adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, IndependentCleanupPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedIndependentCleanupPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); string pointerPath = selectedPointerPath ?? Path.Combine(root, "launcher", "current.json"); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == IndependentCleanupSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == IndependentCleanupSnapshot, "Current200629 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == IndependentCleanupSnapshot, "Current200629 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", IndependentCleanupSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == IndependentCleanupSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == StageSchemaPackage && Text(snapshot, "version") == "26.1103.200629" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + StageSchemaPackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == StageSchemaPackage && Digest(installation, "snapshotSha256") == IndependentCleanupSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == IndependentCleanupPriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == IndependentCleanupPriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == StageSchemaSelection && Digest(installation, "priorSelectionSha256") == StageSchemaSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateStageSchemaCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, StageSchemaSelection, allowWrites, IndependentCleanupPriorReceipt, "68e2f2364e7f3ccc50c137536562c1e96a4c136e096594ba20e6cecee9c7a33b", "97b98365dd935b9856b00d76f50bb6037b09892502bc67eb31906ae41dbafd5b", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == IndependentCleanupDelta, "Only the complete fixed independent-worker-cleanup source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == IndependentCleanupProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckIndependentCleanupProof(lease, fixture);
                CheckIndependentCleanupReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current200629 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = IndependentCleanupFormat, candidateZipSha256 = IndependentCleanupPackage, candidateSourceCommit = IndependentCleanupCommit, installedBaselinePackageSha256 = StageSchemaPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = IndependentCleanupPriorReceipt, historical200629Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, publication = "Current200629 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
