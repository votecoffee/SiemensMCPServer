# Siemens on-demand middleware

The Windows x64 CLI runs saved-file engineering and scoped native jobs on demand. It reuses the same Classic and Unified HMI, offline PLC, library and project-text handlers as the other Siemens interfaces.

## Deploy the CLI

From the repository root on Windows, use a .NET SDK with the .NET 8 target pack. The framework-dependent build requires the Windows x64 .NET 8 runtime at the destination.

```powershell
$destination = 'C:\Review\Siemens standalone'
& .\build\Publish-Standalone.ps1 -Destination $destination -TiaVersions V15.1,V19
$cli = Join-Path $destination 'SiemensMCPServer.Cli.exe'
& $cli list
& $cli --version
& $cli help inspect-export
& $cli inspect-export --input 'C:\Exports\Machine Status.xml' --limit 25 --timeout-seconds 30
```

Publish each release to a fresh directory for review before replacing an active deployment. Move the entire package together. The standard per-user install folder is `%LOCALAPPDATA%\OpenAIEngineeringMiddleware\Siemens`. Retain the previous package before swapping it. The native workers require .NET Framework 4.8 and the corresponding installed TIA Portal Openness API. Omit `-TiaVersions` for a file-only build. The built-in `list` command reports packaged native profiles and `help <operation>` reports argument schemas.

Operations return JSON on stdout. Use fully qualified local drive paths. The original translation commands limit each file to 4 MiB and each result to 1 MiB. The SHA-256 covers the exact bytes read. The semantic fingerprint covers the parsed text list. Plain text rows contain their text and styled rows preserve exported markup.

| Exit | Meaning |
| --- | --- |
| 0 | Completed |
| 64 | Invalid command or options |
| 65 | Input unavailable, malformed, unsupported, or outside the size limit |
| 70 | Windows Job or execution unavailable |
| 124 | Deadline exceeded |
| 130 | Cancelled |

Independent invocations can process distinct files. File-only commands run in a one-process Windows Job. Source XML and the edit request are held open for reading while the translation copy is prepared. Publication uses a fresh destination in an existing directory. On a hard deadline or cancellation, Windows closes the process-owned file handles. Inspect any final or `.siemens-translation-*.tmp` file before another attempt. Under an unresponsive output reader, rely on the exit code if the error object could not be written.

## Prepare a Classic export bundle

`hmi_prepare_classic_export_bundle` reads a saved export without opening TIA Portal. For a V15.1 TextLists-only export folder or ZIP, use a JSON request such as the following.

```json
{
  "sourceDirectory": "C:\\Exports\\Classic.zip",
  "categories": ["TextLists"],
  "folderNames": [],
  "repairXmlDeclaration": false,
  "targetVersion": "V15.1"
}
```

```powershell
& $cli help hmi_prepare_classic_export_bundle
$receipt = & $cli invoke hmi_prepare_classic_export_bundle --request 'C:\Review\bundle.json' `
  --artifact-root 'C:\Review\Siemens receipts' | ConvertFrom-Json
```

The existing bundle receipt appears under `result`. For a successful TextLists preflight, it includes `validation.canPublish`, source and output SHA-256 values, companion verification, `artifactDirectory` for the import folder and `archivePath` for the ZIP. The same receipt is saved to `validation.json` under the outer `artifactDirectory`. Pass the nested receipt or that file to a downstream validator. Each invocation creates a fresh child under the explicit artifact root. Use `help analyze-hmi-export-directory` for project-wide HMI and controller declaration analysis, and `help project-text-workbook` for offline workbook extraction and translation.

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

## Native jobs

`plan-native-copy` binds a saved V15.1 `.zap15_1` archive, new copy directory, HMI and text list. It produces a local plan and leaves archive retrieval and native execution for a coordinated pilot.

```powershell
& $cli plan-native-copy --input 'C:\Archives\Demo.zap15_1' --expected-sha256 '<reviewed SHA-256>' `
  --copy-root 'C:\Review\Demo disposable' --hmi 'HMI_RT_1' --text-list 'Machine Status'
```

Use matching TIA Portal to retrieve only the disposable copy, verify the opened project path, and export the selected text list through the desktop transfer utility. Use the translation preview and copy workflow above, then import and re-export only on the approved disposable project. Check re-exported translations and compile before any separate save decision. The plan hashes the archive bytes. TIA verifies archive contents and project compatibility during retrieval.

To discover running projects, use a JSON request with a packaged version and a discovery step.

```json
{
  "version": "V15.1",
  "steps": [{"id": "projects", "operation": "tia_list_processes", "arguments": {}}]
}
```

```powershell
$request = 'C:\Review\siemens-job.json'
$hash = (Get-FileHash -LiteralPath $request -Algorithm SHA256).Hash
& $cli native-job --request $request --expected-sha256 $hash
```

Use the exact returned `processId` and `expectedProjectPath` at the top level of a job that attaches. Each job takes up to 32 ordered steps, attaches at most once, and releases its own attachment and workers. Native results are retained by step in the directory printed by the CLI. `native-status --job-id <id>` reads the saved job and cleanup result. An external TIA session remains operator-owned.

For changes, run a preview-only job against the exact target and review its fingerprint and candidate SHA-256. In a separately authorized request, repeat the exact preview arguments and add an apply step with `previewStep` set to the earlier step ID in that request. Its `arguments` contain the approved `candidateSha256`. Pass `--allow-writes true` with the SHA-256 of the complete reviewed job. The executor re-previews in the new attachment and substitutes only the fresh plan ID when the candidate matches. Existing Safeguards, exclusive access, transaction and readback checks still apply. Compile, archive, reopen and save are separate explicit operations. Keep the dispatch and result files. A deadline, lost cleanup or uncertain write leaves a per-project hold for manual inspection. Never replay a partially completed request.

Use `tia_get_api_capabilities` for version-specific Unified behavior. V15.1 covers Classic and the PLC APIs available there. V19 Unified text-list and transfer availability depends on the installed API, and V15.1 lacks the native PLC cross-reference service. The CLI attaches to an already-open project. Use the TIA GUI for initial archive retrieval. The native operations are for engineering and offline PLC work.

| Previous capability | Standalone route |
| --- | --- |
| Classic text-list inspection and translation edits | `inspect-export`, `preview-translation`, `write-translation-copy` |
| Native V15.1 open, read, export, import and readback | `plan-native-copy` plus the coordinated desktop workflow |
| Classic/Unified screen and offline PLC transfers | Existing desktop GUI with matching TIA/Openness API. Standalone scripted routes pending. |
| HMI reference analysis and project-text workbook preview | Existing file-only feature-worker scripts in `build/`. CLI integration pending. |
| Unified text lists, PLC source and project text changes | Existing API-dependent implementations. Standalone commands and native acceptance pending. |
