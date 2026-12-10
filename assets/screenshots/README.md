# Application and workflow media

`desktop.png` is an unmodified, previously captured V15.1 desktop application in its detached state. It contains no customer project, target or engineering data. The current GUI also includes the Safeguards button; this earlier capture illustrates the import/export layout.

`translation-pipeline.gif` is a 24-second animation rendered from actual CLI receipts produced by the maintained synthetic example in `examples/translation-review`. It illustrates inspect → preview → write a new copy → reopen and verify. It is an animated presentation of saved-file results, not a recording of a native TIA import or controller operation.

Reproduce the demo with `RunDemo.ps1`, then render the animation and social image with `scripts/render_release_media.py --receipts <demo-output> --output assets`. Rendering requires Pillow and the Windows Segoe UI/Consolas fonts. Keep source paths and private receipts outside the public assets.
