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
        public const string StdioCleanupFormat = "siemens-native-maintenance-publication-worker-stdio-cleanup-v1";
        internal const string StdioCleanupPackage = "27d34d91154963ca4c74f80d5085b9370356b16eab4a4da04b4365eae5648444";
        internal const string StdioCleanupCommit = "a704ae2f675796913d127746cec956469c6b69b0";
        internal const string StdioCleanupBackend = "bd329497768c0914ef99e60166b144d5b5342b5eb0786d51a2acfe9ec9f372c5";
        internal const string StdioCleanupSelection = "f3af091aaa31fef9c31e66ff91a1ec5df6b28dbd0b83ad22f709311fb93d9853";
        internal const string StdioCleanupSnapshot = "c0831b81ef2921b5ee56085599d98f4785e1c0b67552d00e45c97b7080ee5300";
        internal const string StdioCleanupPriorReceipt = "bd2438c53f380d25a56e8fc4061d4f4c11faa4e15f615cfc7cca0a919492949f";
        internal const string StdioCleanupDelta = "ffe412a1d8e03e76b8895a0a8076909c564b3ac921db67c8d94dfbe0f450c906";
        internal const string StdioCleanupProof = "bf1f30db3651e84cdfb74b4a9390d02dda7426a7d419c2f25670890ff14cd9b6";
        internal static void FixedStdioCleanupPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == StdioCleanupPackage && candidate.Commit == StdioCleanupCommit && candidate.BackendHash == StdioCleanupBackend && candidate.Version == "26.1104.010313", "Only exact010313 worker stdio cleanup maintenance is supported.");
            Need(baseline.Hash == IndependentCleanupPackage && baseline.Commit == IndependentCleanupCommit && baseline.BackendHash == IndependentCleanupBackend && baseline.Version == "26.1103.221022" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only settled221022.");
        }
        private static void CheckStdioCleanupProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "focusedTests", "retainedFailedTests", "realHelperFailedTests", "baselineSequence", "realControlSequence", "audit", "preservation", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-worker-stdio-cleanup-proof-v1" && Digest(proof, "candidateZipSha256") == StdioCleanupPackage && Text(proof, "candidateSourceCommit") == StdioCleanupCommit, "Stdio proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("focusedTests")), 51, 51, 0);
            IdleTestCounts(IdleRef(lease, proof.GetProperty("retainedFailedTests")), 8, 1, 7);
            IdleTestCounts(IdleRef(lease, proof.GetProperty("realHelperFailedTests")), 1, 0, 1);
            IdleRef(lease, proof.GetProperty("baselineSequence")); IdleRef(lease, proof.GetProperty("realControlSequence"));
            var audit = Json(IdleRef(lease, proof.GetProperty("audit")));
            Need(Text(audit, "state") == "SELECTED_WORKER_STDIO_CLEANUP_GAPS_REPRODUCED_AND_FIXED", "Selected stdio audit missing.");
            Number(audit, "baselineFailures", 7); Number(audit, "realHelperBaselineFailures", 1); Number(audit, "focusedChecksPassed", 51); Number(audit, "nativeTiaCalls", 0);
            Yes(audit, "baselineIsExtractedPriorSequence"); No(audit, "exactPreviousRuntimeBinaryTested"); Yes(audit, "actualProcessFixtures");
            Yes(audit, "processControlStillRequiresBoundAndCleanupReceipt"); Yes(audit, "unboundTerminationForbidden"); Yes(audit, "unconfirmedDeparturePreserved"); Yes(audit, "originalErrorsPreserved"); Yes(audit, "repeatedStopDoesNotReplay");
            No(audit, "limitsChanged"); No(audit, "pinsChanged"); No(audit, "unknownOwnershipCleared"); No(audit, "broadCampaignRepeated");
            var originals = Json(IdleRef(lease, proof.GetProperty("preservation")));
            Number(originals, "activeBefore", 95); Number(originals, "activeAfter", 95); Number(originals, "archived", 0); Yes(originals, "all95BytesFileIdsSecurityAttributesFourTimesPreserved"); No(originals, "nativeUncertaintyCleared");
        }
        internal static void CheckStdioCleanupReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-worker-stdio-source-review-v1" && Text(review, "status") == "WORKER_STDIO010313_SOURCE_AND_FOCUSED_CLEANUP_ACCEPTED" && Digest(review, "candidateZipSha256") == StdioCleanupPackage && Text(review, "candidateSourceCommit") == StdioCleanupCommit && Digest(review, "sourceDeltaSha256") == StdioCleanupDelta && Digest(review, "proofSha256") == StdioCleanupProof, "Independent exact stdio-cleanup review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactStdioCleanup(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof) => ValidateStdioCleanupCore(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedFixtureProof, null);
        private static PublicationLease ValidateStdioCleanupCore(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof, string? selectedPointerPath) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent worker-stdio-cleanup bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == StdioCleanupFormat && Digest(r, "candidateZipSha256") == StdioCleanupPackage && Text(r, "candidateSourceCommit") == StdioCleanupCommit, "Unsupported exact worker-stdio-cleanup adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, StdioCleanupPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedStdioCleanupPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); string pointerPath = selectedPointerPath ?? Path.Combine(root, "launcher", "current.json"); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == StdioCleanupSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == StdioCleanupSnapshot, "Current221022 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == StdioCleanupSnapshot, "Current221022 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", StdioCleanupSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == StdioCleanupSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == IndependentCleanupPackage && Text(snapshot, "version") == "26.1103.221022" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + IndependentCleanupPackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == IndependentCleanupPackage && Digest(installation, "snapshotSha256") == StdioCleanupSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == StdioCleanupPriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == StdioCleanupPriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == IndependentCleanupSelection && Digest(installation, "priorSelectionSha256") == IndependentCleanupSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateIndependentCleanupCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, IndependentCleanupSelection, allowWrites, StdioCleanupPriorReceipt, "6dee7db1e392987a2ba7ddc0d308cac7a6ebf1f0c0b6248ef7ec65771482aecf", "54018255806e179813e1f2239ec56d2be1a7cc3e8fce48e984fd6374f7261c1c", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == StdioCleanupDelta, "Only the complete fixed worker-stdio-cleanup source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == StdioCleanupProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckStdioCleanupProof(lease, fixture);
                CheckStdioCleanupReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current221022 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = StdioCleanupFormat, candidateZipSha256 = StdioCleanupPackage, candidateSourceCommit = StdioCleanupCommit, installedBaselinePackageSha256 = IndependentCleanupPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = StdioCleanupPriorReceipt, historical221022Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, publication = "Current221022 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
