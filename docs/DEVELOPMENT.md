# Development

## Local development

### MCP server (Python, runs on any operating system)

```bash
cd mcp-server
python -m venv .venv && source .venv/bin/activate   # Windows: .venv\Scripts\activate
pip install -e ".[dev]"
pytest            # tests against a simulated bridge (tests/conftest.py)
ruff check . && ruff format --check .
```

New bridge method? Mirror it in `tests/conftest.py` (`FakeBridge`) and test it.

### Bridge add-on (C#)

Build on Windows with Citavi installed:

```powershell
dotnet build bridge\src\CitaviMcp.Bridge -c Release -p:CitaviDir="C:\Program Files (x86)\Citavi 6\bin"
```

Without Citavi (e.g. in CI or on Linux), against placeholder assemblies, for a syntax check only:

```bash
bridge/ci-stubs/build-stubs.sh /tmp/citavi-stubs
dotnet build bridge/src/CitaviMcp.Bridge -c Release -p:CitaviDir=/tmp/citavi-stubs
```

### Structure of the add-on

| File | Purpose |
|---|---|
| `Addon.cs` | Entry point, starts the server once per Citavi process |
| `BridgeServer.cs` | HTTP, token check, error format |
| `BridgeConfig.cs` | `bridge.json`, log file |
| `RpcDispatcher.cs` | Method registry, UI thread, lookup helpers (references, categories, persons ...) |
| `Cv.cs` | Reflection helpers for the Citavi object model |
| `Serializer.cs` | Citavi objects → JSON |
| `Handlers/*.cs` | One file per area; new method = `d.Read(...)` or `d.Write(...)` |

## Looking up the Citavi API

Citavi's object model is not officially documented. If a field or method does not fit:

1. In Claude: *"Describe the Citavi type Reference"* (tool `describe_citavi_type`) or call
   `debug.describeType` directly from PowerShell (see [INSTALLATION.md](INSTALLATION.md#does-it-work)).
2. Copy the output into an issue. The fix is derived from it.

## Bring-up checklist

Go through it with a **test project** (not your real project):

- [ ] The add-on builds against a real Citavi (`dotnet build`)
- [ ] Citavi starts without an error message, `bridge.json` and `bridge.log` exist
- [ ] `citavi_status` returns the project name
- [ ] `list_reference_types` returns reference types
- [ ] `create_reference` (book with author, publisher, place, year, category) → appears in Citavi immediately, no `warnings`
- [ ] `import_reference_by_doi` with `10.1038/nature14539` → journal article with the periodical "Nature"
- [ ] `search_references` finds the reference
- [ ] `create_category` "Test > Subcategory" → hierarchy is correct
- [ ] `assign_categories` / `assign_keywords` on a reference
- [ ] `create_knowledge_item` (direct, with page and category) → visible in the knowledge organizer
- [ ] `attach_file` with `copy` → PDF in the attachments folder and visible as a location, can be opened
- [ ] `get_citation_style`, `list_citation_styles`, `set_citation_style`
- [ ] Close and reopen Citavi → all changes saved

Additionally with a **cloud project**:

- [ ] Local and cloud project open at the same time → `list_open_projects` shows both, `isCloud` is correct
- [ ] `select_project` on the cloud project → `create_reference` appears on a second computer after sync
- [ ] Upload a PDF on computer B → on computer A `list_attachments(only_missing=True)` shows the file as `cloud`
- [ ] `download_attachments` → status `downloaded`, the file is in the target folder and opens
- [ ] If `not_available`: run `find_citavi_members` with the pattern `Download` and put the output into the issue
- [ ] With `readOnly: true`, write commands are rejected
