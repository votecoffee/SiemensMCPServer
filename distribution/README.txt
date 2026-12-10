SiemensMCPServer for Windows x64

DESKTOP
Extract the complete ZIP into a normal folder. Double-click Install.cmd to
install the V15.1 desktop app for the current user and add a Start menu icon.
No .NET SDK, administrator account, or source checkout is needed.
Requires Windows, .NET Framework 4.8, and TIA Portal V15.1 with Openness.
For V19, run: Install.cmd -TiaPortalVersion V19
Run.cmd opens the installed app later. You can also open the matching
desktop/V15.1 or desktop/V19/SiemensMCPServer.exe directly from this folder.
Installation retains the prior desktop selection and does not edit Codex.

STANDALONE CLI
SiemensMCPServer.Cli.exe includes its .NET runtime. It can inspect and edit
saved XML without TIA Portal. Run it from PowerShell or Command Prompt:
  .\SiemensMCPServer.Cli.exe --help
  .\SiemensMCPServer.Cli.exe list
  .\SiemensMCPServer.Cli.exe help comfort/validate_text_list_delta
See examples/README.md and examples/RunDemo.ps1 for a synthetic working
inspect -> preview -> write copy -> verify pipeline. Original input stays intact.
The separately downloadable CLI EXE supports saved-file operations by itself.
The ZIP also includes V15.1/V19 workers needed for explicitly scoped native jobs.
Native jobs require matching installed Openness, Siemens access approval,
an explicitly selected project and the existing reviewed write controls.

MCP / CODEX
This download does not change or install a Codex plugin. See the repository's
MCP installation instructions for that separate interface and its safeguards.

VERIFY
Compare downloads against the release's SHA256SUMS.txt with Get-FileHash.
distribution.json records payload hashes and the exact source commit.
No Siemens vendor engineering DLLs are redistributed. Native import/compile
acceptance is distinct from the saved-file demo. No controller runtime control
or download route is provided. Binaries are unsigned.

SOURCE / LICENSE
https://github.com/votecoffee/SiemensMCPServer
MIT license; see LICENSE. See THIRD-PARTY-NOTICES.txt for bundled dependencies.
