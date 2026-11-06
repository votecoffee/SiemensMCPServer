---
name: siemens-middleware
description: Inspect saved WinCC Comfort or Advanced text-list XML and prepare reviewed translation copies with the local Siemens Windows CLI. Use for offline translations or staging a V15.1 disposable-copy plan.
---

# Siemens middleware

Use the local Windows shell and invoke the CLI by its absolute path. The standard deployment lives under the local user's application data folder.

```powershell
$cli = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OpenAIEngineeringMiddleware/Siemens/SiemensMCPServer.Cli.exe'
& $cli list
& $cli inspect-export --input 'C:\Exports\Machine Status.xml' --limit 25 --timeout-seconds 30
```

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

For a coordinated V15.1 pilot, `help plan-native-copy` describes the archive hash and disposable target required to stage a plan. The plan makes no TIA calls. Import, compile, save and live project changes need a separate authorized native workflow. Hosted ChatGPT needs a connector to the Windows machine before it can use this CLI.
