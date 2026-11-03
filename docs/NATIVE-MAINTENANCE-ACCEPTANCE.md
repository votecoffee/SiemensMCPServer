# Scoped native maintenance adoption

The normal native installer retains its original full native acceptance gate.
An additional receipt format, `siemens-native-maintenance-acceptance-v1`, permits
one narrowly reviewed maintenance migration without claiming new engineering
edit, compile, save or reopen results for the candidate.

V1 supports the accepted `26.1026.092143` installed baseline and the exact
reviewed lifecycle/retention sources through `26.1028.124155`. Other baselines,
unreviewed maintenance implementations, native object changes, feature-worker
changes, dependency changes or launcher changes require the full gate. This is
not a general permission to label a release as maintenance.

## Exact retention follow-up (V2)

`siemens-native-maintenance-acceptance-v2` supports only the retained
`26.1028.140421` package (`5c327a2b680b1d620fcb048d96150b9baa21d74d486f1f9c0468912d45f052e9`)
and snapshot (`4d74d02aff90237ebae40ef28e919970e17b20b07e9d2a227fa1b0a1e382bfb6`).
It revalidates the complete hash-pinned V1 acceptance chain, including all four
original proof roles and the original Comfort scope. Historical pointer values
remain historical evidence; the current pointer, policy, complete runtime and
twelve approved launcher assets are checked separately. The launcher's physical
path, bytes and last-write times remain unchanged. A copied launcher used for a
metadata test does not establish Siemens approval for that copy.

Only these reviewed runtime deltas from commit
`53a39a88b1f45a8006873a2ae08f5b03daa19d94` are recognized:

| Source | Previous SHA-256 | Reviewed SHA-256 | Change |
| --- | --- | --- | --- |
| `Mcp/NativeIndexCommand.cs` | `08b1545b83c546396d1831ffd0b285060c57a46bd9d7cebdf7415aba6a40a818` | `de5490567b1f5e90997cdfa7d9666f5a1424ac0d840a688eb2a86969d5b33393` | Buffered, bounded management diagnostics. |
| `Mcp/NativeIndexMaintenance.cs` | `974c7a6a4d441bda245106cf46e0f36e75f2230db1f7d402da1ea63c03e1cb19` | `2fad17def513870a5ca64ab7cc18db125ecff5f87200f9d377c4a0a54f093f4c` | Retained directory scope, per-entry deadlines and finite scheduling diagnostics. |
| `Mcp/NativeIndexWindows.cs` | `2c36f90eee021aa8e6d054ad35f63601c46de5bf548630662453f67c095f6b12` | `60f14b06995d6ff0b1b3ac8c5843429b594a360d0bdfd0f31d0d65473d33c777` | No-delete ancestor handles permit child atomic writes while retaining ancestor/reparse/physical-leaf checks. |
| `Mcp/Program.cs` | `795f893f23d833029a823fa70dce105788483d129cf6d17cd88d9d624e03b50c` | `14c62314953fda46fc52a92803166bef2fe42dbdb3da7bdeaf147f1bb92c9770` | Queue automatic maintenance after metadata setup and before SDK readiness. |
| `Mcp/NativeIndexTrace.cs` | Absent | `5478ba86ea27e60b535d322575e97377f7f36d44871835acecb25d0f635a4321` | Allowlisted phase/outcome/error/timing data; deferred publication avoids changing the reference preimage during scanning. |

Additional native, worker, dependency, runtime or build-script substitutions are
rejected. The two installer entry points are separately hash-pinned: they
recognize V2 and pass through its independently supplied acceptance-bundle hash.
They still invoke the leased data validator and require independent review and
the original selection compare-and-swap. Validator source and version inputs are
explicit complete-delta inputs. The 128-entry bound, 32-entry reserve, deadlines,
reference fences, legacy admission and UNKNOWN barriers remain in force.

V2 retains the four proof roles, with these exact bindings:

- `scope` and `worker-lifetime` reuse their original, separately hashed V1
  receipts and tested package. They do not claim to exercise the new scheduler.
