# Installation (Windows)

Three options, all with the same functions. Which one fits is explained in the overview in the
[README](../README.md#which-option-fits-you). Option B (add-on on a work computer, installed once by the
institution's IT) has its own guide for IT: [IT-INSTALLATION.md](IT-INSTALLATION.md).

Required for all options:

| What | Note |
|---|---|
| Windows 10 or 11, 64-bit | |
| Citavi 6 Desktop | verified with 6.20 and cloud projects |
| Python 3.12, 64-bit | [python.org](https://www.python.org/downloads/); for option C an installation for your own user account is enough |
| Claude Desktop or Claude Code | with your own account |

The packages are under [Releases](../../../releases). They contain the finished DLL with a SHA256 checksum and
all Python packages offline (folder `wheelhouse`). No internet connection is needed to install.

## Option A: Add-on on your own computer

On your own computer you are your own IT and follow the [guide for IT](IT-INSTALLATION.md):

1. Close Citavi and unpack `citavi-mcp-<version>-AddOn.zip`.
2. Open PowerShell **as administrator** in the unpacked folder and run `.\it-install.ps1`. If the execution
   policy does not allow the script, use `powershell -ExecutionPolicy Bypass -File .\it-install.ps1` for this call.
   The script copies the add-on to `C:\Program Files (x86)\Citavi 6\AddOns` and the MCP server to
   `C:\Program Files\citavi-mcp`.
3. Double-click `C:\Program Files\citavi-mcp\Connect-Claude.cmd`. It registers the MCP server in Claude Desktop
   and, if installed, in Claude Code.
4. Restart Claude and start Citavi. The bridge already runs in Citavi's start window; Claude opens projects itself.

**Computer without screen access (home server).** If Citavi is not running, the MCP server starts it on the
first call (can be turned off with `CITAVI_AUTOSTART=0`). Projects that should always be open go into
`%APPDATA%\citavi-mcp\bridge.json` under `"autoOpenProjects": ["Thesis"]`. If you update the add-on from the
source often, you can give your own user write access to the AddOns folder once
(`icacls "<AddOns>" /grant "%USERNAME%:(OI)(CI)M"` as administrator) and then use `scripts\deploy.ps1`.

## Option C: Citavi macro on a work computer

Option C starts the bridge through Citavi's macro feature, in the user's own Citavi session. Nothing is
installed in program folders and no system setting is changed. The macro is a readable text file. For permanent
use on work computers, option B is intended, in agreement with IT. Before using it on a work computer, clarify
whether Citavi macros and Claude may be used under your institution's rules.
Step by step: [macro-guide/MACRO-GUIDE.md](macro-guide/MACRO-GUIDE.md).

1. Unpack `citavi-mcp-<version>-Macro.zip`.
2. Double-click `Setup.cmd`. It starts `setup.py` with Python 3.12. It places the bridge and macro in
   `%APPDATA%\citavi-mcp`, the MCP server in `%LOCALAPPDATA%\citavi-mcp`, and registers it in Claude.
3. **Once in every Citavi session:** open a project, *Tools > Macro Editor* (Alt+F11), *File > Open*
   `%APPDATA%\citavi-mcp\StartCitaviMcpBridge.cs`, *Run* (F5). You get the message "citavi-mcp bridge started (port 8765)".

Difference from options A and B: the bridge only starts with the macro and needs an open project. Claude can
then open further projects itself. After restarting Citavi, the macro has to be started again.

## Build from source (developers)

Additionally [.NET SDK 8](https://dotnet.microsoft.com/download), see [DEVELOPMENT.md](DEVELOPMENT.md). Close
Citavi, then in the repository:

```powershell
.\scripts\install.ps1                         # option A from source (admin rights for the AddOns folder)
.\scripts\install.ps1 -Macro                  # option C from source
.\scripts\build-release.ps1 -OutDir .\release # build both packages
```

Claude Code instead of Claude Desktop: `claude mcp add --scope user citavi -- "<path>\citavi-mcp.exe"`.

## Does it work?

A quick test without Claude, in PowerShell while Citavi is running:

```powershell
$cfg = Get-Content "$env:APPDATA\citavi-mcp\bridge.json" | ConvertFrom-Json
Invoke-RestMethod -Method Post -Uri "http://127.0.0.1:$($cfg.port)/rpc" `
  -Headers @{ Authorization = "Bearer $($cfg.token)" } `
  -ContentType 'application/json' -Body '{"method":"system.ping"}'
```

Expected: `ok = True` and the name of your project.

## Troubleshooting

| Symptom | Cause / solution |
|---|---|
| "Citavi is not reachable" | Citavi is not running, no project is open, or the add-on is not loaded. Is `CitaviMcp.Bridge.dll` in the `AddOns` folder? Check the log: `%APPDATA%\citavi-mcp\bridge.log` |
| "No token found" | Citavi has never been started with the add-on. Start Citavi once. |
| Message on Citavi start "The citavi-mcp bridge could not be started" | Port 8765 is in use. Enter another `port` in `bridge.json` and restart Citavi. |
| Build error "Citavi not found" | Pass `-CitaviDir` with the folder that contains `Citavi.exe`. |
| Build error about `CitaviAddOn` | This Citavi version uses a different add-on base class. Please open an issue (template "Report a bug"). |
| Response contains `warnings` | Individual fields could not be set. Usually a field name differs in this Citavi version. Open an issue with the warning. |
| Timeout | A dialog is open in Citavi. Close the dialog. |
| Installation: "The process cannot access the file … citavi-mcp.exe" | Claude Desktop is still running and uses the MCP server. Quit Claude completely (also in the notification area) and run the script again. |

## Uninstalling

1. Delete `CitaviMcp.Bridge.dll` from the `AddOns` folder.
2. Remove the entry `citavi` from `%APPDATA%\Claude\claude_desktop_config.json`.
3. Delete the folder `%APPDATA%\citavi-mcp`.

## Settings in `bridge.json`

```json
{
  "port": 8765,
  "token": "…created automatically…",
  "readOnly": false,
  "downloadFolder": "D:\\Thesis\\Literature",
  "citationStyleFolders": ["D:\\Thesis\\Citavi 6\\Custom Citation Styles"]
}
```

Restart Citavi after changes.

## Allow read-only access

Set `"readOnly": true` in `%APPDATA%\citavi-mcp\bridge.json` and restart Citavi.
