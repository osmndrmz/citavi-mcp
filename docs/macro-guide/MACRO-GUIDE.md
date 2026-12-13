# Macro User Guide (Option C — Without Admin Rights)

Use this option if `C:\Program Files (x86)\Citavi 6\AddOns\` is locked by IT policies. It installs completely in user space (`%APPDATA%\citavi-mcp\`) and requires **no administrator rights and no Python**.

## Step 1: Install in user space

1. Unpack `citavi-mcp-v<version>-macro.zip` into any folder (e.g., `Downloads\citavi-mcp-macro`).
2. Double-click **`Setup.cmd`** (or run `powershell -ExecutionPolicy Bypass -File .\install-macro.ps1`).

`Setup.cmd`:
- Copies `CitaviMcp.AddOn.dll`, `citavi-mcp.exe`, and `StartCitaviMcp.cs` into `%APPDATA%\citavi-mcp\`.
- Automatically registers `"Citavi"` (`%APPDATA%\citavi-mcp\citavi-mcp.exe`) in Claude Desktop if Claude Desktop is detected.

## Step 2: Start Citavi MCP in Citavi

Because `CitaviMcp.AddOn.dll` is not in Citavi's global `AddOns` folder under Option C, Citavi does not auto-load it on startup — start it once per Citavi session with the macro:

1. Open Citavi and open a project.
2. Press **`Alt+F11`** (or open **Tools > Macro Editor**).
3. Choose **File > Open**, select `%APPDATA%\citavi-mcp\StartCitaviMcp.cs`, and press **`F5`** (Run).

You will see the confirmation dialog (port `8765`, config path, and HTTP endpoint). From this point on until you close Citavi, all 84 MCP tools — plus **Tools > Citavi MCP** in Citavi's menu bar — are active!

## Step 3: Connect other AI clients (optional)

With the macro running in Citavi:
- Open **Tools > Citavi MCP** in Citavi's menu bar and click **Add** next to any installed AI client (Claude Code, Antigravity, Gemini CLI, Codex, Cursor, VS Code, Windsurf).
- Or point any stdio MCP client manually to `%APPDATA%\citavi-mcp\citavi-mcp.exe`.

## Troubleshooting

- **"Not found: ... CitaviMcp.AddOn.dll":** Re-run `Setup.cmd` so `CitaviMcp.AddOn.dll`, `citavi-mcp.exe`, and `StartCitaviMcp.cs` exist in `%APPDATA%\citavi-mcp\`.
- **AI client timed out waiting for Citavi:** Start Citavi and run `StartCitaviMcp.cs` (`Alt+F11` -> `F5`) before asking your assistant to use Citavi tools (under Option C, auto-starting `Citavi.exe` alone does not auto-load the add-on until the macro is run).
- **Logs:** Check `%APPDATA%\citavi-mcp\citavi-mcp.log` (or open it directly from **Tools > Citavi MCP > Open citavi-mcp.log**).
