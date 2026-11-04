# Experimental native bootstrap ABI v2

This source-only implementation stages recovery before the original launcher's claim acquisition. It is excluded from normal builds and installers. It does not replace the approved v1 launcher, alter a framework dependency, create a broker process or activate a Codex route.

The v1 boundary remains concrete: `NativeLauncher/Program.cs` creates `Generation` before executing the backend. At 128 active claims the backend cannot run recovery. Abrupt process death can bypass v1 disposal. V2 uses the same physical root, immutable selection decoder, ledger mutex and 128-claim bound; a fresh ledger would bypass accounting.

## Implemented sequence

1. The distinct `SiemensMCPServer.NativeLauncherV2.exe` reuses the unchanged v1 `Selection` code, pins the complete runtime closure and requires an indexed `bootstrap-v2.json` marker. The marker fixes ABI 2, the exact launcher/type, clock contract and contract DLL hash. That DLL must match the launcher's retained contract. A v2 backend's ordinary executable entry refuses direct dispatch.
2. A launcher-owned `MarshalByRefObject` bridge captures and retains the original process query/synchronize handle. Its selection DTO comes from that actor, pinned snapshot and startup policy. It accepts no caller actor, snapshot, ledger path or permission flag.
3. The selected backend establishes `OwnedWorkerJob` and `NativeHostLifetime` exactly once, with existing discovery admission and policy limits. A recovery-only observer checks inherited stdin pipe state without consuming transport bytes. It is bounded-drained exactly once before SDK dispatch; the existing `NativeInputStream` then observes EOF, while the original parent/drain guards remain active. A failed observer handoff prevents SDK dispatch and retains uncertainty. Reference participation uses the exact v1 or v2 executable name; diagnostics retain the existing strict schema. No extra forwarding process exists.
4. `ExistingRecoveryV2` invokes the staged `BootstrapV2` engine entry before its own claim. It retains the full writer/reference/file/security/epoch/intent audit and unchanged capacity limits. Its explicit clock contract is a 10-second scan, 2-second preflight and an independent 3-second write/move clock starting before the first durable batch/intent. It does not call the 30-second manual path or alter automatic/manual defaults. Incomplete proof or cancellation dispatches no MCP host. Failed or started-write attempts are never replayed.
5. The original bridge freshly checks capacity under the existing launcher mutex and issues one own-actor claim token. Recovery's observed count is not a reservation. The token crosses the AppDomain boundary; lifetime objects and cancellation tokens do not.
6. The staged MCP entry skips duplicate lifetime/admission initialization. After host disposal, the backend checks its private Job and the existing typed resource ledger under its existing lock. Unknown workers, receipts or own resource barriers prevent retirement. Other generations remain untouched.
7. Managed return is recorded separately from an observed OS/native outcome. Only confirmed own drainage can request own-claim retirement. The bridge consumes the ticket before writing a durable return intent and moving that original claim. It checks the retained handle, destination file identity, bytes and security. It never restores its claim's timestamps. Dispose alone leaves an uncertain claim active; partial intents/moves are not retried.

Mutable startup policy is leased during recovery/admission and released after the acquisition attempt. Subsequent GUI edits remain possible. The private Job and discovery admission charge remain owned until OS teardown; lifetime disposal does not close a kill-on-close Job containing the live root.

## Source separation

`Backend/Backend.targets` is an explicit build opt-in. It substitutes eight narrowly changed source copies for the ordinary MCP program, reference registration, diagnostics, resource ownership and recovery/budget files. Original v1 files remain unchanged. `Backend/source-origins.json` records source and fork hashes over UTF-8 with CRLF normalized to LF, so checkout line-ending preferences do not invalidate a source comparison. `verify_source.py` checks them and prints the source differences. This inventory is review evidence, not publication authority or an executable-byte attestation. Changes to a baseline require explicit reconciliation.

V1 legacy tuple coverage remains exact and unchanged. A v2 root participates through the existing typed reference contract, not a new legacy filename allowance. An unregistered live or unqueryable v2 root is not granted legacy coverage. The explicit manual maintenance command remains the existing separate interface.

The marker's `clockContract` must be `bootstrap-v2-scan10000-preflight2000-moves3000-v1`. Only the staged bootstrap adapter calls that entry; there is no user-supplied mode or permission flag. Its distinct allowlisted diagnostic mode is `bootstrap-v2`. Ordinary automatic recovery still uses 10 s plus its shared 500/1,000 ms clock. Manual recovery retains 30 s plus 2 s and an independent 1 s phase.

V2 executable diagnostics live under `state/bootstrap-v2-stages/` with the exact v2 physical image and original PID/birth bound to that filename. The staged reader validates this path and the existing bounded stage/details schema; a bootstrap mode in a legacy stage path refuses. Older v1 readers see the new directory as ordinary reference text, conservatively protecting referenced v2 claims instead of rejecting the entire legacy diagnostic schema. Mixed-reader eligibility still requires independent review before production migration. The earlier full-index source control predates this diagnostic-only label/path change; its original evidence remains unchanged. A focused component control covers the new label and deadline classification.

