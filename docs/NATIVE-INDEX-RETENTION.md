# Native lifecycle diagnostics and retention limits

The mutable backend records lifecycle stages under the app-owned
`state/launcher-stages/` directory when launched through the stable native entry.
Each file is bound to the executable PID and creation time. It contains backend
entry, installed metadata lifetime/parent identity, stop request, host stopping,
work-admission request, main-return intent, forced-drain-exit intent and maintenance
attempt diagnostics. It does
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
of the four engineering workspaces. It does not request an engineering workspace,
promote its Job, clear a native barrier, or move its own live claim before exit.

New roots publish an exact PID/creation/image participant record. Before work can
dispatch, the root advances a durable reference epoch and holds a shared file
lease through native/local work, worker lifetime and detach drainage. Maintenance
requires the exclusive lease. After metadata/reference/resource initialization,
the backend requests its coalesced background scan before SDK readiness. It does
not wait for the scan. Requests are limited to one per minute per backend; doctor
can request that same lane without waiting for it. A scan is bounded to10 seconds,4096 text
files and32MiB total. The commit revalidates the epoch, all active IDs, owners and
claim preimages under the exclusive fence, both exact launcher mutex spellings
and existing resource-ledger byte zero. Automatic preflight refuses after500ms
and retains its original shared1000ms commit/move clock. Explicit manual
preflight allows2000ms, followed by a separate1000ms batch/move clock starting
immediately before the first durable batch or intent write. Cancellation is
checked before that write. There is no automatic retry of a partial batch.

Windows process-image comparisons use fully rooted canonical paths with ordinal
case-insensitive matching. PID and creation time still must match exactly;
different paths, unregistered owners and uncertain live resource members retain
their existing refusal behavior. Original records are never rewritten to change
their spelling, ownership or outcome.

Legacy writer coverage includes the exact reviewed `26.1104.010313`
version/snapshot/backend tuple. Its source contract retains the same SID/session
execution slots and reference writer lease before dispatch. Coverage still needs
the pinned code bytes, matching live owner identity and complete SID/session
observation; a version string alone is insufficient. Maintenance must retain all
sixteen execution exclusions and the exclusive reference lease. Covered live
owners remain protected, and resource history or uncertain ownership still blocks
archival. Missing participant records are not recreated on another owner's behalf.

Reference enumeration and full-file reads use four bounded reader lanes. Each
owns an independent directory scope, joins its reads before releasing handles
and yields results in input order. The consumer still hashes and decodes every
file and builds the complete sorted reference inventory. At most four read tasks
are outstanding; buffered raw records are bounded to40MiB, with the original
8MiB per-file,32MiB aggregate,4096 reference-file and16384 entry limits.
Directory scopes cache only original ancestor handle chains. Every traversal
still inspects each original handle; inspection results are never cached.
Physical-path queries start with512 characters and fall back once to the
original32768-character maximum when Windows reports insufficient space. Both
file-lease identity queries and post-open directory checks use this fresh
handle query. API flags, prefix normalization, error/length checks and final
path comparisons remain unchanged; no path result is cached. The focused
old/new control measures allocation separately from installed scan latency.
Buffer resizing follows the [Windows API size contract](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfinalpathnamebyhandlew).
Automatic/background scans retain their10s budget. The explicit manual command
uses a fixed30s budget for Prepare and the full fresh Apply/Restore validation,
including its owner audit under the retained writer exclusions. It reports that
budget on stderr and in the Prepare response. This selects no new launcher/CLI
flag and changes no saved policy or plan schema. Cancellation, full reference
inventory, stale-plan checks and original read joins remain required. The manual
short-lock window is nominally up to3000ms plus the bounded final inventory,
result-write and handle-release tail. A deadline check does not preempt an
individual filesystem call. Automatic500/1000ms semantics, nonblocking lock
acquisition, resource caps and15s automatic-host shutdown remain unchanged.
The CLI declares both preflight budgets and the manual write/move clock anchor.
An earlier refused plan is never replayed after updating this budget; prepare
and independently review a new complete plan against the installed version.

