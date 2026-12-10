# SiemensMCPServer

<p align="center"><img src="assets/branding/mark.svg" width="96" alt="SiemensMCPServer project logo"></p>

Windows tools for Siemens HMI and PLC engineering, including an on-demand reader for saved WinCC exports.

**[Download Windows app and CLI](https://github.com/votecoffee/SiemensMCPServer/releases/latest/download/SiemensMCPServer-Windows-x64.zip)** · **[Standalone Windows EXE](https://github.com/votecoffee/SiemensMCPServer/releases/latest/download/SiemensMCPServer.Cli-win-x64.exe)** · [Releases and checksums](https://github.com/votecoffee/SiemensMCPServer/releases)

<p align="center"><img src="assets/screenshots/desktop.png" width="1220" alt="SiemensMCPServer desktop GUI for HMI and PLC import and export, shown detached from TIA Portal"></p>

*V15.1 desktop import/export layout, shown without an attached project. This earlier capture contains no customer data; the current GUI also includes editable Safeguards.*

The repository includes these Windows entry points.

- **Desktop GUI — `SiemensMCPServer.exe`:** a WinForms application for Comfort / Advanced HMI import/export, API-supported Unified transfers and offline PLC resource import/export.
- **MCP server — `SiemensMCPServer.Mcp.exe`:** connects clients such as Codex to Comfort/classic HMIs, capability-checked Unified operations and offline PLC tools, with reloadable feature workers.
- **On-demand CLI — `SiemensMCPServer.Cli.exe`** processes saved WinCC exports and runs bounded HMI, PLC and project jobs against an explicitly selected TIA Portal project. It can run directly from the local Codex skill. [Standalone CLI](Middleware/README.md)

| Target | Desktop GUI import/export | MCP server import/export |
| --- | --- | --- |
| Comfort / classic WinCC Comfort / Advanced | Supported | Supported |
| WinCC Unified | Supported where the installed API exposes native transfer methods | Supported where the installed API exposes native transfer methods |
| Siemens PLC software | Supported offline for API-exportable blocks, data types and tag tables | Supported offline for supported blocks, types and tag resources |

The repository and .NET solution use `SiemensMCPServer`; the plugin and MCP registration use the package ID `siemens-mcp-server`.

The current source release stamp is recorded in [app-version.json](plugin/app-version.json). Native and offline packages have separate acceptance and installation records. Both use app-owned, windowless launchers with immutable runtime selection, retained generation records and physical installation paths under Windows MSIX virtualization. Source changes, installed bytes and a chat's active connection are separate states. See [timestamp release rules](docs/VERSIONING.md).

## Table of Contents

- [Background](#background)
- [Install](#install)
- [Usage](#usage)
- [Development](#development)
- [API](#api)
- [Maintainers](#maintainers)
- [Contributing](#contributing)
- [License](#license)

## Background

The server exposes engineering operations through the Model Context Protocol (MCP). Clients inspect an explicit project and target, prepare a preview, review its diff and apply the matching candidate hash. Native writes use Siemens transactions and readback checks. Compile and save are separate operations.

| Area | Scope |
| --- | --- |
| Comfort / classic HMI | Primary profile: V15.1. Styled caption-run edits, text lists, native XML resources, reviewed control/behavior copying and removal, layout and reference changes, scalar properties, supported object creation/deletion, prototype-based screen/tag packages and bulk transfers. |
| Unified HMI | API-visible objects and supported screen properties. Text lists require the native paired-YAML API; V19 does not expose that route. |
| Siemens PLC | Offline blocks, data types, tags, native XML transfers, SCL/STL generation, readable-source export/search, API-supported cross-references and compile diagnostics. |
| Desktop utility | Comfort / Advanced screens and resources; Unified native transfers where available; offline PLC XML resources. |
| Libraries | Read-only project/open global library metadata: folders, types, versions and master-copy contents. No library updates or instance creation. |
| Project texts | Active-language discovery, native XLSX extraction/search, language-aware comment/description/text records and reviewed existing-translation updates. Native import acceptance pending. |

Classic V15.1 screen imports share [screen preflight](docs/CLASSIC-SCREEN-VALIDATION.md): known group-visibility rejection, unique IDs/names and preserved native input bytes. The Comfort worker also validates hash-bound screen resources and actual graphic companions, with Mode-aware list checks and explicit unchanged-widget baseline qualification. Invalid native handles stop import and require explicit reattachment. [Intentional deletion manifests](docs/HMI-DELETION.md) reuse the existing reviewed object-plan path; omitted XML leaves existing objects alone, and apply requires a native restoration archive of the saved project. These changes have offline/build checks; native acceptance remains separate.

Authored classic folders follow the [receiving package contract](plugin/CLASSIC-PACKAGE-WORKFLOW.md): GUI root markers and categories, indexed MCP bundles and XML metadata validation have separate checks.

The server does not provide device download, runtime control, watch or force operations. See [feature coverage](plugin/FEATURE-COVERAGE.md) and [validation status](plugin/NATIVE-ACCEPTANCE.md) and the [RT Advanced V15.1 monitoring feasibility](docs/RUNTIME-TAG-MONITORING.md) for supported routes and their limits.

Routine native updates preserve the small launcher executable so its Siemens Openness approval can remain valid. New candidates package bundled features and guidance as hash-pinned archives, expand workers after execution admission and retain payload read leases. Concurrent cold startup acceptance remains pending; see the [native launcher design and approval behavior](docs/NATIVE-LAUNCHER.md).

An [experimental ABI-v2 launcher and backend adapter](Experimental/NativeBootstrapV2/README.md) stages bounded recovery before acquiring its own claim in the same OS process. Its declared contract is a 10 s scan, 2 s preflight and separate 3 s write/move phase. An isolated full-backend control completed metadata startup and natural EOF after recovery at 128 claims; this is not native TIA acceptance. V2 reads its separately pinned selector while cached v1 launchers retain their original selector and shared accounting. The [reviewed publisher](Experimental/NativeBootstrapV2/Publisher/README.md) stages three new assets for initial migration, then supports compatible backend-only snapshot/selector updates preserving all fifteen root identity files and the frozen ABI. A staged single-pass matcher reduces repeated literal scans while preserving overlapping references and PID boundaries. These projects remain excluded from normal builds and installation; production/native acceptance and route migration remain pending.

Native maintenance recognizes reviewed legacy writer contracts by exact version, snapshot and backend hashes, including the `26.1104.010313` successor. Matching process scope and retained execution/reference exclusions remain required; live owners and uncertain records stay protected. See [native index retention](docs/NATIVE-INDEX-RETENTION.md).

Explicit manual maintenance allows a 2,000 ms commit preflight and a separate 1,000 ms batch/move phase. Automatic maintenance retains its original shared 500/1,000 ms clock. Both paths retain complete fresh validation, writer exclusions and original file/security checks; failed or partial plans are never replayed.

Physical-path checks use a small initial buffer with fallback to the original maximum, reducing short-path allocation while retaining fresh handle identity checks. This backend optimization does not change the frozen launcher's admission order: it still counts active files before starting the backend, and abrupt process death can bypass its normal claim disposal.

Native retention compares Windows process-image paths without regard to capitalization while retaining exact PID/creation-time checks and resource uncertainty barriers. See [native lifecycle and retention](docs/NATIVE-INDEX-RETENTION.md).

Reference scans overlap enumeration and file reads through four bounded lanes while preserving full hashes, text checks and ordered decisions. Automatic/background scans have a 10-second budget; the explicit manual maintenance command allows 30 seconds for Prepare and fresh Apply/Restore validation. At most five 8 MiB raw records can be buffered; metadata process memory limits remain unchanged.
Reference matching precomputes owner PID spellings and recognizes complete ASCII digit runs without regex match/token allocation. Leading zeros remain significant, and generation/creation-time references retain literal, case-sensitive matching anywhere in each decoded file.

The strict archival reader recognizes the exact idle-drain diagnostic emitted by local worker retirement, including its boolean release field. Unknown stages, extra payload fields and invented terminal outcomes still refuse archival. The normal retention target remains the configured metadata reserve; departed owners alone do not authorize removing every historical record from the active index.

Completed request payloads are released while the connection stays idle. Private worker cleanup requires every recorded member to have departed; live or unqueryable members retain the original cleanup receipt and recovery barrier. These lifecycle source checks do not establish installation or native engineering acceptance. Cleanup attempts each independent worker and generation even when another cleanup fails. It retains the original errors and uncertain resources, refuses further extension dispatch after a cleanup failure, and never retries that cleanup automatically. Worker shutdown also attempts authorized termination, exit observation, both readers and final handles independently when another step fails. Unbound launches never gain termination permission; original errors and unconfirmed ownership remain retained.

Local-only worker execution retires after 30 idle seconds by default, using the existing verified drain and fence-release path. The GUI exposes a 0–3600 second timeout; zero disables it. An instantiated native session, active work or queued request prevents automatic retirement. Subsequent local requests reacquire execution and workers on demand. Completed worker frames and first-request execution contexts are released without disconnecting the frontend.

The [scoped maintenance validator](docs/NATIVE-MAINTENANCE-ACCEPTANCE.md) recognizes an exact reviewed retention follow-up while retaining the original native acceptance chain. The follow-up still requires its own candidate metadata and automatic-retention proof plus independent review before installation.

The separate [exact maintenance publisher](MaintenancePublisher/README.md) validates fixed transitions through `142259`, the `160728` image-case repair, the `164025` bounded reference reader, the `181203` idle-lifecycle repair, the `192012` automatic local-worker retirement, the `200629` strict idle-stage schema repair, the `221022` independent extension-cleanup repair, the `010313` worker-stdio cleanup repair, the `113050` four-reader scan increment, the `120656` allocation-bounded reference matcher, the `123832` bounded manual recovery path, the `131330` exact successor writer coverage, the `133856` bounded manual commit phases and the `141801` physical-path buffer allocation reduction. Its operator manifest, exact approvals, retained proof chain and current installation preimage must match; publication and final normal-route verification remain separate.

Development candidates retain bounded lifecycle diagnostics with terminal outcomes explicitly unknown. Automatic retention prepares once under the retained writer exclusions and records their execution-admission denial duration; a host-owned lane allows two delayed fresh attempts after safe pre-write contention. Shutdown cancels pending work and joins the current attempt under the existing drain limit; write failures retain an uncertain outcome. Externally reviewed manual plans keep their independent full rescan. Candidate managed index retention preserves original claims and native barriers, with an independent reviewed maintenance command for a full index. An audited legacy admission fence can exclude stateless older writers while keeping their unknown rows protected; unreviewed code, scope or native/resource history refuses maintenance. See [lifecycle diagnostics and retention limits](docs/NATIVE-INDEX-RETENTION.md). Scoped maintenance adoption uses a separately reviewed receipt with exact baseline, source delta and mechanism evidence; historical native acceptance retains its original scope. See [maintenance acceptance](docs/NATIVE-MAINTENANCE-ACCEPTANCE.md).

New maintenance candidates retain original directory handles during scans, allow child ledger publication and record finite phase/error diagnostics after each attempt. Maintenance is requested before SDK readiness. The unchanged launcher still refuses a full 128-claim index before the backend can run; the independent reviewed maintenance command handles that boundary. These source and disposable-file checks do not establish installed or native acceptance.

The direct native host includes explicit detach, four revision/hash-pinned guidance tools, retained parent identity, bounded EOF drain and Windows Job process/memory limits. The GUI exposes the shared Safeguards policy. Exact worker and TIA attachment claims retain ownership and uncertainty; no automatic cleanup of user-owned TIA or write replay is enabled. A packaged Comfort V15.1 pilot passed a selected screen edit, exact readback, compile, save/reopen, restoration and attached worker reload. See the [validation scope](plugin/NATIVE-ACCEPTANCE.md); other operations and families need their own acceptance.

[Comfort TextLists preparation](plugin/CLASSIC-TEXT-LIST-WORKFLOW.md) validates original XML encoding, reviewed entry/translation deltas and supplied native evidence. Selected TextLists stream from verified ZIPs without extracting unrelated graphics/screens. Required checks gate publication. Plain single-paragraph native text with empty `br` line breaks supports add/edit delta planning. Styled and dynamic text remains protected; original-file byte hashes and supplied XML-string hashes have separate contracts. Literal CR/LF preservation in exported XML does not establish that the native HMI accepts every multiline value.

| MCP profile | Exposure | Dependency and acceptance boundary |
| --- | --- | --- |
| [Direct offline](plugin-offline/README.md) | Three tools / seventeen supplied-content operations; four scoped skills | Windows/.NET 8; no TIA, worker or framework service. Bounded offline acceptance. |
| [Direct native](plugin-native/README.md) | 52 engineering/lifecycle tools plus four guidance/doctor readers; four native skills | Windows/.NET Framework 4.8 and matching Openness API. Selected Comfort V15.1 native acceptance; Unified/PLC acceptance remains separate. |
| [Earlier optional framework profile](plugin/APP-HOST.md) | App-owned discovery/context/receipt frontend to native backends and dynamic guidance | Separately pinned Python framework; direct-profile acceptance does not validate this route. |

The [CodexMCPBroker project](https://github.com/votecoffee/CodexMCPBroker) provides a **shared MCP application framework** and a **separate Windows management app**. Siemens keeps its standalone MCP server, application-owned Codex plugin and skills. There is no universal plugin. Direct Siemens profiles do not depend on the framework; the earlier framework profile retains its reviewed dependency pins. The independent manager is optional, is not installed by Siemens' root commands, and cannot infer native project state. Direct-native doctor reports management/restart unavailable. See [implementation architecture](docs/ARCHITECTURE.md) and [profile-specific guidance](plugin/CURRENT-GUIDANCE.md).

## Install

### Prebuilt Windows download

1. Download and extract the complete [Windows ZIP](https://github.com/votecoffee/SiemensMCPServer/releases/latest/download/SiemensMCPServer-Windows-x64.zip).
2. Double-click `Install.cmd` to install the V15.1 desktop app and add its Start menu icon. For V19, run `Install.cmd -TiaPortalVersion V19`.
3. Open SiemensMCPServer from the Start menu or use the downloaded `Run.cmd`.

The prebuilt desktop installer requires Windows x64, .NET Framework 4.8 and the matching installed TIA Portal Openness API. It needs no SDK, administrator account or source checkout. It retains the previous desktop selection and does not change Codex settings or install an MCP plugin.

The [standalone CLI EXE](https://github.com/votecoffee/SiemensMCPServer/releases/latest/download/SiemensMCPServer.Cli-win-x64.exe) includes its .NET runtime and runs saved-file operations without TIA Portal. Use the complete ZIP for the V15.1/V19 workers needed by explicitly scoped native jobs. Downloads are unsigned; compare `Get-FileHash -Algorithm SHA256 <download>` with the release's `SHA256SUMS.txt`. See [release verification](docs/RELEASING.md).

For the standalone Windows app, see the [CLI build and deployment commands](Middleware/README.md). The [Siemens middleware skill](skills/siemens-middleware/SKILL.md) invokes the installed CLI directly from a local Windows chat.

### Dependencies

- Windows x64 with .NET Framework 4.8.
- TIA Portal with the matching Openness API and required WinCC or STEP 7 components.
- A Windows account with Siemens Openness access, including membership in the local `Siemens TIA Openness` group.
- For source builds: a .NET 8 or newer SDK and .NET Framework 4.8 targeting support. Visual Studio can open `SiemensMCPServer.sln`.

Siemens engineering DLLs come from the installed TIA Portal environment and are not redistributed. V15.1, V16, V17, V18 and V19 API builds pass MCP/desktop checks; V16–V18 were checked using V19 compatibility APIs. Native project acceptance is narrower. V20/V21 SDK validation remains pending; V21 uses a separate modular assembly family. See the [compatibility matrix](plugin/API-COMPATIBILITY.md) and [build configuration](docs/BUILDING.md).

### Build and install the plugin

For analysis of exported content without TIA, use the separate [direct offline profile](plugin-offline/README.md):

```powershell
powershell.exe -NoProfile -File build/Build-OfflinePlugin.ps1
```

That package contains three direct tools and four scoped Siemens skills, requires Windows x64/.NET 8, and has no framework service, Python runtime, native attachment or controller route. It analyzes supplied XML/L5X/PLCopen content, HMI references/bindings/impact and classic/Unified text-list translations. Its installer skips framework preparation. Static/package checks and a disposable MCP/Codex loading check are separate acceptance steps. The engineering package described below remains a separate profile.

Install/select the reviewed offline package with `.\InstallMcp.cmd -Package 'C:\packages\reviewed-offline.zip' -NoPause`. This stages the standalone plugin and selects retained bytes behind a stable app-owned launcher/cwd outside the checkout and disposable plugin caches. It does not start MCP or edit Codex settings. Publish the returned stable binding through one serialized host-settings update, then check a fresh connection. See [launcher deployment and verification](docs/STABLE-LAUNCHER.md). The root `InstallAndRun.cmd` and `Run.cmd` remain desktop GUI commands.

For `siemens_offline_analyze`, pass `input` as one JSON string encoding the described operation object. `siemens_offline_describe.inputSchema` applies to the decoded object; the [offline guide](plugin-offline/README.md) includes an exact call example and input limits.

The [native direct candidate](plugin-native/README.md) restores the existing TIA engineering implementation through a standalone stdio host, with 56 declared tools, four native workflow skills, revision-pinned guidance, explicit detach and bounded private-worker/parent/EOF lifetimes. Build it without starting any runtime:

```powershell
powershell.exe -NoProfile -File build/Build-NativePlugin.ps1 -TiaPortalVersion V15.1
```

This candidate has no gateway or shared-service dependency. Normal installation requires an acceptance receipt bound to the exact package for disposable native edits, compile, save/reopen and restoration. The [native launcher guide](docs/NATIVE-LAUNCHER.md) describes installation, editable safeguards and extension staging. Building a candidate preserves the accepted offline installation. Source builds and package hashes alone do not establish native engineering acceptance.

The earlier framework engineering profile remains available for existing deployments. Build that separate profile for the installed API:

```powershell
git clone https://github.com/votecoffee/SiemensMCPServer.git
cd SiemensMCPServer
powershell.exe -NoProfile -File build/Build-Plugin.ps1 -TiaPortalVersion V15.1 -FrameworkWheel 'C:\packages\universal_codex_tools-0.20.0-py3-none-any.whl'
```

The build prints the ZIP path and creates its SHA-256 sidecar under `artifacts/`. Pass that exact ZIP to the installer, keeping the sidecar beside it:

```powershell
powershell.exe -NoProfile -File build/Install-CodexPlugin.ps1 -Package 'C:\path\to\plugin.zip'
```

The installer installs the standalone Siemens Codex plugin with its app-owned framework gateway (framework 0.20.0 / MCP Python 2.3.0). Python 3.13 is required; exact dependencies are installed offline from the verified bundle into a dedicated per-user runtime. Use `-PrepareOnly` to verify and stage a package without changing Codex settings. Load the installed tools and skills in a new Codex chat. See the [plugin guide](plugin/README.md).

For that optional profile, `universal-codex-tools` / `universal_tools` identify the versioned [shared framework dependency](https://github.com/votecoffee/CodexMCPBroker), not a universal plugin. The framework repository's newer source does not upgrade this app's reviewed wheel automatically. The [separate Windows manager](https://github.com/votecoffee/CodexMCPBroker/blob/main/docs/service-management.md) has its own installer/runtime and needs no Codex connection.

Fresh installations and upgrades always install the standalone plugin. Obsolete integration-choice files do not affect installation. Concurrent installers using one root are rejected before settings changes.

Version 0.18.2 also retains [evidence-backed request reconciliation](plugin/APP-HOST.md#reconciled-requests-and-upgrades) for upgrades after independently reviewed interrupted work. Original error/uncertainty receipts and replay protection remain intact; the installer does not acknowledge outcomes automatically.

## Usage

### A working saved-file pipeline in 24 seconds

![Inspect an XML export, preview a translation, write a new review copy, then reopen and verify it](assets/screenshots/translation-pipeline.gif)

The animation presents actual CLI results from the included synthetic example. It updates one English translation, preserves the Spanish value and original XML, and verifies the candidate bytes on readback. It performs no native TIA or controller operation.

From the extracted Windows ZIP:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\examples\RunDemo.ps1
```

The demo creates a fresh folder with the review XML and four JSON receipts. See [the runnable example](examples/translation-review), [media provenance](assets/screenshots/README.md) and [project branding](assets/branding/README.md).

### Desktop GUI

Double-click [InstallAndRun.cmd](InstallAndRun.cmd) in the project root, or run:

```powershell
.\InstallAndRun.cmd
```

It builds the V15.1 desktop GUI, installs it under `%LOCALAPPDATA%\SiemensMCPServer\Desktop`, adds **SiemensMCPServer (V15.1)** to the Start menu with an application icon, and opens the GUI. No administrator access is required for the app installation. Building requires a .NET 8 or newer SDK, .NET Framework 4.8 targeting support and the selected installed Openness API. Later, use the Start menu shortcut or [Run.cmd](Run.cmd) to launch without rebuilding.

For another installed API, use `.\InstallAndRun.cmd -TiaPortalVersion V19`. Add `-TiaPortalInstallVersion V19` when an older API is supplied by that installation; `-NoShortcut` skips the Start menu entry. Each update uses a fresh application folder and retains earlier versions. These commands install the GUI only; Codex plugin setup remains separate. See [desktop installation options](docs/DESKTOP.md#install-and-launch).

Both root commands accept `-Help` and `-NoPause`. Use `InstallAndRun.cmd -InstallOnly` to install without opening the GUI, and `Run.cmd -CheckOnly` to verify the selected installation without launching it. Quoted paths with spaces/Unicode are forwarded through the shared command wrapper; failures return a nonzero exit code.

Open the project in TIA Portal, attach to its process and select a target labeled **Comfort / Advanced**, **Unified** or **PLC**. Classic targets retain selected-screen/folder export, all-screen export, screen XML import, screens-only import and complete-HMI export/import. Unified and PLC targets show a resource browser with selected/whole-target exports, native resource-folder imports and export-bundle imports. Imports leave the project unsaved; inspect and compile before saving explicitly.

Classic screen imports check the receiving HMI across all screen folders before dispatch. A number owned by a different screen blocks the import even with Overwrite selected. The blocker identifies both screen names and destination paths. If the existing screen must be removed, review it through the separate native deletion workflow before preparing the import again.

**Unified transfers depend on the selected API. V19 supports native tag/script transfers, but has no native screen or text-list transfer route. PLC transfers require a verified Offline state.** See [desktop usage](docs/DESKTOP.md) and [classic screen workflows](docs/CLASSIC-DESKTOP.md). The plugin ZIP packages the MCP server and workers; install the desktop application separately with the command above. Its generated DLLs and configuration stay beside the executable.

### Safeguards settings

Desktop 1.3.0 adds **Safeguards...** for the shared desktop/MCP policy: write permissions, native deletion and overwrite ceilings, import/Save confirmations, preview expiry, request limits, project scope and evidence folders. Open the editor without connecting to TIA with `Run.cmd -Safeguards`. Host 0.15.0 reads the same per-user policy before subsequent protected operations; scheduler changes require a host restart. MCP still requires `--allow-writes` and client permission. Mandatory integrity checks are visible and remain enforced. See [all settings and their exact scope](plugin/SAFEGUARDS.md).

### CLI

Launch the server from a built package or its build output. It communicates over stdio and requires an MCP client:

```powershell
& .\Mcp\bin\Release\V15.1\net48\SiemensMCPServer.Mcp.exe --tia-version=V15.1
```

Writes are disabled by default. Add `--allow-writes` when applying changes, compiling, archiving or saving is intended. Optional `--artifact-root` and `--extensions-root` arguments choose local output directories. `TIA_PORTAL_VERSION` can also select the engineering version.

### Engineering workflow

1. Open the intended project in TIA Portal.
2. Discover compatible APIs and processes; attach using the exact process ID and project path. Allow the Siemens access prompt if shown.
3. Inspect the returned HMI or PLC target and its capabilities.
4. Read the resource, preview changes and review the diff and candidate hash.
5. Apply the matching plan once, inspect native readback, compile and save explicitly.

An MCP client can begin with these discovery calls:

```text
tia_list_versions()
tia_list_processes()
tia_get_api_capabilities()
```

Direct native clients keep one owning stdio connection: attachments, preview plans and worker generations belong to that host. Read the current guide, attach to an explicit process/project and invoke the direct live tool schemas. A transport that starts a fresh host for every call cannot carry an attach/preview/apply sequence. Explicit `tia_detach` releases the Openness attachment and previews without saving or closing user TIA. Preserve uncertain outcomes and inspect native state; do not replay an old plan or switch hosts to bypass retained evidence.

New native source separates lightweight discovery connections from bounded native/worker workspaces. Explicit detach drains workers before returning a workspace to its discovery budget. Older installed roots retain their original admission behavior until they exit; the [native launcher guide](docs/NATIVE-LAUNCHER.md) gives budgets, transition limits and validation boundaries.

Only the earlier framework profile requires explicit [app-service startup](plugin/APP-HOST.md#installation-and-private-state) and acquisition of `siemens-engineering`. Keep that context for the workflow. A stopped service is reported without automatic launch/restart. Direct profiles require no service/context acquisition. The desktop **Safeguards...** editor controls the native connection ceiling and Job memory along with the other shared policy settings.

### Reload feature workers

Stage a trusted worker bundle, then call `tia_reload_extensions` for its module. Successful reload preserves the TIA attachment and invalidates outstanding previews; reread before another edit. Host changes require a host upgrade. See [extension development and updates](plugin/EXTENSIONS.md).

Comfort extensions build screen/tag packages from native XML prototypes and validate supplied PLC bindings. Review generated files before native import; see the [Comfort package workflow](plugin/COMFORT-PACKAGES.md).

PLC extensions export readable native SCL/STL/DB/UDT source, search it and read API-supported cross-references. They require explicit PLC/object paths and verified Offline state; see [PLC inspection](plugin/PLC-INSPECTION.md).

Project extensions provide bounded [library metadata browsing](plugin/LIBRARY-INSPECTION.md) and [multilingual project texts](plugin/PROJECT-TEXTS.md). Version 0.12.0 extracts comments, descriptions, captions and text values by category/path and explicit active culture pair, then previews exact translation updates with native workbook evidence. Source-language changes require opt-in; apply uses a fresh snapshot and native import/readback. The companion `build/Edit-ProjectTexts.ps1` extracts complete retained workbooks or prepares disk-only candidates. The bundled [library](plugin/skills/inspect-libraries/SKILL.md) and [project-text](plugin/skills/inspect-project-texts/SKILL.md) skills describe selection and paging.

The native host supports [concurrent requests](plugin/CONCURRENCY.md). Direct MCP clients can run pure local analysis in parallel worker processes (two jobs by default, configurable with `--analysis-parallelism=1..8`); native operations and transactions retain one FIFO STA lane. The standalone framework gateway currently serializes calls to its native backend. Queued native requests can be cancelled before dispatch, and `tia_list_extensions` reports lane limits, active/queued work and worker IDs. Reload drains active generations; conflicting edits retain their fingerprint guards.

The project-text import route requires a 0.12.0 host upgrade/reconnect once; later translation logic can reload on the same contract. V15.1 native extraction has been exercised; import/rollback and Unified/PLC category acceptance remain pending. The desktop GUI does not yet expose this project-text workflow. See [API compatibility](plugin/API-COMPATIBILITY.md) and [native validation status](plugin/NATIVE-ACCEPTANCE.md).

Comfort workers support [layout](plugin/COMFORT-LAYOUT.md), [styled captions](plugin/COMFORT-SCREEN-TEXTS.md), [control/group copies](plugin/COMFORT-SCREEN-ITEMS.md), [symbolic tag/connection rebinding](plugin/COMFORT-REFERENCES.md) and [event/animation copies with explicit owner links](plugin/COMFORT-BEHAVIORS.md). The 0.10.4 host/worker fixes native V15.1 `ObjectName` controls and `#ID` references, including import readback comparisons. Upgrade/reconnect the host before staging this Comfort bundle; subsequent compatible workers can reload through the same `classicReferences` contract. See [native XML compatibility](plugin/EXTENSIONS.md#classic-native-xml).

Comfort worker 0.10.5 adds layout for horizontal/vertical lines with one zero extent, updates their primary endpoints and dependent bounds together, exposes control `TabIndex` values for reviewed copies, and preserves exported composition positions when copying behaviors. Inconsistent line geometry is rejected before scalar-edit staging. These worker changes reload on host 0.10.4 or newer. The 0.10.5 host additionally owns runtime shutdown cleanup and records failed readback artifact paths; obtaining those host changes requires an upgrade/reconnect.

Comfort worker 0.11.0 adds [project reference analysis](plugin/HMI-REFERENCE-ANALYSIS.md), Rockwell L5X/PLCopen declaration import, member/type/array/alias binding checks and proposed-change impact reports. A companion command reads complete export folders and large controller files directly. These read-only operations reload on host 0.10.4 or newer; native connection partners and runtime behavior require separate checks.

## Development

Run the offline tests from the repository root:

```powershell
dotnet test Tests/SiemensMCPServer.Tests.csproj -c Release -p:RestoreLockedMode=true
dotnet test Offline.Tests/SiemensMCPServer.Offline.Tests.csproj -c Release -p:RestoreLockedMode=true
dotnet test Launcher.Tests/SiemensMCPServer.Launcher.Tests.csproj -c Release -p:RestoreLockedMode=true
```

[Build configuration](docs/BUILDING.md) covers API selection, desktop/MCP builds, packaging and protocol checks. Offline tests do not establish native project or runtime acceptance.

Keep machine-specific notes, project exports, acceptance evidence, logs and customer data outside the checkout or under the ignored `.local/` directory. `artifacts/`, IDE caches and build outputs are also ignored. See [contribution guidelines](CONTRIBUTING.md).

## API

The installed plugin exposes 14 stable discovery/invocation tools backed by 51 Siemens engineering operations. The native .NET executable also retains its 51 direct MCP tools. See [gateway usage and lifecycle](plugin/APP-HOST.md). Their descriptions and JSON schemas are available through MCP `tools/list`.

- `tia_*`: API/process discovery, project attachment, status, archive/save/reopen and extension discovery/reload.
- `siemens_*`: current workflow/reference discovery and pinned reads, plus a read-only capability/doctor report; no engineering context is required.
- `hmi_*`: Comfort/classic and capability-checked Unified inspection, previews, edits, transfers and compilation.
- `plc_*`: offline PLC inspection, previews, transfers, source generation and compilation.

See the [plugin guide](plugin/README.md), [feature coverage](plugin/FEATURE-COVERAGE.md) and [workflow skills](plugin/skills) for operation-specific requirements. No OpenAI API key is required to connect this local server; the repository does not include a model-calling application or public HTTP service.

## Maintainers

[@votecoffee](https://github.com/votecoffee).

## Contributing

Questions and bug reports are welcome through [GitHub Issues](https://github.com/votecoffee/SiemensMCPServer/issues). Pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md), use sanitized fixtures, run relevant checks and state native-validation limits.

## License

[MIT](LICENSE) © 2026 votecoffee. Packaged dependency notices are in [plugin/licenses](plugin/licenses). Siemens software and SDK assemblies are supplied separately by Siemens.
