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
        public const string ManualBudgetFormat = "siemens-native-maintenance-publication-manual-index-budget-v1";
        internal const string ManualBudgetPackage = "fdad40edf0f45b0438d513a88a468304ed695aac9299293dd2674f148b740d63";
        internal const string ManualBudgetCommit = "783ab2c886b6cba4b392b0a7aa7ed44e178c758a";
        internal const string ManualBudgetBackend = "371aaf3bd153c14acc0f1986a640d8b3909bb581462fd244008991263373ec2a";
        internal const string ManualBudgetSelection = "cb9f7f2e15938b8c82671e6a4a3adbf8db3d633f78087dd73f17677da3fe73c6";
        internal const string ManualBudgetSnapshot = "ddb8ac836e5e37d9b42a6f7c08d11cea14fb44b235e8bdb5aa5f72090b4fd8cd";
        internal const string ManualBudgetPriorReceipt = "f63a58c68ff81c1721375bd2090f350d6107964ddc85748181ccb3e7bbb65b07";
        internal const string ManualBudgetDelta = "9cf44bd5b53e7172e3769c81c27fe3114b898f847f461b518ccf462f472e2050";
        internal const string ManualBudgetProof = "2ff85b73ed57d64e8fc2b9fe82cd54994c78105abafb622bb2ddfd6b7312626d";
        internal static void FixedManualBudgetPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == ManualBudgetPackage && candidate.Commit == ManualBudgetCommit && candidate.BackendHash == ManualBudgetBackend && candidate.Version == "26.1104.123832", "Only exact123832 manual index budget maintenance is supported.");
            Need(baseline.Hash == ReferenceMatcherPackage && baseline.Commit == ReferenceMatcherCommit && baseline.BackendHash == ReferenceMatcherBackend && baseline.Version == "26.1104.120656" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only settled120656.");
        }
        private static void CheckManualBudgetProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "componentTests", "baselineValidationSource", "controlSource", "retainedFailedPrepare", "retainedFailedFinal", "audit", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-manual-index-budget-proof-v1" && Digest(proof, "candidateZipSha256") == ManualBudgetPackage && Text(proof, "candidateSourceCommit") == ManualBudgetCommit, "Manual budget proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("componentTests")), 1, 1, 0);
            IdleRef(lease, proof.GetProperty("baselineValidationSource")); IdleRef(lease, proof.GetProperty("controlSource"));
            var refused = Json(IdleRef(lease, proof.GetProperty("retainedFailedPrepare")));
            Need(Text(refused, "state") == "PREPARE_REFUSED_NO_REPLAY" && Text(refused, "selectedVersion") == "26.1104.120656", "Retained ten-second refusal missing."); Number(refused, "activeBefore", 128); Number(refused, "activeAfter", 128); Number(refused, "claimsMoved", 0); Number(refused, "nativeCalls", 0);
            Number(refused.GetProperty("originalTerminal"), "actualExitCode", 1); Yes(refused.GetProperty("originalTerminal"), "signaled"); EmptyJob(refused.GetProperty("jobBeforeClose")); Yes(refused, "allOriginalClaimBytesAndMetadataUnchanged"); Yes(refused, "approvedLauncherBytesAndMetadataUnchanged");
            var retained = Json(IdleRef(lease, proof.GetProperty("retainedFailedFinal"))); Need(Text(retained, "state") == "REFERENCE_MATCHER120656_INSTALLED_ONE_NORMAL_PREPARE_STILL_DEADLINE_REFUSED", "Installed refusal was relabeled."); Yes(retained, "protectedUnknownOwnerRecordUnchanged"); Number(retained, "applyInvocations", 0);
            var audit = Json(IdleRef(lease, proof.GetProperty("audit")));
            Need(Text(audit, "state") == "MANUAL30_AUTOMATIC10_CANCELLATION_AND_STALE_PLAN_CONTROL_PASSED", "Manual budget audit missing.");
            Number(audit, "automaticBudgetMilliseconds", 10000); Number(audit, "manualBudgetMilliseconds", 30000); Number(audit, "commitPreflightMilliseconds", 500); Number(audit, "moveDeadlineMilliseconds", 1000);
            Yes(audit, "commitBodyByteIdenticalToBaseline"); Digest(audit, "commitBodySha256"); Yes(audit, "fullReadsDecodeHashesInventoryChecksUnchanged"); Yes(audit, "fencesAndOwnershipBarriersUnchanged"); Yes(audit, "planSchemaUnchanged"); Yes(audit, "fixedManualCommandSelectsBudget"); No(audit, "newLauncherArguments");
            No(audit, "resourceCapsChanged"); No(audit, "savedPolicyChanged"); No(audit, "automaticBudgetChanged"); Yes(audit, "manualBudgetChanged"); Yes(audit, "manualBudgetReported"); Yes(audit, "controlledElapsedValuesNotWallClockSleep"); Yes(audit, "oldTenSecondRefusalRemainsFailed"); Yes(audit, "all12ApprovedAssetsIdenticalToBaseline"); Yes(audit, "toolDeclarationsIdentical"); No(audit, "newNativeSemanticsTested"); Number(audit, "nativeCalls", 0); Yes(audit, "installedManualPrepareRequiredAfterPublication");
            var control = audit.GetProperty("control"); Number(control, "automaticBoundaryOracleCases", 6); Number(control, "automaticBudgetMilliseconds", 10000); Number(control, "manualBudgetMilliseconds", 30000); Number(control, "acceptedManualElapsedMilliseconds", 30000); Number(control, "refusedManualElapsedMilliseconds", 30001);
            Yes(control, "invalidModeRefused"); Yes(control, "cancellationRefusedBeforeIntent"); Yes(control, "freshApplyStaleInventoryRefused"); Number(control, "originalClaims", 97); Yes(control, "allOriginalClaimsMetadataPreserved"); Number(control, "moves", 0); Number(control, "nativeCalls", 0); No(control, "productionScanTested");
        }
        internal static void CheckManualBudgetReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-manual-index-budget-source-review-v1" && Text(review, "status") == "MANUAL30_123832_SOURCE_AND_BOUNDED_CONTROL_ACCEPTED" && Digest(review, "candidateZipSha256") == ManualBudgetPackage && Text(review, "candidateSourceCommit") == ManualBudgetCommit && Digest(review, "sourceDeltaSha256") == ManualBudgetDelta && Digest(review, "proofSha256") == ManualBudgetProof, "Independent exact manual-index-budget review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactManualBudget(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent manual-index-budget bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == ManualBudgetFormat && Digest(r, "candidateZipSha256") == ManualBudgetPackage && Text(r, "candidateSourceCommit") == ManualBudgetCommit, "Unsupported exact manual-index-budget adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, ManualBudgetPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedManualBudgetPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); string pointerPath = Path.Combine(root, "launcher", "current.json"); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == ManualBudgetSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == ManualBudgetSnapshot, "Current120656 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == ManualBudgetSnapshot, "Current120656 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", ManualBudgetSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == ManualBudgetSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == ReferenceMatcherPackage && Text(snapshot, "version") == "26.1104.120656" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + ReferenceMatcherPackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == ReferenceMatcherPackage && Digest(installation, "snapshotSha256") == ManualBudgetSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == ManualBudgetPriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == ManualBudgetPriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == ReferenceMatcherSelection && Digest(installation, "priorSelectionSha256") == ReferenceMatcherSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateReferenceMatcherCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, ReferenceMatcherSelection, allowWrites, ManualBudgetPriorReceipt, "81c46a4dc82ef6d1b9b77ddb1eef79f715ac3653774bccffeaa5af648d26a01a", "a106095f63d48c695ee3407f8fda435d32e5740bfc3b13d832e31900496e5cbe", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == ManualBudgetDelta, "Only the complete fixed manual-index-budget source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == ManualBudgetProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckManualBudgetProof(lease, fixture);
                CheckManualBudgetReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current120656 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = ManualBudgetFormat, candidateZipSha256 = ManualBudgetPackage, candidateSourceCommit = ManualBudgetCommit, installedBaselinePackageSha256 = ReferenceMatcherPackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = ManualBudgetPriorReceipt, historical120656Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, finalSupportedPrepareRequired = true, publication = "Current120656 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
