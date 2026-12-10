# Windows downloads and repository presentation

The Windows release is a prebuilt desktop application plus a self-contained x64 CLI. Consumers do not need the .NET SDK or a source checkout. Desktop/native use still requires the matching installed TIA Portal Openness API and .NET Framework 4.8.

## Build

Use a clean Windows checkout with the .NET SDK and the V15.1/V19 APIs installed. Choose fresh output and scratch directories.

```powershell
.\build\Publish-WindowsRelease.ps1 `
  -Destination 'C:\Releases\SiemensMCPServer-26.1210.1' `
  -DistributionVersion '26.1210.1' `
  -ScratchRoot 'C:\Build\SiemensMCPServer-release-unique-run'
```

The script builds the single-file CLI, both desktop profiles, both native worker profiles and their feature bundles. Catalog generation reads operation metadata without starting or attaching to TIA. It refuses bundled `Siemens.Engineering*` assemblies. Third-party licenses and runtime notices are included. `distribution.json` records the build-source commit and exact package file hashes. The distribution version is separate from the existing desktop/MCP component stamps and the CLI version.

Outputs are `SiemensMCPServer-Windows-x64.zip`, `SiemensMCPServer.Cli-win-x64.exe` and `SHA256SUMS.txt`. The ZIP includes an `Install.cmd` that installs the prebuilt desktop app for the current user, adds a Start menu shortcut, and retains the previous desktop selection. It does not install a Codex plugin or edit Codex settings. The standalone EXE alone runs saved-file operations; use the complete ZIP for native worker profiles.

## Verify and publish

1. Verify all ZIP entries and `distribution.json` file hashes. Check that no vendor API assemblies or private files are present.
2. Run `examples/RunDemo.ps1` against the built CLI. Inspect all four receipts and the review copy. Run the maintained CLI and distribution checks on Windows.
3. Test desktop installation and upgrade in a private install root and Start menu directory. A modified payload must fail before changing the active selection. Native import, compile and save acceptance remain separate.
4. Render the GIF/social assets from the actual successful demo receipts using `scripts/render_release_media.py`. Keep the source receipts outside the public tree. Inspect the images and confirm the GIF is 15–30 seconds.
5. Commit the reviewed source/media, push the release commit and create a versioned GitHub release. Attach the ZIP, standalone EXE and checksums. Read back release metadata and verify downloaded asset hashes before calling it published.

```powershell
gh release create v26.1210.1 --repo votecoffee/SiemensMCPServer `
  --target '<reviewed pushed commit>' --title 'Windows desktop and standalone CLI' `
  --notes-file '<reviewed release notes file>' `
  'C:\Releases\SiemensMCPServer-26.1210.1\SiemensMCPServer-Windows-x64.zip' `
  'C:\Releases\SiemensMCPServer-26.1210.1\SiemensMCPServer.Cli-win-x64.exe' `
  'C:\Releases\SiemensMCPServer-26.1210.1\SHA256SUMS.txt'
```

Use the GitHub repository's General settings to upload `assets/branding/social-preview.png`. Suggested repository topics are `siemens`, `tia-portal`, `tia-openness`, `wincc`, `wincc-unified`, `hmi`, `plc`, `industrial-automation`, `mcp-server`, `model-context-protocol`, `codex`, `windows` and `csharp`.

Keep release artifacts, checksums, acceptance receipts and unresolved failure evidence in retained ignored storage. Remove only completed, positively owned disposable build scratch after checking retained copies. Existing pinned installed applications and rollback/recovery records have their own reviewed update path.
