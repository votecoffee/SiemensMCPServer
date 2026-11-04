# Classic V15.1 screen preflight

The Comfort feature worker exposes the local operation `validate_native_screen`. Supply an absolute `sourceDirectory` containing one native screen XML and its original companions, `expectedXmlSha256` for the exact XML bytes, and `targetVersion: "V15.1"`. The operation reads files and returns a report and complete source inventory/hash. It does not edit, import, compile, save or establish native/runtime acceptance.

The profile checks strict XML byte encoding, duplicate XML IDs, duplicate names within each `ScreenItems` composition, actual external-file companions and these targeted conditions:

- V15.1 rejects `Hmi.Dynamic.VisibilityAnimation` owned by `Hmi.Screen.Group`. Visibility owned by a child `GraphicView` is not rejected by that group rule. No automatic relocation of bindings occurs; preserve the authored tag, ranges, visibility value and unique IDs when reviewing a repair.
- `SymbolicIOField` in `TwoState` mode can use inline text without a `TextList`. Other unassigned symbolic list selectors remain blocking by default. This is a scoped check, not a complete animation/control support matrix.

Optional `baselineDirectory`, `expectedBaselineXmlSha256` and `allowUnchangedBaselineWidgets: true` qualify an existing unassigned selector only when its uniquely identified native subtree, whitespace and IDs are unchanged. Both complete resource inventories and whole-file XML hashes are retained. This is authored-baseline qualification; a baseline file alone does not prove prior native acceptance. Cloned/rebased IDs, changed widget whitespace or changed content do not qualify. Known native rejections, duplicate IDs/names, missing companions and bad encoding cannot be waived this way.

The shared native import gate also rejects the known V15.1 group-visibility pattern. Classic GUI imports preflight selected XML before dispatch and stop a batch after a native failure. Disposed/disconnected Openness handles invalidate the cached attachment instead of being reused. Earlier successful imports can already have changed the unsaved project; retain their outcomes and inspect rather than replaying the package.

Validation preserves input bytes and filenames. Native subtree copying and ID/TargetID rebasing already use the reviewed classic screen-item path; narrow scalar edits preserve unrelated widget formatting. Arbitrary group animation support and native import/compile/runtime acceptance remain separate.
