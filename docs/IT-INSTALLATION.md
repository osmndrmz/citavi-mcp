# citavi-mcp: installation guide for IT

## What this is about

citavi-mcp connects the reference manager Citavi with the AI assistant Claude. With it, Claude can create
references, attach PDFs, record knowledge items and maintain categories in the open Citavi project, as if the
user were clicking in Citavi. This needs administrator rights once. Citavi 6 loads its own add-ons only from the
folder `AddOns` next to its program folder `bin` (determined from Citavi 6.20). It does not load add-ons from
the user profile.

## Source and verification

- Package: `citavi-mcp-<version>-AddOn.zip`. Obtain it from the releases of the public GitHub repository
  [osmndrmz/citavi-mcp](https://github.com/osmndrmz/citavi-mcp/releases).
- The SHA256 checksums of the packages are in the release notes on GitHub, i.e. separate from the package.
  Compare them before installing: `Get-FileHash .\citavi-mcp-<version>-AddOn.zip`.
- All Python packages in the folder `wheelhouse` are listed with their SHA256 checksum in
  `wheelhouse\requirements.txt`. The installation aborts if a file differs.
- The complete source code of the add-on and the MCP server is included in the package as `source.zip`. The DLL
  can be rebuilt from it with the .NET SDK 8.

## What is installed

| Component | Location | Rights |
|---|---|---|
| Citavi add-on `CitaviMcp.Bridge.dll` | `C:\Program Files (x86)\Citavi 6\AddOns\` | administrator, once |
| MCP server (Python) in its own environment | `C:\Program Files\citavi-mcp\mcp-server\` | administrator, once |
| Setup for users (`setup.py`, `Connect-Claude.cmd`) | `C:\Program Files\citavi-mcp\` | administrator, once |
| Entry in Claude Desktop, with a `.bak` backup | `%APPDATA%\Claude\claude_desktop_config.json` | user |
| Entry in Claude Code, if installed | `%USERPROFILE%\.claude.json` | user |
| Settings with port and access token | `%APPDATA%\citavi-mcp\bridge.json`, created by the add-on on first start | user |
| Log of the add-on | `%APPDATA%\citavi-mcp\bridge.log` | user |
| Target folder for downloaded PDFs | `%USERPROFILE%\Documents\citavi-mcp\Downloads`, only when used | user |

There is no service, no scheduled task, no autostart, no registry entry and no change to system settings.

## Prerequisites

- Windows 10 or 11, 64-bit
- Citavi 6 Desktop. Verified with version 6.20.
- Python 3.12, 64-bit, with the Python launcher `py`, installed for all users (installer from python.org). The
  packages in the folder `wheelhouse` are built for Python 3.12. The MCP server depends on this Python
  installation. If it is removed or replaced by another major version, run `it-install.ps1` again.
- Claude Desktop or Claude Code with the user's account

## Installation by IT (once per computer)

1. Close Citavi.
2. Compare the package checksum with the release notes, then unpack the package.
3. Open PowerShell as administrator, change to the unpacked folder and run `.\it-install.ps1`. The script is
   not signed. How it is allowed under your institution's execution policy is up to IT, for example with
   `powershell -ExecutionPolicy Bypass -File .\it-install.ps1` for this one call.
   The script checks the checksum of the DLL, copies it to Citavi's AddOns folder, checks for Python 3.12
   64-bit and installs the MCP server into its own Python environment. All packages come from the folder
   `wheelhouse` and are checked against their checksums. The computer needs no internet access for this.
   Give other Citavi paths with `-CitaviDir "<folder with Citavi.exe>"`.

By hand, equivalent to the script:

```powershell
Get-FileHash .\AddOn\CitaviMcp.Bridge.dll        # compare with AddOn\CitaviMcp.Bridge.dll.sha256
New-Item -ItemType Directory -Force "C:\Program Files (x86)\Citavi 6\AddOns"
Copy-Item .\AddOn\CitaviMcp.Bridge.dll "C:\Program Files (x86)\Citavi 6\AddOns\"
py -3.12 -m venv "C:\Program Files\citavi-mcp\mcp-server\.venv"
& "C:\Program Files\citavi-mcp\mcp-server\.venv\Scripts\python.exe" -m pip install --no-index --find-links .\wheelhouse --require-hashes -r .\wheelhouse\requirements.txt
Copy-Item .\setup.py, .\Connect-Claude.cmd "C:\Program Files\citavi-mcp\"
```

## Setup by the user

The user double-clicks `C:\Program Files\citavi-mcp\Connect-Claude.cmd` once. It starts `setup.py` with
Python 3.12. It only changes the user's own Claude configuration and registers the MCP server in Claude Desktop
and, if installed, in Claude Code. Then restart Claude, start Citavi and ask Claude: "Check the connection to
Citavi."

## Security

- The add-on listens only on `localhost` and `127.0.0.1`, port 8765, and rejects connections from other
  addresses. No Windows Firewall rule is needed. Tested with a user account without elevated rights.
- Every call needs a random 256-bit token that the add-on creates per user in `bridge.json`.
  The token protects against web pages in the browser and against other Windows accounts. Programs that run
  under the same user can read the file. The token does not protect against them.
- On a computer with several users signed in at the same time (terminal server), each user needs their own
  port. It can be changed in `bridge.json` under `"port"`.
- The add-on itself does not open any connection to the internet. Network access only happens through Citavi
  and at the user's request: when a reference is created by DOI or ISBN, Citavi queries its usual catalogs; when
  PDFs from a cloud project are downloaded, Citavi fetches them from the Citavi Cloud with the user's Citavi
  login. For DOI import, the MCP server queries `api.crossref.org` through Crossref.
- With `"readOnly": true` in `bridge.json`, the add-on blocks all write functions. The add-on only performs
  deleting and merging of duplicates when the call explicitly contains `confirm: true`. This is implemented in
  the add-on, not only in the dialog with Claude.
- The DLL is not signed. If security software raises an alert, IT can allow it by checksum or path.

## Relationship to option C (Citavi macro)

The project describes a second option for computers where the add-on is not installed: the user starts the
bridge in their Citavi session through Citavi's macro feature. Nothing is installed in program folders, the
bridge runs with the same security features as above and has to be restarted in every Citavi session. For
permanent use on work computers, the project recommends the installation by IT described here. Please tell
your users whether Citavi macros and Claude may be used in your institution.

## Data protection

What Claude reads in Citavi (references, knowledge items, text from PDFs) goes to Anthropic through the user's
Claude account, like any other content the user gives Claude. Whether and with which account type Claude may be
used for research data in your institution is for the institution to decide, independently of this add-on.
The log `bridge.log` contains error messages that can include titles or field contents. It stays local with
the user.

## Updates and uninstalling

- **Update:** Close Citavi and run `it-install.ps1` from the new package. The script replaces the DLL and
  rebuilds the Python environment. After a Citavi update, check that the AddOns folder still contains the DLL.
- **Uninstalling by IT:** Delete `CitaviMcp.Bridge.dll` from the AddOns folder and the folder
  `C:\Program Files\citavi-mcp`.
- **Uninstalling by the user:** Remove the entry `citavi` from `%APPDATA%\Claude\claude_desktop_config.json`
  (delete the `.bak` backup next to it), run `claude mcp remove citavi --scope user` in Claude Code, and delete
  the folders `%APPDATA%\citavi-mcp` and `%USERPROFILE%\Documents\citavi-mcp`.

## Status and questions

Tested on Windows 11 Pro with Citavi 6.20 and cloud projects. Local projects and team projects on a Citavi
DBServer are not tested.
Please report questions and errors as an [issue](https://github.com/osmndrmz/citavi-mcp/issues).
