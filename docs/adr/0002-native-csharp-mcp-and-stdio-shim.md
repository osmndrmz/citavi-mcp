# ADR 0002: Native C# MCP server inside the Citavi add-on with standalone stdio shim

- **Status:** accepted
- **Date:** 2026-12-13
- **Supersedes:** [ADR 0001](0001-addon-bridge-and-mcp.md)

## Context

Under ADR 0001, `citavi-mcp` consisted of a thin C# HTTP bridge inside Citavi (`CitaviMcp.Bridge`) paired with a separate Python 3.12 MCP server (`mcp-server`). While that separation validated the object model quickly, maintaining two runtimes created real operational friction on Windows:

1. End users and IT departments had to deploy Python 3.12, manage virtual environments or offline wheelhouses, and keep Python package versions synchronized with the Citavi DLL.
2. Launching an MCP tool paid an extra local hop (AI client -> Python stdio process -> HTTP -> Citavi add-on -> UI thread).
3. Client configuration required external helper scripts (`Connect-Claude.cmd`) rather than letting Citavi itself manage installed AI integrations.
4. Managed Windows environments frequently block external Python script execution or Store-hosted apps (`Claude-Data\claude_*`) from resolving user virtual environments.

## Decision

Move the entire MCP protocol implementation and all 84 tools natively into **`CitaviMcp.AddOn.dll`** (`.NET Framework 4.8`), paired with a minimal zero-dependency stdio-to-HTTP executable (**`citavi-mcp.exe`**):

1. **In-process MCP server (`CitaviMcp.AddOn.Mcp`):**
   - `BridgeServer` exposes `POST /mcp` and `DELETE /mcp` (Streamable HTTP, JSON responses) on `127.0.0.1` alongside the internal `POST /rpc` endpoint used by diagnostics and local callers.
   - `McpServer`, `ToolCatalog`, and `Mcp/Logic/*` (`Citability`, `Crossref`, `BibIo`, `ProjectMerge`) run natively in C# on top of `Newtonsoft.Json` already shipped with Citavi.
   - Citavi's **Tools > Citavi MCP** menu (`ToolsMenu.cs` + `ClientIntegrations.cs`) auto-detects AI clients installed on the machine and updates their user-space MCP configs in one click.
2. **Standalone stdio shim (`CitaviMcp.Stdio` -> `citavi-mcp.exe`):**
   - Compiled against `.NET Framework 4.8` (built into Windows 10/11) with no external NuGet/runtime dependencies (~12 KB).
   - Forwards newline-delimited JSON-RPC 2.0 stdin/stdout directly to `POST /mcp`, handles Citavi auto-start (`CITAVI_AUTOSTART`), handles MSIX `%APPDATA%` virtualization fallback, and emits BOM-less UTF-8.
3. **Remove the Python layer (`mcp-server/`):**
   - Eliminate all Python dependencies, wheelhouse archives, `setup.py`, and `Connect-Claude.cmd`. Unit tests move to a zero-dependency C# unit test runner (`addon/tests/CitaviMcp.AddOn.Tests`) compiled against CI stubs.

## Consequences

### Positive
- **Zero runtime prerequisites:** Windows machines only need two self-contained files (`CitaviMcp.AddOn.dll` + `citavi-mcp.exe`), eliminating Python 3.12, pip, and wheelhouse maintenance.
- **Native UX inside Citavi:** Users discover and configure AI clients directly from **Tools > Citavi MCP** without editing JSON/TOML manually.
- **Smaller attack & failure surface:** One codebase, one version number, fewer serialization layers, and zero drift between Python tool schemas and C# handlers.
- **Full MCP parity:** Direct Streamable HTTP clients connect natively to `/mcp`, while stdio clients seamlessly share the exact same 84-tool server via `citavi-mcp.exe`.

### Trade-offs / Neutral
- Development and unit testing require the `.NET 8 SDK` (to target `net48`) instead of Python; CI verifies Linux compilation via `addon/ci-stubs` and runs full C# unit tests on `windows-latest`.
- `CitaviMcp.AddOn` remains bound to `.NET Framework 4.8` as long as Citavi runs on .NET Framework.
