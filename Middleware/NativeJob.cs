using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Schema;
using Microsoft.Win32.SafeHandles;

namespace SiemensMCPServer.Middleware;

internal static partial class Cli
{
    private static string NativeRoot => Path.Combine(AppContext.BaseDirectory, "native");
    private static string StateRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OpenAIEngineeringMiddleware", "SiemensState");

    private static Dictionary<string, JsonElement> NativeCatalog()
    {
        var catalog = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!Directory.Exists(NativeRoot)) return catalog;
        foreach (string folder in Directory.EnumerateDirectories(NativeRoot).Order(StringComparer.Ordinal)) {
            string metadata = Path.Combine(folder, "catalog.json");
            if (!File.Exists(metadata) || !File.Exists(Path.Combine(folder, "SiemensMCPServer.NativeJob.exe"))) continue;
            using var stream = File.OpenRead(metadata);
            using var document = JsonDocument.Parse(ReadBounded(stream, EngineeringInputLimit));
            catalog.Add(Path.GetFileName(folder), document.RootElement.Clone());
        }
        return catalog;
    }

    private static object NativeHelp(string name) => name == "native-status"
        ? new { name, usage = "native-status --job-id <id>", description = "Read retained local evidence and hold state without TIA." }
        : new { name, usage = "native-job --request <absolute.json> --expected-sha256 <hash> [--allow-writes true] [--timeout-seconds 1..900]",
            description = "Run a bounded job against an already-open exact project. Omit both project path and PID for discovery.",
            inputSchema = RequestJson.GetJsonSchemaAsNode(typeof(NativeRequest)) };

    private static int RunNative(string[] args)
    {
        if (args[0] == "native-status") {
            string id = Required(Options(args, 1, "--job-id"), "--job-id");
            if (!Guid.TryParseExact(id, "N", out var jobId)) throw new ArgumentException("Supply the exact job ID.");
            string directory = AbsolutePath(Path.Combine(StateRoot, "jobs", jobId.ToString("N")));
            Console.WriteLine(Serialize(new { jobId, directory, admission = ReadEvidence(directory, "admission.json"),
                completion = ReadEvidence(directory, "completion.json"), worker = ReadEvidence(directory, "worker-result.json") }));
            return 0;
        }
        var options = Options(args, 1, "--request", "--expected-sha256", "--allow-writes", "--timeout-seconds");
        string requestPath = AbsolutePath(Required(options, "--request"), ".json");
        string expected = Required(options, "--expected-sha256");
        bool allowWrites = options.TryGetValue("--allow-writes", out var permission);
        if (allowWrites && permission != "true") throw new ArgumentException("--allow-writes accepts true only.");
        int seconds = Seconds(options, 90, 900);
        var job = WindowsJob.Enter(10, 1536);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        using var watchdog = new Timer(_ => Environment.Exit(124), null, TimeSpan.FromSeconds(seconds + 6), Timeout.InfiniteTimeSpan);
        try {
            var deadline = Stopwatch.StartNew();
            byte[] bytes;
            using (var file = File.OpenRead(requestPath)) bytes = ReadBounded(file, EngineeringInputLimit);
            string hash = Sha256(bytes);
            if (!string.Equals(expected, hash, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Request SHA-256 differs from the reviewed bytes.");
            using var doc = JsonDocument.Parse(JsonBytes(bytes));
            ValidateObject(doc.RootElement);
            var request = doc.RootElement.Deserialize<NativeRequest>(RequestJson) ?? throw new ArgumentException("Missing native request.");
            if (!NativeCatalog().TryGetValue(request.Version, out _)) throw new ArgumentException("No installed native worker for " + request.Version);
            if ((request.ProcessId == null) != (request.ExpectedProjectPath == null) || request.ProcessId is <= 0)
                throw new ArgumentException("Supply both a positive processId and an exact expectedProjectPath, or omit both.");

            string? project = request.ExpectedProjectPath == null ? null : AbsolutePath(request.ExpectedProjectPath);
            string? key = project == null ? null : Sha256(Encoding.UTF8.GetBytes(PhysicalProjectPath(project).ToUpperInvariant()));
            string id = Guid.NewGuid().ToString("N");
            string directory = AbsolutePath(Path.Combine(StateRoot, "jobs", id));
            string? hold = key == null ? null : AbsolutePath(Path.Combine(StateRoot, "targets", key + ".hold"));
            string worker = Path.Combine(NativeRoot, request.Version, "SiemensMCPServer.NativeJob.exe");
            Directory.CreateDirectory(directory);
            string snapshot = Path.Combine(directory, "request.json");
            WriteNew(snapshot, bytes);
            WriteNew(Path.Combine(directory, "admission.json"), new { jobId = id, requestSha256 = hash, version = request.Version,
                request.ProcessId, expectedProjectPath = project, hold, allowWrites });

            bool acquired = false;
            bool started = false;
            bool release = false;
            JsonElement? result = null;
            int exit = 70;
            string status = "start_failed";
            try {
                if (hold != null) {
                    Directory.CreateDirectory(Path.GetDirectoryName(hold)!);
                    try {
                        using var lease = new FileStream(hold, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                        acquired = true;
                        lease.Write(Encoding.UTF8.GetBytes(id));
                        lease.Flush(true);
                    }
                    catch (IOException) when (!acquired && File.Exists(hold)) {
                        throw new IOException("An active or uncertain native job owns this project. Inspect the hold at " + hold);
                    }
                }
                cancellation.Token.ThrowIfCancellationRequested();
                var start = new ProcessStartInfo(worker) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = directory };
                foreach (string value in new[] { snapshot, hash, request.Version, allowWrites ? "true" : "false" })
                    start.ArgumentList.Add(value);
                start.Environment["SIEMENS_MCP_MANAGEMENT_REGISTRY"] = Path.Combine(directory, "ownership");
                using var process = Process.Start(start) ?? throw new InvalidOperationException("Native worker could not start.");
                started = true;
                TimeSpan remaining = TimeSpan.FromSeconds(seconds) - deadline.Elapsed;
                try {
                    if (remaining <= TimeSpan.Zero) throw new TimeoutException();
                    process.WaitForExitAsync().WaitAsync(remaining, cancellation.Token).GetAwaiter().GetResult();
                    ConfirmJobDrained(job);
                    result = ReadEvidence(directory, "worker-result.json");
                    release = result is { } receipt && receipt.GetProperty("cleanupConfirmed").GetBoolean() &&
                        !receipt.GetProperty("writeOutcomeUncertain").GetBoolean();
                    exit = result == null ? 70 : process.ExitCode;
                    status = release ? exit == 0 ? "ok" : "rejected_or_failed" : "uncertain";
                }
                catch (TimeoutException) {
                    exit = 124; status = "deadline";
                    StopNative(process, job);
                }
                catch (OperationCanceledException) {
                    exit = 130; status = "cancelled";
                    StopNative(process, job);
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or Win32Exception
                or UnauthorizedAccessException or JsonException or OperationCanceledException) {
                result = JsonSerializer.SerializeToElement(new { failure = error.GetBaseException().Message }, Json);
                if (started) status = "uncertain";
            }
            finally {
                if (acquired && (!started || release) && File.ReadAllText(hold!) == id) File.Delete(hold!);
                WriteNew(Path.Combine(directory, "completion.json"), new { jobId = id, status, exitCode = exit,
                    started, cleanupConfirmed = release, targetHoldRetained = acquired && File.Exists(hold) });
            }
            Console.WriteLine(Serialize(new { jobId = id, directory, status, exitCode = exit,
                targetHoldRetained = acquired && File.Exists(hold), result }));
            return exit;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static void StopNative(Process owned, WindowsJob job)
    {
        if (!owned.HasExited) {
            try { owned.Kill(); }
            catch (InvalidOperationException) when (owned.HasExited) { }
            catch (Win32Exception) when (owned.HasExited) { }
        }
        if (!owned.WaitForExit(2000)) throw new IOException("Owned worker exit was not confirmed. Inspect the retained job evidence.");
        ConfirmJobDrained(job);
    }

    private static void ConfirmJobDrained(WindowsJob job)
    {
        var timer = Stopwatch.StartNew();
        while (true) {
            try { job.VerifyNoChildren(); return; }
            catch (InvalidOperationException) when (timer.Elapsed < TimeSpan.FromSeconds(2)) { Thread.Sleep(25); }
        }
    }

    private static JsonElement? ReadEvidence(string directory, string file)
    {
        string path = Path.Combine(directory, file);
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(ReadBounded(stream, EngineeringInputLimit));
        return document.RootElement.Clone();
    }

    private static void WriteNew(string path, object value) => WriteNew(path, Encoding.UTF8.GetBytes(Serialize(value)));

    private static void WriteNew(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        stream.Write(bytes);
        stream.Flush(true);
    }

    private static string PhysicalProjectPath(string path)
    {
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (!GetFileInformationByHandle(handle, out var info))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot identify the exact local project.");
        if (info.NumberOfLinks != 1) throw new IOException("A project file with hard-link aliases is unsupported.");
        var resolved = new StringBuilder(32768);
        uint length = GetFinalPathNameByHandle(handle, resolved, (uint)resolved.Capacity, 1); // volume GUID + normalized name
        if (length == 0 || length >= resolved.Capacity) throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot identify the exact local project.");
        return resolved.ToString();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint size, uint flags);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime, LastAccessTime, LastWriteTime;
        public uint VolumeSerialNumber, FileSizeHigh, FileSizeLow, NumberOfLinks, FileIndexHigh, FileIndexLow;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation info);
}
