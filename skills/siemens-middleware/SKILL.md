---
name: siemens-middleware
description: Run Siemens engineering jobs on Windows with the installed standalone CLI. Use for saved WinCC Classic export validation and bundles, HMI/PLC binding analysis, multilingual text, and explicitly scoped TIA Openness jobs for Classic, Unified, PLC, libraries and project lifecycle.
---

# Siemens middleware

Use the local Windows shell and invoke the CLI by its absolute path. The standard deployment lives under the local user's application data folder.

```powershell
$cli = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OpenAIEngineeringMiddleware/Siemens/SiemensMCPServer.Cli.exe'
& $cli list
& $cli inspect-export --input 'C:\Exports\Machine Status.xml' --limit 25 --timeout-seconds 30
```

Use `--version`, `list` and `help <operation>` to verify the installed version, callable routes and request schemas. Use `invoke <operation> --request <absolute.json>` for saved-file analysis. For folder, workbook and bundle commands pass an explicit private `--artifact-root` outside the source. Keep the input and receipt hashes and use the actual result paths.

For the Classic bundle preflight, call `invoke hmi_prepare_classic_export_bundle --request <absolute.json> --artifact-root <absolute directory>`. For a V15.1 TextLists preflight, supply `sourceDirectory`, `categories: ["TextLists"]`, `folderNames: []`, `repairXmlDeclaration: false`, and `targetVersion: "V15.1"`. The existing receipt is the stdout `result` and the outer `artifactDirectory\validation.json` file. Use `result.validation.canPublish` and the archive and bundle hashes to check success. This command needs only the saved folder or ZIP.

Use the user-selected saved XML file. `inspect-export` returns the input path, byte count, exact SHA-256, text-list name, semantic fingerprint, cultures, and a page of translation rows. For additional pages, pass `--offset` and require the same input SHA-256 before combining results.

For a translation request, select an existing SingleValue entry and culture. Prepare a JSON array of edits with `entry`, `culture`, `expectedText`, and `newText` string fields. Use the exact old text from the saved export.

```powershell
$inputXml = 'C:\Exports\Machine Status.xml'
$edits = 'C:\Exports\edits.json'
$source = & $cli inspect-export --input $inputXml | ConvertFrom-Json
$preview = & $cli preview-translation --input $inputXml --expected-sha256 $source.input.sha256 --edits $edits | ConvertFrom-Json
# Review the exact edits and candidate SHA-256 before creating a copy.
& $cli write-translation-copy --input $inputXml --expected-sha256 $source.input.sha256 --edits $edits `
  --expected-candidate-sha256 $preview.candidate.sha256 --output 'C:\Exports\Machine Status - review.xml'
```

Check the exit code and JSON status after each command. Retain the preview and write receipt, including both hashes, and inspect the resulting copy. Exit 124 means the deadline was exceeded. Check the requested output and any staging file before another attempt after a timeout or cancellation.

For a coordinated V15.1 pilot, `help plan-native-copy` describes the archive hash and new disposable target path. Retrieve the archive in TIA Portal and select the exact opened copy. Use `help native-job` and the selected operation schema. A discovery job has `version` and ordered `steps`, each with `id`, `operation` and an `arguments` object. Use `tia_list_processes` to obtain the exact PID and project path. Add `processId` and `expectedProjectPath` at the top level for an attached job.

Hash the exact request file with `Get-FileHash -Algorithm SHA256`. Pass the hash as `--expected-sha256` to `native-job --request <absolute.json>`. The CLI prints a job ID and evidence directory. Inspect the retained step results and use `native-status --job-id <id>` for cleanup status.

For a native change, review a preview-only job first. After approval, put the same typed preview arguments and the apply step in a fresh reviewed job. Set the apply step's `previewStep` to the earlier step ID in the same job and pass the approved `candidateSha256` in its arguments. Pass `--allow-writes true` only for authorized guarded operations. A changed candidate or stale fingerprint needs a fresh review. Compile, archive, reopen and save are separately requested operations. Preserve before/after files, step outcomes and any hold. Inspect a timeout, partial result or uncertain cleanup before any further action. Use version-specific API capabilities for Unified and PLC support, and keep controller work offline.
