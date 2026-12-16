# IT Offline Installation Guide

Deployment instructions for IT administrators managing Citavi workstations without developer SDKs or internet access at install time.

## What gets installed

`citavi-mcp` requires **only Windows (.NET Framework 4.8, built in) + Citavi 6 or 7** — zero Python, Node.js, or external services.

The IT offline archive (`citavi-mcp-v<version>-it-bundle.zip`) contains:
- `CitaviMcp.AddOn.dll` — Citavi add-on (84 native MCP tools + **Tools > Citavi MCP** menu)
- `citavi-mcp.exe` — Standalone ~12 KB stdio shim for stdio MCP clients (Claude Desktop, etc.)
- `it-install.ps1` — Offline installer script
- `SHA256SUMS.txt` — Integrity checksums for both binaries
- `IT-INSTALLATION.pdf` (or `.md`)

Both binaries go into Citavi's `AddOns` folder (`C:\Program Files (x86)\Citavi 6\AddOns\` or `C:\Program Files\Citavi 7\AddOns\`). Per-user settings (`config.json`), logs (`citavi-mcp.log`), and AI client registrations stay in user space (`%APPDATA%\citavi-mcp\` and the user's client profile).

## Security & compliance summary

- **Network scope:** Binds strictly to `127.0.0.1:8765` (loopback only); never listens externally or phones home (except Crossref metadata lookups when an assistant explicitly runs `citavi_import_reference_by_doi` / `citavi_import_reference_by_identifier`).
- **Authentication:** Generates a cryptographically random per-user Bearer token in `%APPDATA%\citavi-mcp\config.json` and rejects non-local `Origin` headers.
- **No external runtimes:** Uses only `.NET Framework 4.8` and `Newtonsoft.Json` already shipped inside Citavi.
- **Safety lock:** IT or users can set `"readOnly": true` in `%APPDATA%\citavi-mcp\config.json` to forbid all project writes.

## Automated deployment steps

1. Close Citavi on the target workstation.
2. Unpack `citavi-mcp-v<version>-it-bundle.zip` to a temporary folder.
3. Verify checksums (also checked automatically by `it-install.ps1`) and run as Administrator:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\it-install.ps1
```

If Citavi is installed in a non-default directory:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\it-install.ps1 -CitaviDir "D:\Apps\Citavi 6\bin"
```

## User handoff (no admin rights needed)

Once `CitaviMcp.AddOn.dll` and `citavi-mcp.exe` are in `<Citavi>\AddOns\`, standard users complete client setup themselves without elevated rights:

1. Start Citavi and open any project.
2. Click **Tools > Citavi MCP**.
3. Click **Add** next to an installed AI client (Claude Desktop, Claude Code, Antigravity, Gemini CLI, OpenAI Codex, Cursor, VS Code, Windsurf).

## Uninstall

Close Citavi and remove both files from `<Citavi>\AddOns\`:
- `CitaviMcp.AddOn.dll`
- `citavi-mcp.exe`

Optionally remove user data in `%APPDATA%\citavi-mcp\`.
