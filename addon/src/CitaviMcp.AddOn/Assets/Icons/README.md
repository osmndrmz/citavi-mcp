# Custom Menu & MCP Icons

Any `.png`, `.ico`, or `.svg` file placed in this folder is automatically embedded into
`CitaviMcp.AddOn.dll` during build (`CitaviMcp.AddOn.csproj`).

For live testing without rebuilding, you can also drop files with the same names into
`%APPDATA%\citavi-mcp\icons\`.

## Supported file names

| File | Used for |
|---|---|
| `citavi-mcp.png` | **Tools > Citavi MCP** menu icon (scaled to 16×16) and MCP `serverInfo.icons` PNG |
| `citavi-mcp.svg` | MCP `serverInfo.icons` vector icon (optional; falls back to built-in SVG if removed) |
| `claude_desktop.png` / `.ico` | Claude Desktop menu item |
| `claude_code.png` / `.ico` | Claude Code menu item |
| `antigravity.png` / `.ico` | Antigravity menu item |
| `gemini_cli.png` / `.ico` | Gemini CLI menu item |
| `codex.png` / `.ico` | OpenAI Codex menu item |
| `cursor.png` / `.ico` | Cursor menu item |
| `vscode.png` / `.ico` | VS Code menu item |
| `windsurf.png` / `.ico` | Windsurf menu item |
| `status.png` / `.ico` | `Status...` button |
| `copy_url.png` / `.ico` | `Copy MCP URL` button |
| `config.png` / `.ico` | `Open config.json` button |
| `log.png` / `.ico` | `Open citavi-mcp.log` button |
| `folder.png` / `.ico` | `Open Data Folder` button |

## Lookup priority

1. `%APPDATA%\citavi-mcp\icons\<name>.png` or `.ico` (runtime override, no rebuild needed)
2. `Assets\Icons\<name>.png` or `.ico` (embedded in `CitaviMcp.AddOn.dll`)
3. Real application icon extracted from the installed client's `.exe` (for desktop/CLI clients)
4. Built-in GDI+ fallback icon

Transparent PNGs of 64×64 (or 32×32) work best; menu icons are scaled smoothly to 16×16.
