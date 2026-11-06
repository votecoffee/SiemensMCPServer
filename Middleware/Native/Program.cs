using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Middleware
{
    internal static class Program
    {
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        private static readonly HashSet<string> Omitted = new HashSet<string>(StringComparer.Ordinal) {
            "tia_list_extensions", "tia_reload_extensions", "tia_select_version",
            "tia_attach", "tia_detach", "hmi_prepare_classic_export_bundle"
        };
        private static readonly HashSet<string> Discovery = new HashSet<string>(StringComparer.Ordinal) {
            "tia_list_versions", "tia_list_processes", "tia_get_api_capabilities", "tia_get_status"
        };
        private static readonly HashSet<string> ExplicitWrites = new HashSet<string>(StringComparer.Ordinal) {
            "hmi_compile", "plc_compile", "tia_save_project", "tia_archive_project", "tia_reopen_project"
        };
        private static readonly Dictionary<string, string[]> PreviewFamilies = new Dictionary<string, string[]>(StringComparer.Ordinal) {
            ["tia_apply_extension_plan"] = new[] { "tia_preview_extension" },
            ["hmi_apply_unified_edits"] = new[] { "hmi_preview_unified_edits" },
            ["hmi_apply_text_edits"] = new[] { "hmi_preview_text_edits", "hmi_preview_classic_text_list_changes" },
            ["hmi_apply_object_plan"] = new[] { "hmi_preview_object_edits", "hmi_preview_create_object", "hmi_preview_delete_object", "hmi_preview_import", "hmi_preview_import_bundle" },
            ["hmi_apply_classic_xml_edits"] = new[] { "hmi_preview_classic_xml_edits", "hmi_preview_classic_behavior_changes" },
            ["plc_apply_object_plan"] = new[] { "plc_preview_object_edits", "plc_preview_create_object", "plc_preview_delete_object",
                "plc_preview_import", "plc_preview_xml_import", "plc_preview_import_bundle", "plc_preview_generate_source" }
        };
        private static readonly Dictionary<string, MethodInfo> Methods = typeof(McpTools).GetMethods()
            .Select(method => new { Method = method, Name = method.GetCustomAttribute<McpServerToolAttribute>()?.Name })
            .Where(x => x.Name != null && !Omitted.Contains(x.Name))
            .ToDictionary(x => x.Name!, x => x.Method, StringComparer.Ordinal);
        private static readonly IProgress<ProgressNotificationValue> Progress = new NullProgress();

        private sealed class NullProgress : IProgress<ProgressNotificationValue>
        {
            public void Report(ProgressNotificationValue value) { }
        }

        private static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--catalog") {
                WriteNew(args[1], Methods.OrderBy(x => x.Key, StringComparer.Ordinal).Select(Describe).ToArray());
                return 0;
            }
            if (args.Length != 4 || (args[3] != "true" && args[3] != "false")) return 64;
            string directory = Path.GetDirectoryName(args[0])!;
            if (!File.Exists(Path.Combine(directory, "admission.json"))) return 64;
            bool cleanup = false;
            bool writeUncertain = false;
            string? failure = null;
            string? cleanupError = null;
            var completed = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            OpennessRuntime? runtime = null;
            try {
                var safeguards = new SafeguardStore();
                var settings = safeguards.Current();
                OwnedWorkerJob.Install(Math.Min(9, settings.MaxProcessTreeSize), Math.Min(1280, settings.MaxOwnedJobMemoryMiB));
                var bytes = File.ReadAllBytes(args[0]);
                using var algorithm = SHA256.Create();
                string hash = BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
                if (hash != args[1]) throw new InvalidDataException("Staged request bytes changed.");
                var content = bytes.AsSpan();
                if (content.Length >= 3 && content[0] == 0xef && content[1] == 0xbb && content[2] == 0xbf) content = content.Slice(3);
                var request = JsonSerializer.Deserialize<NativeRequest>(content, Json) ?? throw new ArgumentException("Missing request.");
                if (request.Version != args[2]) throw new ArgumentException("Worker version does not match the request.");
                bool allowWrites = args[3] == "true";
                var prepared = Prepare(request, allowWrites);
                if (!TiaPortalAssemblyResolver.GetCompatibleEngineeringVersions().Contains(request.Version, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Requested TIA version does not provide the Siemens Openness API this worker requires.");

                ResourceOwnership.Initialize(settings.MaxOwnedResources);
                runtime = new OpennessRuntime(request.Version, Path.Combine(directory, "artifacts"), allowWrites,
                    Path.Combine(directory, "extension-override-disabled"), safeguards: safeguards);
                var operations = new McpTools(runtime);
                if (request.ProcessId.HasValue) {
                    WriteNew(Path.Combine(directory, "attaching.json"), new { request.ProcessId, request.ExpectedProjectPath });
                    Result(operations.Attach(request.ProcessId.Value, request.ExpectedProjectPath!, Progress, CancellationToken.None));
                }
                for (int i = 0; i < prepared.Length; i++) {
                    var step = request.Steps[i];
                    var invocation = prepared[i];
                    if (step.PreviewStep != null) {
                        var preview = completed[step.PreviewStep];
                        string approved = step.Arguments.GetProperty("candidateSha256").GetString()!;
                        if (!preview.TryGetProperty("candidateSha256", out var candidate) ||
                            !string.Equals(candidate.GetString(), approved, StringComparison.Ordinal))
                            throw new InvalidOperationException("Fresh preview does not match the approved candidate. Review the retained preview again.");
                        int planIndex = Array.FindIndex(invocation.Method.GetParameters(), p => p.Name == "planId");
                        invocation.Arguments[planIndex] = preview.GetProperty("planId").GetString()!;
                    }
                    string evidence = Path.Combine(directory, "step-" + (i + 1).ToString("D2", CultureInfo.InvariantCulture));
                    WriteNew(evidence + "-dispatch.json", new { step.Id, step.Operation, step.PreviewStep, guardedWrite = invocation.Writes });
                    writeUncertain = invocation.Writes;
                    var result = Result((Task<CallToolResult>)invocation.Method.Invoke(operations, invocation.Arguments)!);
                    WriteNew(evidence + "-result.json", result);
                    completed.Add(step.Id, result);
                    writeUncertain = false;
                }
            }
            catch (Exception error) { failure = error.GetBaseException().Message; }
            finally {
                try {
                    if (runtime != null) {
                        try { runtime.Detach(CancellationToken.None).GetAwaiter().GetResult(); }
                        finally { runtime.Dispose(); }
                    }
                    cleanup = true;
                }
                catch (Exception error) { cleanupError = error.GetBaseException().Message; }
            }
            WriteNew(Path.Combine(directory, "worker-result.json"), new {
                cleanupConfirmed = cleanup, writeOutcomeUncertain = writeUncertain, failure, cleanupError, completedSteps = completed.Keys.ToArray()
            });
            return failure == null && cleanup ? 0 : 65;
        }

        private static (MethodInfo Method, object?[] Arguments, bool Writes)[] Prepare(NativeRequest request, bool allowWrites)
        {
            if (request.Steps == null || request.Steps.Length < 1 || request.Steps.Length > 32)
                throw new ArgumentException("Supply 1 to 32 ordered steps.");
            if ((request.ProcessId == null) != (request.ExpectedProjectPath == null) || request.ProcessId is <= 0)
                throw new ArgumentException("An attachment requires both an exact project path and a positive process ID.");
            var result = new (MethodInfo, object?[], bool)[request.Steps.Length];
            var seen = new Dictionary<string, string>(StringComparer.Ordinal);
            var usedPreviews = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < request.Steps.Length; i++) {
                var step = request.Steps[i];
                if (step == null || string.IsNullOrWhiteSpace(step.Id) || step.Id.Length > 64 || step.Id.Any(char.IsControl) || seen.ContainsKey(step.Id))
                    throw new ArgumentException("Each step needs a unique ID of up to 64 characters.");
                if (step.Operation == null || !Methods.TryGetValue(step.Operation, out var method))
                    throw new ArgumentException("Unknown native operation " + step.Operation);
                if (request.ProcessId == null && !Discovery.Contains(step.Operation))
                    throw new ArgumentException("Operation requires an explicit attached project: " + step.Operation);
                if (step.Arguments.ValueKind != JsonValueKind.Object) throw new ArgumentException("Step arguments must be a JSON object.");
                bool apply = PreviewFamilies.TryGetValue(step.Operation, out var family);
                bool writes = apply || ExplicitWrites.Contains(step.Operation);
                if (writes && !allowWrites) throw new ArgumentException("Guarded operation requires --allow-writes true: " + step.Operation);
                if (apply) {
                    if (step.PreviewStep == null || !seen.TryGetValue(step.PreviewStep, out var previous) ||
                        !family!.Contains(previous) || !usedPreviews.Add(step.PreviewStep))
                        throw new ArgumentException("An apply must reference a preceding unused preview of the same operation family.");
                    if (!step.Arguments.TryGetProperty("candidateSha256", out var candidate) ||
                        candidate.ValueKind != JsonValueKind.String || !IsHash(candidate.GetString()))
                        throw new ArgumentException("Supply the lowercase SHA-256 approved from a separate preview run.");
                }
                else if (step.PreviewStep != null) throw new ArgumentException("previewStep is for apply operations.");

                var parameters = method.GetParameters();
                var allowed = new HashSet<string>(Parameters(method).Where(p => !apply || p.Name != "planId").Select(p => p.Name!), StringComparer.Ordinal);
                foreach (var property in step.Arguments.EnumerateObject())
                    if (!allowed.Remove(property.Name)) throw new ArgumentException("Unexpected or duplicate argument: " + property.Name);
                var arguments = new object?[parameters.Length];
                for (int p = 0; p < parameters.Length; p++) {
                    var parameter = parameters[p];
                    if (parameter.ParameterType == typeof(IProgress<ProgressNotificationValue>)) arguments[p] = Progress;
                    else if (parameter.ParameterType == typeof(CancellationToken)) arguments[p] = CancellationToken.None;
                    else if (apply && parameter.Name == "planId") continue;
                    else if (step.Arguments.TryGetProperty(parameter.Name!, out var value)) {
                        if (value.ValueKind == JsonValueKind.Null && !parameter.IsOptional) throw new ArgumentException("Null argument: " + parameter.Name);
                        arguments[p] = value.Deserialize(parameter.ParameterType, Json);
                    }
                    else if (parameter.HasDefaultValue) arguments[p] = parameter.DefaultValue;
                    else throw new ArgumentException("Missing argument: " + parameter.Name);
                }
                result[i] = (method, arguments, writes);
                seen.Add(step.Id, step.Operation);
            }
            return result;
        }

        private static bool IsHash(string? value) => value != null && value.Length == 64 &&
            value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        private static IEnumerable<ParameterInfo> Parameters(MethodInfo method) => method.GetParameters()
            .Where(p => p.ParameterType != typeof(IProgress<ProgressNotificationValue>) && p.ParameterType != typeof(CancellationToken));

        private static object Describe(KeyValuePair<string, MethodInfo> operation)
        {
            bool apply = PreviewFamilies.TryGetValue(operation.Key, out var family);
            var properties = new JsonObject();
            var required = new List<string>();
            foreach (var p in Parameters(operation.Value).Where(p => !apply || p.Name != "planId")) {
                var type = Json.GetJsonSchemaAsNode(p.ParameterType);
                var field = type as JsonObject ?? new JsonObject { ["allOf"] = new JsonArray(type) };
                var description = p.GetCustomAttribute<DescriptionAttribute>()?.Description;
                if (description != null) field["description"] = description;
                if (p.HasDefaultValue) field["default"] = JsonSerializer.SerializeToNode(p.DefaultValue, Json);
                else required.Add(p.Name!);
                properties.Add(p.Name!, field);
            }
            return new { name = operation.Key, description = operation.Value.GetCustomAttribute<DescriptionAttribute>()?.Description,
                requiresProject = !Discovery.Contains(operation.Key), requiresWritePermission = apply || ExplicitWrites.Contains(operation.Key),
                previewOperations = family, inputSchema = new { type = "object", properties, required, additionalProperties = false } };
        }

        private static JsonElement Result(Task<CallToolResult> task)
        {
            var result = task.GetAwaiter().GetResult();
            if (result.IsError == true)
                throw new InvalidOperationException(result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "Native operation failed.");
            return result.StructuredContent!.Value.GetProperty("result").Clone();
        }

        private static void WriteNew(string path, object value)
        {
            var bytes = Utf8.GetBytes(JsonSerializer.Serialize(value, Json));
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
    }
}
