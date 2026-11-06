using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using System.Xml;
using SiemensMCPServer.Analysis;
using SiemensMCPServer.Extensions;
using SiemensMCPServer.Mcp;

namespace SiemensMCPServer.Middleware;

internal static partial class Cli
{
    private const string BundleOperation = "hmi_prepare_classic_export_bundle";
    private const string ReferencesOperation = "analyze-hmi-export-directory";
    private const string WorkbookOperation = "project-text-workbook";
    private const int EngineeringInputLimit = 16 * 1024 * 1024;
    private static readonly JsonSerializerOptions RequestJson = new(JsonSerializerDefaults.Web) {
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    private static readonly (string Module, ExtensionOperation Operation)[] Features =
        (from module in new[] { "comfort", "unified", "plc", "project" }
         from operation in FeatureOperations.Describe(module)
         select (module, operation)).ToArray();

    private sealed record BundleRequest(string SourceDirectory, string[] Categories, ClassicFolderName[] FolderNames,
        bool RepairXmlDeclaration = false, string TargetVersion = "V15.1", string[]? SelectedTextLists = null);

    private static readonly (string Name, Type Request, string Description)[] FileCommands = {
        (BundleOperation, typeof(BundleRequest), "Prepare and validate a Classic export bundle and retain the original SiemensMCPServer receipt."),
        (ReferencesOperation, typeof(HmiAnalysisFileRequest), "Analyze saved Classic exports and controller declarations, validate bindings, and produce impact evidence."),
        (WorkbookOperation, typeof(ProjectTranslationFileRequest), "Read a saved project text workbook or produce a reviewed translation candidate in a new directory.")
    };

    private static bool EngineeringCommand(string command) => command is "invoke" or "native-job" or "native-status";

    private static object Catalog()
    {
        var native = NativeCatalog();
        return new {
            schemaVersion = 2, version = Version,
            operations = Operations.Select(op => new { op.Name, usage = op.Name + " " + op.Usage, op.Effect }),
            fileCommands = FileCommands.Select(op => new { op.Name, op.Description, requiresArtifactRoot = true }),
            fileOperations = Features.Where(x => x.Operation.Route == "local").Select(x => new { name = x.Module + "/" + x.Operation.Name, x.Operation.Description }),
            nativeFeatureOperations = Features.Where(x => x.Operation.Route is not ("local" or "internal" or "internalText"))
                .Select(x => new { name = x.Module + "/" + x.Operation.Name, x.Operation.Description,
                    operation = x.Operation.Preview ? "tia_preview_extension" : "tia_read_extension" }),
            nativeOperations = native,
            nativeAvailable = native.Count > 0
        };
    }

    private static bool EngineeringHelp(string name)
    {
        var file = FileCommands.FirstOrDefault(x => x.Name == name);
        if (file.Name != null) {
            Console.WriteLine(Serialize(new { name, file.Description, usage = $"invoke {name} --request <absolute.json> --artifact-root <absolute directory>",
                inputSchema = RequestJson.GetJsonSchemaAsNode(file.Request, new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true }) }));
            return true;
        }
        var feature = Features.FirstOrDefault(x => x.Module + "/" + x.Operation.Name == name);
        if (feature.Operation != null) {
            var op = feature.Operation;
            string route = op.Route == "local" ? "invoke" : op.Preview ? "tia_preview_extension" : "tia_read_extension";
            Console.WriteLine(Serialize(new { name, op.Description, op.Route, op.Preview, op.SnapshotKind, op.InputSchema,
                dispatch = op.Route is "internal" or "internalText" ? "Use the dedicated native text-list operation." : route }));
            return true;
        }
        if (name is "native-job" or "native-status") {
            Console.WriteLine(Serialize(NativeHelp(name)));
            return true;
        }
        foreach (var catalog in NativeCatalog().Values)
            foreach (var operation in catalog.EnumerateArray())
                if (operation.GetProperty("name").GetString() == name) {
                    Console.WriteLine(operation.GetRawText());
                    return true;
                }
        return false;
    }

