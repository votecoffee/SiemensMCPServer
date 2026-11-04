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
        public const string IdleWorkersFormat = "siemens-native-maintenance-publication-idle-workers-v1";
        internal const string IdleWorkersPackage = "a5e2cd69d020c9e5200a12e2ec69edcfcd0a1afcd22c6595d1142c71f14d3e98";
        internal const string IdleWorkersCommit = "60cf1fe938f0cf6d3bfafabbd403d9adb44ef373";
        internal const string IdleWorkersBackend = "317c08317f80328753cd63e7c51513395e54535ca2c24e59673911f297932d6f";
        internal const string IdleWorkersSelection = "9c74098ff664e1bb7545e11955845ac784a047c71f6044861e4f5d33804a947b";
        internal const string IdleWorkersSnapshot = "da1bfb49159601e06b728e495b6329df5f9dd40797209129a578270e33c3772a";
        internal const string IdleWorkersPriorReceipt = "901bd1808ba6c629055dcf1e1e7e1c4147a6a051423142291e0068812bcf58b8";
        internal const string IdleWorkersDelta = "160d41eb90852d94829aa8fea92d06b958af682a7ce705eb29f5b65886ff72ec";
        internal const string IdleWorkersProof = "d4d84030e0a626ac50189522e22153ff6b86b82bede57ee5da1c5aec92626399";
        internal static void FixedIdleWorkersPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == IdleWorkersPackage && candidate.Commit == IdleWorkersCommit && candidate.BackendHash == IdleWorkersBackend && candidate.Version == "26.1103.192012", "Only exact192012 idle-worker maintenance is supported.");
            Need(baseline.Hash == IdleLifecyclePackage && baseline.Commit == IdleLifecycleCommit && baseline.BackendHash == IdleLifecycleBackend && baseline.Version == "26.1103.181203" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Use only the settled181203 baseline.");
        }
        private static void CheckIdleWorkersProof(Lease lease, JsonElement proof) {
            Keys(proof, "format", "candidateZipSha256", "candidateSourceCommit", "focusedTests", "retainedFailedRun", "candidateActual", "newNativeSemanticsTested", "scope");
            Need(Text(proof, "format") == "siemens-idle-workers-proof-v1" && Digest(proof, "candidateZipSha256") == IdleWorkersPackage && Text(proof, "candidateSourceCommit") == IdleWorkersCommit, "Idle-worker proof identity differs."); No(proof, "newNativeSemanticsTested");
            IdleTestCounts(IdleRef(lease, proof.GetProperty("focusedTests")), 58, 58, 0);
            var failed = Json(IdleRef(lease, proof.GetProperty("retainedFailedRun"))); Need(Text(failed, "state") == "FAILED_OR_UNCERTAIN_NO_REPLAY", "Earlier observation failure was relabeled."); Number(failed, "nativeTiaCalls", 0);
            var actual = Json(IdleRef(lease, proof.GetProperty("candidateActual")));
            Need(Text(actual, "state") == "ONE_PRIVATE_IDLE_WORKER_READ_RETIRE_REACQUIRE_DRAIN_EOF_PASSED" && Digest(actual, "packageSha256") == IdleWorkersPackage && Text(actual, "version") == "26.1103.192012", "Actual idle-worker candidate differs.");
            Number(actual, "nativeTiaCalls", 0); No(actual, "normalInstallationChanged"); No(actual, "closedWithMembers"); Yes(actual, "normalPointerPolicy12ApprovedAssetsBytesMtimesPreserved"); Yes(actual, "discoveryRemainsUsable");
            Need(actual.GetProperty("essentialObservationGaps").GetArrayLength() == 0 && actual.GetProperty("workersOriginalTerminal").GetArrayLength() == 10, "Worker observations incomplete.");
            foreach (var worker in actual.GetProperty("workersOriginalTerminal").EnumerateArray()) Terminal(worker.GetProperty("terminal"));
            var idle = actual.GetProperty("automaticIdle"); Number(idle, "defaultSeconds", 30); No(idle.GetProperty("execution"), "referenceWriterHeld");
            long elapsed = idle.GetProperty("elapsedMilliseconds").GetInt64(); Need(elapsed >= 29000 && elapsed <= 50000 && idle.GetProperty("originalWorkers").GetArrayLength() == 5, "Default idle bound/worker cohort differs.");
            foreach (var worker in idle.GetProperty("originalWorkers").EnumerateArray()) Terminal(worker.GetProperty("terminal"));
            var before = actual.GetProperty("usefulRead"); var after = actual.GetProperty("afterIdleUsefulRead");
            Need(Text(before.GetProperty("data"), "status") == "passed" && Text(after.GetProperty("data"), "status") == "passed" && Digest(before.GetProperty("data"), "sourceSha256") == Digest(after.GetProperty("data"), "sourceSha256") && Text(before.GetProperty("extension"), "generation") != Text(after.GetProperty("extension"), "generation"), "Useful same-source read did not reacquire workers.");
            Terminal(actual.GetProperty("originalTerminalBeforeClose")); EmptyJob(actual.GetProperty("jobBeforeClose")); Yes(actual.GetProperty("detach"), "executionReleased");
        }
        internal static void CheckIdleWorkersReview(JsonElement review) {
            Need(Text(review, "format") == "siemens-idle-workers-source-review-v1" && Text(review, "status") == "IDLE_WORKERS192012_SOURCE_PACKAGE_AND_FOCUSED_LIFECYCLE_ACCEPTED" && Digest(review, "candidateZipSha256") == IdleWorkersPackage && Text(review, "candidateSourceCommit") == IdleWorkersCommit && Digest(review, "sourceDeltaSha256") == IdleWorkersDelta && Digest(review, "proofSha256") == IdleWorkersProof, "Independent exact idle-worker review is required.");
            Number(review, "approvedLauncherAssetsPreserved", 12); No(review, "newNativeSemanticsTested");
        }
        public static PublicationLease ValidateExactIdleWorkers(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof)
            => ValidateIdleWorkersCore(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedFixtureProof, Path.Combine(root, "launcher", "current.json"));
        private static PublicationLease ValidateIdleWorkersCore(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedFixtureProof, string pointerPath) {
            var lease = new Lease(); PublicationLease? historical = null;
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash, "Independent idle-workers bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedPublication", "sourceReview", "fixtureProof", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == IdleWorkersFormat && Digest(r, "candidateZipSha256") == IdleWorkersPackage && Text(r, "candidateSourceCommit") == IdleWorkersCommit, "Unsupported exact idle-workers adoption."); No(r, "newNativeSemanticsTested");
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets");
                var m = new Model { Candidate = ReadPackage(lease, packagePath, IdleWorkersPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), Baseline = ReadPackage(lease, Text(b.GetProperty("package"), "path"), Digest(b.GetProperty("package"), "sha256")) }; FixedIdleWorkersPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); byte[] pointer = lease.Read(pointerPath, 4096, true);
                Need(expectedSelection == IdleWorkersSelection && Hash(pointer) == expectedSelection && Digest(b, "selectionSha256") == expectedSelection && Digest(b, "snapshotSha256") == IdleWorkersSnapshot, "Current181203 CAS preimage differs."); var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); Need(Digest(pd, "snapshotSha256") == IdleWorkersSnapshot, "Current181203 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", IdleWorkersSnapshot + ".json"), 1024 * 1024); Need(Hash(snap) == IdleWorkersSnapshot, "Current snapshot changed."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == IdleLifecyclePackage && Text(snapshot, "version") == "26.1103.181203" && Text(snapshot, "tiaVersion") == "V15.1" && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && b.GetProperty("allowWrites").GetBoolean() == allowWrites, "Current permissions/API differ.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + IdleLifecyclePackage.Substring(0, 16), "Current runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Current inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Current runtime changed."); } Need(names.Count == 51 && names.Count == m.Baseline.ServerFiles.Count, "Current runtime inventory incomplete.");
                string policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Current policy/override changed.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use this root's retained current installation."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == IdleLifecyclePackage && Digest(installation, "snapshotSha256") == IdleWorkersSnapshot && Digest(installation, "selectionSha256") == expectedSelection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == IdleWorkersPriorReceipt, "Settled installation/acceptance differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved launcher path changed.");
                byte[] priorRaw = Ref(lease, r.GetProperty("retainedPublication")); Need(Hash(priorRaw) == IdleWorkersPriorReceipt, "Prior exact case publication changed."); var prior = Json(priorRaw); var priorBaseline = prior.GetProperty("baseline"); string backup = Path.GetFullPath(Text(installation, "selectionBackup"));
                Need(Path.GetDirectoryName(backup)!.Equals(Path.Combine(root, "launcher"), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(backup).StartsWith("selection-before-", StringComparison.Ordinal) && Hash(lease.Read(backup, 4096)) == IdleLifecycleSelection && Digest(installation, "priorSelectionSha256") == IdleLifecycleSelection && policy == Digest(priorBaseline, "policySha256"), "Historical backup/policy binding differs.");
                historical = ValidateIdleLifecycleCore(Text(r.GetProperty("retainedPublication"), "path"), Text(b.GetProperty("package"), "path"), "", root, IdleLifecycleSelection, allowWrites, IdleWorkersPriorReceipt, "c005871292cece530c7500de94149dab6024d1fc3dbbe0eeaa3da2d436a2d39f", "3404c615112c1a1fdfb506fea1c13738d52532b9917308c885cfb27085552c9f", backup);
                Need(JsonSerializer.Serialize(b.GetProperty("assets")) == JsonSerializer.Serialize(priorBaseline.GetProperty("assets")), "Approved asset evidence changed."); foreach (var asset in m.Baseline.Assets) Need(m.Candidate.Assets.TryGetValue(asset.Key, out string hash) && hash == asset.Value, "Candidate replaces approved launcher assets."); Need(m.Candidate.Assets.Count == 12, "Candidate launcher assets incomplete.");
                byte[] delta = Ref(lease, r.GetProperty("delta")); Need(Hash(delta) == IdleWorkersDelta, "Only the complete fixed idle-workers source delta is supported."); m.Delta = Json(delta); CheckDelta(m);
                byte[] proof = Ref(lease, r.GetProperty("fixtureProof")); Need(expectedFixtureProof == IdleWorkersProof && Hash(proof) == expectedFixtureProof, "Independent reference proof hash differs."); var fixture = Json(proof); CheckIdleWorkersProof(lease, fixture);
                CheckIdleWorkersReview(ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview)); Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Current181203 selection changed during validation.");
                return new PublicationLease(lease, historical, JsonSerializer.Serialize(new { kind = IdleWorkersFormat, candidateZipSha256 = IdleWorkersPackage, candidateSourceCommit = IdleWorkersCommit, installedBaselinePackageSha256 = IdleLifecyclePackage, acceptanceBundleSha256 = expectedReceiptHash, retainedPublicationSha256 = IdleWorkersPriorReceipt, historical181203Basis = Json(Encoding.UTF8.GetBytes(historical.ReportJson)), newNativeSemanticsTested = false, fixtureProofSha256 = expectedFixtureProof, finalSavedNormalMetadataRequired = true, publication = "Current181203 CAS/full inventory/policy/approved assets, complete historical proof chain and unchanged publication body; focused lifecycle and private local-read evidence does not expand native engineering acceptance." }));
            } catch { historical?.Dispose(); lease.Dispose(); throw; }
        }
    }
}
