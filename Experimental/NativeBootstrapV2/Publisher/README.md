# Bootstrap v2 migration publisher

This experimental, data-only .NET Framework 4.8 command prepares and publishes an initial ABI-v2 closure alongside an existing native v1 installation, and compatible backend updates after that migration. It never starts TIA, the MCP backend or feature workers, edits Siemens approval, changes Codex settings or switches the normal route. Normal installers do not invoke it.

## Identity and coexistence

V1 continues reading `launcher/current.json`. V2 reads only `launcher/bootstrap-v2-current.json`, which pins its launcher SHA-256, contract DLL SHA-256, snapshot SHA-256 and clock contract. Both use the same physical installation root, `launcher/snapshots`, `r`, active-claim ledger, mutexes, reference fence, resource registry and unchanged capacity limits. A missing v2 selector never falls back to v1.

The plan freezes all twelve existing v1 root assets. Stage creates exactly three new root assets: `SiemensMCPServer.NativeLauncherV2.exe`, its `.config` and `SiemensMCPServer.NativeBootstrapV2.dll`. All nine shared dependencies must already match the package and are skipped entirely. Existing identities, hashes, creation/modification times and security must still match at stage and publication. Access/change times are not approval preconditions because existing processes can read the files; the publisher never restores timestamps. Sanitized controls compare the full captured metadata of all twelve v1 assets.

Only a clean review package with complete member, runtime and launcher inventories is accepted. Runtime and selector paths are derived from hashes. The selector also binds `bootstrap-v2-scan10000-preflight2000-moves3000-v1`; its indexed marker must name this exact selector and match the root/runtime contract DLL.

## Prepare and review

Build explicitly from the repository root:

```powershell
dotnet build Experimental/NativeBootstrapV2/Publisher/SiemensMCPServer.BootstrapPublisherV2.csproj -c Release -p:RestoreLockedMode=true -o .local/bootstrap-v2/publisher
$publisher = (Resolve-Path .local/bootstrap-v2/publisher/SiemensMCPServer.BootstrapPublisherV2.exe).Path
```

Set `$installedRoot`, `$package`, `$packageSha256` and `$plan` to the exact reviewed physical root, immutable review ZIP, its SHA-256 and a new external plan path. Keep the package, plan and review outside the managed installation. Prepare reads the installation without writing it; it writes only the new external plan:

```powershell
& $publisher prepare --root $installedRoot --package $package --package-sha256 $packageSha256 --plan $plan
if ($LASTEXITCODE -ne 0) { throw 'Prepare refused; retain evidence.' }
```

Independently review the actual package and plan before creating an operator review. The exact JSON fields are:

```json
{
  "format": "siemens-bootstrap-v2-transition-review-v1",
  "status": "stage-and-v2-selector-only-approved",
  "planSha256": "<exact plan SHA-256>",
  "packageSha256": "<exact package SHA-256>",
  "selectorSha256": "<selector SHA-256 from the plan>"
}
```

This receipt records the operator's concrete decision. It is not a signature, Siemens approval or authorization to switch a route or run native operations. Do not generate it before the independent review. Record its exact bytes/hash externally as `$review` and `$reviewSha256`, and the plan hash as `$planSha256`.

## Stage and selector publication

These are separate, explicit actions. They use the existing `publication.lock` and the same reference-writer mutex, shared lease and durable epoch protocol as v1. Maintenance exclusion blocks them. Stage writes a durable intent before creating the runtime, three new assets and immutable shared snapshot. It verifies the closure and records the new assets' physical identities. It leaves both selectors untouched.

```powershell
& $publisher stage --plan $plan --plan-sha256 $planSha256 --review $review --review-sha256 $reviewSha256
if ($LASTEXITCODE -ne 0) { throw 'Stage refused or incomplete; retain all evidence. Do not replay.' }
```

Publication freshly checks all preimages, the same plan/review binding, completed stage evidence and the staged assets' identities. After a durable publication intent it atomically moves a new selector into the previously absent fixed v2 path. It never overwrites a selector. V1's pointer, policy and frozen root assets remain unchanged.

```powershell
& $publisher publish-selector --plan $plan --plan-sha256 $planSha256 --review $review --review-sha256 $reviewSha256
if ($LASTEXITCODE -ne 0) { throw 'Publication refused or incomplete; retain all evidence. Do not replay.' }
```

An existing runtime, v2 asset, selector, consumed plan or incomplete intent refuses. There is no force, rollback, adoption or retry mode. Preserve partial files and journals under `state/bootstrap-v2-staging` for independent review; a new plan does not clear an unsettled attempt. Neither command starts a process to test native access.

## Native approval handoff

Before a later, separately authorized disposable TIA test, retain the completed stage receipt and record the v2 launcher's final physical path, SHA-256 and UTC modification FILETIME from its `stagedIdentity`. Siemens approval belongs to that exact executable identity and TIA version. Approve it through Siemens' normal prompt; do not automate registry writes. Preserve the launcher bytes and modification time during future compatible backend updates. Rebuilding, moving or touching it can require a new approval.

