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
        public const string ReferenceMatcherFormat = "siemens-native-maintenance-publication-reference-matcher-v1";
        internal const string ReferenceMatcherPackage = "76e11bce72b495a79d5175eb084de029c8a01dbd5608a08e8e890f3434242011";
        internal const string ReferenceMatcherCommit = "e9fd24909f623712a7ca50cd4f3ab613cf70dc73";
        internal const string ReferenceMatcherBackend = "c27f8b527f1aed0b83ed594e541ca624b77b671fda996a361a4aaf0fa3a56d75";
        internal const string ReferenceMatcherSelection = "74e8514c0e1bf23a7e0b49fe34489e3ab3da6de3253b3f22a83b95b0a5921c6e";
        internal const string ReferenceMatcherSnapshot = "fe206b5b136e7460a99d5ab6ec23893e0ea97a3063824ed05c61309297b2618a";
        internal const string ReferenceMatcherPriorReceipt = "3b618f5cb49059ad362cac8ff85901162743b76a4e111d0bececd3aed68a4a65";
        internal const string ReferenceMatcherDelta = "4cc67bf5bf34bbc483da9db816fa25676bf3b2e262221855abf0ce85d47a2c2a";
        internal const string ReferenceMatcherProof = "a106095f63d48c695ee3407f8fda435d32e5740bfc3b13d832e31900496e5cbe";
        internal static void FixedReferenceMatcherPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == ReferenceMatcherPackage && candidate.Commit == ReferenceMatcherCommit && candidate.BackendHash == ReferenceMatcherBackend && candidate.Version == "26.1104.120656", "Only exact120656 reference matcher maintenance is supported.");
            Need(baseline.Hash == FourReadersPackage && baseline.Commit == FourReadersCommit && baseline.BackendHash == FourReadersBackend && baseline.Version == "26.1104.113050" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only settled113050.");
        }
        private static void CheckReferenceMatcherProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "componentTests", "baselineDecisionSource", "oracleAndControlSource", "retainedFailedPrepare", "retainedFailedFinal", "audit", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-reference-matcher-proof-v1" && Digest(proof, "candidateZipSha256") == ReferenceMatcherPackage && Text(proof, "candidateSourceCommit") == ReferenceMatcherCommit, "Matcher proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("componentTests")), 1, 1, 0);
            IdleRef(lease, proof.GetProperty("baselineDecisionSource")); IdleRef(lease, proof.GetProperty("oracleAndControlSource"));
            var refused = Json(IdleRef(lease, proof.GetProperty("retainedFailedPrepare")));
            Need(Text(refused, "state") == "PREPARE_REFUSED_NO_REPLAY" && Text(refused, "selectedVersion") == "26.1104.113050", "Retained installed refusal missing."); Number(refused, "activeBefore", 128); Number(refused, "activeAfter", 128); Number(refused, "claimsMoved", 0); Number(refused, "nativeCalls", 0);
            Number(refused.GetProperty("originalTerminal"), "actualExitCode", 1); Yes(refused.GetProperty("originalTerminal"), "signaled"); EmptyJob(refused.GetProperty("jobBeforeClose")); Yes(refused, "allOriginalClaimBytesAndMetadataUnchanged"); Yes(refused, "approvedLauncherBytesAndMetadataUnchanged");
            var retained = Json(IdleRef(lease, proof.GetProperty("retainedFailedFinal"))); Need(Text(retained, "state") == "FOUR_READER113050_INSTALLED_ONE_NORMAL_PREPARE_STILL_DEADLINE_REFUSED", "Installed failed attempt was relabeled."); Yes(retained, "protectedUnknownOwnerRecordUnchanged"); Number(retained, "applyInvocations", 0);
            var audit = Json(IdleRef(lease, proof.GetProperty("audit")));
            Need(Text(audit, "state") == "REFERENCE_MATCHER569_ORACLE_PARITY_AND_COMPONENT_COST_REDUCTION_PASSED", "Matcher audit missing."); Yes(audit, "oldDecisionIsSourceOracle"); No(audit, "exactPreviousRuntimeBinaryTested");
            Yes(audit, "asciiWholeRuns1To10Preserved"); Yes(audit, "leadingZeroSpellingPreserved"); Yes(audit, "literalOrdinalAnywhereAndOverlapPreserved"); Yes(audit, "onlyKnownPidTokenSpellingsCollected"); Yes(audit, "fullReadsDecodeHashesInventoryUnchanged");
            Number(audit, "readers", 4); Number(audit, "maximumFileBytes", 8 * 1024 * 1024); Number(audit, "maximumBufferedRawBytes", 40 * 1024 * 1024); Number(audit, "metadataMemoryMiB", 128); Number(audit, "scanDeadlineMilliseconds", 10000); Number(audit, "nativeCalls", 0);
            No(audit, "capsChanged"); No(audit, "nativeSemanticsChanged"); No(audit, "newNativeSemanticsTested"); Yes(audit, "all12ApprovedAssetsIdenticalToBaseline"); Yes(audit, "toolDeclarationsIdentical"); Yes(audit, "installedPrepareRequiredAfterPublication");
            var control = audit.GetProperty("control"); Number(control, "parityCases", 569); Number(control, "claims", 128); Number(control, "componentFiles", 32); No(control, "referenceCoverageChanged"); No(control, "installedScanTested");
            Need(control.GetProperty("newAllocatedBytes").GetInt64() < control.GetProperty("oldAllocatedBytes").GetInt64() && control.GetProperty("newMilliseconds").GetInt64() < control.GetProperty("oldMilliseconds").GetInt64(), "Component cost did not improve.");
        }
        internal static void CheckReferenceMatcherReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-reference-matcher-source-review-v1" && Text(review, "status") == "REFERENCE_MATCHER120656_SOURCE_AND_COMPONENT_PARITY_ACCEPTED" && Digest(review, "candidateZipSha256") == ReferenceMatcherPackage && Text(review, "candidateSourceCommit") == ReferenceMatcherCommit && Digest(review, "sourceDeltaSha256") == ReferenceMatcherDelta && Digest(review, "proofSha256") == ReferenceMatcherProof, "Independent exact reference-matcher review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactReferenceMatcher(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent reference-matcher bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == ReferenceMatcherFormat && Digest(r, "candidateZipSha256") == ReferenceMatcherPackage && Text(r, "candidateSourceCommit") == ReferenceMatcherCommit, "Unsupported exact reference-matcher adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, ReferenceMatcherPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedReferenceMatcherPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); string pointerPath = Path.Combine(root, "launcher", "current.json"); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == ReferenceMatcherSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == ReferenceMatcherSnapshot, "Current113050 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == ReferenceMatcherSnapshot, "Current113050 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", ReferenceMatcherSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == ReferenceMatcherSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == FourReadersPackage && Text(snapshot, "version") == "26.1104.113050" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + FourReadersPackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == FourReadersPackage && Digest(installation, "snapshotSha256") == ReferenceMatcherSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == ReferenceMatcherPriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == ReferenceMatcherPriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == FourReadersSelection && Digest(installation, "priorSelectionSha256") == FourReadersSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateFourReadersCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, FourReadersSelection, allowWrites, ReferenceMatcherPriorReceipt, "0e8d2b09ea3aaa94caaeaaebfcfe01551db5d2458a352366a99f5dfcaffc5867", "44e4b5537805739b8b6d9035c6cb332b805dc05337c30eeb10438e73734bca68", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == ReferenceMatcherDelta, "Only the complete fixed reference-matcher source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == ReferenceMatcherProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckReferenceMatcherProof(lease, fixture);
                CheckReferenceMatcherReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current113050 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = ReferenceMatcherFormat, candidateZipSha256 = ReferenceMatcherPackage, candidateSourceCommit = ReferenceMatcherCommit, installedBaselinePackageSha256 = FourReadersPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = ReferenceMatcherPriorReceipt, historical113050Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, finalSupportedPrepareRequired = true, publication = "Current113050 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
