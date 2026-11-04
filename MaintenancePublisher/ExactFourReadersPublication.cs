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
        public const string FourReadersFormat = "siemens-native-maintenance-publication-reference-read-concurrency-v1";
        internal const string FourReadersPackage = "7e777defa0675863a27ba88164930741ec09c0c5e6e56ca2b05b6026a48a239d";
        internal const string FourReadersCommit = "cc4fc427e356eebec4b131dd2a57a14549f33cf6";
        internal const string FourReadersBackend = "450b3ef003af7e883055e06bbd5ef4ffde9d7867a2680cc277557894305025da";
        internal const string FourReadersSelection = "57896a2a68a2c6e7f68ee0ac80274d882e92725afc782c94cad13f092594c546";
        internal const string FourReadersSnapshot = "8d3cbd69ea1f51f02c121746d1ec891f527ef85fceb7c5f68eb2c08b57b2141a";
        internal const string FourReadersPriorReceipt = "703484eff02ded1ca2a5c13317a26eff4c76b51e145ba93cf7ddf22da3921de7";
        internal const string FourReadersDelta = "b652c2be0d1f03c85209251ac92656010d58aee923c5c24dd4aec66602732778";
        internal const string FourReadersProof = "44e4b5537805739b8b6d9035c6cb332b805dc05337c30eeb10438e73734bca68";
        internal static void FixedFourReadersPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == FourReadersPackage && candidate.Commit == FourReadersCommit && candidate.BackendHash == FourReadersBackend && candidate.Version == "26.1104.113050", "Only exact113050 reference read concurrency maintenance is supported.");
            Need(baseline.Hash == StdioCleanupPackage && baseline.Commit == StdioCleanupCommit && baseline.BackendHash == StdioCleanupBackend && baseline.Version == "26.1104.010313" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only settled010313.");
        }
        private static void CheckFourReadersProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "focusedTests", "retainedFailedTests", "baselineReaderSource", "baselineControlSource", "retainedFailedPrepare", "audit", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-reference-read-concurrency-proof-v1" && Digest(proof, "candidateZipSha256") == FourReadersPackage && Text(proof, "candidateSourceCommit") == FourReadersCommit, "Reader proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("focusedTests")), 2, 2, 0);
            IdleTestCounts(IdleRef(lease, proof.GetProperty("retainedFailedTests")), 1, 0, 1);
            IdleRef(lease, proof.GetProperty("baselineReaderSource")); IdleRef(lease, proof.GetProperty("baselineControlSource"));
            var refused = Json(IdleRef(lease, proof.GetProperty("retainedFailedPrepare")));
            Need(Text(refused, "state") == "PREPARE_REFUSED_NO_REPLAY", "Retained installed refusal missing."); Number(refused, "activeBefore", 128); Number(refused, "activeAfter", 128); Number(refused, "claimsMoved", 0); Number(refused, "nativeCalls", 0);
            Number(refused.GetProperty("originalTerminal"), "actualExitCode", 1); Yes(refused.GetProperty("originalTerminal"), "signaled"); EmptyJob(refused.GetProperty("jobBeforeClose")); Yes(refused, "allOriginalClaimBytesAndMetadataUnchanged"); Yes(refused, "approvedLauncherBytesAndMetadataUnchanged");
            var audit = Json(IdleRef(lease, proof.GetProperty("audit")));
            Need(Text(audit, "state") == "FOUR_READER_ORDER_JOIN_AND_COMPLETE_REFERENCE_PARITY_PASSED", "Reader audit missing.");
            Number(audit, "readersBefore", 2); Number(audit, "readersAfter", 4); Number(audit, "maximumFileBytes", 8 * 1024 * 1024); Number(audit, "maximumBufferedRawBytes", 40 * 1024 * 1024); Number(audit, "metadataMemoryMiB", 128); Number(audit, "scanDeadlineMilliseconds", 10000); Number(audit, "nativeCalls", 0);
            No(audit, "capsChanged"); No(audit, "nativeSemanticsChanged"); No(audit, "newNativeSemanticsTested"); Yes(audit, "oldControlIsComponentSource"); No(audit, "exactPreviousRuntimeBinaryTested"); Yes(audit, "all12ApprovedAssetsIdenticalToBaseline"); Yes(audit, "toolDeclarationsIdentical"); Yes(audit, "installedPrepareRequiredAfterPublication");
            var scheduler = audit.GetProperty("scheduler"); Number(scheduler, "maximumOverlappingReads", 4); Number(scheduler, "orderedRecords", 8); Number(scheduler, "originalReadsAtReturn", 0); Number(scheduler, "rawBufferBoundBytes", 40 * 1024 * 1024);
            var parity = audit.GetProperty("parity"); Number(parity, "referenceFiles", 2624); Number(parity, "originalClaims", 128); Yes(parity, "all2752OriginalMetadataAndBytesPreserved"); No(parity, "nativeUncertaintyCleared"); Need(Text(parity, "originalExit") == "UNKNOWN" && parity.GetProperty("newFullScanMilliseconds").GetInt64() < 10000, "Reference parity/deadline differs.");
        }
        internal static void CheckFourReadersReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-reference-concurrency-source-review-v1" && Text(review, "status") == "FOUR_READER113050_SOURCE_AND_BOUNDED_CONTROLS_ACCEPTED" && Digest(review, "candidateZipSha256") == FourReadersPackage && Text(review, "candidateSourceCommit") == FourReadersCommit && Digest(review, "sourceDeltaSha256") == FourReadersDelta && Digest(review, "proofSha256") == FourReadersProof, "Independent exact four-reader review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactFourReaders(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof) => ValidateFourReadersCore(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedFixtureProof, null);
        private static PublicationLease ValidateFourReadersCore(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof, string? selectedPointerPath) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent reference-read-concurrency bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == FourReadersFormat && Digest(r, "candidateZipSha256") == FourReadersPackage && Text(r, "candidateSourceCommit") == FourReadersCommit, "Unsupported exact reference-read-concurrency adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, FourReadersPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedFourReadersPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); string pointerPath = selectedPointerPath ?? Path.Combine(root, "launcher", "current.json"); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == FourReadersSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == FourReadersSnapshot, "Current010313 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == FourReadersSnapshot, "Current010313 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", FourReadersSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == FourReadersSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == StdioCleanupPackage && Text(snapshot, "version") == "26.1104.010313" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + StdioCleanupPackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == StdioCleanupPackage && Digest(installation, "snapshotSha256") == FourReadersSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == FourReadersPriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == FourReadersPriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == StdioCleanupSelection && Digest(installation, "priorSelectionSha256") == StdioCleanupSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateStdioCleanupCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, StdioCleanupSelection, allowWrites, FourReadersPriorReceipt, "45aba0a41db08c5e63544acf5b3830f7602237bcb257117c5e99ded2bf426b8d", "bf1f30db3651e84cdfb74b4a9390d02dda7426a7d419c2f25670890ff14cd9b6", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == FourReadersDelta, "Only the complete fixed reference-read-concurrency source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == FourReadersProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckFourReadersProof(lease, fixture);
                CheckFourReadersReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current010313 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = FourReadersFormat, candidateZipSha256 = FourReadersPackage, candidateSourceCommit = FourReadersCommit, installedBaselinePackageSha256 = StdioCleanupPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = FourReadersPriorReceipt, historical010313Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, finalSupportedPrepareRequired = true, publication = "Current010313 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
