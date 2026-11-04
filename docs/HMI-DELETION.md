# Intentional HMI deletion

Use the existing `hmi_preview_delete_object` / `hmi_apply_object_plan` path. Importing a package with fewer XML files leaves the other native objects alone. No missing-file, wildcard or category omission is interpreted as permission to delete.

For one object, read its exact HMI/path and fingerprint, preview deletion, inspect the result and apply that exact plan ID/candidate hash once. For a list, supply `deletionManifestPath` to the same preview tool, selecting the containing HMI subtree and its current fingerprint. The manifest is an explicit local JSON file:

```json
{
  "format": "siemens-hmi-deletions-v1",
  "projectPath": "C:\\Examples\\Example.ap15_1",
  "hmiId": "<exact HMI ID returned by discovery>",
  "objects": [
    {
      "path": "p:ScreenFolder/p:Screens/n:ObsoleteHelper",
      "nativeType": "Siemens.Engineering.Hmi.Screen.Screen",
      "expectedFingerprint": "<64 lowercase hexadecimal characters from object read>",
      "screenNumber": 250
    }
  ]
}
```

Each of the 1..100 targets needs an exact native member path, supported type and fingerprint; classic screens also require their number. Named members, unique paths and a non-overlapping list are required. Roots, permanent areas, singletons, cycles, unsupported native deletion, wildcard expansion and parent/child overlap are rejected. The project/HMI and selected subtree must match. All targets are read again before native dispatch and each deletion gets an absence/count check without reusing the destroyed object handle.

Preview retains per-target native exports, the exact manifest, plan and hashes. It also exports API-visible HMI resources for a bounded static reference audit. Read `deletion-references.json`: known screen-name/number/link and structured parameter matches are reference candidates, not a proof that navigation is safe. Scripts, computed names, PLC/tag-driven navigation, runtime values and non-exportable browser/camera controls can remain unresolved. The report's hash is part of the reviewed plan.

XML and JSON exports are not always restorable screen backups. Apply therefore requires both Delete and Archive permission and an unmodified saved project. Under native exclusive access it creates a fresh native project archive before the deletion transaction and retains its path/hash in `deletion-restoration.json`. It never saves to satisfy that prerequisite. Save and compile remain separate tools. Archive restoration/reopen requires separate authorization; this server exposes no device-download operation.

The existing apply call consumes the plan before dispatch. `deletion-outcomes.json` records each target's progress, and `deletion-transaction.json` records a returned native commit/disposal boundary. A stale target, partial failure, lost/disposed native handle or uncertain outcome stops further dispatch and retains the evidence. No automatic replay or archive restoration is performed; a native transaction rollback is not assumed to have completed. Inspect the actual project and explicitly reattach after an invalidated session before preparing a new plan.

This implementation has synthetic/offline checks and build validation. Native import/deletion/restoration/compile/runtime acceptance is separate. Siemens documents explicit `Screen.Delete()` and protects the permanent area in its [screen-deletion API](https://docs.tia.siemens.cloud/r/en-us/v21/tia-portal-openness-api-for-automation-of-engineering-workflows/tia-portal-openness-api/functions-for-accessing-the-data-of-an-hmi-device/screens/deleting-a-screen-from-a-folder).
