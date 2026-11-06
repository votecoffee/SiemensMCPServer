# Siemens on-demand middleware

The Windows x64 CLI reads and edits copies of saved WinCC Comfort/Advanced text-list XML. It uses the same parser and guarded translation edits as the offline and native tools. The CLI also prepares a V15.1 disposable-project plan for coordinated local execution.

## Deploy the CLI

From the repository root on Windows, use a .NET SDK with the .NET 8 target pack. The framework-dependent build requires the Windows x64 .NET 8 runtime at the destination.

```powershell
$destination = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OpenAIEngineeringMiddleware/Siemens'
dotnet publish .\Middleware\SiemensMCPServer.Cli.csproj -c Release -r win-x64 --self-contained false -o $destination
$cli = Join-Path $destination 'SiemensMCPServer.Cli.exe'
& $cli list
& $cli --version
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
| 124 | Deadline exceeded |
| 130 | Cancelled |

Independent invocations can process distinct files. Each CLI operation runs in a one-process Windows Job and creates no child processes. Source XML and the edit request are held open for reading while the copy is prepared. Publication uses a fresh destination in an existing directory. On a hard deadline or cancellation, Windows closes the process-owned file handles. Inspect any final or `.siemens-translation-*.tmp` file before another attempt. Under an unresponsive output reader, rely on the exit code if the error object could not be written.

## Review and write a translation copy

Create an edit request such as `C:\Exports\edits.json`. Use an existing numeric SingleValue entry, its exact culture and old text from `inspect-export`.

```json
[{ "entry": "1", "culture": "en-US", "expectedText": "Ready", "newText": "Ready for review" }]
```

```powershell
$inputXml = 'C:\Exports\Machine Status.xml'
$edits = 'C:\Exports\edits.json'
$source = & $cli inspect-export --input $inputXml | ConvertFrom-Json
$preview = & $cli preview-translation --input $inputXml --expected-sha256 $source.input.sha256 --edits $edits | ConvertFrom-Json
# Review preview.editRequest.edits and preview.candidate before continuing.
& $cli write-translation-copy --input $inputXml --expected-sha256 $source.input.sha256 --edits $edits `
  --expected-candidate-sha256 $preview.candidate.sha256 --output 'C:\Exports\Machine Status - review.xml'
& $cli inspect-export --input 'C:\Exports\Machine Status - review.xml'
```

Check `$LASTEXITCODE` and the JSON status after each command. Save the preview and write JSON alongside review evidence if needed. The output is UTF-8 XML. The CLI verifies the selected changes, the other exported rows, and the published bytes. Native import and compile remain a separate acceptance step.

## Optional MCP adapter

Build the adapter into a separate folder when a local MCP client needs it. Tool discovery and connection do not launch the CLI or acquire a work slot. `siemens_inspect_export` calls the same CLI with explicit arguments. The adapter enters a Windows Job before spawning the CLI, verifies child exit, and refuses another invocation if cleanup cannot be confirmed. The adapter takes no shared admission itself.

```powershell
dotnet publish .\Middleware\Adapter\SiemensMCPServer.MiddlewareAdapter.csproj -c Release -r win-x64 --self-contained false -o 'C:\Review\SiemensAdapter'
```

For an explicit future local setup, use the absolute adapter executable as the stdio command and pass `--cli` followed by the absolute CLI executable path. The [skill](../skills/siemens-middleware/SKILL.md) uses the CLI directly without an MCP registration. Remote or cloud-hosted chats need a connector to this Windows host before they can use local paths.

## Native boundary

`plan-native-copy` binds a saved V15.1 `.zap15_1` archive, new copy directory, HMI and text list. It produces a local plan and leaves archive retrieval and native execution for a coordinated pilot.

```powershell
& $cli plan-native-copy --input 'C:\Archives\Demo.zap15_1' --expected-sha256 '<reviewed SHA-256>' `
  --copy-root 'C:\Review\Demo disposable' --hmi 'HMI_RT_1' --text-list 'Machine Status'
```

Use matching TIA Portal to retrieve only the disposable copy, verify the opened project path, and export the selected text list through the desktop transfer utility. Use the translation preview and copy workflow above, then import and re-export only on the approved disposable project. Check re-exported translations and compile before any separate save decision. The plan hashes the archive bytes. TIA verifies archive contents and project compatibility during retrieval.

Existing native attach, export, preview/apply, archive, compile and save operations provide the implementation for a future standalone executor. That executor needs original process identity, a bounded Openness worker and an explicit uncertainty hold. A user-owned attachment is report-only for cleanup. A failed or unconfirmed native change needs inspection before another action.

| Previous capability | Standalone route |
| --- | --- |
| Classic text-list inspection and translation edits | `inspect-export`, `preview-translation`, `write-translation-copy` |
| Native V15.1 open, read, export, import and readback | `plan-native-copy` plus the coordinated desktop workflow |
| Classic/Unified screen and offline PLC transfers | Existing desktop GUI with matching TIA/Openness API. Standalone scripted routes pending. |
| HMI reference analysis and project-text workbook preview | Existing file-only feature-worker scripts in `build/`. CLI integration pending. |
| Unified text lists, PLC source and project text changes | Existing API-dependent implementations. Standalone commands and native acceptance pending. |
