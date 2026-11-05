using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SiemensMCPServer.Experimental.NativeBootstrapV2;

namespace SiemensMCPServer.Mcp
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class IndexClaim {
        [JsonRequired] public int SchemaVersion { get; set; }
        [JsonRequired] public string Generation { get; set; } = "";
        [JsonRequired] public IndexOwner Owner { get; set; } = new IndexOwner();
        [JsonRequired] public string SnapshotSha256 { get; set; } = "";
        [JsonRequired] public string Version { get; set; } = "";
        [JsonRequired] public string State { get; set; } = "";
        [JsonRequired] public int? ExitCode { get; set; }
        [JsonRequired] public string NativeOutcome { get; set; } = "";
    }
    internal sealed class IndexEntry {
        public IndexClaim Claim { get; set; } = new IndexClaim();
        public NativeIndexWindows.Snapshot Preimage { get; set; } = new NativeIndexWindows.Snapshot();
        public string OwnerObservation { get; set; } = "unknown";
        public string[] References { get; set; } = Array.Empty<string>();
    }
    internal sealed class IndexPlan {
        public string Format { get; set; } = "siemens-index-plan-v1";
        public string Root { get; set; } = "";
        public string Batch { get; set; } = "";
        public int Reserve { get; set; }
        public long Epoch { get; set; }
        public string[] ActiveIds { get; set; } = Array.Empty<string>();
        public IndexEntry[] Selected { get; set; } = Array.Empty<IndexEntry>();
        public string[] Blockers { get; set; } = Array.Empty<string>();
        public string[] ProtectedLegacyIds { get; set; } = Array.Empty<string>();
        public int ReferenceFiles { get; set; }
        public long ReferenceBytes { get; set; }
        public string ReferenceInventorySha256 { get; set; } = "";
        public string OriginalExit { get; set; } = "UNKNOWN";
        public bool NativeUncertaintyCleared { get; set; }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed class IndexParticipant {
        public string Format { get; set; } = "";
        public IndexOwner Owner { get; set; } = new IndexOwner();
        public string Contract { get; set; } = "";
        public int Reserve { get; set; }
    }
    internal static class NativeIndexMaintenance
    {
        internal static readonly JsonSerializerOptions Json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        private static readonly HashSet<string> Text = new HashSet<string>(new[] { ".json", ".jsonl", ".xml", ".txt", ".log", ".csv", ".yaml", ".yml", ".scl", ".stl", ".md" }, StringComparer.OrdinalIgnoreCase);
        private static readonly NativeIndexWakeup wakeup = new NativeIndexWakeup();
        internal sealed class AutomaticAttempt { internal bool WritesStarted, WriteFailed; }
        private static string last = "not-scheduled";
        internal static string Status => Volatile.Read(ref last);
        internal static int Needed(int active, int reserve) {
            if (active < 0 || active > 128 || reserve < 1 || reserve > 64) throw new ArgumentOutOfRangeException();
            return Math.Max(0, active - (128 - reserve));
        }
        internal static string[] MutexNames(string root) {
            string plain = Path.GetFullPath(root).TrimEnd('\\', '/');
            return new[] { plain, plain + "\\" }.Select(p => "Local\\SiemensNativeLauncherLedger-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(p.ToUpperInvariant()))).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }
        private static bool Hex(string value, int size) => value != null && Regex.IsMatch(value, "\\A[0-9a-f]{" + size + "}\\z");
        internal static T Decode<T>(byte[] bytes) {
            using var document = JsonDocument.Parse(bytes);
            void Check(JsonElement value) {
                if (value.ValueKind == JsonValueKind.Object) { var keys = new HashSet<string>(StringComparer.Ordinal); foreach (var p in value.EnumerateObject()) { if (!keys.Add(p.Name)) throw new InvalidDataException("Duplicate index property."); Check(p.Value); } }
                else if (value.ValueKind == JsonValueKind.Array) foreach (var child in value.EnumerateArray()) Check(child);
            }
            Check(document.RootElement); return JsonSerializer.Deserialize<T>(bytes, Json) ?? throw new InvalidDataException("Empty index record.");
        }
        internal static void WriteNew(string path, object value) {
            NativeIndexWindows.Ordinary(path);
            byte[] raw = JsonSerializer.SerializeToUtf8Bytes(value, Json);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read); stream.Write(raw, 0, raw.Length); stream.Flush(true);
        }
        private static byte[] Read(string path, int maximum, out NativeIndexWindows.Snapshot before, NativeIndexWindows.DirectoryScope? directories = null) { using var file = new NativeIndexWindows.FileLease(path, directories: directories); return file.Read(maximum, out before); }
        private static string[] Ids(string root, NativeIndexWindows.DirectoryScope? directories = null) {
            if (directories == null) NativeIndexWindows.Ordinary(Path.Combine(root, "state", "active")); else directories.Directory(Path.Combine(root, "state", "active"));
            var paths = Directory.EnumerateFiles(Path.Combine(root, "state", "active"), "*.json").Take(129).ToArray();
            if (paths.Length > 128 || paths.Any(p => !Hex(Path.GetFileNameWithoutExtension(p), 32))) throw new InvalidDataException("Invalid active generation index; preserve records.");
            return paths.Select(Path.GetFileNameWithoutExtension).OrderBy(p => p, StringComparer.Ordinal).ToArray()!;
        }
        private static string ClaimPath(string root, string id) => Path.Combine(root, "state", "active", id + ".json");
        private static bool Participates(string root, IndexOwner owner, NativeIndexWindows.DirectoryScope? directories = null) {
            string path = Path.Combine(root, "state", "index-participants", owner.Pid + "-" + owner.CreationFileTime + ".json");
            if (!File.Exists(path)) return false;
            var p = Decode<IndexParticipant>(Read(path, 4096, out _, directories));
            return p.Format == "siemens-index-participant-v1" && p.Contract == "execution-reference-fence-v1" && p.Owner.Pid == owner.Pid && p.Owner.CreationFileTime == owner.CreationFileTime && NativeIndexWindows.SameImage(p.Owner.Image, owner.Image) && p.Reserve >= 1 && p.Reserve <= 64;
        }
        private static bool Gone(string state) => state == "absent" || state == "different";
        internal static bool MemberCanWrite(string ownership, string state, bool barrier, string? receipt)
            // A released attachment has no owning RPC stream. Its retained
            // native/project uncertainty is still scanned as a reference barrier.
            => !(ownership == "attached" && state == "released" || !barrier && ownership == "private" && state == "terminated" && receipt == "terminated");
        private static IndexEntry Entry(string root, string id, NativeIndexWindows.DirectoryScope? directories = null) {
            var claim = Decode<IndexClaim>(Read(ClaimPath(root, id), 32768, out var preimage, directories));
            if (claim.SchemaVersion != 1 || claim.Generation != id || !Hex(claim.SnapshotSha256, 64) || claim.State != "active" || claim.ExitCode != null || claim.Version.Length < 1 || claim.Version.Length > 64 || claim.NativeOutcome.Length > 1024) throw new InvalidDataException("Unknown claim schema/state; preserve index.");
            return new IndexEntry { Claim = claim, Preimage = preimage, OwnerObservation = NativeIndexWindows.OwnerState(claim.Owner) };
        }
        private static void Deadline(Stopwatch clock, NativeIndexScanMode mode = NativeIndexScanMode.Automatic, CancellationToken stopping = default)
            => NativeIndexScanBudget.Check(clock.ElapsedMilliseconds, mode, stopping);
        private static IEnumerable<string> References(string root, NativeIndexWindows.DirectoryScope directories, NativeReferenceReader readers, Action deadline) {
            var pending = new Stack<string>(); pending.Push(root); int count = 0;
            while (pending.Count != 0) {
                string directory = pending.Pop(); directories.Directory(directory);
                string[] children = Directory.EnumerateFileSystemEntries(directory).Select(path => { deadline(); return path; }).Take(16385 - count).ToArray();
                if (count + children.Length > 16384) throw new IOException("Reference directory bound exceeded.");
                foreach (var entry in readers.Attributes(children, deadline)) {
                    deadline(); count++; string path = entry.Path; var attributes = entry.Attributes;
                    string rel = path.Substring(root.Length + 1).Replace('\\', '/');
                    if ((attributes & FileAttributes.Directory) != 0) {
                        if (rel == "r" || rel == "p" || rel == "CodexMarketplace" || rel == "extensions" || rel == "state/active") continue;
                        pending.Push(path);
                    } else if (Text.Contains(Path.GetExtension(path))) yield return path;
                }
            }
        }
        internal static bool LifecycleOnly(string root, string relative, byte[] raw) {
            var parts = relative.Split('/');
            if (parts.Length == 4 && parts[0] == "state" && parts[1] == "retained-inactive" && Hex(parts[2], 32) && parts[3] == "plan.json") {
                var archived = Decode<IndexPlan>(raw); ValidatePlan(new NativeReferenceFence(root), archived);
                if (archived.Batch != parts[2]) throw new InvalidDataException("Archived lifecycle plan mismatch.");
                return true; // typed launcher lifecycle metadata, not a native/session artifact
            }
            if (relative.StartsWith("state/index-participants/", StringComparison.Ordinal)) {
                var p = Decode<IndexParticipant>(raw);
                if (p.Format != "siemens-index-participant-v1" || p.Contract != "execution-reference-fence-v1" || p.Reserve < 1 || p.Reserve > 64 || relative != "state/index-participants/" + p.Owner.Pid + "-" + p.Owner.CreationFileTime + ".json") throw new InvalidDataException("Unknown participant evidence.");
                return true;
            }
            string? lifecyclePrefix = relative.StartsWith("state/launcher-stages/", StringComparison.Ordinal) ? "state/launcher-stages/"
                : relative.StartsWith("state/bootstrap-v2-stages/", StringComparison.Ordinal) ? "state/bootstrap-v2-stages/" : null;
            if (lifecyclePrefix == null) return false;
            // Only the exact bounded stage schema is lifecycle-only. A native
            // work-admission stage is retained and still is not native acceptance.
            if (raw.Length > 32768) throw new InvalidDataException("Oversized lifecycle evidence.");
            var allowed = new HashSet<string>(new[] { "backend-entered", "metadata-lifetime-installed", "stop-requested", "host-stopping", "work-admission-requested", "main-return-intent", "backend-error", "forced-drain-exit-intent", "index-maintenance", "local-idle-drained",
                "bootstrap-recovery-returned", "bootstrap-claim-requested", "bootstrap-claim-refused", "bootstrap-claim-acquired", "bootstrap-observer-drained", "bootstrap-sdk-dispatch", "bootstrap-sdk-build-start", "bootstrap-sdk-built", "bootstrap-sdk-run-entered", "bootstrap-sdk-run-returned" });
            int rows = 0;
            foreach (string line in new UTF8Encoding(false, true).GetString(raw).Split('\n')) {
                if (line.Length == 0) continue;
                if (++rows > 64 || Encoding.UTF8.GetByteCount(line) > 4096) throw new InvalidDataException("Lifecycle evidence bound exceeded.");
                using var d = JsonDocument.Parse(line); var v = d.RootElement;
                string[] stageFields = { "format", "utc", "identity", "stage", "details", "observedTerminal", "nativeOutcome" };
                if (!v.EnumerateObject().Select(p => p.Name).OrderBy(p => p).SequenceEqual(stageFields.OrderBy(p => p)) || v.GetProperty("format").GetString() != "siemens-native-stage-v1" || v.GetProperty("observedTerminal").GetString() != "UNKNOWN" || v.GetProperty("nativeOutcome").GetString() != "Inspect native journals separately; this is lifecycle metadata." || !DateTimeOffset.TryParse(v.GetProperty("utc").GetString(), out _) || !allowed.Contains(v.GetProperty("stage").GetString()!)) throw new InvalidDataException("Unknown lifecycle schema.");
                var owner = Decode<IndexOwner>(Encoding.UTF8.GetBytes(v.GetProperty("identity").GetRawText()));
                if (relative != lifecyclePrefix + owner.Pid + "-" + owner.CreationFileTime + ".jsonl") throw new InvalidDataException("Lifecycle identity mismatch.");
                if (lifecyclePrefix == "state/bootstrap-v2-stages/" && !NativeIndexWindows.SameImage(owner.Image, Path.Combine(root, SiemensMCPServer.Experimental.NativeBootstrapV2.BootstrapWireV2.LauncherName))) throw new InvalidDataException("V2 lifecycle original image mismatch.");
                // Details must match the stage-specific producer shape, not arbitrary nested payload.
                string stage = v.GetProperty("stage").GetString()!; var details = v.GetProperty("details");
                string[] fields = stage == "stop-requested" ? new[] { "code", "reason" } : stage == "main-return-intent" || stage == "forced-drain-exit-intent" ? new[] { "code" } : stage == "backend-error" ? new[] { "type" } : Array.Empty<string>();
                if (stage == "index-maintenance") {
                    if (!NativeIndexTrace.Valid(details)) throw new InvalidDataException("Unknown maintenance diagnostic details.");
                    if (details.GetProperty("mode").GetString() == "bootstrap-v2" && lifecyclePrefix != "state/bootstrap-v2-stages/") throw new InvalidDataException("Bootstrap mode requires its exact v2 evidence path.");
                }
                else if (stage == "local-idle-drained") {
                    if (details.ValueKind != JsonValueKind.Object || !details.EnumerateObject().Select(p => p.Name).SequenceEqual(new[] { "executionReleased" })
                        || details.GetProperty("executionReleased").ValueKind != JsonValueKind.True && details.GetProperty("executionReleased").ValueKind != JsonValueKind.False)
                        throw new InvalidDataException("Unknown idle-drain diagnostic details.");
                }
                else if (stage == "metadata-lifetime-installed") {
                    string[] names = { "root", "parent", "maximumSessions", "drainSeconds", "parentRights" };
                    if (details.ValueKind != JsonValueKind.Object || !details.EnumerateObject().Select(p => p.Name).OrderBy(p => p).SequenceEqual(names.OrderBy(p => p))) throw new InvalidDataException("Lifecycle lifetime schema mismatch.");
                    var own = Decode<IndexOwner>(Encoding.UTF8.GetBytes(details.GetProperty("root").GetRawText()));
                    var parent = Decode<IndexOwner>(Encoding.UTF8.GetBytes(details.GetProperty("parent").GetRawText()));
                    if (own.Pid != owner.Pid || own.CreationFileTime != owner.CreationFileTime || !NativeIndexWindows.SameImage(own.Image, owner.Image) || parent.Pid < 1 || !long.TryParse(parent.CreationFileTime, out _) || !Path.IsPathRooted(parent.Image) || details.GetProperty("maximumSessions").GetInt32() < 1 || details.GetProperty("maximumSessions").GetInt32() > 64 || details.GetProperty("drainSeconds").GetInt32() < 1 || details.GetProperty("drainSeconds").GetInt32() > 600 || details.GetProperty("parentRights").GetString() != "query-limited-and-synchronize") throw new InvalidDataException("Lifecycle parent identity mismatch.");
                }
                else if (fields.Length == 0 ? details.ValueKind != JsonValueKind.Null : details.ValueKind != JsonValueKind.Object || !details.EnumerateObject().Select(p => p.Name).OrderBy(p => p).SequenceEqual(fields.OrderBy(p => p))) throw new InvalidDataException("Unknown lifecycle details.");
                if (fields.Contains("code") && !details.GetProperty("code").TryGetInt32(out _)) throw new InvalidDataException("Invalid lifecycle code.");
                if (stage == "stop-requested" && !new[] { "parent-handle-signaled-or-unverifiable", "input-pipe-eof" }.Contains(details.GetProperty("reason").GetString())) throw new InvalidDataException("Unknown stop reason.");
                if (stage == "backend-error" && !Regex.IsMatch(details.GetProperty("type").GetString() ?? "", "\\A[A-Za-z0-9_.+`]{1,256}\\z")) throw new InvalidDataException("Invalid error type.");
            }
            return rows > 0;
        }
        private static void ResourceWriters(string root, List<string> blockers, HashSet<string> coveredOwners, Action? deadline = null, NativeIndexWindows.DirectoryScope? directories = null) {
            string directory = Path.Combine(root, "state", "registry", "resources");
            if (!Directory.Exists(directory)) return;
            if (directories == null) NativeIndexWindows.Ordinary(directory); else directories.Directory(directory);
            var paths = Directory.EnumerateFiles(directory, "*.json").Take(4097).ToArray();
            if (paths.Length > 4096) throw new IOException("Resource reference bound exceeded.");
            foreach (string path in paths) {
                deadline?.Invoke();
                using var document = JsonDocument.Parse(Read(path, 32768, out _, directories)); var record = document.RootElement;
                IndexOwner Owner(JsonElement value) => new IndexOwner { Pid = value.GetProperty("pid").GetInt32(), CreationFileTime = value.GetProperty("created").GetString()!, Image = value.GetProperty("executable").GetString()! };
                var owner = Owner(record.GetProperty("owner"));
                // This narrow bridge is only for stateless legacy roots. An old
                // worker/TIA history may carry effects outside the host mutex;
                // preserve that case for its existing native/resource recovery.
                if (coveredOwners.Contains(NativeLegacyCoverage.Key(owner))) blockers.Add("legacy-owner-has-resource-history:" + Path.GetFileName(path));
                if (!Gone(NativeIndexWindows.OwnerState(owner)) && !Participates(root, owner, directories) && !coveredOwners.Contains(NativeLegacyCoverage.Key(owner))) blockers.Add("resource-legacy-or-unverifiable-owner:" + Path.GetFileName(path));
                var members = record.GetProperty("members").EnumerateArray().Select(Owner).ToList();
                if (record.TryGetProperty("process", out var process) && process.ValueKind != JsonValueKind.Null) members.Add(Owner(process));
                string state = record.GetProperty("state").GetString()!;
                if (members.Count == 0 && (state == "launching" || state == "uncertain")) blockers.Add("resource-unconfirmed-dispatch:" + Path.GetFileName(path));
                // A live orphan can still write after its root disappeared. Never
                // assume that process containment proves its observed termination.
                string ownership = record.GetProperty("ownership").GetString()!;
                bool barrier = record.TryGetProperty("recovery_barrier", out var recovery) && recovery.ValueKind != JsonValueKind.Null;
                string? outcome = record.TryGetProperty("receipt", out var receipt) && receipt.ValueKind == JsonValueKind.Object ? receipt.GetProperty("outcome").GetString() : null;
                if (MemberCanWrite(ownership, state, barrier, outcome)) foreach (var member in members) if (!Gone(NativeIndexWindows.OwnerState(member))) blockers.Add("resource-member-live-or-unverifiable:" + Path.GetFileName(path));
            }
        }
        internal static IndexPlan Prepare(NativeReferenceFence fence, int reserve, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null)
            => PrepareCore(fence, reserve, legacyCoverage, trace, NativeIndexScanMode.Automatic, default);
        internal static IndexPlan PrepareManual(NativeReferenceFence fence, int reserve, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null, CancellationToken stopping = default)
            => PrepareCore(fence, reserve, legacyCoverage, trace, NativeIndexScanMode.Manual, stopping);
        private static IndexPlan PrepareCore(NativeReferenceFence fence, int reserve, Func<IndexClaim, bool>? legacyCoverage, NativeIndexTrace? trace, NativeIndexScanMode mode, CancellationToken stopping) {
            stopping.ThrowIfCancellationRequested();
            using var codeScope = legacyCoverage == null ? new NativeLegacyCoverage(fence.Root) : null;
            trace?.Phase("epoch"); long epoch; using (fence.Exclusive()) epoch = fence.Epoch();
            return Scan(fence, reserve, epoch, legacyCoverage ?? codeScope!.Covers, trace, mode, stopping);
        }
        private static IndexPlan Scan(NativeReferenceFence fence, int reserve, long epoch, Func<IndexClaim, bool> legacyCoverage, NativeIndexTrace? trace = null, NativeIndexScanMode mode = NativeIndexScanMode.Automatic, CancellationToken stopping = default) {
            var clock = Stopwatch.StartNew(); using var directories = new NativeIndexWindows.DirectoryScope(fence.Root); string root = fence.Root; var plan = new IndexPlan { Root = root, Reserve = reserve, Epoch = epoch, Batch = Guid.NewGuid().ToString("N") };
            void Check() => Deadline(clock, mode, stopping);
            trace?.Phase("claims"); plan.ActiveIds = Ids(root, directories); int required = Needed(plan.ActiveIds.Length, reserve);
            var entries = plan.ActiveIds.Select(id => { Check(); return Entry(root, id, directories); }).ToArray();
            var blockers = new List<string>();
            trace?.Phase("retained-batches"); string retained = Path.Combine(root, "state", "retained-inactive");
            if (Directory.Exists(retained)) foreach (string batch in Directory.EnumerateDirectories(retained).Take(4097)) {
                Check(); directories.Directory(batch);
                if (!Hex(Path.GetFileName(batch), 32) || !File.Exists(Path.Combine(batch, "plan.json"))) continue;
                bool complete = File.Exists(Path.Combine(batch, "retained.json")), restored = File.Exists(Path.Combine(batch, "restored.json"));
                if ((!complete && !restored) || !restored && Directory.EnumerateFiles(batch, "*.restore-intent.json").Any()) blockers.Add("incomplete-retention-batch:" + Path.GetFileName(batch));
            }
            trace?.Phase("writer-eligibility"); var legacy = new List<string>(); var coveredOwners = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in entries) if (!Gone(e.OwnerObservation) && !Participates(root, e.Claim.Owner, directories)) {
                if (legacyCoverage(e.Claim)) { legacy.Add(e.Claim.Generation); coveredOwners.Add(NativeLegacyCoverage.Key(e.Claim.Owner)); }
                else blockers.Add("legacy-or-unverifiable-writer:" + e.Claim.Generation);
            }
            plan.ProtectedLegacyIds = legacy.OrderBy(id => id, StringComparer.Ordinal).ToArray();
            trace?.Phase("resources"); ResourceWriters(root, blockers, coveredOwners, Check, directories);
            if (mode == NativeIndexScanMode.BootstrapV2 && plan.ActiveIds.Length < BootstrapContextV2.ActiveClaimLimit) {
                // The launcher checks for its one slot again under the ledger mutex.
                // Only a full ledger needs the reference proof for moving peer claims.
                trace?.Phase("headroom");
                plan.Blockers = blockers.ToArray();
                Check();
                return plan;
            }
            var hits = entries.ToDictionary(e => e.Claim.Generation, e => new List<string>());
            var matcher = new NativeReferenceMatcher(entries.Select(e => e.Claim).ToArray());
            var inventory = new List<object>();
            using var readers = new NativeReferenceReader(root);
            trace?.Phase("enumerate"); var referencePaths = References(root, directories, readers, Check).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            trace?.Phase("references");
            var records = mode == NativeIndexScanMode.BootstrapV2 ? readers.ReadAhead(referencePaths, Check) : readers.Read(referencePaths, Check);
            foreach (var input in records) {
                Check(); if (++plan.ReferenceFiles > 4096) throw new IOException("Reference file bound exceeded.");
                string path = input.Path; byte[] raw = input.Bytes; var metadata = input.Metadata; plan.ReferenceBytes += raw.Length;
                if (plan.ReferenceBytes > 32 * 1024 * 1024) throw new IOException("Reference byte bound exceeded.");
                string relative = path.Substring(root.Length + 1).Replace('\\', '/'); bool lifecycle = LifecycleOnly(root, relative, raw);
                inventory.Add(new { relative, metadata.Sha256, metadata.Bytes, lifecycle });
                if (lifecycle) continue;
                string text = raw.Length >= 2 && (raw[0] == 255 && raw[1] == 254 || raw[0] == 254 && raw[1] == 255) ? new UnicodeEncoding(raw[0] == 254, true, true).GetString(raw, 2, raw.Length - 2) : new UTF8Encoding(false, true).GetString(raw);
                foreach (string generation in matcher.Matches(text)) hits[generation].Add(relative);
            }
            foreach (var e in entries) e.References = hits[e.Claim.Generation].ToArray();
            // A positively dead generation cannot become a future native writer.
            // Existing live/unknown legacy writers block automatic commits globally.
            trace?.Phase("finalize"); plan.ReferenceInventorySha256 = NativeIndexWindows.Hash(JsonSerializer.SerializeToUtf8Bytes(inventory, Json));
            plan.Selected = entries.Where(e => Gone(e.OwnerObservation) && e.References.Length == 0).OrderBy(e => e.Claim.Generation, StringComparer.Ordinal).Take(required).ToArray();
            if (plan.Selected.Length != required) blockers.Add("insufficient-unreferenced-proven-dead-claims");
            plan.Blockers = blockers.ToArray(); Check(); return plan;
        }
        private sealed class CommitLocks : IDisposable {
            private readonly List<IDisposable> leases = new List<IDisposable>();
            internal CommitLocks(NativeReferenceFence fence) {
                try {
                    foreach (string name in MutexNames(fence.Root)) {
                        var m = new Mutex(false, name); bool held; try { held = m.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
                        if (!held) { m.Dispose(); throw new IOException("Launcher ledger is busy; no commit."); }
                        leases.Add(new NativeReferenceFence.MutexLease(m));
                    }
                    string path = Path.Combine(fence.Root, "state", "registry", "resources", "ledger.lock");
                    if (File.Exists(path)) {
                        NativeIndexWindows.Ordinary(path);
                        var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
                        try { file.Lock(0, 1); } catch { file.Dispose(); throw; }
                        leases.Add(file); // closing the handle releases byte zero
                    }
                } catch { Dispose(); throw; }
            }
            public void Dispose() { for (int i = leases.Count - 1; i >= 0; i--) leases[i].Dispose(); leases.Clear(); }
        }
        private static void ValidatePlan(NativeReferenceFence fence, IndexPlan p) {
            if (p.Format != "siemens-index-plan-v1" || p.Root != fence.Root || !Hex(p.Batch, 32) || !Hex(p.ReferenceInventorySha256, 64) || p.OriginalExit != "UNKNOWN" || p.NativeUncertaintyCleared || p.Blockers.Length != 0 || p.ProtectedLegacyIds.Any(id => !Hex(id, 32) || !p.ActiveIds.Contains(id)) || !p.ProtectedLegacyIds.SequenceEqual(p.ProtectedLegacyIds.Distinct().OrderBy(id => id, StringComparer.Ordinal)) || p.ActiveIds.Any(id => !Hex(id, 32)) || !p.ActiveIds.SequenceEqual(p.ActiveIds.Distinct().OrderBy(id => id, StringComparer.Ordinal)) || p.Selected.Length != Needed(p.ActiveIds.Length, p.Reserve) || p.Selected.Select(e => e.Claim.Generation).Distinct().Count() != p.Selected.Length || p.Selected.Any(e => !Hex(e.Claim.Generation, 32) || !p.ActiveIds.Contains(e.Claim.Generation) || p.ProtectedLegacyIds.Contains(e.Claim.Generation) || !Hex(e.Preimage.Sha256, 64) || e.References.Length != 0 || !Gone(e.OwnerObservation))) throw new InvalidDataException("Index plan is blocked or invalid.");
        }
        internal static object Apply(NativeReferenceFence fence, IndexPlan plan, bool restore = false, string[]? legacyNames = null, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null)
            => ApplyCore(fence, plan, restore, legacyNames, legacyCoverage, trace, NativeIndexScanMode.Automatic, default);
        internal static object ApplyManual(NativeReferenceFence fence, IndexPlan plan, bool restore = false, string[]? legacyNames = null, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null, CancellationToken stopping = default)
            => ApplyCore(fence, plan, restore, legacyNames, legacyCoverage, trace, NativeIndexScanMode.Manual, stopping);
        private static object ApplyCore(NativeReferenceFence fence, IndexPlan plan, bool restore, string[]? legacyNames, Func<IndexClaim, bool>? legacyCoverage, NativeIndexTrace? trace, NativeIndexScanMode mode, CancellationToken stopping) {
            stopping.ThrowIfCancellationRequested();
            trace?.Phase("validate"); ValidatePlan(fence, plan);
            using var codeScope = legacyCoverage == null ? new NativeLegacyCoverage(fence.Root) : null;
            Func<IndexClaim, bool> covered = legacyCoverage ?? codeScope!.Covers;
            using var reference = fence.Exclusive();
            using var legacy = new NativeLegacyAdmissionFence(legacyNames ?? NativeLegacyAdmissionFence.Names());
            // Legacy writers do not advance the new epoch. Rescan while all
            // sixteen old leases AND the new writer fence are retained, but
            // outside both launcher mutexes and the resource-ledger byte. This
            // also resolves/pins scope and sources before a restore's short commit.
            var exclusionClock = Stopwatch.StartNew();
            var fresh = Scan(fence, plan.Reserve, fence.Epoch(), covered, trace, mode, stopping);
            string? stalePhase = fresh.Epoch != plan.Epoch ? "epoch"
                : fresh.Blockers.Length != 0 || !fresh.ProtectedLegacyIds.SequenceEqual(plan.ProtectedLegacyIds) ? "writer-eligibility"
                : !restore && fresh.ReferenceInventorySha256 != plan.ReferenceInventorySha256 ? "references"
                : !restore && !fresh.Selected.Select(e => e.Claim.Generation).SequenceEqual(plan.Selected.Select(e => e.Claim.Generation)) ? "claims" : null;
            if (stalePhase != null) { trace?.Phase(stalePhase); throw new IOException("Reference snapshot changed; prepare a new reviewed plan."); }
            return CommitPrepared(fence, plan, fresh, restore, covered, exclusionClock, trace, stopping, scanMode: mode);
        }
        // Automatic selection has no externally reviewed snapshot to preserve.
        // Hash/select once INSIDE the same retained writer exclusions used by the
        // final CAS. Manual Apply/Restore above still take an independent full scan.
        internal static string Automatic(NativeReferenceFence fence, int reserve, string[]? legacyNames = null, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null, CancellationToken stopping = default, AutomaticAttempt? attempt = null)
            => AutomaticCore(fence, reserve, legacyNames, legacyCoverage, trace, stopping, attempt, NativeIndexScanMode.Automatic);
        // ABI-v2 bootstrap only: fixed 10s scan + 2s preflight + independent 3s
        // write/move phase. No caller flag and no fallback to manual recovery.
        internal static string BootstrapV2(NativeReferenceFence fence, int reserve, string[]? legacyNames = null, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null, CancellationToken stopping = default, AutomaticAttempt? attempt = null)
            => AutomaticCore(fence, reserve, legacyNames, legacyCoverage, trace, stopping, attempt, NativeIndexScanMode.BootstrapV2);
        private static string AutomaticCore(NativeReferenceFence fence, int reserve, string[]? legacyNames, Func<IndexClaim, bool>? legacyCoverage, NativeIndexTrace? trace, CancellationToken stopping, AutomaticAttempt? attempt, NativeIndexScanMode mode) {
            using var codeScope = legacyCoverage == null ? new NativeLegacyCoverage(fence.Root) : null;
            Func<IndexClaim, bool> covered = legacyCoverage ?? codeScope!.Covers;
            attempt ??= new AutomaticAttempt();
            stopping.ThrowIfCancellationRequested(); trace?.Phase("epoch");
            var reference = fence.Exclusive();
            var exclusionClock = Stopwatch.StartNew();
            try {
                using (reference)
                using (var legacy = new NativeLegacyAdmissionFence(legacyNames ?? NativeLegacyAdmissionFence.Names())) {
                    var plan = Scan(fence, reserve, fence.Epoch(), covered, trace, mode, stopping);
                    stopping.ThrowIfCancellationRequested();
                    if (plan.Blockers.Length != 0) return "retained-blocked:" + plan.Blockers[0];
                    if (plan.Selected.Length == 0) return "headroom-satisfied";
                    trace?.Phase("validate"); ValidatePlan(fence, plan);
                    CommitPrepared(fence, plan, plan, false, covered, exclusionClock, trace, stopping, attempt, mode);
                    return "headroom-restored-unknown-outcomes-retained";
                }
            } finally { trace?.ExecutionExclusion(exclusionClock.ElapsedMilliseconds); }
        }
        // Both entry points retain reference + all sixteen legacy exclusions.
        // No caller-controlled bypass, plan refresh, retry or move-intent replay.
        private static object CommitPrepared(NativeReferenceFence fence, IndexPlan plan, IndexPlan fresh, bool restore, Func<IndexClaim, bool> covered, Stopwatch exclusionClock, NativeIndexTrace? trace, CancellationToken stopping = default, AutomaticAttempt? attempt = null, NativeIndexScanMode scanMode = NativeIndexScanMode.Automatic) {
            // Original claim ownership is immutable. Recheck every potential
            // writer under BOTH retained writer fences, within the selected scan
            // phase. An excluded original cannot dispatch or regain its birth
            // identity while we take the short ledger locks. New/removed claims
            // are caught by the exact index/epoch checks below. Keep this full
            // file/owner audit outside the selected launcher-lock preflight.
            var coveredOwners = new HashSet<string>(StringComparer.Ordinal);
            // Bootstrap reuses the existing retained-directory proof for this
            // independent full audit. Every claim still gets a fresh bounded
            // read, hash, security/file/time snapshot and original-owner query;
            // every original ancestor handle is rechecked on each open.
            using var bootstrapAuditDirectories = scanMode == NativeIndexScanMode.BootstrapV2 ? new NativeIndexWindows.DirectoryScope(fence.Root) : null;
            trace?.Phase("owner-audit"); foreach (string id in fresh.ActiveIds) {
                stopping.ThrowIfCancellationRequested(); Deadline(exclusionClock, scanMode, stopping);
                var e = Entry(fence.Root, id, bootstrapAuditDirectories);
                if (!Gone(e.OwnerObservation) && !Participates(fence.Root, e.Claim.Owner)) {
                    if (!covered(e.Claim)) throw new IOException("Legacy/unverifiable writer appeared; no commit.");
                    coveredOwners.Add(NativeLegacyCoverage.Key(e.Claim.Owner));
                }
            }
            stopping.ThrowIfCancellationRequested(); Deadline(exclusionClock, scanMode, stopping);
            string batch = Path.Combine(fence.Root, "state", "retained-inactive", plan.Batch); NativeIndexWindows.Ordinary(batch);
            var clock = Stopwatch.StartNew();
            trace?.Phase("commit"); using (var held = new CommitLocks(fence)) {
                if (fence.Epoch() != plan.Epoch) throw new IOException("Reference writer epoch changed; prepare a new plan.");
                var ids = Ids(fence.Root); var selected = plan.Selected.Select(e => e.Claim.Generation).ToArray();
                var expected = restore ? plan.ActiveIds.Except(selected).OrderBy(p => p, StringComparer.Ordinal).ToArray() : plan.ActiveIds;
                if (!ids.SequenceEqual(expected) || restore && ids.Length + selected.Length > 128) throw new IOException("Active index changed; no replay or implicit restore.");
                var resourceBlockers = new List<string>(); ResourceWriters(fence.Root, resourceBlockers, coveredOwners, () => {
                    if (scanMode == NativeIndexScanMode.Manual) { NativeIndexCommitBudget.CheckManualPreflight(clock.ElapsedMilliseconds, stopping); return; }
                    if (scanMode == NativeIndexScanMode.BootstrapV2) { NativeIndexCommitBudget.CheckBootstrapPreflight(clock.ElapsedMilliseconds, stopping); return; }
                    if (clock.ElapsedMilliseconds > 500) throw new IOException("Short commit preflight deadline exceeded.");
                });
                if (resourceBlockers.Count != 0) throw new IOException("Native resource writer is not fenced; no commit.");
                if (!restore && Directory.Exists(batch)) throw new IOException("Batch already exists; inspect partial evidence.");
                var claims = new List<NativeIndexWindows.FileLease>();
                try {
                    foreach (var e in plan.Selected) {
                        if (!Gone(NativeIndexWindows.OwnerState(e.Claim.Owner))) throw new IOException("Owner is live/unknown; preserved.");
                        string source = restore ? Path.Combine(batch, e.Claim.Generation + ".json") : ClaimPath(fence.Root, e.Claim.Generation);
                        var file = new NativeIndexWindows.FileLease(source, true); claims.Add(file); file.Read(32768, out var current);
                        if (!current.Same(e.Preimage)) throw new IOException("Claim preimage changed; preserved.");
                    }
                    if (scanMode == NativeIndexScanMode.Manual) NativeIndexCommitBudget.CheckManualPreflight(clock.ElapsedMilliseconds, stopping);
                    else if (scanMode == NativeIndexScanMode.BootstrapV2) NativeIndexCommitBudget.CheckBootstrapPreflight(clock.ElapsedMilliseconds, stopping);
                    else if (clock.ElapsedMilliseconds > 500) throw new IOException("Short commit preflight deadline exceeded; no move.");
                    stopping.ThrowIfCancellationRequested();
                    // Start immediately before the first durable batch/intent
                    // write. Automatic retains its original shared clock below.
                    var manualMoveClock = scanMode == NativeIndexScanMode.Manual ? NativeIndexCommitBudget.BeginManualMoves(stopping)
                        : scanMode == NativeIndexScanMode.BootstrapV2 ? NativeIndexCommitBudget.BeginBootstrapMoves(stopping) : null;
                    if (!restore) { if (attempt != null) attempt.WritesStarted = true; Directory.CreateDirectory(batch); WriteNew(Path.Combine(batch, "plan.json"), plan); }
                    // Pending intent is durable before each move. A partial failure is never retried.
                    trace?.Phase("moves"); for (int i = 0; i < plan.Selected.Length; i++) {
                        // Once the batch may exist, finish this bounded unit;
                        // shutdown joins it rather than interrupting its moves.
                        if (manualMoveClock != null && scanMode == NativeIndexScanMode.BootstrapV2) NativeIndexCommitBudget.CheckBootstrapMoves(manualMoveClock.ElapsedMilliseconds);
                        else if (manualMoveClock != null) NativeIndexCommitBudget.CheckManualMoves(manualMoveClock.ElapsedMilliseconds);
                        else if (clock.ElapsedMilliseconds > 1000) throw new IOException("Commit deadline exceeded; preserve partial batch and do not retry.");
                        var e = plan.Selected[i]; string active = ClaimPath(fence.Root, e.Claim.Generation), retained = Path.Combine(batch, e.Claim.Generation + ".json");
                        WriteNew(Path.Combine(batch, e.Claim.Generation + (restore ? ".restore-intent.json" : ".move-intent.json")), new { format = "siemens-index-move-v1", generation = e.Claim.Generation, originalExit = "UNKNOWN", nativeUncertaintyCleared = false, preimage = e.Preimage });
                        claims[i].Move(restore ? retained : active, restore ? active : retained, e.Preimage);
                    }
                    var after = Ids(fence.Root); var expectedAfter = restore ? plan.ActiveIds : expected.Except(selected).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                    if (!after.SequenceEqual(expectedAfter)) throw new IOException("Index drift after moves; inspect retained partial evidence.");
                    WriteNew(Path.Combine(batch, restore ? "restored.json" : "retained.json"), new { format = "siemens-index-result-v1", originalExit = "UNKNOWN", nativeUncertaintyCleared = false, count = selected.Length, active = after.Length });
                    return new { state = restore ? "restored" : "retained-inactive-unknown", archive = batch, active = after.Length, free = 128 - after.Length, reserve = plan.Reserve, moved = selected.Length, originalExit = "UNKNOWN", nativeUncertaintyCleared = false, elapsedMilliseconds = clock.ElapsedMilliseconds,
                        commitPreflightBudgetMilliseconds = NativeIndexCommitBudget.PreflightMilliseconds(scanMode), manualCommitPreflightBudgetMilliseconds = NativeIndexCommitBudget.ManualPreflightMilliseconds, automaticCommitPreflightBudgetMilliseconds = NativeIndexCommitBudget.AutomaticPreflightMilliseconds,
                        moveBudgetMilliseconds = scanMode == NativeIndexScanMode.BootstrapV2 ? NativeIndexCommitBudget.BootstrapMoveMilliseconds : NativeIndexCommitBudget.MoveMilliseconds, moveBudgetStarts = scanMode == NativeIndexScanMode.Manual || scanMode == NativeIndexScanMode.BootstrapV2 ? "before-first-batch-or-intent-write" : "commit-preflight", manualNominalLockWindowMilliseconds = NativeIndexCommitBudget.ManualNominalWindowMilliseconds, boundedTail = "Final inventory/result write and handle release remain after the last move check." };
                } finally { foreach (var file in claims) file.Dispose(); }
            }
        }
        internal static void Schedule(NativeReferenceFence fence, int reserve, CancellationToken stopping) {
            wakeup.Request(() => {
                var attempt = new AutomaticAttempt();
                try { return ScheduledAttempt(fence, reserve, stopping, attempt: attempt); }
                finally { if (attempt.WriteFailed) wakeup.PreserveWriteFailure(); }
            }, stopping, () => Volatile.Write(ref last, "queued"));
        }
        internal static Task DrainAsync() => wakeup.DrainAsync();
        // Only a narrowly identified, proven pre-write refusal can ask the finite
        // owning lane for a NEW attempt. No retained plan or intent is replayed.
        internal static bool Retryable(AutomaticAttempt attempt, Exception error, CancellationToken stopping) => !attempt.WritesStarted && !stopping.IsCancellationRequested && error is IOException &&
            (error.HResult == unchecked((int)0x80070020)
            || error.Message == "Index reference fence is busy; no work dispatched."
            || error.Message == "Active index changed; no replay or implicit restore."
            || error.Message.StartsWith("An old admission lease is held", StringComparison.Ordinal));
        internal static bool ScheduledAttempt(NativeReferenceFence fence, int reserve, CancellationToken stopping, string[]? legacyNames = null, Func<IndexClaim, bool>? legacyCoverage = null, NativeIndexTrace? trace = null, AutomaticAttempt? attempt = null) {
            trace ??= new NativeIndexTrace("automatic", details => NativeLifecycleDiagnostics.Record("index-maintenance", details));
            string outcome = "refused"; Exception? failure = null; attempt ??= new AutomaticAttempt();
            try {
                stopping.ThrowIfCancellationRequested();
                Volatile.Write(ref last, "running"); trace.Phase("register"); fence.Register();
                // Registration stays ahead of scan coalescing. A peer whose
                // registration is temporarily excluded retains its own wakeup.
                trace.Phase("coalesce");
                using var mutex = new Mutex(false, "Local\\SiemensIndexScan-" + NativeIndexWindows.Hash(Encoding.UTF8.GetBytes(fence.Root.ToUpperInvariant())));
                bool owned; try { owned = mutex.WaitOne(0); } catch (AbandonedMutexException) { owned = true; }
                if (!owned) { outcome = "coalesced"; Volatile.Write(ref last, "coalesced-peer-scan"); return false; }
                try {
                    stopping.ThrowIfCancellationRequested(); trace.Phase("headroom");
                    if (Needed(Ids(fence.Root).Length, reserve) == 0) { outcome = "headroom-satisfied"; Volatile.Write(ref last, outcome); return false; }
                    string result = Automatic(fence, reserve, legacyNames, legacyCoverage, trace, stopping, attempt);
                    outcome = result.StartsWith("retained-blocked:", StringComparison.Ordinal) ? "blocked" : result == "headroom-satisfied" ? result : "applied";
                    Volatile.Write(ref last, result);
                    return !attempt.WritesStarted && result.StartsWith("retained-blocked:legacy-or-unverifiable-writer:", StringComparison.Ordinal);
                } finally { mutex.ReleaseMutex(); }
            } catch (Exception ex) {
                failure = ex; attempt.WriteFailed = attempt.WritesStarted;
                Volatile.Write(ref last, "retained-refused:" + ex.GetType().Name);
                return Retryable(attempt, ex, stopping);
            } finally { trace.Finish(outcome, failure); }
        }
    }
}
