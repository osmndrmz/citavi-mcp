# Usage Examples

Once Citavi is open and connected to your AI client via **Tools > Citavi MCP**, you can talk to your Citavi library in natural language.

> Looking for exact tool parameters, defaults, and modes? See the full **[MCP Tools Reference (84 Tools)](TOOLS.md)**.

## Quick menu actions inside Citavi

Under **Tools > Citavi MCP** in any Citavi project window:
- **Status:** Displays Citavi version, add-on version (`by Osman Durmaz`), HTTP endpoint (`127.0.0.1:8765`), and currently open project(s).
- **Copy MCP URL:** Copies `http://127.0.0.1:8765/mcp` to the clipboard for Streamable HTTP clients.
- **Open config.json / citavi-mcp.log / Data folder:** Quick access to settings in `%APPDATA%\citavi-mcp\config.json` (see [Configuration](#configuration-configjson) below) and diagnostics.
- **Detected AI Clients:** One-click **Add**, **Update**, or **Remove** for Claude Desktop, Claude Code, Antigravity, Gemini CLI, OpenAI Codex, Cursor, VS Code, and Windsurf.

---

## Configuration (`config.json`)

The add-on creates `%APPDATA%\citavi-mcp\config.json` on first run with minimal defaults (`port`, `token`, `readOnly`, `defaultAttachMode`). All optional fields below can be added manually — attachment and highlight settings are read live on each call without restarting Citavi:

| Key | Default | Description |
|---|---|---|
| `port` | `8765` | Local HTTP port for `/mcp` and `/rpc` (requires Citavi restart). |
| `indexPort` | `port + 1` | Local port for the fulltext index daemon (`citavi-index.exe`). |
| `token` | *(generated)* | Bearer token required by HTTP clients. |
| `readOnly` | `false` | Set `true` to block all write and delete operations. |
| `defaultAttachMode` | `"auto"` | Default `mode` for `citavi_attach_file`: `"auto"` (links in place when existing local attachments are mostly linked; otherwise copies), `"link"`, `"copy"`, or `"move"`. |
| `attachModeByProject` | — | Map of Citavi project name → `"auto"` \| `"link"` \| `"copy"` \| `"move"` (overrides `defaultAttachMode` for that project). |
| `defaultAttachNaming` | `"keep"` | File naming when `copy`/`move` is used: `"keep"`, `"auto"`, or `"rename"`. |
| `defaultDownloadNaming` | `"citation"` | Default `naming` for `citavi_download_attachments`: `"citation"` or `"original"`. |
| `defaultHighlightColor` | `#FFFF00` | Default PDF highlight `#RRGGBB` color when `color` is omitted. |
| `highlightColors` | — | Per-type PDF highlight `#RRGGBB` colors: keys `direct`, `indirect`, `summary`, `comment`. |
| `autoOpenProjects` | — | Array of project names from Citavi's start window to open automatically on startup. |
| `fulltextFolder` | — | Optional folder with external fulltext sidecar `.txt` files (`docs/FULLTEXT-SIDECAR.md`). |
| `downloadFolder` | `Documents\citavi-mcp\Downloads` | Default target folder for `citavi_download_attachments`. |
| `citationStyleFolders` | — | Extra folders containing custom `.ccs` citation styles. |
| `uiTimeoutSeconds` | `300` | Maximum seconds a command waits for Citavi's UI thread. |

Example customization (keep `token` as generated):

```json
{
  "port": 8765,
  "token": "<your-generated-token>",
  "readOnly": false,
  "defaultAttachMode": "auto",
  "attachModeByProject": {
    "My Thesis Project": "link"
  },
  "defaultAttachNaming": "keep",
  "defaultDownloadNaming": "citation",
  "defaultHighlightColor": "#FFFF00",
  "highlightColors": {
    "direct": "#FFF59D",
    "indirect": "#80DEEA",
    "summary": "#C5E1A5",
    "comment": "#FFCC80"
  }
}
```

---

## Example prompts

### 1. Check status and open projects
> "Check Citavi status and list all open and known projects."

Uses `citavi_status` and `citavi_list_open_projects` (even from Citavi's start window) and switches active targets via `citavi_select_project` or `citavi_open_project`.

### 2. Import literature by DOI or BibTeX/RIS
> "Import `10.1038/nature14539` into my active project under category `Methods > Foundation Models` and check for duplicates first."

Uses `citavi_find_duplicates` / `citavi_search_references` and `citavi_import_reference_by_identifier` (or `citavi_import_file` for `.bib`/`.ris` files).

### 3. Read a PDF cleanly and cite with highlight + citability check
> "Read pages 1–5 of the attached PDF for Miller (2024), find the main experimental result, verify it passes citability rules, and create an indirect quotation highlighted in the PDF."

1. `citavi_get_pdf_text` extracts the pages with printed page labels.
2. `citavi_check_citability` verifies the passage is in the main text and has no secondary citation.
3. `citavi_create_knowledge_item` saves the quotation with its printed page number and highlights the passage in Citavi's PDF viewer (`citavi_highlight_in_pdf`).

### 4. Reorganize categories & audit missing PDFs
> "Show everything currently in `Draft > Old Notes`, move `Draft > Old Notes` under `Chapter 2`, and list all cloud references whose PDFs are not downloaded yet."

Uses `citavi_list_category_contents`, `citavi_move_category`, `citavi_list_attachments(only_missing=true)`, and `citavi_download_attachments`.

### 5. Compare and merge another project cleanly
> "Compare `AssistantProject` against my main project and propose a category mapping before doing a dry-run merge."

Uses `citavi_compare_projects` followed by `citavi_merge_project(dry_run: true)`.

### 6. Work with the open Word document
> "Check the paragraph I selected in Word and suggest which of my Citavi knowledge items support it; then insert a citation for the best match."

1. `citavi_word_get_selection` reads the selection, its paragraph, and existing Citavi citations.
2. `citavi_word_cited_items` lists what the document already cites; match the claim against uncited knowledge items.
3. `citavi_word_insert` inserts the chosen source as a real Citavi citation (or `citavi_word_insert_text` for text plus citation).

The Word Add-In must be running; `citavi_word_status` confirms the connection. If the document is not open in Word, use `citavi_docx_inspect` (offline `.docx` analysis) and `citavi_docx_audit` (broken citations, uncited sources, missing metadata vs. the open project).