Native acceptance and any later Codex route switch require their own concrete review. This command intentionally provides neither operation.

## Compatible backend updates

The separate backend-update protocol preserves all fifteen existing root identity files: the twelve v1 assets and the three final v2 assets. The candidate package must contain identical copies of all twelve v2 launcher payloads; none is copied to the installation. Its runtime contract DLL must match the frozen root contract. Neither the clock contract, TIA API version nor snapshot write policy may change. Build the backend and publisher with `-p:BootstrapV2ContractPath=<verified frozen DLL>` so the contract project is not rebuilt. Independently verify the DLL's SHA-256 before building and again in the package. Never rebuild the launcher for this operation.

Prepare reads the actual selected v2 closure and freezes the fifteen asset identities plus v1 pointer, policy and exact prior v2 selector:

```powershell
& $publisher prepare-backend-update --root $installedRoot --package $package --package-sha256 $packageSha256 --plan $plan
if ($LASTEXITCODE -ne 0) { throw 'Backend prepare refused; retain evidence.' }
```

After independent review, use a separate exact operator receipt with format `siemens-bootstrap-v2-backend-update-review-v1`, status `backend-stage-and-selector-only-approved`, and `planSha256`, `packageSha256`, `previousSelectorSha256` and `selectorSha256` copied from the reviewed plan. Pin the receipt's exact hash; an initial-migration receipt cannot authorize a backend update.

```powershell
& $publisher stage-backend-update --plan $plan --plan-sha256 $planSha256 --review $review --review-sha256 $reviewSha256
if ($LASTEXITCODE -ne 0) { throw 'Backend stage refused or incomplete; do not replay.' }
& $publisher publish-backend-selector --plan $plan --plan-sha256 $planSha256 --review $review --review-sha256 $reviewSha256
if ($LASTEXITCODE -ne 0) { throw 'Backend publication refused or incomplete; do not replay.' }
```

Stage writes only a new immutable runtime, snapshot and journal under `state/bootstrap-v2-backend-updates`; both selectors remain unchanged. Publication uses the same publication lock and reference-writer protocol as the initial migration. Under that cooperating-publisher lock it checks the exact prior selector, writes a durable intent and atomically replaces only the v2 selector, retaining the old file at `previous-selector.json`. A strict preimage lease and a separate read/write/delete-sharing observation handle first prove the same original file. The strict lease is released before replacement, since Windows ReplaceFileW can fail with sharing error 32 when it remains open. The observation handle stays retained across replacement and proves the previous selector's bytes and physical identity reached the backup. Primary metadata reader sharing is unchanged. The new closure, fifteen identity files, v1 pointer and policy are freshly verified before the completion receipt. Old runtime leases continue protecting existing readers. This is not a kernel compare-by-hash primitive against arbitrary external writers; the existing publication lock is part of the protocol. Unexpected replacement/readback retains uncertainty without rollback or retry.

Incomplete attempts in either initial-migration or backend-update history block both protocols. No identity-file write, timestamp restoration, Codex route change, native approval or process launch is performed. A later connection check requires separate authorization for that reviewed candidate.

## Review a V2 write-capability promotion

`prepare-write-promotion` requires the selected V1 snapshot to allow writes and the selected V2 snapshot to be read-only, with both selecting the same TIA version. It reuses the validated V2 runtime and produces an immutable candidate snapshot that changes only `allowWrites` to `true`. The plan pins the exact V1 pointer, policy, old V2 selector, source snapshots and fifteen fixed launcher assets. Prepare writes the plan to a new external path.

```powershell
& $publisher prepare-write-promotion --root $installedRoot --plan $plan
```

After independent review, bind the exact plan and selector hashes in a separate operator receipt. The write-promotion review has its own format and status:

```json
{
  "format": "siemens-bootstrap-v2-write-promotion-review-v1",
  "status": "v2-write-capability-selector-only-approved",
  "planSha256": "<exact plan SHA-256>",
  "previousSelectorSha256": "<previous selector SHA-256 from the plan>",
  "selectorSha256": "<candidate selector SHA-256 from the plan>"
}
```

```powershell
& $publisher publish-write-promotion --plan $plan --plan-sha256 $planSha256 --review $review --review-sha256 $reviewSha256
```

Publication uses the shared publication lock and reference-writer lease, holds the policy and V1 pointer preimages, and replaces only the V2 selector after verifying the new snapshot. It retains the original selector at `previous-selector.json` under `state/bootstrap-v2-backend-updates/<plan-id>`. An incomplete promotion blocks other publication attempts through that shared history. Existing backend updates continue to inherit the current write flag.

The launcher flag permits the backend to apply its existing execution and write safeguards. The policy file, approved executable, contract, V1 selector and Codex configuration retain their separate roles. Native approval, disposable TIA acceptance and any future Codex route change each require their own review.
