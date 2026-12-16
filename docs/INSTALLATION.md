# Installation

**Requirements:** Windows 10/11 and **Citavi 6** or **Citavi 7** (uses `.NET Framework 4.8`, already built into Windows — **no Python or Node.js required**).

Three installation options are available depending on your machine's permissions:

| Option | For whom | Method |
|---|---|---|
| **A. Developer / Admin install** | You have `.NET 8 SDK` and write rights to `Program Files\Citavi *\AddOns` | `scripts\install.ps1` |
| **B. IT offline bundle** | IT installs centrally with Admin rights (no compiler or internet needed) | [IT-INSTALLATION.md](IT-INSTALLATION.md) |
| **C. Macro package (no Admin)** | Restricted university/work PC where `Program Files` is locked | [MACRO-GUIDE.md](macro-guide/MACRO-GUIDE.md) |

---

## Option A: Developer / standard install from source

1. Clone or unpack `citavi-mcp`.
2. Close Citavi if it is currently open.
3. Run PowerShell (as Administrator if Citavi lives under `Program Files (x86)` / `Program Files`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\install.ps1
```

This builds `CitaviMcp.AddOn.dll` and `citavi-mcp.exe` and copies both files into `<Citavi>\AddOns\`.

> **Citavi installed in a non-standard folder?** Pass `-CitaviDir "D:\Programs\Citavi 6\bin"`.

---

## Connecting your AI client

Once Citavi is running with the add-on loaded:

1. Open any Citavi project.
2. Click **Tools > Citavi MCP** in Citavi's top menu bar.
3. Under detected clients, click **Add** (or **Update** if upgrading from an older config) next to your AI client:
   - **Claude Desktop** (standard & Windows Store/MSIX `Claude-Data` installs)
   - **Claude Code** (`~/.claude.json`)
   - **Antigravity** (`~/.gemini/config/mcp_config.json`)
   - **Gemini CLI** (`~/.gemini/settings.json`)
   - **OpenAI Codex** (`~/.codex/config.toml`)
   - **Cursor** (`~/.cursor/mcp.json`)
   - **VS Code** (`%APPDATA%\Code\User\mcp.json`)
   - **Windsurf** (`~/.codeium/windsurf/mcp_config.json`)
4. Restart the AI client if required by that client.

> **Direct HTTP option:** Tools > Citavi MCP > **Copy MCP URL** copies `http://127.0.0.1:8765/mcp` (Authorization header: `Bearer <token from config.json>`) for clients that connect natively over Streamable HTTP.

### Manual `citavi-mcp.exe` snippet (stdio clients)

For any stdio MCP client not listed above, point it directly at `citavi-mcp.exe`:

```json
{
  "mcpServers": {
    "Citavi": {
      "command": "C:\\Program Files (x86)\\Citavi 6\\AddOns\\citavi-mcp.exe"
    }
  }
}
```

(In macro Option C, the path is `%APPDATA%\citavi-mcp\citavi-mcp.exe`.)

---

## Does it work?

1. Start Citavi and open a project.
2. Check **Tools > Citavi MCP > Status** — it should report `Listening on 127.0.0.1:8765`, real `Citavi` version, `Add-on 0.5.0`, and your open project.
3. From PowerShell you can also inspect logs or ping `/rpc`:

```powershell
Get-Content "$env:APPDATA\citavi-mcp\citavi-mcp.log" -Tail 20
```

```powershell
$cfg = Get-Content "$env:APPDATA\citavi-mcp\config.json" | ConvertFrom-Json
Invoke-RestMethod -Uri "http://127.0.0.1:$($cfg.port)/rpc" -Method Post `
  -Headers @{ Authorization = "Bearer $($cfg.token)" } `
  -ContentType "application/json" -Body '{"method":"system.ping","params":{}}'
```

## Configuration (`%APPDATA%\citavi-mcp\config.json`)

Created automatically on first Citavi launch with `CitaviMcp.AddOn`:

- `port`: local HTTP port (default `8765`).
- `token`: random Bearer token required on every `/mcp` and `/rpc` call.
- `readOnly`: set `true` to block all write and delete tools (`403 read_only`).
- `uiTimeoutSeconds`: max seconds a command waits for Citavi's UI thread (default `300`).
- `downloadFolder`: default destination for `citavi_download_attachments`.
- `citationStyleFolders`: optional array of extra folders containing custom `*.ccs` styles.
- `autostartProjects`: optional list of project names opened automatically on Citavi startup.
