# Siemens on-demand middleware

The Windows x64 CLI reads one saved WinCC Comfort/Advanced text-list XML export per invocation. It uses the same text-list parser as the offline and native tools. The first release supports file reads. TIA Portal Openness stays in the separate native implementation and is outside this CLI's operation set.

## Deploy the CLI

From the repository root on Windows, use a .NET SDK with the .NET 8 target pack. The framework-dependent build requires the Windows x64 .NET 8 runtime at the destination.

```powershell
$destination = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OpenAIEngineeringMiddleware/Siemens'
dotnet publish .\Middleware\SiemensMCPServer.Cli.csproj -c Release -r win-x64 --self-contained false -o $destination
$cli = Join-Path $destination 'SiemensMCPServer.Cli.exe'
& $cli list
& $cli help inspect-export
& $cli inspect-export --input 'C:\Exports\Machine Status.xml' --limit 25 --timeout-seconds 30
```

Publish each release to a fresh directory for review before replacing an active deployment. Keep the published `.exe`, `.dll`, `.deps.json`, and `.runtimeconfig.json` together. The CLI runs on demand and returns a JSON object on stdout for operations and errors. `--help` and `help inspect-export` print text. Input paths must be fully qualified Windows drive paths. Each file is limited to 4 MiB and each result to 1 MiB. The SHA-256 covers the exact bytes read. The semantic fingerprint covers the parsed text list. Plain text rows contain their text and styled rows preserve their exported markup.

| Exit | Meaning |
| --- | --- |
| 0 | Completed |
| 64 | Invalid command or options |
| 65 | Input unavailable, malformed, unsupported, or outside the size limit |
| 70 | Windows Job or execution unavailable |
| 75 | Another middleware job holds the session-wide mutex |
| 124 | Deadline exceeded |
| 130 | Cancelled |

Every operation takes the same `Local\OpenAIEngineeringMiddleware.Job.v1` mutex used by the other engineering middleware apps. Admission has a zero-timeout wait. Help and listing take no admission. The CLI runs in a one-process Windows Job and creates no child processes. On a hard deadline or cancellation it exits while holding admission so Windows closes its file handles and releases the mutex at process teardown. Under an unresponsive output reader, rely on the exit code if the error object could not be written.

## Optional MCP adapter

Build the adapter into a separate folder when a local MCP client needs it. Tool discovery and connection do not launch the CLI or acquire a work slot. `siemens_inspect_export` calls the same CLI with explicit arguments. The adapter enters a Windows Job before spawning the CLI, verifies child exit, and refuses another invocation if cleanup cannot be confirmed. The adapter takes no shared admission itself.

```powershell
dotnet publish .\Middleware\Adapter\SiemensMCPServer.MiddlewareAdapter.csproj -c Release -r win-x64 --self-contained false -o 'C:\Review\SiemensAdapter'
```

For an explicit future local setup, use the absolute adapter executable as the stdio command and pass `--cli` followed by the absolute CLI executable path. The [skill](../skills/siemens-middleware/SKILL.md) uses the CLI directly without an MCP registration. Remote or cloud-hosted chats need a connector to this Windows host before they can use local paths.

## Native boundary

Saved XML analysis does not attest runtime behavior or authorize native edits. A future native route requires a bounded on-demand Openness worker and its own acceptance. An attachment to user-owned TIA is report-only for cleanup. An owned launch requires original OS process identity and Job containment. Any uncertain native effect or cleanup must remain blocked for review rather than replaying an edit.
