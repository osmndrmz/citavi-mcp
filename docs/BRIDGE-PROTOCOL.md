# Bridge & MCP Protocol

Technical reference for the local HTTP interface hosted by `CitaviMcp.AddOn.dll`.

> For the user-facing MCP tool schemas, parameter tables, and descriptions exposed on `/mcp`, see **[MCP Tools Reference (99 Tools)](TOOLS.md)**.

## Endpoints

### 1. Streamable HTTP MCP (`/mcp`)

Used directly by Streamable HTTP clients and forwarded line-by-line from stdio by `citavi-mcp.exe`:

```http
POST http://127.0.0.1:<port>/mcp
Authorization: Bearer <token>
Content-Type: application/json
Mcp-Session-Id: <assigned after initialize>
```

- Supported JSON-RPC 2.0 methods: `initialize`, `ping`, `tools/list`, `tools/call`, and `notifications/*`.
- `DELETE /mcp` closes an active session cleanly (sent automatically by `citavi-mcp.exe` on exit).
- Requests from non-loopback addresses or non-local `Origin` headers are rejected with `403`.

### 2. Internal RPC (`/rpc`)

Available locally for diagnostics, macros, and handler-level inspection:

```http
POST http://127.0.0.1:<port>/rpc
Authorization: Bearer <token>
Content-Type: application/json

{"method": "<name>", "params": { ... }, "project": "<optional: name of an open project>"}
```

Without `project`, the dispatcher targets the most recently active Citavi window.

Response:

```json
{"ok": true,  "result": { ... }}
{"ok": false, "error": {"code": "not_found", "message": "Reference ... not found."}}
```

`port` and `token` live in `%APPDATA%\citavi-mcp\config.json`. `citavi-mcp.exe` also respects `CITAVI_MCP_CONFIG` (override path to `config.json`) and `CITAVI_AUTOSTART=0` (disable automatic launch of `Citavi.exe`).

## RPC error codes

| Code | HTTP | Meaning |
|---|---|---|
| `unauthorized` | 401 | Token missing or wrong |
| `forbidden` | 403 | Non-local request or invalid `Origin` |
| `read_only` | 403 | Write command blocked (`"readOnly": true`) |
| `unknown_method` | 404 | RPC method does not exist |
| `not_found` | 404 | Reference, knowledge item, category, or file not found |
| `no_project` | 409 | No project window is open |
| `bad_request` | 400 | Parameter missing or invalid (`confirm_required`, etc.) |
| `api_mismatch` | 500 | Expected Citavi type or member not found via reflection |
| `citavi_error` | 500 | Exception thrown inside Citavi |

## RPC methods

`system.methods` returns the live method catalog directly from the running add-on.

