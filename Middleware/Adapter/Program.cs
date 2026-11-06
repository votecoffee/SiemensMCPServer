using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace SiemensMCPServer.Middleware;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args is not ["--cli", var cli] || !Path.IsPathFullyQualified(cli) ||
            !Path.GetFileName(cli).Equals("SiemensMCPServer.Cli.exe", StringComparison.OrdinalIgnoreCase)) {
            Console.Error.WriteLine("Use --cli with the absolute path to the installed SiemensMCPServer.Cli.exe.");
            return 64;
        }
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(new CliInvocation(Path.GetFullPath(cli)));
        builder.Services.AddHostedService<SiemensMCPServer.Mcp.StdioEofShutdown>();
        builder.Services.AddMcpServer()
            .WithStreamServerTransport(Console.OpenStandardInput(), Console.OpenStandardOutput())
            .WithTools<ExportTools>();
        using var host = builder.Build();
        await host.RunAsync().ConfigureAwait(false);
        return 0;
    }
}

[McpServerToolType]
internal sealed class ExportTools(CliInvocation cli)
{
    [McpServerTool(Name = "siemens_inspect_export", ReadOnly = true, OpenWorld = false)]
    [Description("Read one saved classic WinCC text-list XML file on the Windows host. Provide an absolute path. Returns the input SHA-256 and paged translations. No TIA connection.")]
    public Task<CallToolResult> Inspect(string inputPath, CancellationToken cancellationToken, int offset = 0, int limit = 25, int timeoutSeconds = 30)
        => cli.Inspect(inputPath, offset, limit, timeoutSeconds, cancellationToken);
}

internal sealed class CliInvocation(string executable)
{
    private readonly SemaphoreSlim invocation = new(1, 1);
    private WindowsJob? job;
    private bool cleanupUncertain;

    internal async Task<CallToolResult> Inspect(string inputPath, int offset, int limit, int timeoutSeconds, CancellationToken token)
    {
        if (timeoutSeconds is < 1 or > 60) return Failure(64, "usage", "timeoutSeconds must be between 1 and 60.");
        // This is only a process cap for this adapter. The CLI owns cross-app admission.
        if (!invocation.Wait(0)) return Failure(75, "busy", "This adapter already has an active CLI invocation.");
        try {
            if (cleanupUncertain) return Failure(70, "cleanup_unconfirmed", "A previous CLI exit could not be verified. End this adapter after inspecting its original job.");
            token.ThrowIfCancellationRequested();
            job ??= WindowsJob.Enter(2, 1024);
            var start = new ProcessStartInfo(executable) {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            };
            foreach (var argument in new[] { "inspect-export", "--input", inputPath, "--offset", offset.ToString(CultureInfo.InvariantCulture),
                         "--limit", limit.ToString(CultureInfo.InvariantCulture), "--timeout-seconds", timeoutSeconds.ToString(CultureInfo.InvariantCulture) })
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The Siemens CLI could not start.");
            try {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds + 5));
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
                var raw = await stdout.WaitAsync(deadline.Token).ConfigureAwait(false);
                var diagnostic = await stderr.WaitAsync(deadline.Token).ConfigureAwait(false);
                if (raw.Length == 0) return Failure(process.ExitCode, "missing_result", diagnostic);
                using var document = JsonDocument.Parse(raw);
                return Result(process.ExitCode, document.RootElement.Clone());
            }
            finally {
                try {
                    if (!process.HasExited) {
                        try { process.Kill(); }
                        catch (InvalidOperationException) when (process.HasExited) { }
                    }
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                    job.VerifyNoChildren();
                }
                catch { cleanupUncertain = true; throw; }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or TimeoutException or OperationCanceledException or JsonException) {
            if (cleanupUncertain) return Failure(70, "cleanup_unconfirmed", e.Message);
            if (e is OperationCanceledException) return Failure(124, "deadline", "The CLI reached the adapter deadline and its exit was verified.");
            return Failure(70, "cli_failed", e.Message);
        }
        finally { invocation.Release(); }
    }

    private static CallToolResult Failure(int code, string error, string message)
        => Result(code == 0 ? 70 : code, JsonSerializer.SerializeToElement(new { status = "error", error, message }));

    private static CallToolResult Result(int code, JsonElement response)
    {
        var body = JsonSerializer.SerializeToElement(new { exitCode = code, response });
        return new CallToolResult { IsError = code != 0, StructuredContent = body, Content = new[] { new TextContentBlock { Text = body.GetRawText() } } };
    }
}
