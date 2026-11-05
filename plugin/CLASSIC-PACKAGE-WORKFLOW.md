# Authored classic import packages

Choose the receiving importer before packaging. XML validation establishes properties of the XML bytes; it does not establish that an import folder is recognizable, that its manifest matches, or that TIA accepted it.

## GUI category folder

**Import Complete HMI** recognizes a root containing `ExportSummary.txt`, or exactly one immediate child with that marker. A README or manifest alone does not identify the root. A Screens-only prepared import can use this layout:

```text
prepared-import/
  ExportSummary.txt
  transfer-manifest.json
  Screens/
    052/
      Example.xml
```

For authored resources, label the summary explicitly. Include exactly one `OK` record for each intended nonempty category, with the native resource type matching that directory:

```text
Prepared classic import package
Provenance: authored; no native export/import performed
OK     Screens
```

Here `OK` declares prepared category contents. It is not a receipt of successful native export/import. Do not synthesize successful native history, mark unrelated categories `OK`, or use an omitted XML file to request deletion. Preserve native filenames, folder mapping and real sidecars.

After the marker, resources, README and other delivery files are final, have the producer write `transfer-manifest.json` with `format: "siemens-transfer-files-v1"` and `files` records containing each relative `path`, byte count `bytes` and lowercase `sha256`. Include every file except the manifest itself. Refresh it after any packaging change. A differently structured `manifest.json` is not accepted by this verifier.

Use `hmi_prepare_classic_export_bundle` on the exact marked root with explicit `categories` and `folderNames=[]` (or reviewed native folder mappings). It checks the marker, one unambiguous selected-category record, nonempty category directories, native resource types, companions and the source manifest when present. Existing native GUI exports can lack a source manifest; retain that limitation. For an authored GUI handoff, require `sourceManifestVerified: true` in the conversion report. A missing marker blocks preparation even when every XML file passes its own validator.

For a GUI delivery, retain the original marked category folder and its verified source manifest. Review all category directories present: the GUI imports present recognized categories and does not use the converter's `categories` argument to restrict them. Keep only intended import categories in a prepared delivery. The converter preserves source bytes and writes a separate indexed MCP bundle; that output is not the GUI category folder.

## Indexed MCP bundle

For `hmi_preview_import_bundle`, use the converter's returned `artifactDirectory`. Its `export-index.json`, `conversion.json`, native resource/companion files and generated `transfer-manifest.json` are verified together. Do not hand that indexed directory to **Import Complete HMI**, or call an unmarked directory of XML files a complete GUI import package. `build_screen_package` / `Write-ComfortPackage.ps1` also produce indexed MCP bundles, rather than GUI category folders.

TextLists-only preparation has its own folder/ZIP discovery and metadata gate; follow the [TextLists workflow](CLASSIC-TEXT-LIST-WORKFLOW.md). Do not generalize that discovery behavior to other categories.

Record three separate results: package recognition/inventory verification, applicable XML metadata validation, and native import/readback/compile acceptance. When only packaging changes, exact unchanged XML hashes can justify reusing the earlier XML report within its original version/profile scope. Recheck the package marker, category records and complete manifest. Native acceptance remains not-run until separately authorized and observed.