| Method | Writes | Parameters |
|---|---|---|
| `system.ping` | | Status, `citaviVersion`, `addonVersion`, active/known projects |
| `system.methods` | | Registered RPC method list |
| `projects.list` | | `{open[], known[]}` — works even from Citavi's start window |
| `projects.open` | ✔ | `name` (as in `known`), `timeoutSeconds=180` |
| `projects.create` | ✔ | `name`, `type` (`cloud`/`local`, default `cloud`), `folder?` |
| `debug.describeType` | | `typeName` |
| `debug.findMembers` | | `pattern`, `limit=300` |
| `debug.inspect` | | `knowledgeItemId` or `locationId`, `depth=3` |
| `references.types` | | Available `ReferenceType` enum values |
| `references.search` | | `query?`, `categoryPath?[]`, `limit=25` |
| `references.get` | | `id` |
| `references.create` | ✔ | `type`, `fields{}`, `authors[]`, `editors[]`, `periodical`, `publishers[]`, `abstract`, `keywords[]`, `categories[]` |
| `references.update` | ✔ | `id` + fields/relations to update |
| `references.delete` | ✔ ⚠ | `ids[]`, `confirm=true` |
| `references.importIdentifier` | ✔ | `identifier` (DOI/ISBN/PMID/arXiv), `categories[]`, `keywords[]`, `groups[]`, `allowDuplicate=false` |
| `references.duplicates` | | `useCitaviComparer=true` |
| `references.merge` | ✔ ⚠ | `keepId`, `duplicateIds[]`, `overrideData=false`, `confirm=true` |
| `references.copyToProject` | ✔ | `referenceIds[]`, `targetProject`, copy switches (`copyCategories=false`, `copyKeywords`, `copyGroups`, `copyTasks`, `copyAttachments`) |
| `references.exportFile` | | `path`, `format` (`ris`), `referenceIds[]?`, `categoryPath?` |
| `categories.list` | | Category tree |
| `categories.create` | ✔ | `path` |
| `categories.assign` | ✔ | `categories[]`, `referenceIds[]`, `knowledgeItemIds[]`, `remove=false`, `create=true` |
| `categories.set` | ✔ | `categories[]`, `referenceIds[]`, `knowledgeItemIds[]` (replaces) |
| `categories.rename` | ✔ | `path`, `newName` |
| `categories.move` | ✔ | `path`, `newParent?`, `after?` or `position?` (`first`/`last`) |
| `categories.reorder` | ✔ | `parent?`, `order[]` |
| `categories.sort` | ✔ | `parent?`, `recursive=false` |
| `categories.merge` | ✔ | `source`, `target` |
| `categories.delete` | ✔ ⚠ | `path`, `mergeInto?` (or `confirm=true`) |
| `categories.contents` | | `path`, `includeSubcategories=false`, `limit=200` |
| `categories.unassigned` | | `limit=200` |
| `keywords.list` / `.usage` | | Project keywords / usage counts |
| `keywords.assign` / `.rename` / `.merge` / `.delete` ⚠ | ✔ | Manage keywords |
| `groups.list` / `.assign` / `.rename` / `.merge` / `.delete` ⚠ | / ✔ | Manage keyword/reference groups |
| `knowledgeItems.list` | | `referenceId?`, `categoryPath?[]`, `query?`, `limit=50` |
| `knowledgeItems.create` | ✔ | `referenceId`, `type`, `text`, `coreStatement`, `pageRange`, `categories[]`, `keywords[]` |
| `knowledgeItems.update` | ✔ | `id`, `text?`, `coreStatement?`, `pageRange?`, `categories[]`, `keywords[]` |
| `knowledgeItems.delete` | ✔ ⚠ | `ids[]`, `removeHighlights=true`, `confirm=true` |
| `knowledgeItems.copyTo` | ✔ | `knowledgeItemIds[]`, `targetReferenceId`, `targetProject?`, copy switches |
| `thoughts.list` / `.create` | / ✔ | Standalone thoughts (`query?` / `coreStatement`, `text?`, `categories[]`, `keywords[]`, `groups[]`) |
| `tasks.list` / `.create` / `.update` / `.delete` ⚠ | / ✔ | Project & reference tasks |
| `attachments.add` | ✔ | `referenceId`, `path`, `mode=auto\|link\|copy\|move`, `notes?` |
| `attachments.remove` | ✔ ⚠ | `referenceId`, `locationId`, `confirm=true` |
| `attachments.rename` | ✔ | `referenceId`, `locationId`, `fileName` |
| `references.setParent` | ✔ | `id`, `parentId` (empty = detach) |
| `references.render` | | `ids[]` (1-50) |
| `project.backup` | ✔ | `folder?` |
| `pdf.importAnnotations` | ✔ | `referenceId`, `locationId?`, `dryRun=true`, `categories[]?`, `includeUncitable=false` |
| `attachments.list` | | `referenceIds[]?`, `categoryPath?[]`, `query?`, `onlyMissing=false`, `onlyPdf=false`, `limit=500` |
| `attachments.download` | (file system) | `referenceIds[]?`, `locationIds[]?`, `categoryPath?[]`, `query?`, `targetFolder?`, `naming=citation\|original`, `onlyPdf=true`, `overwrite=false`, `timeoutSeconds=300`, `limit=200` |
| `pdf.text` | | `referenceId` or `locationId`, `fromPage=1`, `toPage=0`, `maxChars` |
| `pdf.findText` | | `referenceId` or `locationId`, `text`, `page=0`, `limit=20` |
| `pdf.highlight` | ✔ | `knowledgeItemId`, `text?`, `page?`, `occurrence=1`, `locationId?`, `color?`, `quads[]?` |
| `word.status` | | Word Add-In running, project assigned, publication reference/knowledge-item counts, live Word info |
| `word.citedItems` | | `includeUncited=false`, `categoryPath?`, `limit=200` — cited + optionally uncited references/knowledge items |
| `word.insert` | ✔ | `referenceIds[]`, `knowledgeItemIds[]`, `categoryIds[]`, `asFootnote=false`, `includeSubheading=false`, `overridingPlaceholders?` |
| `word.bibliography` | | Bibliography details via `WordAddInBridge.GetBibliographyDetails` |
| `word.getSelection` | | Active Word selection, enclosing paragraph, nearest heading, page, Citavi citations in the paragraph |
| `word.getOutline` | | `maxParagraphs=2500` — heading outline with paragraph/citation counts per section |
| `word.insertText` | ✔ | `text?`, `asFootnote=false`, `addSpaceBeforeCitation=true`, plus `referenceIds[]`/`knowledgeItemIds[]`/`categoryIds[]` |
| `citationStyle.get` / `.list` / `.set` | / / ✔ | Active citation style & `*.ccs` search |
| `links.list` / `.create` / `.delete` ⚠ | / ✔ / ✔ | Entity cross-references |
| `organizer.list` / `.reorder` / `.addSubheading` | / ✔ / ✔ | Knowledge Organizer ordering and subheadings |
| `savedSearches.list` / `.create` / `.delete` ⚠ | / ✔ / ✔ | Saved project searches |
| `lists.get` / `.update` / `.merge` / `.deleteUnused` ⚠ | / ✔ | Persons, periodicals, publishers, series titles |
| `project.export` | | `referenceIds[]?`, `includeKnowledgeItems=true` |

### Data formats & notes

- **Attachments:** `{"locationId", "referenceId", "fileName", "storage": "local|cloud|linked|url|unknown", "resourceType", "availableLocally", "localPath", "address"}`.
- **Persons:** `{"lastName": "Schuh", "firstName": "Günther"}` or `"Schuh, Günther"` / `"Günther Schuh"`.
- **Category paths:** `"Chapter 2 > Methods"` or `["Chapter 2", "Methods"]`.
- **Fields (`fields`):** Citavi `Reference` properties (`Title`, `Subtitle`, `Year`, `Doi`, `Isbn`, `Volume`, `Number`, `PageRange`, `PlaceOfPublication`, `Edition`, `OnlineAddress`, `Notes`, `Rating`, `HasLabel1`, `HasLabel2`, `CustomField1`..`CustomField9`).
- **RIS & BibTeX:** RIS and BibTeX parsing (`citavi_import_file`) and BibTeX export (`citavi_export_file`) run in pure C# (`Mcp/Logic/BibIo.cs`) without triggering Citavi's import/export dialogs; `references.exportFile` handles native Citavi `.ris` export.
- Methods marked **⚠** require `confirm: true`.