Each fresh scan precomputes owner PID spellings. Reference matching recognizes
whole ASCII digit runs of length1..10 in one pass and retains only requested PID
tokens, bounded by the128 claims. Leading-zero spelling remains significant;
longer runs do not produce embedded shorter tokens. Generation and creation-time
strings still match literally and case-sensitively anywhere, including overlaps.
There is no reference-result cache, decoding shortcut or reduced file inventory.

Automatic retention acquires the reference exclusion and all sixteen legacy
admission leases before its one complete preparation. It hashes every reference,
including typed lifecycle files, selects only proven-dead unreferenced claims,
and keeps those same exclusions through the owner audit and final short CAS.
There is no earlier unfenced plan whose complete fingerprint can be invalidated
by a peer's harmless lifecycle append. New metadata claims remain independently
visible: an unregistered owner blocks the scan, or an arriving claim invalidates
the final exact index comparison. Registration and execution still require the
reference writer lease. Busy exclusions refuse without dispatch. One app-owned
lane coalesces requests and permits at most two later, fresh attempts, sixty
seconds apart, after a narrowly identified pre-write contention/index refusal or
an owner still waiting to register. It stores no reviewed plan, reserves no native
workspace and creates no extra process. The owning host's drain token cancels a
pending delay and is checked before commit writes. Main awaits the lane's current
attempt after host disposal and before any main-return intent. The existing host
drain fence keeps its original configured deadline; joining does not extend it.
A pre-intent scan cancels before commit. Once a batch may exist, the current
one-second commit unit finishes or fails with its evidence retained. A genuine
post-write failure latches an uncertainty barrier in the owning lane, so shutdown
returns a failed result instead of reporting clean EOF. If the existing drain
fence expires, its forced/uncertain exit remains authoritative. An attempt marks
write risk before creating its batch; after that point it can never request a retry. An
incomplete batch, invalid data, changed preimage, scan/commit deadline or uncertain
write does not enable another attempt. There is no repeating timer or move-intent
replay. A new request after exhaustion still observes the existing cooldown.

The finite lane can restore headroom after a quiescent metadata burst without
another MCP launch or client request. It does not promise progress through a
continuing burst, unregistered/unknown owners or a native writer that remains
active: after three total attempts it stops and retains the refusal/barriers.
Actual startup, EOF cancellation and installed timing require their own exact
package gate; synthetic controls do not establish those acceptance results.

Manual externally reviewed apply and restore retain their separate full rescan
and epoch/writer checks. Apply still compares the complete reference fingerprint
and selected identities with the reviewed plan; automatic mode cannot skip that
manual validation. All paths share the unchanged short commit, preimage checks
and durable move intents. The automatic scan and owner audit share the existing
ten-second exclusion deadline; a blocking OS call can delay observation of it,
and a late observation refuses before entering the commit.

Each scan retains original directory handles with data-read access and read/write
sharing, without delete sharing. It checks those handles for reparse conversion
on every traversal and checks the physical leaf path after opening it. Directory
child append and atomic replacement remain available. Each file still receives
its own bounded read, SHA-256, file identity and security snapshot; claim access
times remain suppressed. Original claim bytes, ACLs and all four timestamps remain
part of the existing commit comparison. Directory pinning is scoped to one scan,
not a persistent path cache. The selected automatic10s or manual30s budget is
checked while enumerating reference entries as well as while reading them.

