# Saved-export translation review

This synthetic example runs without TIA Portal. It changes one English value in a saved Classic text list, preserves the Spanish translation, and writes a new review copy. It performs no native import, compile, save or controller operation.

From the extracted Windows download:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\examples\RunDemo.ps1
```

From a source checkout, pass an already-built CLI:

```powershell
.\examples\translation-review\RunDemo.ps1 -Cli 'C:\Tools\SiemensMCPServer.Cli.exe'
```

The four steps inspect the original XML, preview the hash-bound edit, write a new copy using the reviewed candidate hash, then reopen and verify it. A fresh output directory holds the four JSON receipts and `MachineStatus-review.xml`. The original XML remains untouched. Nothing is overwritten on a repeat run.

Original input and candidate SHA-256 values cover exact file bytes. The semantic fingerprint is a separate identity. Native paragraph line breaks read as newlines; the editor keeps the paragraph and emits `br` elements. Native acceptance is a separate workflow.
