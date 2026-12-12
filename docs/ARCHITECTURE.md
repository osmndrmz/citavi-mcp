# Architecture

## Goal

Claude should be able to do everything you do in Citavi by clicking, in the background while Citavi is
running. Changes should be visible in the Citavi interface immediately and must not bypass Citavi's own
mechanisms (saving, undo, cloud synchronization).

## Components

```
┌───────────────────────── Your Windows computer ────────────────────────┐
│                                                                        │
│  Claude Desktop / Claude Code                                          │
│        │ starts it as a subprocess, speaks MCP over stdin/stdout       │
│        ▼                                                               │
│  citavi-mcp (Python)                                                   │
│   • describes the tools for Claude (names, parameters, help texts)     │
│   • convenience functions, e.g. resolving a DOI via Crossref           │
│        │ HTTP POST http://127.0.0.1:8765/rpc                           │
│        │ Header: Authorization: Bearer <token from bridge.json>        │
│        ▼                                                               │
│  Citavi.exe                                                            │
│   └─ CitaviMcp.Bridge.dll (add-on)                                     │
│       • local HTTP server, loopback only                               │
│       • runs every command on Citavi's UI thread                       │
│       • accesses the project through the Citavi object model          │
└────────────────────────────────────────────────────────────────────────┘
```

| Component | Language | Location in the repo | Runs in |
|---|---|---|---|
| Bridge add-on | C#, .NET Framework 4.8 | `bridge/src/CitaviMcp.Bridge` | Citavi process |
| MCP server | Python ≥ 3.10 | `mcp-server/src/citavi_mcp` | own process, started by Claude |
| Shared configuration | JSON | `%APPDATA%\citavi-mcp\bridge.json` | created by the add-on on first start |

## Important design decisions

**Add-on instead of direct database access.** Local Citavi projects are SQLite files. Writing into them
directly while Citavi is open would bypass Citavi's cache and can corrupt the project. Cloud projects have
no local file at all. An add-on, in contrast, works with exactly the objects the user interface uses.
Details: [ADR 0001](adr/0001-addon-bridge-and-mcp.md).

**UI thread.** Citavi's object model is not thread-safe. Every command is therefore executed on the UI thread
via `Form.Invoke`. Consequence: an open modal dialog in Citavi can delay commands; the MCP server then reports
a timeout after 30 s.

**Reflection instead of fixed types.** Citavi has no officially documented add-on API, and the internal API
differs between versions. Apart from the entry point (`CitaviAddOn<MainForm>`), the add-on therefore
accesses everything through reflection (`Cv.cs`). Advantage: the add-on can always be built; if a field is
missing in a Citavi version, there is an understandable error message or a warning instead of a crash.
With the tool `describe_citavi_type` the real API can be inspected on site.

**Warnings instead of aborting.** When a reference is created, all fields are set individually. If one field
fails, the reference is still created and the response contains `warnings`. Claude should report these to
the user.

**Active project.** If several projects are open, the bridge works with the window that was active last.

**Start without a project.** Citavi creates the add-on when the program starts. The bridge starts then and
uses the start window as the target for `Invoke`. This lets Claude open projects with `projects.open`
without anyone clicking (`Program.OpenProjectAsync` with the `ConnectionString` from `KnownProjects`). New
project windows are detected when they open (`OnHostingFormLoaded` and `Application.OpenForms`).

## Cloud projects

Citavi Cloud projects have no local project file and Citavi offers no public cloud API. The add-on solves
this by working **inside the desktop app**: when a cloud project is open, the add-on sees the same object
model as with a local project. Citavi synchronizes changes with the cloud itself, using the user's login.

**Several projects:** The add-on remembers all open project windows. Every request can choose a project by
name through the field `project` (MCP tool `select_project`); otherwise the most recently active window is used.

**Attachments from the cloud:** Files uploaded from other computers or by other people are normally only
downloaded by Citavi when they are opened. `attachments.download` runs in two steps:

1. *UI thread:* For each missing attachment, Citavi is asked to download it. The exact method is
   undocumented; the add-on searches via reflection for `Download*` methods on `Location`/`LinkedResource`
   and matching extension methods, and logs what it tried.
2. *Worker thread:* Wait for the downloads (without blocking Citavi), resolve the paths again and copy the
   files to the target folder.

If Citavi does not deliver a file, the tool reports `not_available` with diagnostics. With
`debug.findMembers` (tool `find_citavi_members`, e.g. pattern "Download") the matching Citavi method can be
found on site and then built in permanently.

## Security

- The HTTP server listens only on `localhost`/`127.0.0.1` and rejects other addresses.
- Every call needs the random token from `bridge.json` (256 bit, created at first start). This stops other
  programs or web pages in the browser from accessing Citavi unnoticed.
- `"readOnly": true` in `bridge.json` blocks all write commands.
- Deleting requires `confirm=true` and only happens after the user agrees.

## Limits

- Works only with the **Windows desktop version** of Citavi (local and cloud projects), not with Citavi Web.
- Citavi must be running with the project open (minimized is enough).
- Downloading cloud attachments is unverified (see above).
- The bridge is written for Citavi 6. Citavi 7 should work largely the same but has not been verified.
