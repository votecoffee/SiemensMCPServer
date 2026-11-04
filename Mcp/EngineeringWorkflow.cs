using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SiemensMCPServer.Mcp
{
    internal interface IEngineeringBackend
    {
        EngineeringSnapshot ReadEngineering(string targetId, string path);
        void ValidateCreation(EngineeringSnapshot state, string type, CreationArgument[] args);
        object ExportEngineering(string targetId, string path, string directory, bool requireComplete);
        object ValidateImport(EngineeringPlan plan);
        object ApplyEngineering(EngineeringPlan plan);
    }
    internal sealed class EngineeringPlan
    {
        public string Action { get; set; } = "";
        public EngineeringSnapshot Before { get; set; } = null!;
        public EngineeringSnapshot? Candidate { get; set; }
        public string NativeType { get; set; } = "";
        public CreationArgument[] Arguments { get; set; } = Array.Empty<CreationArgument>();
        public bool Overwrite { get; set; }
        public string Directory { get; set; } = "";
        public string BaselineHash { get; set; } = "";
        public EngineeringDeletionManifest? DeletionManifest { get; set; }
        public string DeletionManifestSourceSha256 { get; set; } = "";
        public EngineeringDeletionState[] Deletions { get; set; } = Array.Empty<EngineeringDeletionState>();
        public string DeletionReferenceAuditSha256 { get; set; } = "";
        public object? DeletionProjectIdentity { get; set; }
        [JsonIgnore] public bool NativeDispatchEntered { get; set; }
    }
    internal sealed class EngineeringWorkflow
    {
        private readonly IEngineeringBackend backend;
        private readonly string root;
        private readonly PreviewPolicy policy;
        private readonly Dictionary<string, Pending> pending = new Dictionary<string, Pending>();
        public EngineeringWorkflow(IEngineeringBackend backend, string root, Func<SafeguardSettings>? settings = null, Func<DateTime>? utcNow = null) { this.backend = backend; this.root = root; policy = new PreviewPolicy(settings, utcNow); }
        public object Preview(string action, string targetId, string path, string fingerprint, EngineeringEdit[]? edits = null,
            string nativeType = "", CreationArgument[]? arguments = null, string sourceDirectory = "", bool overwrite = false)
        {
            policy.RequireCapacity(pending.Count);
            var before = backend.ReadEngineering(targetId, path);
            if (before.Fingerprint != fingerprint) throw new InvalidOperationException("Object changed; read it again.");
            if (before.Errors.Length != 0) throw new InvalidOperationException("Object inspection is incomplete: " + string.Join("; ", before.Errors));
            var plan = new EngineeringPlan { Action = action, Before = before, NativeType = nativeType, Arguments = arguments ?? Array.Empty<CreationArgument>(), Overwrite = overwrite };
            switch (action)
            {
                case "edit": plan.Candidate = before.Edit(edits!); break;
                case "create": backend.ValidateCreation(before, nativeType, plan.Arguments); break;
                case "delete":
                    if (sourceDirectory.Length == 0) { if (!before.CanDelete) throw new InvalidOperationException("This object cannot be deleted."); }
                    else {
                        plan.DeletionManifest = EngineeringDeletionManifest.Read(sourceDirectory);
                        if (plan.DeletionManifest.HmiId != targetId) throw new InvalidOperationException("Deletion manifest selects a different HMI.");
                        plan.Deletions = plan.DeletionManifest.Objects.Select(target => {
                            if (path.Length != 0 && !target.Path.StartsWith(path + "/", StringComparison.Ordinal) && target.Path != path) throw new InvalidOperationException("Deletion target lies outside the selected subtree.");
                            var state = backend.ReadEngineering(targetId, target.Path); EngineeringDeletionManifest.Match(target, state);
                            return new EngineeringDeletionState { Target = target, Before = state };
                        }).ToArray();
                    }
                    break;
                case "import": if (!before.CanImport) throw new NotSupportedException("This object has no supported native import."); break;
                case "bundle": TransferBundle.Read(sourceDirectory); break;
                case "source": PlcSourceFiles.Read(sourceDirectory); break;
                default: throw new ArgumentException("Unknown engineering action.");
            }
            string id = Guid.NewGuid().ToString("N");
            plan.Directory = Path.Combine(root, id); Directory.CreateDirectory(plan.Directory);
            if (plan.DeletionManifest != null) {
                byte[] source = File.ReadAllBytes(sourceDirectory);
                var recheck = JsonSerializer.Deserialize<EngineeringDeletionManifest>(source, JsonDefaults.Options);
                if (JsonSerializer.Serialize(recheck, JsonDefaults.Options) != JsonSerializer.Serialize(plan.DeletionManifest, JsonDefaults.Options)) throw new InvalidOperationException("Deletion manifest changed during preview.");
                File.WriteAllBytes(Path.Combine(plan.Directory, "deletion-manifest.json"), source); plan.DeletionManifestSourceSha256 = TextListDocument.Hash(source);
            }
            object? importOperations = null;
            if (HasFiles(action))
            {
                TransferFiles.Copy(sourceDirectory, Path.Combine(plan.Directory, "candidate-files"));
                importOperations = backend.ValidateImport(plan);
                backend.ExportEngineering(targetId, path, Path.Combine(plan.Directory, "before-export"), requireComplete: true);
                plan.BaselineHash = TransferFiles.SemanticHash(Path.Combine(plan.Directory, "before-export"));
            }
            if (action == "delete")
            {
                plan.DeletionProjectIdentity = (backend as IEngineeringDeletionAudit)?.DeletionProjectIdentity(targetId);
                if (plan.Deletions.Length == 0) {
                    backend.ExportEngineering(targetId, path, Path.Combine(plan.Directory, "before-export"), requireComplete: true);
                    plan.BaselineHash = TransferFiles.SemanticHash(Path.Combine(plan.Directory, "before-export"));
                } else for (int n = 0; n < plan.Deletions.Length; n++) {
                    string folder = Path.Combine(plan.Directory, "before-export", n.ToString("D3"));
                    backend.ExportEngineering(targetId, plan.Deletions[n].Target.Path, folder, requireComplete: true);
                    plan.Deletions[n].BaselineHash = TransferFiles.SemanticHash(folder);
                }
                object audit = backend is IEngineeringDeletionAudit source ? source.AuditDeletionReferences(targetId, plan.Deletions.Length == 0 ? new[] { before } : plan.Deletions.Select(d => d.Before).ToArray(), Path.Combine(plan.Directory, "reference-export"))
                    : new { scope = "Reference audit unavailable from this backend; no assertion of reference absence.", unresolved = "Dynamic, scripted and PLC-driven navigation." };
                byte[] auditBytes = JsonSerializer.SerializeToUtf8Bytes(audit, JsonDefaults.Options);
                File.WriteAllBytes(Path.Combine(plan.Directory, "deletion-references.json"), auditBytes); plan.DeletionReferenceAuditSha256 = TextListDocument.Hash(auditBytes);
            }
            // Exact plan bytes and the staged file inventory are bound together. Apply uses the in-memory plan.
            string json = JsonSerializer.Serialize(plan, JsonDefaults.Options);
            File.WriteAllText(Path.Combine(plan.Directory, "candidate.json"), json, new UTF8Encoding(false));
            var files = HasFiles(action) ? TransferFiles.Inventory(Path.Combine(plan.Directory, "candidate-files")) : Array.Empty<TransferFile>();
            string hash = TextListDocument.Hash(json + "\n" + TransferFiles.Hash(files));
            var item = new Pending { Plan = plan, Hash = hash, Created = policy.Now, Expires = policy.Expires };
            var report = new { planId = id, action, targetId, path, candidateSha256 = hash, beforeFingerprint = before.Fingerprint,
                changes = edits, nativeType, arguments = plan.Arguments, overwrite, files, importOperations, artifactDirectory = plan.Directory,
                deletions = action == "delete" ? (object)plan.Deletions : null,
                deletionProject = action == "delete" ? plan.DeletionProjectIdentity : null,
                deletionManifestSourceSha256 = action == "delete" ? plan.DeletionManifestSourceSha256 : null,
                targetNativeType = before.NativeType,
                deletionReferenceAuditSha256 = action == "delete" ? plan.DeletionReferenceAuditSha256 : null,
                restoration = action == "delete" ? "Apply requires Archive permission and an unmodified saved project, then creates a native project archive before deletion. XML/JSON exports alone may omit browser/camera controls and are not a complete restoration backup." : null,
                referenceScope = action == "delete" ? "Inspect the native deletion-reference report. Static exported references are candidates; scripts, runtime values and PLC-driven navigation can remain unresolved. Omitted XML never means deletion." : null,
                nativeImportScope = action == "source" ? "Offline native source generation. May replace the blocks declared in the reviewed source; retains the external source in the project."
                    : HasFiles(action) ? "Native resource import. Unified directory imports can replace the entire exported composition. Review all candidate files and native scope." : null,
                expiresUtc = item.Expires, projectSaved = false, nativeWriteAcceptance = "pending" };
            File.WriteAllText(Path.Combine(plan.Directory, "preview.json"), JsonSerializer.Serialize(report, JsonDefaults.Options), new UTF8Encoding(false));
            pending.Add(id, item); return report;
        }
        public object Apply(string id, string hash)
        {
            if (!pending.TryGetValue(id, out var item)) throw new InvalidOperationException("Unknown or already attempted engineering plan.");
            if (policy.Expired(item.Created, item.Expires)) { pending.Remove(id); throw new InvalidOperationException("Preview expired."); }
            var plan = item.Plan;
            var guards = policy.Current;
            if (!guards.AllowApply) throw new InvalidOperationException("Apply is disabled in Safeguards.");
            if (plan.Action == "delete" && !guards.AllowDelete) throw new InvalidOperationException("Delete is disabled in Safeguards.");
            if (plan.Action == "delete" && !guards.AllowArchive) throw new InvalidOperationException("A native restoration archive is required; Archive is disabled in Safeguards.");
            if (plan.Action == "delete" && (TextListDocument.Hash(File.ReadAllBytes(Path.Combine(plan.Directory, "deletion-references.json"))) != plan.DeletionReferenceAuditSha256
                || plan.DeletionManifest != null && TextListDocument.Hash(File.ReadAllBytes(Path.Combine(plan.Directory, "deletion-manifest.json"))) != plan.DeletionManifestSourceSha256)) throw new InvalidOperationException("Reviewed deletion evidence changed; preview again.");
            if (plan.Overwrite && !guards.AllowOverwrite) throw new InvalidOperationException("Overwrite is disabled in Safeguards.");
            if (plan.Action == "source" && PlcSourceFiles.Read(Path.Combine(plan.Directory, "candidate-files")).AllowBlockReplacement && !guards.AllowSourceReplacement)
                throw new InvalidOperationException("PLC source block replacement is disabled in Safeguards.");
            string json = File.ReadAllText(Path.Combine(plan.Directory, "candidate.json"), Encoding.UTF8);
            var files = HasFiles(plan.Action) ? TransferFiles.Inventory(Path.Combine(plan.Directory, "candidate-files")) : Array.Empty<TransferFile>();
            if (hash != item.Hash || TextListDocument.Hash(json + "\n" + TransferFiles.Hash(files)) != hash
                || TextListDocument.Hash(File.ReadAllBytes(Path.Combine(plan.Directory, "candidate.json"))) != TextListDocument.Hash(JsonSerializer.Serialize(plan, JsonDefaults.Options)))
                throw new InvalidOperationException("Plan or staged files changed; preview again.");
            pending.Remove(id);
            string log = Path.Combine(plan.Directory, "apply.json");
            File.WriteAllText(log, "{\"state\":\"started\",\"projectSaved\":false}", new UTF8Encoding(false));
            try
            {
                object nativeResult = backend.ApplyEngineering(plan);
                var result = new { planId = id, state = "applied", nativeResult, projectSaved = false, compileRequired = true, artifactDirectory = plan.Directory };
                File.WriteAllText(log, JsonSerializer.Serialize(result, JsonDefaults.Options), new UTF8Encoding(false)); return result;
            }
            catch (Exception ex)
            {
                File.WriteAllText(log, JsonSerializer.Serialize(new { state = plan.NativeDispatchEntered ? "native-outcome-needs-inspection" : "not-dispatched", error = ex.GetBaseException().Message, nativeDispatchEntered = plan.NativeDispatchEntered, attachmentInvalidated = NativeHandleFailure.InvalidatesAttachment(ex), projectSaved = false, inspectCurrentTargetBeforeRetry = true, retryAllowed = false }, JsonDefaults.Options), new UTF8Encoding(false)); throw;
            }
        }
        private sealed class Pending { public EngineeringPlan Plan = null!; public string Hash = ""; public DateTime Created, Expires; }
        private static bool HasFiles(string action) => action == "import" || action == "bundle" || action == "source";
    }
}