The bootstrap writer-exclusion window is nominally up to 10 + 2 + 3 seconds plus the existing bounded final inventory/result-write/handle-release tail. Selection/loading and admission are separate startup steps; clock checks cannot interrupt a blocked Windows call. The inherited parent/EOF drain deadline remains the existing configured policy, 15 seconds in the isolated control. The external process fixture waits at most 25 seconds before retaining uncertainty and original handles; it never stops a peer or silently reruns a failed attempt.

The staged backend uses a separate NuGet lock path. Its pins match the ordinary backend; the only additional project dependency is this ABI library. Neither the solution nor existing installers automatically selects this experiment.

## Build and controls

From the repository root in PowerShell:

```powershell
dotnet build Experimental/NativeBootstrapV2/Launcher/SiemensMCPServer.NativeLauncherV2.csproj -c Release
$backendTargets = (Resolve-Path Experimental/NativeBootstrapV2/Backend/Backend.targets).Path
dotnet build Mcp/SiemensMCPServer.Mcp.csproj -c Release -p:StageFeatureExtensions=false "-p:CustomAfterMicrosoftCommonTargets=$backendTargets" -o .local/bootstrap-v2/backend
$testTargets = (Resolve-Path Experimental/NativeBootstrapV2/Tests/Tests.targets).Path
$env:SIEMENS_MCP_DIAGNOSTIC_ROOT = Join-Path (Get-Location) '.local/bootstrap-v2/controls'
dotnet test Tests/SiemensMCPServer.Tests.csproj -c Release "-p:CustomAfterMicrosoftCommonTargets=$testTargets" --filter 'FullyQualifiedName~BootstrapV2|FullyQualifiedName~ResourceOwnershipTests'
py -3.13 Experimental/NativeBootstrapV2/verify_source.py
```

The focused Windows file controls exercise actual recovery at 128 claims before the next own claim, original claim metadata preservation, cancellation, admission races, foreign tickets, uncertainty, one-use retirement and resource gating. Model dispatch creates no MCP connection, process or Job. The additional `Fixture/` project builds a separate net48 backend without Siemens or MCP SDK references; it can test the actual AppDomain bridge in an explicitly marked isolated root. Its execution uses unique synthetic admission names and preserves its files. It never substitutes for normal-route or native acceptance.

Observed development controls are deliberately separate. The earlier isolated net48 process at 128 refused before writing a batch when preflight took 907 ms against the original 500 ms limit; that fixture remains retained. A distinct headroom control passed the AppDomain bridge at 96 to 97 to 96. After the declared v2 clock change, one fresh net48 full-capacity fixture passed 128 to 96 recovery before admission, then 97 own claim to 96 natural own retirement, in the same original process. All 128 original records retained their bytes and complete captured metadata, with 32 retained UNKNOWN. The external observer confirmed exit 0 and an empty one-process/128 MiB Job; peak committed Job memory was about 33.7 MiB. No Siemens engineering assembly or MCP SDK was loaded.

That earlier 1-second-move control observed 203 ms commit preflight and 609 ms moves, so its timing alone does not show a causal improvement or universal reliability. Current boundary controls accept 907/2,000 ms and refuse 2,001 ms in the new preflight, accept 3,000 ms and refuse 3,001 ms in the v2 move phase, and preserve existing automatic/manual behavior.

A later matching full-backend metadata startup under the earlier 1-second move contract stopped before its initialize reply, with 24 of 32 move units retained and 104 claims still active. Independent readback verified every original byte and captured metadata field across all 128 records. The incomplete batch remains UNKNOWN and is not replayed. Its exact exception was not flushed before exit; the partial shape alone does not attest a deadline cause. The source now drains pre-SDK diagnostics through the recorder's existing bounded 250 ms flush window before returning, with a focused component check. A separately pinned v2 contract gives the move phase 3 seconds, justified by that near-boundary partial case and the earlier bounded 32-move manual result; neither change replays the consumed batch or changes installed v1 clocks.

The 3-second full-backend control subsequently completed recovery and own retirement with exit 0, but its initialize reply missed the unchanged 25-second probe deadline. Source review found the recovery timer still peeking alongside the SDK's synchronous pipe read. [Microsoft documents that PeekNamedPipe can block in that situation](https://learn.microsoft.com/en-us/windows/win32/api/namedpipeapi/nf-namedpipeapi-peeknamedpipe). The staged adapter now drains that observer before transport dispatch, and bounded stage records locate recovery return, claim acquisition, handoff, host construction and host run. Focused controls cover successful, failed and cancelled handoff without another transport loop just for instrumentation.

## Remaining migration work

No production v2 package, acceptance receipt, publication transition or installer route exists. Strict v1/v2 mixed-writer, EOF/cancellation, partial intent and native disposable acceptance still need a separately reviewed staged closure. Shared-installation timing and recurrence remain unproved. The full MCP adapter compiles but has not run a production MCP or TIA connection. Cross-AppDomain fixture success does not establish that broader acceptance.

A new executable requires its own Siemens approval. Any future migration must stage v2 beside v1, preserve the existing approved path/hash/modification time and twelve v1 assets, retain all old owners/UNKNOWN records, and use a separate publication and acceptance gate. Do not change the current installation to run these controls.
