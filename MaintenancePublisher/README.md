# Exact maintenance publisher

This data-only .NET Framework library supports one operator-side publication:
the retained `26.1102.113912` baseline to the immutable reviewed
`26.1103.142259` runtime ZIP. It has no executable entry point, MCP SDK or Siemens
API reference. Its JSON dependency matches the native launcher's pinned version.

Use Windows PowerShell5.1 for the operator entry. Its host guard avoids JSON
assembly conflicts with PowerShell Core; it does not change any installed runtime.

The library links the original V1/V2 validator and adds the exact publication
check through a partial class. Original checks and historical proof roles remain
required. It does not replace or rebuild the tested runtime. The operator bundle
has its own source commit and externally checked manifest.

Use [the maintenance guide](../docs/NATIVE-MAINTENANCE-ACCEPTANCE.md) for building,
read-only validation and separately authorized publication. Rebuilding a future
runtime still requires its own new application stamp and acceptance.