- `retention` requires the already-reviewed `26.1102.091119` management package,
  its exact actual apply receipt and independent review. Its 32 moves and 128
  preserved originals remain attributed to that one completed command. Old
  synthetic fixture receipts cannot replace it; no second management run is
  needed to create a V2 receipt.
- `metadata` requires the new candidate package itself: one private cycle with
  112 owned synthetic history entries plus its live launcher generation,
  automatic retention of 17 entries, 96 active before EOF and 95 after EOF.
  Readiness, the 56-tool schema, pinned guidance, doctor, detach, automatic
  retention and natural EOF must finish inside the same 20-second bound.
  Original Job membership/actor accounting and all history file metadata must
  be preserved. Empty-index readiness alone cannot satisfy this role.

The V2 receipt has `format`, `candidateZipSha256`, `candidateSourceCommit`,
`baseline`, `retainedMaintenance`, `retentionReview`, `delta`, `proofs`, `review`
and `newNativeSemanticsTested: false`. Installation-specific receipt and review
hashes stay in this private bundle; they are not constants in the public
validator. `retainedMaintenance` references the exact retained V1 receipt;
`retentionReview` references the independently accepted management review, whose
`actual_receipt_sha256` must match the retention proof reference. The V2 review
binds the candidate ZIP/source commit, baseline
snapshot, retained acceptance, management review, complete delta and every proof
package/receipt hash. Pending metadata or review remains a refusal. Source or
pure-model test success is not a production acceptance receipt or authorization
to install, attach to TIA or publish a provider configuration.

V2 also requires `-ExpectedAcceptanceSha256 <independently-reviewed-bundle-hash>`
on the existing install command. The installer and leased validator both check
that external binding before accepting the bundle. The six-argument V1 validator
refuses V2; omitting the new binding cannot fall back to the full-native path.
This permits separately reviewed instance-specific evidence without broadening
the fixed code/package allowlists or reusing another installation's approvals.

## Exact immutable 142259 publication

The separate [operator publisher](../MaintenancePublisher/README.md) supports only
`26.1102.113912` package
`00db61896b82113ba15fcbf380c4a792eccc77a58fa54da79b5954246b11814f`
and snapshot
`c7816768e51d834beac1a113ee89028ee77d956764318821a99dfb21819fbdba`
to the exact `26.1103.142259` ZIP
`c6fed4f8b67f5d8080657eb549a35f9ff56d2c749a1e6bda0544db27f476aab8`.
It uses `siemens-native-maintenance-publication-142259-v1`, revalidates the retained
V2/V1/native/scope/worker/retention chain and checks the actual physical
installation, full runtime inventory, policy, approved asset bytes/times and CAS.
The original V1/V2 entry points keep their original meaning.

The new bundle binds independent source and actual mechanism reviews through
separately supplied hashes. The actual proof retains its first deliberate
refusal, production sixty-second wakeup and same-root fresh preparation. Its
startup limit is twenty seconds; the background cooldown does not extend startup
readiness. This adds no native engineering scope and does not replace historical
native or worker evidence.

Run the operator entry in Windows PowerShell5.1 (`powershell.exe -NoProfile -File`),
which uses the same .NET Framework4.8 runtime as the validator. PowerShell Core
can preload a conflicting JSON assembly and is rejected before validation.

Build a separately reviewed operator bundle using
`build/Build-MaintenancePublisher.ps1 -OutputDirectory C:\packages\publisher142259`.
Invoke its `Publish-Reviewed142259Maintenance.ps1` entry with explicit `-Package`,
`-InstallRoot`, `-AcceptanceReceipt`, `-ExpectedSelectionSha256`,
`-ExpectedAcceptanceSha256`, `-ExpectedSourceReviewSha256`,
`-ExpectedActualReviewSha256`, `-PublisherManifest` and
`-ExpectedPublisherManifestSha256`. Preserve the existing launch-write setting
with `-AllowWrites` when the current installation requires it. Machine-specific
receipts, hashes, paths and commands stay outside the public repository.

