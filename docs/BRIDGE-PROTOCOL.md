# Bridge protocol

The interface between the MCP server and the Citavi add-on. Technical, for development and troubleshooting.

## Transport

```
POST http://127.0.0.1:<port>/rpc
Authorization: Bearer <token>
Content-Type: application/json

{"method": "<name>", "params": { ... }, "project": "<optional: name of an open project>"}
```

Without `project`, the bridge works with the most recently active Citavi window.

Response:

```json
{"ok": true,  "result": { ... }}
{"ok": false, "error": {"code": "not_found", "message": "Reference ... not found."}}
```

`port` and `token` are in `%APPDATA%\citavi-mcp\bridge.json`. The MCP server can override them through the
environment variables `CITAVI_BRIDGE_URL`, `CITAVI_BRIDGE_TOKEN` and `CITAVI_BRIDGE_CONFIG`.

## Error codes

| Code | HTTP | Meaning |
|---|---|---|
| `unauthorized` | 401 | Token missing or wrong |
| `forbidden` | 403 | Access not from localhost |
| `read_only` | 403 | Write command, the bridge is read-only |
| `unknown_method` | 404 | The method does not exist |
| `not_found` | 404 | Reference, knowledge item, category or file not found |
| `no_project` | 409 | No project window is open |
| `bad_request` | 400 | A parameter is missing or invalid |
| `api_mismatch` | 500 | The Citavi version lacks an expected type/member |
| `citavi_error` | 500 | Exception inside Citavi |

## Methods

`system.methods` returns the current list with short descriptions directly from the add-on.

| Method | Writes | Parameters |
|---|---|---|
| `system.ping` | | (without an open project: a hint and the project list) |
| `system.methods` | | |
| `projects.list` | | returns `{open[], known[]}`: open projects and Citavi's project list. Works without an open project |
| `projects.open` | ✔ | `name` (as in `known`), `timeoutSeconds=180`. Opens local and cloud projects without a click, also from the start window |
| `debug.describeType` | | `typeName` |
| `debug.findMembers` | | `pattern`, `limit=300` |
| `debug.inspect` | | `knowledgeItemId` or `locationId`, `depth=3` |
| `references.types` | | |
| `references.search` | | `query?`, `categoryPath?[]`, `limit=25` |
| `references.get` | | `id` |
| `references.create` | ✔ | `type`, `fields{}`, `authors[]`, `editors[]`, `periodical`, `publishers[]`, `abstract`, `keywords[]`, `categories[]` |
| `references.update` | ✔ | `id` + as in `create` |
| `categories.list` | | |
| `categories.create` | ✔ | `path` |
| `categories.assign` | ✔ | `categories[]`, `referenceIds[]`, `knowledgeItemIds[]`, `remove=false`, `create=true` |
| `keywords.list` | | |
| `keywords.assign` | ✔ | `keywords[]`, `referenceIds[]`, `knowledgeItemIds[]`, `remove=false` |
| `knowledgeItems.list` | | `referenceId?`, `categoryPath?[]`, `query?`, `limit=50` |
| `knowledgeItems.create` | ✔ | `referenceId`, `type`, `text`, `coreStatement`, `pageRange`, `categories[]`, `keywords[]` |
| `knowledgeItems.update` | ✔ | `id`, `text?`, `coreStatement?`, `pageRange?`, `categories[]`, `keywords[]` |
| `attachments.add` | ✔ | `referenceId`, `path`, `mode=copy\|link`, `notes?` |
| `attachments.list` | | `referenceIds[]?`, `categoryPath?[]`, `query?`, `onlyMissing=false`, `onlyPdf=false`, `limit=500` |
| `attachments.download` | (file system) | `referenceIds[]?`, `locationIds[]?`, `categoryPath?[]`, `query?`, `targetFolder?`, `naming=citation\|original`, `onlyPdf=true`, `overwrite=false`, `timeoutSeconds=300`, `limit=200` |
| `pdf.findText` | | `referenceId` or `locationId`, `text`, `page=0`, `limit=20` |
| `pdf.highlight` | ✔ | `knowledgeItemId`, `text?`, `page?`, `occurrence=1`, `locationId?`, `color?` |
| `citationStyle.get` | | |
| `citationStyle.list` | | `query?`, `limit=200` (styles known to Citavi + `*.ccs` in `citationStyleFolders`) |
| `citationStyle.set` | ✔ | `name` (or a unique part of it) or `id` |

### Formats

- **Attachments:** `{"locationId", "referenceId", "fileName", "storage": "local|cloud|linked|url|unknown",
  "resourceType", "availableLocally", "localPath", "address"}`.
- **Download result per file:** `status` = `downloaded` | `copied` | `already_there` | `not_available`
  (the latter with `hint` and `tried`, the list of Citavi methods that were tried).
- **Persons:** `{"lastName": "Schuh", "firstName": "Günther"}` or the text `"Schuh, Günther"` / `"Günther Schuh"`.
- **Category paths:** `"Chapter 2 > Methods"` or `["Chapter 2", "Methods"]`.
- **Fields (`fields`):** Names of the Citavi properties of the class `Reference`, e.g. `Title`,
  `Subtitle`, `Year`, `Doi`, `Isbn`, `Volume`, `Number`, `PageRange`, `PlaceOfPublication`, `Edition`,
  `OnlineAddress`, `Notes`. Which ones exist: `debug.describeType` with `typeName = "Reference"`.
- **Knowledge item types:** `direct`, `indirect`, `summary`, `comment` (or the Citavi enum name directly).

## Example