Maintenance diagnostics contain only an allowlisted mode, phase, outcome, error
category, HRESULT and phase durations. One finite record is buffered until the
attempt ends, so it cannot change the reference inventory between prepare and
apply. The `execution-exclusion` duration within `phases` measures the automatic
reference exclusion from acquisition through release, including legacy refusal.
It overlaps the sequential phase durations and must not be added to their sum.
This adds an allowlisted duration name, retaining the same seven-field schema;
older readers may conservatively refuse unfamiliar diagnostics. Refused manual
comparisons identify epoch, writer eligibility, reference hash or selected claims
with existing phase names. Automatic attempts use the existing bounded lifecycle
sink. A CLI attempt
writes one event, at most4096 bytes, beside its external review plan under an
action/PID/creation-bound name, with a250ms best-effort flush. It does not write
that diagnostic into the managed root. No exception message, caller argument or
native payload is retained. In-memory status distinguishes queued and running
attempts; an abrupt stop can still leave no final diagnostic. These records never
attest original process exit or native outcomes.

Earlier scheduling does not bypass the immutable launcher: at128 active claims,
the launcher refuses before entering the backend. Use the existing independent
reviewed maintenance entry for that case. Clients that pin version, package and
selection identities must be updated coherently before activating another runtime.
Older retention readers can conservatively refuse unfamiliar lifecycle schemas;
retain that evidence and review the selected reader rather than deleting it.

The audited host from source `a78b8e3` retains a `NativeDirect-v1` mutex
through its entire lifetime. Source `163dee0` (version `26.1026.092143`) uses the
same namespace and acquires its execution lease before local, extension or native
work. Its four workspace mutexes are a subset of the original sixteen; maintenance
acquires that same set once. Metadata and in-memory version selection do not write
engineering artifacts; detach drains workers before releasing execution admission.
For these exact pinned backends, snapshots and loader, maintenance may keep an
unknown or live row protected while excluding it as a writer. It nonblockingly
retains **all sixteen** per-user/session admission mutexes beside the new reference
fence. An already-held, unqueryable or reentrant
lease refuses maintenance; partially acquired leases are always released. No
existing owner is stopped or displaced. Current native work therefore wins over
maintenance. While exclusion is held, new native work can be refused before
dispatch; metadata discovery remains independent of these leases.

Old writers do not update the new epoch. Automatic preparation therefore scans
all references with both writer fences retained. A manual reviewed-plan apply or
restore takes its independent rescan under those same exclusions before entering
the short launcher mutex/resource-byte-zero section. The selected scan bound
(automatic10s, explicit manual30s) also bounds the scan/audit exclusion phase;
it is not part of initialization or a readiness wait. The
full immutable-owner audit stays in that same fenced scan phase. It does
not consume the short launcher-lock preflight budget. The short ledger commit
then checks the epoch, exact active IDs, resource barriers, source leases and
selected owners/preimages. No excluded owner can resume native dispatch between
these phases; new or removed claims invalidate the exact index check.

The old mutex namespace is local to a Windows user and session. A read-only
process handle establishes exact creation time, image, token user and session.
It requests query/synchronize and token-query access only. When that handle is
unavailable, a bounded local `Win32_Process` query can establish an absent original
or a different creation identity. DMTF microsecond precision is accounted for; it
must not invent PID reuse. A projected WMI row cannot establish token ownership,
so a matching original without readable token scope remains blocked. The fallback
uses the existing Windows .NET Framework `System.Management` assembly, with no
added SDK/service or helper executable. At most one fallback query can remain in
flight, with a1000ms caller wait bound; measured complete local queries exceeded
the previous500ms bound. The ten-second scan and twenty-second MCP startup limits
are unchanged. A timeout or incomplete scope proof refuses maintenance. This is
writer eligibility only: the original row/identity and terminal fact stay UNKNOWN.

This narrow compatibility bridge is only for stateless legacy roots: any resource
history owned by such a protected row blocks the bridge. Workers can outlive a
host briefly, and an external TIA process is not covered by its mutex. Live/unknown
private workers, outstanding/unconfirmed native dispatch, unreviewed code/scope
and incomplete retention batches remain barriers. Explicitly released attachments
have no owning RPC stream, but their native/project uncertainty remains in the
reference scan. The existing resource byte lock alone never substitutes for writer
exclusion. Unsupported legacy versions still require independent operator review.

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
