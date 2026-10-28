# Native lifecycle diagnostics and retention limits

The mutable backend records lifecycle stages under the app-owned
`state/launcher-stages/` directory when launched through the stable native entry.
Each file is bound to the executable PID and creation time. It contains backend
entry, installed metadata lifetime/parent identity, stop request, host stopping,
work-admission request, main-return intent and forced-drain-exit intent. It does
not record tool arguments, project contents or an observed terminal code.

The sink is asynchronous in the same process, bounded to64 events and32KiB per
root, with at most4096 bytes per event. Queue producers do no file IO. Final flush
is best effort with a25ms wait ceiling; abrupt termination or unavailable storage
can leave incomplete diagnostics. Every record says observedTerminal=UNKNOWN.
A main return or forced exit intention is not proof the process actually exited
with that code, and is never native engineering acceptance.

The approved native launcher and its assets are unchanged. It still refuses a new
generation when128 JSON claims remain in state/active, before entering the
mutable backend. Normal returned EOF archives its claim; graceful parent-stop
return can also archive a failed-or-uncertain result. Forced termination can
bypass this disposal. Completed receipt directories do not consume the active
index bound. Metadata discovery and active engineering work remain separate.

The backend now has bounded managed retention and an independent maintenance
entry. These are candidate features until the exact package passes its deployment
gate. The approved launcher, its128 bound and its twelve assets stay unchanged.
Retention reserves the configured metadata capacity (normally32), independently
of the four engineering workspaces. It never acquires a workspace or metadata
slot, clears a native barrier, or moves its own live claim before process exit.

New roots publish an exact PID/creation/image participant record. Before work can
dispatch, the root advances a durable reference epoch and holds a shared file
lease through native/local work, worker lifetime and detach drainage. Maintenance
requires the exclusive lease. Its reference scan runs on a coalesced background
lane after host startup, with at most one request per minute; doctor can request
that same lane without waiting for it. A scan is bounded to10 seconds,4096 text
files and32MiB total. The commit revalidates the epoch, all active IDs, owners and
claim preimages under the exclusive fence, both exact launcher mutex spellings
and existing resource-ledger byte zero. Preflight refuses after500ms, and moves
stop after one second. There is no automatic retry of a partial batch.

Live or unverifiable legacy roots without the writer contract block automatic
retention. Live/unknown resource writers, unconfirmed child dispatch and incomplete
retention batches also block it. This is deliberate: the resource byte lock alone
does not serialize every old session-artifact writer. An existing full index with
those blockers needs a separately reviewed operator bootstrap; the candidate
does not reinterpret unknown owners as exited or add an unreviewed bypass.

Eligible claims must have a positively absent owner or a positively different
creation identity, with no generation, original PID or creation-time reference.
Only exact bounded lifecycle stage/participant schemas and typed retention plans
are classified as lifecycle metadata. Unknown fields or native payload refuse
that classification. Native/resource/session files remain reference barriers.

Claims move by same-volume rename into `state/retained-inactive/<batch>/`, keeping
original bytes, volume/file ID, security object including SACL, owner/group/DACL,
attributes and all four file timestamps. Durable intent records precede each move.
The original terminal exit remains **UNKNOWN**. Retention does not produce a
closed engineering receipt. The doctor result exposes the retained directory;
recovery must search both `state/active/` and `state/retained-inactive/` by generation
and exact original owner. Retained files remain in future reference scans.

The package includes `scripts/Maintain-NativeIndex.ps1`. It validates and leases
the selected runtime, then calls the existing backend's early maintenance branch
directly, before any MCP host, admission, worker or Siemens API initialization:

```powershell
.\scripts\Maintain-NativeIndex.ps1 -Root 'C:\Apps\SiemensNative' -Action prepare -Plan 'C:\Review\index-plan.json'
.\scripts\Maintain-NativeIndex.ps1 -Root 'C:\Apps\SiemensNative' -Action apply -Plan 'C:\Review\index-plan.json' -ExpectedPlanSha256 '<reviewed-raw-plan-sha256>'
```

Use the approved physical root, and keep review plans outside it. Apply checks the
exact reviewed raw hash, configured reserve and current reference snapshot; a
blocked plan cannot be applied. `-Action restore` uses the same reviewed plan and
requires exact source preimages, no overwrite, an unchanged epoch/index and room
within128. Partial batches require inspection rather than automatic restoration.
`-BackendRoot` may explicitly select code from a reviewed private installation
when the target's older backend lacks this command. It changes only the code
source: `-Root` and the plan still bind every state operation to the original
target index. This does not start the private launcher's MCP route or create a
replacement state directory. No framework runtime, TIA launch or desktop control
is involved. The script can prepare a review even when128 prevents MCP startup;
legacy writer blockers still require separate operator review.