```json
{"method": "references.create", "params": {
  "type": "Book",
  "fields": {"Title": "Production Management", "Year": "2012", "PlaceOfPublication": "Berlin"},
  "authors": ["Schuh, Günther"],
  "publishers": ["Springer"],
  "categories": ["Chapter 2 > Basics"]
}}
```

### Restructuring, maintenance, merging

Methods marked ⚠ require `confirm: true`, otherwise they fail with `confirm_required`.

| Method | Writes | Parameters |
|---|---|---|
| `categories.rename` | ✔ | `path`, `newName` |
| `categories.move` | ✔ | `path`, `newParent?` (path, `""` = top level), `after?` or `position?` (`first`/`last`). Different parent: create anew and move over with `Category.Merge` |
| `categories.reorder` | ✔ | `parent?`, `order[]` |
| `categories.sort` | ✔ | `parent?`, `recursive=false` |
| `categories.merge` | ✔ | `source`, `target` |
| `categories.delete` | ✔ ⚠ | `path`, `mergeInto?` (then without `confirm`) |
| `categories.contents` | | `path`, `includeSubcategories=false`, `limit=200` |
| `categories.set` | ✔ | `categories[]`, `referenceIds[]`, `knowledgeItemIds[]` (replaces) |
| `categories.unassigned` | | `limit=200` |
| `groups.list`, `keywords.usage` | | |
| `groups.assign` | ✔ | `groups[]`, `referenceIds[]`, `knowledgeItemIds[]`, `remove=false` |
| `groups.rename`, `keywords.rename` | ✔ | `name`, `newName` |
| `groups.merge`, `keywords.merge` | ✔ | `sources[]`, `target` |
| `groups.delete`, `keywords.delete` | ✔ ⚠ | `names[]` |
| `thoughts.list` / `thoughts.create` | / ✔ | `query?` / `coreStatement`, `text?`, `categories[]`, `keywords[]`, `groups[]` |
| `tasks.list` | | `referenceId?`, `includeDone=false` |
| `tasks.create` / `tasks.update` | ✔ | `name`, `referenceId?` / `id`; `dueDate`, `importance` (Low/Middle/High), `state` (NotStarted/Started/Advanced/Done), `notes` |
| `tasks.delete` | ✔ ⚠ | `ids[]` |
| `references.importIdentifier` | ✔ | `identifier` (DOI/ISBN/PMID/arXiv), `categories[]`, `keywords[]`, `groups[]`, `allowDuplicate=false` |
| `references.duplicates` | | `useCitaviComparer=true` |
| `references.merge` | ✔ ⚠ | `keepId`, `duplicateIds[]`, `overrideData=false`. Copies knowledge items, attachments and tasks with Citavi's clone logic, then `MergeReference`; deletes the duplicate only when all knowledge items have arrived |
| `references.delete` | ✔ ⚠ | `ids[]` |
| `knowledgeItems.delete` | ✔ ⚠ | `ids[]`, `removeHighlights=true` |
| `references.copyToProject` | ✔ | `referenceIds[]`, `targetProject`, `copyCategories=false`, `copyKeywords`, `copyGroups`, `copyTasks`, `copyAttachments` (each `true`) |
| `knowledgeItems.copyTo` | ✔ | `knowledgeItemIds[]`, `targetReferenceId`, `targetProject?`, copy switches as above |
| `project.export` | | `referenceIds[]?`, `includeKnowledgeItems=true` (including highlight quads) |
| `pdf.highlight` | ✔ | additionally `quads[[page, x1, y1, x2, y2], …]` instead of a text search |

New fields on references: `Rating`, `HasLabel1`/`HasLabel2` (red/blue mark), `CustomField1` to `CustomField9`.
Knowledge items: `groups[]`, `relevance`.

### Reading sources, cross-references, organizer, lists, creating projects

| Method | Writes | Parameters |
|---|---|---|
| `projects.create` | ✔ | `name`, `type` (`cloud`/`local`, default `cloud`), `folder` (local only: parent folder, default is Citavi's project folder, the project gets its own subfolder). Usable without an open project |
| `pdf.text` | | `referenceId` or `locationId`, `fromPage=1`, `toPage=0`, `maxChars`. Pages with text and, if stored in the PDF, the printed page number |
| `links.list` / `links.create` / `links.delete` ⚠ | / ✔ / ✔ | `referenceId` / `sourceId`, `targetId`, `relation?`, `notes?`, `pages?` / `linkIds[]` |
| `organizer.list` | | `path` |
| `organizer.reorder` | ✔ | `path`, `order[]` (IDs). Citavi: `Move(item, target)` places the item behind the target |
| `organizer.addSubheading` | ✔ | `path`, `text`, `afterKnowledgeItemId?` |
| `savedSearches.list` / `.create` / `.delete` ⚠ | / ✔ / ✔ | – / `name`, `query`, `matchCase`, `matchWholeWord` / `names[]` |
| `lists.get` | | `kind` (`persons`, `periodicals`, `publishers`, `seriesTitles`), `query?`, `onlyUnused` |
| `lists.update` / `lists.merge` / `lists.deleteUnused` ⚠ | ✔ | `kind` + `id`, `fields{}` / `targetId`, `sourceIds[]` / `ids[]?` |
| `references.exportFile` | | `path`, `format` (`ris`), `referenceIds[]?`, `categoryPath?` |

RIS and BibTeX import and BibTeX export run in the MCP server (`bibio.py`): in Citavi 6.20, Citavi's
`Importer` returns no references without its preview dialog, and the BibTeX export filter writes an empty file
without a dialog.
