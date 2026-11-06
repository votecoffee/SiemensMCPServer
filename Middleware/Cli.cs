using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace SiemensMCPServer.Middleware;

internal static class Cli
{
    internal const string MutexName = @"Local\OpenAIEngineeringMiddleware.Job.v1";
    private const string Operation = "inspect-export";
    private const int InputLimit = 4 * 1024 * 1024;
    private const int OutputLimit = 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const string Usage = "inspect-export --input <absolute .xml path> [--offset 0..1000000] [--limit 1..100] [--timeout-seconds 1..60]";
    private sealed record Request(string Input, int Offset, int Limit, int Timeout);

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args is ["--help"] or ["help"] or ["help", Operation]) {
            Console.WriteLine($"Siemens middleware {AppRelease.DisplayVersion}\nlist\n{Usage}\nReads a saved WinCC Comfort/Advanced text-list export. Default deadline is 30 seconds.");
            return 0;
        }
        if (args is ["list"]) {
            Console.WriteLine(Serialize(new { schemaVersion = 1, operations = new[] { new { name = Operation, usage = Usage, effect = "read_saved_file" } }, nativeAvailable = false }));
            return 0;
        }
        Request request;
        try { request = Parse(args); }
        catch (ArgumentException e) { return Error(64, "usage", e.Message); }
        try {
            using var admission = new Mutex(false, MutexName);
            bool acquired;
            try { acquired = admission.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; } // This release has only process-owned offline reads.
            if (!acquired) return Error(75, "busy", "Another engineering middleware job is active in this Windows session.");
            try { return Run(request); }
            finally { admission.ReleaseMutex(); }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException) {
            return Error(70, "execution_unavailable", e.Message);
        }
    }

    private static Request Parse(string[] args)
    {
        if (args[0] != Operation || args.Length % 2 == 0) throw new ArgumentException(Usage);
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 1; i < args.Length; i += 2) {
            string key = args[i];
            if (key is not ("--input" or "--offset" or "--limit" or "--timeout-seconds") || !options.TryAdd(key, args[i + 1]))
                throw new ArgumentException("Unexpected or duplicate option. " + Usage);
        }
        if (!options.TryGetValue("--input", out string? input) || !Path.IsPathFullyQualified(input) || input.Length < 4 ||
            !char.IsAsciiLetter(input[0]) || input[1] != ':' || input.AsSpan(2).Contains(':') ||
            !Path.GetExtension(input).Equals(".xml", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Supply a fully qualified Windows drive path to a saved .xml export.");
        int Number(string name, int fallback, int minimum, int maximum) {
            if (!options.TryGetValue(name, out var raw)) return fallback;
            if (!int.TryParse(raw, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int value) || value < minimum || value > maximum)
                throw new ArgumentException($"{name} must be an integer between {minimum} and {maximum}.");
            return value;
        }
        return new Request(Path.GetFullPath(input), Number("--offset", 0, 0, 1000000), Number("--limit", 25, 1, 100), Number("--timeout-seconds", 30, 1, 60));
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
            // Terminate the contained CLI with its admission held on hard deadline/cancel.
            var analysis = Task.Run(() => Inspect(request));
            string output = analysis.WaitAsync(TimeSpan.FromSeconds(request.Timeout), stopping.Token).GetAwaiter().GetResult();
            job.VerifyNoChildren();
            Console.WriteLine(output);
            return 0;
        }
        catch (TimeoutException) { return Stop(124, "deadline", "The offline inspection reached its job deadline."); }
        catch (OperationCanceledException) { return Stop(130, "cancelled", "The offline inspection was cancelled."); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException or ArgumentException or InvalidDataException) {
            job.VerifyNoChildren();
            return Error(65, "invalid_export", e.Message);
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static string Inspect(Request request)
    {
        byte[] bytes;
        using (var file = new FileStream(request.Input, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            if (file.Length is < 1 or > InputLimit) throw new InvalidDataException("Export must be between 1 byte and 4 MiB.");
            bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
        }
        using var stream = new MemoryStream(bytes, writable: false);
        var document = TextListDocument.FromExport(stream);
        var values = document.Read();
        var output = Serialize(new {
            schemaVersion = 1, operation = Operation, status = "ok",
            input = new { path = request.Input, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() },
            result = new { format = "wincc-classic-text-list", document.Name, semanticFingerprint = document.Fingerprint,
                translations = values.Length, cultures = values.Select(v => v.Culture).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray(),
                offset = request.Offset, limit = request.Limit, rows = values.Skip(request.Offset).Take(request.Limit).Select(v => new { v.Entry, v.Culture, v.Text }) },
            nativeOperationsPerformed = false, ownedChildren = 0
        });
        if (Encoding.UTF8.GetByteCount(output) > OutputLimit) throw new InvalidDataException("Result exceeds 1 MiB. Request a smaller page.");
        return output;
    }

    private static string Serialize(object value) => JsonSerializer.Serialize(value, Json);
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
