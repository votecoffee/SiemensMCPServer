---
name: siemens-middleware
description: Read a saved Siemens TIA Portal WinCC Comfort or Advanced text-list XML export on Windows using the Siemens middleware CLI. Use for paged translation inspection and file fingerprints. Native project edits require a separate workflow.
---

# Siemens middleware

Use the local Windows shell and invoke the CLI by its absolute path. The standard deployment lives under the local user's application data folder.

```powershell
$cli = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'OpenAIEngineeringMiddleware/Siemens/SiemensMCPServer.Cli.exe'
& $cli list
& $cli help inspect-export
& $cli inspect-export --input 'C:\Exports\Machine Status.xml' --limit 25 --timeout-seconds 30
```

Use the user-selected saved XML file. `inspect-export` returns the input path, byte count, exact SHA-256, text-list name, semantic fingerprint, cultures, and a page of translation rows. For additional pages, pass `--offset` and require the same input SHA-256 before combining results.

Read stdout as JSON and keep the exit code and stderr with error evidence. Exit 75 means another engineering middleware job is active. Report the contention and leave retry timing to the user. Exit 124 means the deadline was exceeded. A missing executable or Windows shell means this chat cannot use the local CLI. Hosted ChatGPT needs a local connector before it can access this deployment.

The CLI reads exported files and has no live TIA operation. A request to apply, compile, save, or alter a project requires its own native workflow and authorization.