The default command only validates; it creates no normal staging or selection.
Use the physical installation root from its current retained installation record.
After reviewing the concrete result, adding `-Publish` invokes the existing
publication body under its lock and repeats full validation. There is no pilot
fallback or full-native boolean substitution. Publisher files and their original
ancestor directories remain leased through loading and publication.

The immutable runtime and approved launcher are not rebuilt by this operator
change. The publisher's source commit and manifest are separate provenance.
Final publication still requires its one-root normal metadata, default automatic
maintenance and EOF result, then coherent future provider binding. Live roots
retain their generations; failed or uncertain final checks remain blockers.

## Original V1 contract

The receipt contains these required fields:

| Field | Binding |
| --- | --- |
| `format` | Exactly `siemens-native-maintenance-acceptance-v1`. |
| `candidateZipSha256`, `candidateSourceCommit` | The immutable clean candidate package and its source input manifest. |
| `baseline` | Exact installed package ZIP reference, selection and snapshot hashes, policy hash, launch-write permission and all twelve launcher asset hashes and last-write FILETIME strings. |
| `nativeBaselineReceiptSha256` | The already-retained original full native receipt under the target's `acceptance/` directory. Its scope remains attributed to that historical build. |
| `baselineBridge` | Hash-pinned accepted native integration review linking the installed baseline to the same original native screen fingerprint. |
| `delta` | Hash-pinned complete ordered source delta, including additions/removals and exact before/after hashes. |
| `proofs` | Four unique hash-pinned roles: `metadata`, `scope`, `worker-lifetime`, `retention`, each bound to its actual tested package. |
| `review` | A separate approved review binding this candidate, baseline, native receipt, bridge, complete delta and every proof hash. |
| `newNativeSemanticsTested` | Must be `false`. New native acceptance booleans are rejected in this format. |

Each file reference is an object with an absolute local `path` and exact
`sha256`. Receipt and evidence JSON reject duplicate keys, including case
aliases. Unknown receipt fields, missing proof roles, failed or uncertain
outcomes and mismatched hashes refuse adoption.

The data-only validator loads into the installer process. It does not call the
backend's entry point, initialize MCP, obtain a workspace, start a worker, attach
to TIA or operate the desktop. It verifies package inventories and holds input
read leases through publication, suppressing access-time updates without restoring persisted timestamps. The normal publication lock and exact pointer
compare-and-swap still apply. Existing policy and empty-override requirements
are checked; the normal route must retain its absent extension override.

Runtime source hashes must match the reviewed retention implementation. Every
other native/worker source remains unchanged from the installed baseline. The
new validator and reviewed installer changes are explicit source-delta inputs.
Version source text is included as `maintenance-version-inputs.json` and checked
against fixed templates, allowing timestamp changes without allowing extra code
or MSBuild behavior through a version-file exception.

Metadata proof must show the actual 56-tool schema and clean EOF. Scope proof
must retain complete observations and wrong-user/session negative controls.
Worker proof must show a real local analysis worker and confirmed detach/drain.
Retention proof must show actual early CLI prepare/apply/second-prepare,
128 preserved synthetic originals, 32 moves, 96 remaining active and no further
moves. Synthetic outcomes stay `UNKNOWN`; these files never attest production
claims or native project acceptance.

The review is an explicit local approval record, not a publisher signature or
an automatic inference from passing tests. Keep machine/project-specific
receipts and raw evidence outside tracked source, normally under ignored
`.local/`. A pending review (`approved: false`) is a refusal, not authorization.

After review and separate deployment authorization, the existing command accepts
the scoped receipt:

```powershell
.\InstallMcp.cmd -Native -Package 'C:\packages\native.zip' -AcceptanceReceipt 'C:\review\maintenance.json' -ExpectedSelectionSha256 '<exact-current-pointer-sha256>' -AllowWrites -NoPause
```

Installation records label this as `acceptanceKind: maintenance-scope`, retain
the maintenance receipt hash and inherited scope, and leave
`nativeAcceptanceReceiptSha256` unset. Neither staging nor pointer publication
proves an already-open chat has activated the new backend. Preserve existing
clients and uncertainty records; verify the selected route separately after
authorized publication.
