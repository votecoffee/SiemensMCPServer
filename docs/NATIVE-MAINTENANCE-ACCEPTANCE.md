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
