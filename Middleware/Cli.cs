using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace SiemensMCPServer.Middleware;

internal static partial class Cli
{
    private const string InspectOperation = "inspect-export";
    private const string PreviewOperation = "preview-translation";
    private const string WriteOperation = "write-translation-copy";
    private const string NativePlanOperation = "plan-native-copy";
    private const int InputLimit = 4 * 1024 * 1024;
    private const int OutputLimit = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string Version = AppRelease.Identity(typeof(Cli).Assembly);
    private static readonly (string Name, string Usage, string Effect)[] Operations = {
        (InspectOperation, "--input <.xml> [--offset 0..1000000] [--limit 1..100]", "read_saved_file"),
        (PreviewOperation, "--input <.xml> --expected-sha256 <hash> --edits <.json>", "review_only"),
        (WriteOperation, "--input <.xml> --expected-sha256 <hash> --edits <.json> --expected-candidate-sha256 <hash> --output <new .xml>", "create_review_copy"),
        (NativePlanOperation, "--input <.zap15_1> --expected-sha256 <hash> --copy-root <new folder> --hmi <name> --text-list <name>", "plan_only")
    };
    private sealed record Request(string Operation, string Input, int Offset, int Limit, int Timeout,
        string? Expected = null, string? Edits = null, string? Candidate = null, string? Output = null, string? Hmi = null, string? TextList = null);

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args is ["--help"] or ["help"]) {
            Console.WriteLine($"Siemens middleware {Version}\nlist\n" + string.Join("\n", Operations.Select(op => op.Name + " " + op.Usage)) +
                "\ninvoke <operation> --request <absolute JSON file>\nnative-job --request <absolute JSON file> --expected-sha256 <hash>\nnative-status --job-id <id>\nRun list for available operations and help <operation> for its request schema.");
            return 0;
        }
        if (args is ["--version"]) { Console.WriteLine(Version); return 0; }
        if (args is ["help", var name]) {
            if (EngineeringHelp(name)) return 0;
            var operation = Operations.FirstOrDefault(op => op.Name == name);
            if (operation.Name == null) return Error(64, "usage", "Unknown operation. Run list.");
            Console.WriteLine(operation.Name + " " + operation.Usage + " [--timeout-seconds 1..60]");
            return 0;
        }
        if (args is ["list"]) {
            Console.WriteLine(Serialize(Catalog()));
            return 0;
        }
        if (EngineeringCommand(args[0])) return RunEngineering(args);
        Request request;
        try { request = Parse(args); }
        catch (ArgumentException e) { return Error(64, "usage", e.Message); }
        try { return Run(request); }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException) {
            return Error(70, "execution_unavailable", e.Message);
        }
    }

    private static Request Parse(string[] args)
    {
        string operation = args[0];
        string[] allowed = operation switch {
            InspectOperation => new[] { "--offset", "--limit" },
            PreviewOperation => new[] { "--expected-sha256", "--edits" },
            WriteOperation => new[] { "--expected-sha256", "--edits", "--expected-candidate-sha256", "--output" },
            NativePlanOperation => new[] { "--expected-sha256", "--copy-root", "--hmi", "--text-list" },
            _ => throw new ArgumentException("Unknown operation. Run list.")
        };
        if (args.Length % 2 == 0) throw new ArgumentException("Supply a value for each option. Run help " + operation + ".");
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 1; i < args.Length; i += 2) {
            string key = args[i];
            if ((key is not ("--input" or "--timeout-seconds") && !allowed.Contains(key)) || !options.TryAdd(key, args[i + 1]))
                throw new ArgumentException("Unexpected or duplicate option. Run help " + operation + ".");
        }
        string Required(string name) => options.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value : throw new ArgumentException("Supply " + name + ".");
        string PathOption(string name, string? extension) {
            string path = Required(name);
            if (!Path.IsPathFullyQualified(path) || path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
                path.AsSpan(2).Contains(':') || (extension != null && !Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException(name + " requires a fully qualified Windows drive path" + (extension == null ? "." : " ending in " + extension + "."));
            return Path.GetFullPath(path);
        }
        string HashOption(string name) {
            string value = Required(name);
            if (value.Length != 64 || value.Any(c => !Uri.IsHexDigit(c))) throw new ArgumentException(name + " requires a SHA-256 digest.");
            return value.ToLowerInvariant();
        }
        int Number(string name, int fallback, int minimum, int maximum) {
            if (!options.TryGetValue(name, out var raw)) return fallback;
            if (!int.TryParse(raw, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value) || value < minimum || value > maximum)
                throw new ArgumentException($"{name} must be an integer between {minimum} and {maximum}.");
            return value;
        }
        var request = new Request(operation, PathOption("--input", operation == NativePlanOperation ? ".zap15_1" : ".xml"),
            Number("--offset", 0, 0, 1000000), Number("--limit", 25, 1, 100), Number("--timeout-seconds", 30, 1, 60));
        if (operation == InspectOperation) return request;
        request = request with { Expected = HashOption("--expected-sha256") };
        if (operation == NativePlanOperation) return request with { Output = PathOption("--copy-root", null), Hmi = Required("--hmi"), TextList = Required("--text-list") };
        request = request with { Edits = PathOption("--edits", ".json") };
        return operation == WriteOperation ? request with { Candidate = HashOption("--expected-candidate-sha256"), Output = PathOption("--output", ".xml") } : request;
    }

    private static int Run(Request request)
    {
        var job = WindowsJob.Enter(1, 512);
        using var stopping = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stopping.Cancel(); };
        Console.CancelKeyPress += cancel;
        using var watchdog = new Timer(_ => Environment.Exit(124), null, TimeSpan.FromSeconds(request.Timeout + 2), Timeout.InfiniteTimeSpan);
        try {
            // An offline parser or filesystem read can be stuck in a synchronous call.
            var analysis = Task.Run(() => request.Operation switch {
                InspectOperation => Inspect(request),
                NativePlanOperation => PlanNativeCopy(request, stopping.Token),
                _ => Translate(request, stopping.Token)
            });
            string output = analysis.WaitAsync(TimeSpan.FromSeconds(request.Timeout), stopping.Token).GetAwaiter().GetResult();
            job.VerifyNoChildren();
            Console.WriteLine(output);
            return 0;
        }
        catch (TimeoutException) { stopping.Cancel(); return Stop(124, "deadline", "The job reached its deadline. Inspect any requested output before another attempt."); }
        catch (OperationCanceledException) { return Stop(130, "cancelled", "The job was cancelled. Inspect any requested output before another attempt."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or JsonException or ArgumentException or InvalidOperationException or InvalidDataException) {
            job.VerifyNoChildren();
            return Error(65, "invalid_export", e.Message);
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static string Inspect(Request request)
    {
        using var file = File.OpenRead(request.Input);
        byte[] bytes = ReadBounded(file, InputLimit);
        var document = ParseExport(bytes);
        var values = document.Read();
        return BoundOutput(new {
            schemaVersion = 1, operation = InspectOperation, status = "ok",
            input = new { path = request.Input, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() },
            result = new { format = "wincc-classic-text-list", document.Name, semanticFingerprint = document.Fingerprint,
                translations = values.Length, cultures = values.Select(v => v.Culture).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray(),
                offset = request.Offset, limit = request.Limit, rows = values.Skip(request.Offset).Take(request.Limit).Select(v => new { v.Entry, v.Culture, v.Text }) },
            nativeOperationsPerformed = false, ownedChildren = 0
        });
    }

    private static string Serialize(object value) => JsonSerializer.Serialize(value, Json);
    private static string BoundOutput(object value)
    {
        var output = Serialize(value);
        if (Encoding.UTF8.GetByteCount(output) > OutputLimit) throw new InvalidDataException("Result exceeds 1 MiB. Request a smaller page or edit set.");
        return output;
    }
    private static int Error(int code, string error, string message)
    {
        if (message.Length > 2048) message = message[..2048];
        Console.Error.WriteLine(message);
        Console.WriteLine(Serialize(new { schemaVersion = 1, status = "error", error, message, exitCode = code, nativeOperationsPerformed = false }));
        return code;
    }
    private static int Stop(int code, string error, string message)
    {
        // Bound the final output attempt if the caller stopped draining its pipes.
        using var watchdog = new Timer(_ => Environment.Exit(code), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
        Error(code, error, message);
        Environment.Exit(code);
        return code;
    }
}
