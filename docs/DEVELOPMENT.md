# Development

## Local development

Prerequisites: [.NET 8 SDK](https://dotnet.microsoft.com/download) (compiles both `.NET Framework 4.8` projects cleanly on Windows and Linux).

### Build against local Citavi (Windows)

```powershell
# Citavi add-on (CitaviMcp.AddOn.dll)
dotnet build addon\src\CitaviMcp.AddOn -c Release -p:CitaviDir="C:\Program Files (x86)\Citavi 6\bin"

# Standalone stdio shim (citavi-mcp.exe)
dotnet build addon\src\CitaviMcp.Stdio -c Release
```

Or build and deploy straight to your running local Citavi installation with [scripts/deploy.ps1](../scripts/deploy.ps1).

### Build & test without Citavi (CI stubs)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-version.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File addon\ci-stubs\build-stubs.ps1 -OutDir addon\ci-stubs\out
dotnet build addon\src\CitaviMcp.AddOn -c Release -p:CitaviDir="$PWD\addon\ci-stubs\out"
dotnet run --project addon\tests\CitaviMcp.AddOn.Tests -c Release -p:CitaviDir="$PWD\addon\ci-stubs\out"
```

On Linux:

```bash
bash addon/ci-stubs/build-stubs.sh /tmp/citavi-stubs
dotnet build addon/src/CitaviMcp.AddOn -c Release -p:CitaviDir=/tmp/citavi-stubs
dotnet build addon/src/CitaviMcp.Stdio -c Release
```

> **Never install a DLL built against the stubs.** The stubs put every Citavi type into one
> assembly named `Citavi`. A DLL built that way references, for example,
> `[Citavi]SwissAcademic.Controls.BeforePerformingCommandEventArgs`. In the real Citavi that type
> lives in `SwissAcademic.Controls`, so `Addon.OnBeforePerformingCommand` no longer overrides
> Citavi's method. Citavi then reports every Citavi MCP menu command as unknown
> ("There is no command CitaviMcp.Status"). This is what broke 0.6.1 and 0.6.3. A build for
> installation needs `CitaviDir` pointing at Citavi's own `bin` folder (`Citavi.exe`,
> `SwissAcademic.dll`, `SwissAcademic.Citavi.dll`, `SwissAcademic.Controls.dll`,
> `Newtonsoft.Json.dll`). The build prints a warning when it detects the stubs.

### Structure of the solution

| Path | Purpose |
|---|---|
| `addon/src/CitaviMcp.AddOn/Addon.cs` | Add-on entry point + `[assembly: Guid(...)]`, attaches `ToolsMenu`, starts `BridgeServer` |
| `addon/src/CitaviMcp.AddOn/BridgeServer.cs` | Local `127.0.0.1` HTTP server (`/mcp`, `/rpc`), Bearer auth, `Origin` check |
| `addon/src/CitaviMcp.AddOn/BridgeConfig.cs` | `%APPDATA%\citavi-mcp\config.json` and `citavi-mcp.log` |
| `addon/src/CitaviMcp.AddOn/RpcDispatcher.cs` | RPC method registry, UI-thread dispatch (`Control.Invoke`), Citavi lookup helpers |
| `addon/src/CitaviMcp.AddOn/Cv.cs` | Reflection helpers handling Citavi 6 / 7 differences |
| `addon/src/CitaviMcp.AddOn/Serializer.cs` | Citavi objects -> JSON serialization |
| `addon/src/CitaviMcp.AddOn/Handlers/*.cs` | Citavi object-model handlers (`d.Read(...)` / `d.Write(...)`) |
| `addon/src/CitaviMcp.AddOn/Mcp/McpServer.cs` | JSON-RPC 2.0 MCP server & session handling |
| `addon/src/CitaviMcp.AddOn/Mcp/Tools/*.cs` | 99 MCP tool definitions & parameter schemas (regenerate [TOOLS.md](TOOLS.md) + `README.md` with `scripts\generate-tools-doc.ps1 -UpdateReadme` after changes) |
| `addon/src/CitaviMcp.AddOn/Mcp/Logic/*.cs` | Pure C# domain logic (`Citability`, `Crossref`, `BibIo`, `ProjectMerge`) |
| `addon/src/CitaviMcp.AddOn/ToolsMenu.cs` & `ClientIntegrations.cs` | **Tools > Citavi MCP** menu & AI client auto-configuration |
| `addon/src/CitaviMcp.AddOn/MenuIcons.cs` & `Assets/Icons/` | Embedded PNG/SVG icons for Citavi menus and MCP `serverInfo.icons` |
| `addon/src/CitaviMcp.AddOn/UiText.cs` & `Languages/*.json` | Translations of the add-on's screens. Write new screen texts as `T("English text {0}", value)` and add the English text with its translation to every file |
| `addon/src/CitaviMcp.Stdio/Program.cs` | Standalone zero-dependency `citavi-mcp.exe` stdio-to-HTTP shim |
| `addon/tests/CitaviMcp.AddOn.Tests/` | Zero-dependency C# unit tests covering tool catalog, MCP protocol, logic modules, and client config editing |

## Looking up the Citavi API

Citavi's object model is not formally documented. When adapting handlers:

1. Ask your AI client to call `citavi_describe_type` (e.g. `type_name = "Reference"`) or `citavi_find_members`.
2. Inspect the output against `Cv.cs` to add reflection fallbacks if Citavi 6 and Citavi 7 differ.

## Bring-up checklist

Run through this checklist on a **test project** (never your thesis/main project):

- [ ] Add-on and stdio shim build with 0 warnings against local Citavi
- [ ] `dotnet run --project addon/tests/CitaviMcp.AddOn.Tests -c Release` passes
- [ ] Citavi starts cleanly; `%APPDATA%\citavi-mcp\config.json` and `citavi-mcp.log` exist
- [ ] **Tools > Citavi MCP** appears in Citavi and shows **Status**, **Copy MCP URL**, **Add/Update** for installed AI clients
- [ ] `citavi_status` returns the real `citaviVersion`, `addonVersion`, and active project name
- [ ] `citavi_list_reference_types`, `citavi_create_reference`, `citavi_import_reference_by_identifier` (`10.1038/nature14539`), `citavi_search_references` succeed
- [ ] `citavi_create_category`, `citavi_assign_categories`, `citavi_assign_keywords`, `citavi_create_knowledge_item` reflect immediately in Citavi UI
- [ ] `citavi_attach_file`, `citavi_get_pdf_text`, `citavi_check_citability`, `citavi_highlight_in_pdf` work cleanly
- [ ] Close and reopen Citavi -> changes persist; test `readOnly: true` blocks writes
- [ ] On cloud projects: `citavi_list_open_projects` detects `isCloud`, `citavi_list_attachments(only_missing=true)` and `citavi_download_attachments` work