    private static int RunEngineering(string[] args)
    {
        try {
            if (args[0] != "invoke") return RunNative(args);
            if (args.Length < 4) throw new ArgumentException("Use invoke <operation> --request <absolute JSON file>. Run help <operation>.");
            var options = Options(args, 2, "--request", "--artifact-root", "--timeout-seconds");
            string request = AbsolutePath(Required(options, "--request"), ".json");
            var file = FileCommands.FirstOrDefault(x => x.Name == args[1]);
            var feature = Features.FirstOrDefault(x => x.Operation.Route == "local" && x.Module + "/" + x.Operation.Name == args[1]);
            if (file.Name == null && feature.Operation == null) throw new ArgumentException("Unknown file-only operation. Run list.");
            if (file.Name == null && options.ContainsKey("--artifact-root")) throw new ArgumentException("This operation returns its result on stdout.");
            string? artifactRoot = file.Name == null ? null : AbsolutePath(Required(options, "--artifact-root"));
            int seconds = Seconds(options, 30, 300);
            var job = WindowsJob.Enter(1, 768);
            using var stopping = new CancellationTokenSource();
            ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stopping.Cancel(); };
            Console.CancelKeyPress += cancel;
            using var watchdog = new Timer(_ => Environment.Exit(124), null, TimeSpan.FromSeconds(seconds + 2), Timeout.InfiniteTimeSpan);
            try {
                var result = Task.Run(() => ExecuteFile(args[1], feature, request, artifactRoot));
                Console.WriteLine(result.WaitAsync(TimeSpan.FromSeconds(seconds), stopping.Token).GetAwaiter().GetResult());
                job.VerifyNoChildren();
                return 0;
            }
            finally { Console.CancelKeyPress -= cancel; }
        }
        catch (TimeoutException) { return Stop(124, "deadline", "Deadline reached. Inspect the explicit artifact root before retrying."); }
        catch (OperationCanceledException) { return Stop(130, "cancelled", "Job cancelled. Inspect the explicit artifact root before retrying."); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or JsonException or XmlException
            or UnauthorizedAccessException or Win32Exception or FormatException or OverflowException) {
            return Error(65, "engineering_request", e.GetBaseException().Message);
        }
    }

    private static string ExecuteFile(string name, (string Module, ExtensionOperation Operation) feature, string request, string? artifactRoot)
    {
        using var stream = File.OpenRead(request);
        byte[] bytes = ReadBounded(stream, EngineeringInputLimit);
        using var doc = JsonDocument.Parse(JsonBytes(bytes));
        var input = doc.RootElement;
        ValidateObject(input);
        string? artifacts = artifactRoot == null ? null : Path.Combine(artifactRoot, "siemens-" + Guid.NewGuid().ToString("N"));
        object result = name switch {
            BundleOperation => PrepareBundle(input, artifacts!),
            ReferencesOperation => HmiAnalysisFiles.Run(request, artifacts!),
            WorkbookOperation => ProjectTranslationFiles.Run(request, artifacts!),
            _ => FeatureOperations.Execute(feature.Module, feature.Operation.Name, input)
        };
        string output = Serialize(new { schemaVersion = 1, operation = name, version = Version, status = "ok",
            requestSha256 = Sha256(bytes), artifactDirectory = artifacts, result, nativeOperationsPerformed = false, ownedChildren = 0 });
        if (System.Text.Encoding.UTF8.GetByteCount(output) > EngineeringInputLimit)
            throw new InvalidDataException("Result exceeds 16 MiB. Narrow the requested range or use the artifact files.");
        return output;
    }

    private static object PrepareBundle(JsonElement input, string destination)
    {
        var request = input.Deserialize<BundleRequest>(RequestJson) ?? throw new ArgumentException("Supply a bundle request.");
        if (request.Categories == null || request.FolderNames == null) throw new ArgumentException("Supply categories and folderNames arrays.");
        return ClassicExportBundle.PrepareSelected(AbsolutePath(request.SourceDirectory), destination, request.Categories,
            request.FolderNames, request.RepairXmlDeclaration, request.TargetVersion, request.SelectedTextLists);
    }

    private static Dictionary<string, string> Options(string[] args, int start, params string[] allowed)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = start; i < args.Length; i += 2)
            if (i + 1 >= args.Length || !allowed.Contains(args[i]) || !result.TryAdd(args[i], args[i + 1]))
                throw new ArgumentException("Unexpected or duplicate option. Use help for usage.");
        return result;
    }

    private static string Required(Dictionary<string, string> options, string name) =>
        options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException("Supply " + name + ".");

    private static int Seconds(Dictionary<string, string> options, int fallback, int maximum)
    {
        if (!options.TryGetValue("--timeout-seconds", out string? text)) return fallback;
        if (!int.TryParse(text, out int seconds) || seconds < 1 || seconds > maximum)
            throw new ArgumentException($"Timeout must be between 1 and {maximum} seconds.");
        return seconds;
    }

    private static string AbsolutePath(string? path, string? extension = null)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            !Path.IsPathFullyQualified(path) || path.AsSpan(2).Contains(':') || path.Any(char.IsControl) ||
            (extension != null && !Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Use an absolute local drive path" + (extension == null ? "." : " ending in " + extension + "."));
        string full = Path.GetFullPath(path);
        for (string? current = full; current != null; current = Path.GetDirectoryName(current)) {
            try {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Linked request, source and output paths are unsupported.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return full;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static ReadOnlyMemory<byte> JsonBytes(byte[] bytes) => bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf })
        ? bytes.AsMemory(3) : bytes.AsMemory();

    private static void ValidateObject(JsonElement input)
    {
        if (input.ValueKind != JsonValueKind.Object) throw new ArgumentException("Supply a JSON object.");
        ValidateUniqueKeys(input);
    }

    private static void ValidateUniqueKeys(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object) {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in value.EnumerateObject()) {
                if (!seen.Add(property.Name)) throw new ArgumentException("Duplicate JSON property: " + property.Name);
                ValidateUniqueKeys(property.Value);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) ValidateUniqueKeys(item);
    }
}
