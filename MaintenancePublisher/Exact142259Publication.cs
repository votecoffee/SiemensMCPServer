using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SiemensMCPServer.Mcp
{
    // Operator-side data validator only. Not linked into, or a rebuild of, the
    // accepted runtime ZIP. The original V1/V2 validators are reused unchanged.
    public static partial class NativeMaintenanceAcceptance
    {
        public const string Publication142259Format = "siemens-native-maintenance-publication-142259-v1";
        internal const string PublicationPackage = "c6fed4f8b67f5d8080657eb549a35f9ff56d2c749a1e6bda0544db27f476aab8";
        internal const string PublicationCommit = "c174757abc3552dc751479cb3f175f6e7ebaa1fc";
        internal const string PublicationBackend = "5497c69d1f1b8272c0fac4ef9b7b806e71d1de46e5c749e253e572ba90b1e45b";
        internal const string PublicationBaseline = "00db61896b82113ba15fcbf380c4a792eccc77a58fa54da79b5954246b11814f";
        internal const string PublicationBaselineCommit = "cc4224598a46e953dd9dea244d9d04e2ddda04e7";
        internal const string PublicationSnapshot = "c7816768e51d834beac1a113ee89028ee77d956764318821a99dfb21819fbdba";

        internal static void FixedPublicationPackages(Package candidate, Package baseline) {
            Need(candidate.Hash == PublicationPackage && candidate.Commit == PublicationCommit && candidate.BackendHash == PublicationBackend && candidate.Version == "26.1103.142259", "Only the exact tested142259 runtime is supported.");
            Need(baseline.Hash == PublicationBaseline && baseline.Commit == PublicationBaselineCommit && baseline.Version == "26.1102.113912" && baseline.Api == "V15.1" && candidate.Api == baseline.Api, "Only the exact installed113912 baseline is supported.");
        }
        private static void HistoricalAssets(Model m, JsonElement baseline) {
            foreach (var e in baseline.GetProperty("assets").EnumerateArray()) Need(Add(m.Assets, Text(e, "name"), Tuple.Create(Digest(e, "sha256"), Text(e, "lastWriteFileTime"))), "Duplicate historical asset.");
        }
        // Reconstruct historical VERIFIED-INPUT models from retained evidence,
        // never a synthetic current pointer or a replacement normal installation.
        private static Model HistoricalUpgrade(Lease lease, JsonElement old, string oldHash, Package installed, string root) {
            UpgradeHeader(old); var b = old.GetProperty("baseline"); var p = b.GetProperty("package");
            var m = new Model { Receipt = old, Candidate = installed, Baseline = ReadPackage(lease, Text(p, "path"), Digest(p, "sha256")),
                Selection = Digest(b, "selectionSha256"), Snapshot = Digest(b, "snapshotSha256"), Policy = Digest(b, "policySha256"), AllowWrites = b.GetProperty("allowWrites").GetBoolean(), OverrideAbsent = true,
                ReceiptHash = oldHash, ExpectedReceiptHash = oldHash };
            HistoricalAssets(m, b);
            byte[] prior = Ref(lease, old.GetProperty("retainedMaintenance")); m.RetainedHash = Hash(prior); var v1 = Json(prior); Header(v1); var vb = v1.GetProperty("baseline"); var vp = vb.GetProperty("package");
            var retained = new Model { Receipt = v1, Candidate = m.Baseline, Baseline = ReadPackage(lease, Text(vp, "path"), Digest(vp, "sha256")), Selection = Digest(vb, "selectionSha256"), Snapshot = Digest(vb, "snapshotSha256"), Policy = Digest(vb, "policySha256"), AllowWrites = vb.GetProperty("allowWrites").GetBoolean(), OverrideAbsent = true };
            HistoricalAssets(retained, vb); retained.NativeReceiptHash = Digest(v1, "nativeBaselineReceiptSha256"); byte[] native = lease.Read(Path.Combine(root, "acceptance", retained.NativeReceiptHash + ".json"), 2 * 1024 * 1024); Need(Hash(native) == retained.NativeReceiptHash, "Historical native receipt changed."); retained.NativeReceipt = Json(native);
            retained.Bridge = Json(Ref(lease, v1.GetProperty("baselineBridge"))); byte[] delta = Ref(lease, v1.GetProperty("delta")); retained.Delta = Json(delta); retained.DeltaHash = Hash(delta); retained.Review = Json(Ref(lease, v1.GetProperty("review"))); LoadProofs(lease, retained); m.Retained = retained;
            delta = Ref(lease, old.GetProperty("delta")); m.Delta = Json(delta); m.DeltaHash = Hash(delta); m.Review = Json(Ref(lease, old.GetProperty("review")));
            byte[] review = Ref(lease, old.GetProperty("retentionReview")); m.RetentionReview = Json(review); m.RetentionReviewHash = Hash(review); LoadProofs(lease, m);
            CheckUpgrade(m); // Full original V2 -> V1 -> native/scope/worker/retention validation.
            return m;
        }
        private static JsonElement ExternalReview(Lease lease, JsonElement reference, string expected) {
            Need(Regex.IsMatch(expected ?? "", "\\A[0-9a-f]{64}\\z") && Digest(reference, "sha256") == expected, "Independent external review hash required.");
            return Json(Ref(lease, reference));
        }
        private static bool SameActor(JsonElement a, JsonElement b) {
            Keys(a, "pid", "creationFileTime", "image"); Keys(b, "pid", "creationFileTime", "image");
            Need(a.GetProperty("pid").GetInt32() > 0 && long.TryParse(Text(a, "creationFileTime"), NumberStyles.None, CultureInfo.InvariantCulture, out long born) && born > 0 && Path.IsPathRooted(Text(a, "image")), "Invalid original actor identity.");
            return a.GetProperty("pid").GetInt32() == b.GetProperty("pid").GetInt32() && Text(a, "creationFileTime") == Text(b, "creationFileTime") && Text(a, "image") == Text(b, "image");
        }
        internal static void CheckPublicationMechanism(JsonElement raw, JsonElement review, string rawHash) {
            Need(Text(review, "status") == "EXACT142259_SAME_ROOT_METADATA_PREINTENT_REFUSAL_WAKEUP_RETENTION_AND_EOF_ACCEPTED" && Digest(review, "actual_receipt_sha256") == rawHash && Digest(review, "package_sha256") == PublicationPackage && Text(review, "source") == PublicationCommit, "Exact actual mechanism approval differs.");
            Need(Text(raw, "state") == "PASSED-ONE-PRIVATE142259-METADATA-PROGRESS-EOF" && Text(raw, "version") == "26.1103.142259" && Digest(raw, "packageSha256") == PublicationPackage && Text(raw, "sourceCommit") == PublicationCommit, "Actual mechanism is not this immutable runtime.");
            Number(raw, "mcpProcessCreations", 1); Number(raw, "nativeCalls", 0); Number(raw, "workerCalls", 0); Number(raw, "installs", 0); No(raw, "normalPublication"); No(raw.GetProperty("failureLatch"), "latched");
            Need(raw.GetProperty("observationGaps").GetArrayLength() == 0 && raw.GetProperty("samples").GetInt32() > 0, "Essential actor observations missing.");
            double startup = raw.GetProperty("startupSeconds").GetDouble(); Need(startup >= 0 && startup <= 20, "Metadata startup exceeded20s.");
            Need(raw.GetProperty("requestCountAtFixtureRelease").GetInt32() == raw.GetProperty("requestCountAfterRetention").GetInt32(), "A request/body retry replaced the owning wakeup.");
            Need(raw.GetProperty("sentToolNames").EnumerateArray().Select(x => x.GetString()).SequenceEqual(new[] { "siemens_list_workflows", "siemens_read_workflow", "siemens_doctor" }), "Unexpected native/worker tool request.");
            var rows = raw.GetProperty("diagnostics").EnumerateArray().ToArray(); Need(rows.Length == 2 && rows.All(x => SameActor(x.GetProperty("identity"), raw.GetProperty("root"))), "Mechanism root identity changed.");
            var first = rows[0].GetProperty("details"); Need(Text(first, "mode") == "automatic" && Text(first, "outcome") == "refused" && first.GetProperty("hresult").GetInt32() == unchecked((int)0x80070020), "Initial busy refusal was not retained.");
            var second = rows[1].GetProperty("details"); Need(Text(second, "mode") == "automatic" && Text(second, "outcome") == "applied" && Text(second, "error") == "none", "Fresh automatic retention failed.");
            double cooldown = (DateTimeOffset.Parse(Text(rows[1], "utc"), CultureInfo.InvariantCulture) - DateTimeOffset.Parse(Text(rows[0], "utc"), CultureInfo.InvariantCulture)).TotalMilliseconds - second.GetProperty("elapsedMilliseconds").GetInt64();
            Need(cooldown >= 59900 && cooldown <= 75000 && Math.Abs(cooldown - raw.GetProperty("observedCooldownMilliseconds").GetDouble()) < 1, "Production60s cooldown differs.");
            long exclusion = second.GetProperty("phases").GetProperty("execution-exclusion").GetInt64(); Need(exclusion >= 0 && exclusion <= 11000, "Execution exclusion exceeds unchanged scan/commit bounds.");
            Terminal(raw.GetProperty("rootTerminalBeforeClose")); Terminal(raw.GetProperty("terminalWithin15sDrain")); Number(raw.GetProperty("rootTerminalBeforeClose"), "waitResult", 0); Number(raw.GetProperty("terminalWithin15sDrain"), "waitResult", 0); EmptyJob(raw.GetProperty("jobBeforeClose")); No(raw, "boundClosedWithMembers");
            var job = raw.GetProperty("jobBeforeClose"); Need(Text(job, "flags") == "0x2208" && raw.GetProperty("peakObservedCommit").GetInt64() <= 128L * 1024 * 1024, "Owned containment/memory evidence differs."); Number(job, "processLimit", 1); Need(job.GetProperty("memoryBytes").GetInt64() == 128L * 1024 * 1024, "Discovery Job budget changed.");
            var counts = raw.GetProperty("accountingBeforeClose"); Number(counts, "total", 1); Number(counts, "active", 0); Number(counts, "terminated", 0);
            var parent = raw.GetProperty("parentBeforeClose"); Need(SameActor(parent.GetProperty("identity"), raw.GetProperty("parent")), "Original parent changed."); No(parent.GetProperty("terminal"), "signaled"); Number(parent.GetProperty("terminal"), "waitResult", 258); Number(parent.GetProperty("terminal"), "actualExitCode", 259);
            double drained = raw.GetProperty("terminalWithin15sDrain").GetProperty("observed").GetProperty("monotonicNs").GetInt64() / 1e9 - raw.GetProperty("eof").GetProperty("monotonic").GetDouble(); Need(drained >= 0 && drained <= 15, "Original EOF drain exceeded15s.");
            Number(review, "preserved_synthetic_originals_all_fields", 97); Number(review, "retained_originals", 2); Number(review, "committed_headroom", 32); Number(review, "requests_after_fixture_release", 0); Yes(review, "original_root_signal0_exit0_job_empty_before_close"); Number(review, "native_worker_TIA_install_calls", 0);
        }
        public static Lease ValidateExact142259(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedActualReview)
            => ValidatePublication142259Core(receiptPath, packagePath, preparedSource, root, expectedSelection, allowWrites, expectedReceiptHash, expectedSourceReview, expectedActualReview, Path.Combine(root, "launcher", "current.json"));
        // The image-case adoption alone may revalidate this historical chain
        // through the exact selection backup retained by the settled publication.
        // The public142259 entry always validates current.json as before.
        private static Lease ValidatePublication142259Core(string receiptPath, string packagePath, string preparedSource, string root, string expectedSelection, bool allowWrites, string expectedReceiptHash, string expectedSourceReview, string expectedActualReview, string pointerPath) {
            var lease = new Lease();
            try {
                byte[] raw = lease.Read(receiptPath, 2 * 1024 * 1024); Need(Hash(raw) == expectedReceiptHash && Regex.IsMatch(expectedReceiptHash ?? "", "\\A[0-9a-f]{64}\\z"), "Independent publication bundle hash differs."); var r = Json(raw);
                Keys(r, "format", "candidateZipSha256", "candidateSourceCommit", "baseline", "retainedUpgrade", "sourceReview", "actualReview", "actualReceipt", "actualPacket", "delta", "newNativeSemanticsTested"); Need(Text(r, "format") == Publication142259Format, "Unsupported operator publication format."); No(r, "newNativeSemanticsTested");
                Need(Digest(r, "candidateZipSha256") == PublicationPackage && Text(r, "candidateSourceCommit") == PublicationCommit, "Only exact142259 publication is supported.");
                var m = new Model { Receipt = r, Candidate = ReadPackage(lease, packagePath, PublicationPackage, string.IsNullOrEmpty(preparedSource) ? null : preparedSource), AllowWrites = allowWrites };
                var b = r.GetProperty("baseline"); Keys(b, "package", "installation", "selectionSha256", "snapshotSha256", "policySha256", "allowWrites", "assets"); var bp = b.GetProperty("package"); Keys(bp, "path", "sha256"); Need(Digest(bp, "sha256") == PublicationBaseline, "Unsupported current baseline."); m.Baseline = ReadPackage(lease, Text(bp, "path"), PublicationBaseline); FixedPublicationPackages(m.Candidate, m.Baseline);
                root = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); byte[] pointer = lease.Read(pointerPath, 4096, true); m.Selection = Hash(pointer); Need(expectedSelection != "" && m.Selection == expectedSelection && m.Selection == Digest(b, "selectionSha256"), "Selected pointer preimage differs.");
                var pd = Json(pointer); Keys(pd, "schemaVersion", "snapshotSha256"); Number(pd, "schemaVersion", 1); m.Snapshot = Digest(pd, "snapshotSha256"); Need(m.Snapshot == PublicationSnapshot && m.Snapshot == Digest(b, "snapshotSha256"), "Current113912 snapshot differs.");
                byte[] snap = lease.Read(Path.Combine(root, "launcher", "snapshots", m.Snapshot + ".json"), 1024 * 1024); Need(Hash(snap) == m.Snapshot, "Snapshot hash differs."); var snapshot = Json(snap);
                Need(Text(snapshot, "profile") == "direct-native" && Text(snapshot, "packageSha256") == PublicationBaseline && Text(snapshot, "version") == "26.1102.113912" && Text(snapshot, "tiaVersion") == m.Candidate.Api && snapshot.GetProperty("allowWrites").GetBoolean() == allowWrites && allowWrites == b.GetProperty("allowWrites").GetBoolean(), "Baseline permission/API identity differs.");
                string runtime = Relative(Text(snapshot, "runtime")); Need(runtime == "r/" + PublicationBaseline.Substring(0, 16), "Baseline runtime path differs."); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var f in snapshot.GetProperty("files").EnumerateArray()) { string name = Relative(Text(f, "path")); m.Baseline.ServerFiles.TryGetValue(name, out string hash); Need(names.Add(name) && hash == Digest(f, "sha256"), "Baseline inventory substitution."); byte[] bytes = lease.Read(Path.Combine(root, runtime, name), 64 * 1024 * 1024); Need(bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == hash, "Baseline runtime changed."); }
                Need(names.Count == m.Baseline.ServerFiles.Count && names.Count == 51, "Baseline inventory incomplete."); m.Policy = Hash(lease.Read(Path.Combine(root, "settings", "safeguards.json"), 1024 * 1024)); Need(m.Policy == Digest(b, "policySha256") && !File.Exists(Path.Combine(root, "extensions", "active.json")), "Policy/override changed.");
                byte[] old = Ref(lease, r.GetProperty("retainedUpgrade")); string oldHash = Hash(old); var historical = HistoricalUpgrade(lease, Json(old), oldHash, m.Baseline, root); Need(m.Policy == historical.Policy && allowWrites == historical.AllowWrites, "Historical permissions were broadened or replaced.");
                string installationPath = Path.GetFullPath(Text(b.GetProperty("installation"), "path")); Need(Path.GetDirectoryName(installationPath)!.Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(installationPath).StartsWith("installation-", StringComparison.Ordinal), "Use the retained current installation record."); var installation = Json(Ref(lease, b.GetProperty("installation")));
                Need(Text(installation, "state") == "selected" && Text(installation, "profile") == "direct-native" && Digest(installation, "packageSha256") == PublicationBaseline && Digest(installation, "snapshotSha256") == m.Snapshot && Digest(installation, "selectionSha256") == m.Selection && Digest(installation, "maintenanceAcceptanceReceiptSha256") == oldHash, "Current installation/retained acceptance binding differs."); No(installation, "pilotOnly"); No(installation, "settingsChanged");
                Need(Path.GetFullPath(Text(installation, "cwd")).TrimEnd(Path.DirectorySeparatorChar).Equals(root, StringComparison.OrdinalIgnoreCase) && Path.GetFullPath(Text(installation, "command")).Equals(Path.Combine(root, "SiemensMCPServer.NativeLauncher.exe"), StringComparison.OrdinalIgnoreCase), "Approved physical launcher path changed.");
                Need(m.Candidate.Assets.Count == 12 && m.Baseline.Assets.Count == 12 && b.GetProperty("assets").GetArrayLength() == 12, "Approved asset inventory differs."); var assetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in b.GetProperty("assets").EnumerateArray()) { Keys(e, "name", "sha256", "lastWriteFileTime"); string name = Relative(Text(e, "name")); Need(!name.Contains('/') && assetNames.Add(name) && historical.Assets.ContainsKey(name), "Unknown/duplicate approved asset."); string path = Path.Combine(root, name); var current = Tuple.Create(Hash(lease.Read(path, 1024 * 1024)), File.GetLastWriteTimeUtc(path).ToFileTimeUtc().ToString(CultureInfo.InvariantCulture)); Need(current.Equals(historical.Assets[name]) && current.Item1 == Digest(e, "sha256") && current.Item2 == Text(e, "lastWriteFileTime") && m.Candidate.Assets[name] == current.Item1 && m.Baseline.Assets[name] == current.Item1, "Approved asset bytes/mtime differ."); }
                var sourceReview = ExternalReview(lease, r.GetProperty("sourceReview"), expectedSourceReview); Need(Text(sourceReview, "status") == "EXACT_SIEMENS142259_SOURCE_PACKAGE_FOCUSED_CONTROLS_ACCEPTED_FOR_ONE_PRIVATE_METADATA_PROGRESS_GATE" && Text(sourceReview, "source") == PublicationCommit && Digest(sourceReview, "zip_sha256") == PublicationPackage, "Exact source approval differs.");
                var actualReview = ExternalReview(lease, r.GetProperty("actualReview"), expectedActualReview); byte[] actual = Ref(lease, r.GetProperty("actualReceipt")); CheckPublicationMechanism(Json(actual), actualReview, Hash(actual));
                var packet = Json(Ref(lease, r.GetProperty("actualPacket"))); Need(Text(packet, "state") == "SEALED_ONE_ACTUAL_PRIVATE_DIAGNOSTIC_PASSED_PENDING_INDEPENDENT_REVIEW" && Digest(packet, "packageSha256") == PublicationPackage && Text(packet, "sourceCommit") == PublicationCommit, "Mechanism packet binding differs.");
                var packetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0; bool actualBound = false;
                foreach (var f in packet.GetProperty("files").EnumerateArray()) { string path = Text(f, "path"); Need(packetNames.Add(path) && packetNames.Count <= 64, "Duplicate/oversized actual packet."); byte[] bytes = lease.Read(path, 8 * 1024 * 1024); total += bytes.Length; Need(total <= 32 * 1024 * 1024 && bytes.LongLength == f.GetProperty("bytes").GetInt64() && Hash(bytes) == Digest(f, "sha256"), "Actual packet input changed."); if (Path.GetFullPath(path).Equals(Path.GetFullPath(Text(r.GetProperty("actualReceipt"), "path")), StringComparison.OrdinalIgnoreCase)) actualBound = Hash(bytes) == Hash(actual); }
                Need(actualBound, "Raw actual receipt omitted from sealed packet."); byte[] delta = Ref(lease, r.GetProperty("delta")); m.Delta = Json(delta); CheckDelta(m);
                // Still require the same path preimage at the end of a read-only
                // preflight; actual publication repeats validation under its lock.
                Need(Hash(lease.Read(pointerPath, 4096, true)) == expectedSelection, "Selection changed during validation.");
                lease.ReportJson = JsonSerializer.Serialize(new { kind = Publication142259Format, candidateZipSha256 = PublicationPackage, candidateSourceCommit = PublicationCommit, installedBaselinePackageSha256 = PublicationBaseline, acceptanceBundleSha256 = expectedReceiptHash, retainedUpgradeSha256 = oldHash, historicalNativePackageSha256 = NativePackage, inheritedNativeScope = Text(historical.Retained!.NativeReceipt, "scope"), inheritedProofRoles = Roles, newNativeSemanticsTested = false, mechanismProof = "One exact private142259 metadata/refusal/wakeup/retention/EOF cycle", finalSavedNormalMetadataRequired = true, publication = "External source/actual approval, immutable package, full historical chain, current CAS/policy/assets and unchanged publication body." }); return lease;
            } catch { lease.Dispose(); throw; }
        }
    }
}
