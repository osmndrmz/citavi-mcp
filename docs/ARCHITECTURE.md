# Architecture

For why `citavi-mcp` moved from an external Python MCP server to a native C# MCP add-on + standalone `.NET 4.8` stdio shim, see [ADR 0002](adr/0002-native-csharp-mcp-and-stdio-shim.md).

## Overview

```
AI Client (Claude Desktop, Claude Code, Antigravity, Gemini CLI, OpenAI Codex, Cursor, VS Code, Windsurf)
   │
   ├── stdio JSON-RPC 2.0 ──▶ citavi-mcp.exe (.NET 4.8) ──┐
   │                                                      │  POST /mcp, DELETE /mcp
   └── Streamable HTTP ───────────────────────────────────┴─▶ 127.0.0.1:8765 (Bearer token)
                                                              │
                                                     CitaviMcp.AddOn.dll (inside Citavi.exe)
                                                       ├─ BridgeServer (HttpListener)
                                                       ├─ McpServer + 84 Tools + Logic/*
                                                       ├─ RpcDispatcher (Control.Invoke)
                                                       └─ Tools > Citavi MCP Menu & Icons
```

## Components

### 1. Citavi Add-on (`addon/src/CitaviMcp.AddOn`)
Loaded into Citavi as a `.NET Framework 4.8` WinForms add-on (or via `MacroEntry.Start()` in restricted environments). `[assembly: Guid(...)]` is required by Citavi 6 for hosting-form discovery.

- **`Addon.cs` / `MacroEntry.cs`:** Lifecycle entry points; start the `BridgeServer` singleton once per Citavi process, attach `ToolsMenu` to project forms, and read `BridgeConfig`.
- **`BridgeServer.cs`:** `HttpListener` bound exclusively to `127.0.0.1` (default port `8765`), enforcing Bearer token auth and local `Origin` header validation. Routes `POST /mcp` and `DELETE /mcp` to `McpServer`, and `POST /rpc` directly to `RpcDispatcher`.
- **`Mcp/McpServer.cs`:** Stateless/session-tracked JSON-RPC 2.0 MCP server supporting protocol versions `2025-11-25`, `2025-06-18`, `2025-03-26`, and `2024-11-05`. Delivers embedded `docs/CITATION-RULES.md` + workflow guidance in `initialize.instructions` and embedded brand icons in `serverInfo.icons`.
- **`Mcp/Tools/*.cs` & `Mcp/Logic/*.cs`:** Implements all 84 MCP tools natively in C#, including PDF citability enforcement (`Citability.cs`), Crossref metadata lookup (`Crossref.cs`), RIS/BibTeX parsing & export (`BibIo.cs`), and project comparison/merge (`ProjectMerge.cs`).
- **`RpcDispatcher.cs` + `Handlers/*.cs`:** Marshals all Citavi object-model operations onto Citavi's WinForms UI thread (`Control.Invoke`, configurable via `uiTimeoutSeconds`, default `300`). `Cv.cs` handles Citavi 6 vs Citavi 7 API differences via reflection.
- **`ToolsMenu.cs` + `ClientIntegrations.cs` + `MenuIcons.cs`:** Adds **Tools > Citavi MCP** across Citavi's workspaces (`ReferenceEditor`, `KnowledgeOrganizer`, `TaskPlanner`) to inspect add-on status, copy the `/mcp` URL, open `config.json` / `citavi-mcp.log`, and detect + Add/Update/Remove installed AI clients in user-space configs.

### 2. Standalone Stdio Shim (`addon/src/CitaviMcp.Stdio` -> `citavi-mcp.exe`)
A ~12 KB `.NET Framework 4.8` console executable using only BCL `System.Web.Script.Serialization` and `HttpWebRequest` (zero third-party DLLs):
- Configures BOM-less UTF-8 `stdin`/`stdout` (required by strict Node/JSON-RPC MCP hosts such as Claude Desktop).
- Reads `port` and `token` from `%APPDATA%\citavi-mcp\config.json` (with Store/MSIX `%USERPROFILE%\AppData\Roaming\citavi-mcp\config.json` fallback and `CITAVI_MCP_CONFIG` override).
- Auto-starts Citavi if needed (unless `CITAVI_AUTOSTART=0`), forwards newline-delimited JSON-RPC 2.0 messages to `POST /mcp`, tracks `Mcp-Session-Id`, and sends `DELETE /mcp` on shutdown.

## Thread & security model

- Citavi's object model is single-threaded WinForms STA; every Citavi read or write runs via `Control.Invoke` on a host form or desktop dispatch control.
- Pure computational logic (`Citability`, `BibIo`, `Crossref`, `ProjectMerge`) runs off the UI thread before dispatching Citavi mutations.
- No secrets are logged (`citavi-mcp.log`), non-local origins are denied (`403`), and `readOnly: true` in `config.json` rejects all `Write`/`Destroy` actions (`403 read_only`).
