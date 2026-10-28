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
of the four engineering workspaces. It does not request an engineering workspace,
promote its Job, clear a native barrier, or move its own live claim before exit.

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

Old writers do not update the new epoch. Maintenance consequently rescans all
references with both writer fences retained, before entering the short launcher
mutex/resource-byte-zero section. The ten-second scan bound also bounds this
exclusion phase; it is not part of initialization or a readiness wait. The
full immutable-owner audit stays in that same fenced ten-second phase. It does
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
