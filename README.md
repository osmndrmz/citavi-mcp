# citavi-mcp

**citavi-mcp** connects [Citavi](https://www.citavi.com/) (Citavi 6 / Citavi 7 on Windows) directly to AI assistants via the [Model Context Protocol (MCP)](https://modelcontextprotocol.io/) — **with zero Python or Node.js dependencies**.

> **Citavi 6 / 7 (Windows)** · **.NET Framework 4.8** · **99 Native MCP Tools** · **8 Auto-Detected AI Clients** · **Local-Only `127.0.0.1` + Bearer Token**

The Citavi add-on (`CitaviMcp.AddOn.dll`) hosts the entire 99-tool MCP server in-process inside `Citavi.exe` (`http://127.0.0.1:8765/mcp`), paired with a ~12 KB standalone `.NET Framework 4.8` stdio shim (`citavi-mcp.exe`) for stdio-only clients such as Claude Desktop and a native **Tools > Citavi MCP** menu inside Citavi for one-click client registration.

## Key Features

- **Direct in-process execution:** Talks straight to Citavi's object model inside the running process (local & Citavi Cloud projects), so new references, categories, highlights, and tasks appear immediately in Citavi without SQLite locking issues.
- **Zero runtime prerequisites:** Ships as two self-contained `.NET Framework 4.8` binaries (`CitaviMcp.AddOn.dll` + `citavi-mcp.exe`) that run out of the box on Windows 10/11 without installing Python or Node.js.
- **Built-in scholarly rigor:** Embeds [docs/CITATION-RULES.md](docs/CITATION-RULES.md) into MCP server instructions and enforces `citavi_check_citability` before creating quotations or summaries from PDFs (rejecting abstracts, front matter, reference lists, and secondary citations).
- **Safe restructuring & cleanup:** All destructive operations (deleting references, categories, knowledge items, tasks, or merging duplicates) declare `destructiveHint=true` and require explicit `confirm: true`. Includes `"readOnly": true` mode in `config.json`.
- **BOM-less UTF-8 & MSIX support:** `citavi-mcp.exe` automatically handles Windows Store/MSIX `Claude-Data` `%APPDATA%` virtualization, auto-starts Citavi when needed, and closes MCP sessions cleanly via `DELETE /mcp`.

## Architecture

```
┌────────────────────────────────────────┐
│ AI Client (Claude Desktop, Claude Code,│
│ Antigravity, Gemini CLI, OpenAI Codex, ...)│
└───────────────┬────────────────────────┘
                │
     ┌──────────┴──────────┐
     │                     │
  (stdio)          (Streamable HTTP)
     │                     │
     ▼                     │
┌─────────────┐            │
│citavi-mcp   │            │
│    .exe     │            │
└──────┬──────┘            │
       │ POST /mcp         │ POST /mcp
       ▼                   ▼
┌────────────────────────────────────────┐
│ Citavi.exe                             │
│   └─ CitaviMcp.AddOn.dll (.NET 4.8)    │
│        ├─ MCP Server (99 native tools) │
│        ├─ RPC Dispatcher (UI thread)   │
│        └─ Tools > Citavi MCP menu      │
└────────────────────────────────────────┘
```

## Installation

Choose the option matching your environment (full details in [docs/INSTALLATION.md](docs/INSTALLATION.md)):

| Option | Who it's for | Command / Steps |
|---|---|---|
| **A. Developer / Admin install** | Windows machine with write access to Citavi's `AddOns` folder and `.NET 8 SDK` | Run `powershell -ExecutionPolicy Bypass -File scripts\install.ps1` |
| **B. IT offline bundle** | Managed university or enterprise workstations | Extract `citavi-mcp-v*-it-bundle.zip` and run `it-install.ps1` as Admin ([IT-INSTALLATION.md](docs/IT-INSTALLATION.md)) |
| **C. Macro package (no Admin)** | Restricted PCs where `Program Files` is locked | Extract `citavi-mcp-v*-macro.zip`, run `Setup.cmd`, then launch `StartCitaviMcp.cs` in Citavi (`Alt+F11` -> `F5`) ([MACRO-GUIDE.md](docs/macro-guide/MACRO-GUIDE.md)) |

### Supported AI Clients (Auto-Detected in **Tools > Citavi MCP**)

Open any Citavi project and click **Tools > Citavi MCP** to inspect status, copy `http://127.0.0.1:8765/mcp`, or **Add / Update / Remove** Citavi in one click:

| Client | Transport | User-Space Config Path |
|---|---|---|
| **Claude Desktop** | stdio (`citavi-mcp.exe`) | `%APPDATA%\Claude\claude_desktop_config.json` or MSIX `Claude-Data\claude_*\` |
| **Claude Code** | stdio (`citavi-mcp.exe`) | `~/.claude.json` (`mcpServers.Citavi`) |
| **Antigravity** | stdio (`citavi-mcp.exe`) | `~/.gemini/config/mcp_config.json` (`mcpServers.Citavi`) |
| **Gemini CLI** | stdio (`citavi-mcp.exe`) | `~/.gemini/settings.json` (`mcpServers.Citavi`) |
| **OpenAI Codex** | stdio (`citavi-mcp.exe`) | `~/.codex/config.toml` (`[mcp_servers.Citavi]`) |
| **Cursor** | stdio (`citavi-mcp.exe`) | `~/.cursor/mcp.json` (`mcpServers.Citavi`) |
| **VS Code** | stdio (`citavi-mcp.exe`) | `%APPDATA%\Code\User\mcp.json` (`servers.Citavi`) |
| **Windsurf** | stdio (`citavi-mcp.exe`) | `~/.codeium/windsurf/mcp_config.json` (`mcpServers.Citavi`) |
| **Other MCP Clients** | Streamable HTTP / stdio | `http://127.0.0.1:8765/mcp` (`Bearer` token in `config.json`) or `citavi-mcp.exe` |

## Available Tools (99 Tools)

For full parameter tables, types, defaults, enum values, and citation-rule notes for every tool, see **[docs/TOOLS.md](docs/TOOLS.md)**.

<!-- TOOLS-START -->

### Projects & Status (5)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_status`](docs/TOOLS.md#citavi_status) | `Read-only` | Checks the connection to Citavi and returns name, type and size of the active project. |
| [`citavi_list_open_projects`](docs/TOOLS.md#citavi_list_open_projects) | `Read-only` | Lists the open Citavi projects (open, the active one is marked) and all projects from Citavi's project list (known) that can be opened with citavi_open_project. |
| [`citavi_open_project`](docs/TOOLS.md#citavi_open_project) | `Write` | Opens a Citavi project (local or cloud) without a click in Citavi and selects it for all following tools. Also works when only the start window is open in Citavi. |
| [`citavi_select_project`](docs/TOOLS.md#citavi_select_project) | `Write` | Sets which Citavi project all following tools work with. |
| [`citavi_create_project`](docs/TOOLS.md#citavi_create_project) | `Write` | Creates a new Citavi project (default: cloud project) and opens it. Only after asking the user. |

### References & Identifiers (10)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_reference_types`](docs/TOOLS.md#citavi_list_reference_types) | `Read-only` | Lists the reference types available in Citavi (for citavi_create_reference, field `type`). |
| [`citavi_search_references`](docs/TOOLS.md#citavi_search_references) | `Read-only` | Searches references in the active Citavi project. All search terms must match. |
| [`citavi_get_reference`](docs/TOOLS.md#citavi_get_reference) | `Read-only` | Returns all details of a reference, including categories, keywords and attachments (locations). |
| [`citavi_create_reference`](docs/TOOLS.md#citavi_create_reference) | `Write` | Creates a new reference in the active Citavi project. Check for duplicates with citavi_search_references first. |
| [`citavi_update_reference`](docs/TOOLS.md#citavi_update_reference) | `Write` | Changes an existing reference. |
| [`citavi_import_reference_by_identifier`](docs/TOOLS.md#citavi_import_reference_by_identifier) | `Write · Online` | Creates a reference through Citavi's own lookup (like 'ISBN, DOI, other ID' in Citavi). Preferred over citavi_import_reference_by_doi; an existing DOI/ISBN is recognized. |
| [`citavi_import_reference_by_doi`](docs/TOOLS.md#citavi_import_reference_by_doi) | `Write · Online` | Fetches the metadata for a DOI from Crossref and creates the reference in Citavi. If the DOI already exists in the project, the existing reference is returned (unless allow_duplicate=true). |
| [`citavi_enrich_reference`](docs/TOOLS.md#citavi_enrich_reference) | `Write · Online` | Fills missing metadata on an existing reference by re-fetching from Crossref via its DOI. Only fields that are currently empty are overwritten (no clobbering). Use dry_run=true to preview the diff. Returns the before/after values and the fields that changed. |
| [`citavi_find_incomplete`](docs/TOOLS.md#citavi_find_incomplete) | `Read-only` | Reports references whose essential metadata is missing (useful before export, bibliography generation, or enrichment). Default fields: title, year, authors, doi. Known field keys: title, year, authors, editors, persons, doi, isbn, abstract, pages, periodical, publisher, keywords, categories, attachment, language. |
| [`citavi_delete_references`](docs/TOOLS.md#citavi_delete_references) | `Destructive (confirm=true)` | Deletes references together with their knowledge items and attachments from the project. |

### Duplicates (2)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_find_duplicates`](docs/TOOLS.md#citavi_find_duplicates) | `Read-only` | Duplicate check across the whole project: same DOI, ISBN, title+year, and Citavi's own duplicate comparison. |
| [`citavi_merge_duplicates`](docs/TOOLS.md#citavi_merge_duplicates) | `Destructive (confirm=true)` | Merges duplicates: knowledge items with PDF highlights, attachments, tasks, categories, keywords, groups and fields move to the kept reference; the duplicate is deleted only when everything has arrived. |

### Categories & Outline (12)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_categories`](docs/TOOLS.md#citavi_list_categories) | `Read-only` | Returns the project's category system as a tree. |
| [`citavi_create_category`](docs/TOOLS.md#citavi_create_category) | `Write` | Creates a category (missing parent categories are created too). |
| [`citavi_assign_categories`](docs/TOOLS.md#citavi_assign_categories) | `Write` | Assigns categories to references and/or knowledge items (or removes the assignment). |
| [`citavi_set_categories`](docs/TOOLS.md#citavi_set_categories) | `Write` | Replaces the categories of references/knowledge items (re-filing). Missing categories are created. |
| [`citavi_rename_category`](docs/TOOLS.md#citavi_rename_category) | `Write` | Renames a category. Assignments are kept. |
| [`citavi_move_category`](docs/TOOLS.md#citavi_move_category) | `Write` | Moves a category with its subcategories, references and knowledge items to another place in the tree (promote/demote, other parent category, order). |
| [`citavi_reorder_categories`](docs/TOOLS.md#citavi_reorder_categories) | `Write` | Sets the order of the subcategories (changes the outline numbers). |
| [`citavi_sort_categories`](docs/TOOLS.md#citavi_sort_categories) | `Write` | Sorts subcategories alphabetically. |
| [`citavi_merge_categories`](docs/TOOLS.md#citavi_merge_categories) | `Write` | Merges one category into another: references, knowledge items and subcategories move along, the source category disappears. |
| [`citavi_delete_category`](docs/TOOLS.md#citavi_delete_category) | `Destructive (confirm=true)` | Deletes a category. References and knowledge items are kept and only lose this category (or move to merge_into). |
| [`citavi_list_category_contents`](docs/TOOLS.md#citavi_list_category_contents) | `Read-only` | References and knowledge items of a category, e.g. before restructuring the category tree. |
| [`citavi_list_uncategorized`](docs/TOOLS.md#citavi_list_uncategorized) | `Read-only` | References and knowledge items without a category. |

### Keywords & Groups (8)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_keywords`](docs/TOOLS.md#citavi_list_keywords) | `Read-only` | Lists all keywords of the project. |
| [`citavi_assign_keywords`](docs/TOOLS.md#citavi_assign_keywords) | `Write` | Assigns keywords to references and/or knowledge items (or removes them). |
| [`citavi_keyword_usage`](docs/TOOLS.md#citavi_keyword_usage) | `Read-only` | All keywords with the number of assigned references and knowledge items. |
| [`citavi_list_groups`](docs/TOOLS.md#citavi_list_groups) | `Read-only` | All groups with the number of assigned references and knowledge items. |
| [`citavi_assign_groups`](docs/TOOLS.md#citavi_assign_groups) | `Write` | Assigns references/knowledge items to groups (missing groups are created) or removes them (remove=true). |
| [`citavi_rename_keyword_or_group`](docs/TOOLS.md#citavi_rename_keyword_or_group) | `Write` | Renames a keyword or a group. |
| [`citavi_merge_keywords_or_groups`](docs/TOOLS.md#citavi_merge_keywords_or_groups) | `Write` | Merges keywords or groups (assignments move to the target, sources disappear). |
| [`citavi_delete_keywords_or_groups`](docs/TOOLS.md#citavi_delete_keywords_or_groups) | `Destructive (confirm=true)` | Deletes keywords or groups; the assignments are dropped, references and knowledge items are kept. |

### Knowledge Items & Thoughts (6)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_knowledge_items`](docs/TOOLS.md#citavi_list_knowledge_items) | `Read-only` | Lists knowledge items (quotations, summaries, comments), optionally filtered. |
| [`citavi_create_knowledge_item`](docs/TOOLS.md#citavi_create_knowledge_item) | `Write` | Creates a knowledge item for a reference, optionally with a highlight in the PDF (like highlighting in Citavi). The citation rules (docs/CITATION-RULES.md) are checked automatically for quotations and summaries with a PDF passage: main text only, no abstract, no sentence backed by another source. Violations create nothing. Without page_range, the printed page number of the passage is entered. |
| [`citavi_update_knowledge_item`](docs/TOOLS.md#citavi_update_knowledge_item) | `Write` | Changes an existing knowledge item. |
| [`citavi_delete_knowledge_items`](docs/TOOLS.md#citavi_delete_knowledge_items) | `Destructive (confirm=true)` | Deletes knowledge items or thoughts, optionally together with their PDF highlight. |
| [`citavi_list_thoughts`](docs/TOOLS.md#citavi_list_thoughts) | `Read-only` | Thoughts (knowledge items without a reference). |
| [`citavi_create_thought`](docs/TOOLS.md#citavi_create_thought) | `Write` | Creates a thought (your own idea without a source). |

### PDFs, Citability & Attachments (8)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_get_pdf_text`](docs/TOOLS.md#citavi_get_pdf_text) | `Read-only` | Text of a reference's PDF, page by page (from a matching fulltext sidecar if present, otherwise the PDF's text layer), including textSource and printed page number. For reading a source completely once (workflow in docs/CITATION-RULES.md). |
| [`citavi_check_citability`](docs/TOOLS.md#citavi_check_citability) | `Read-only` | Checks a passage against the citation rules (using the fulltext sidecar if present, else the PDF text layer): main text instead of abstract/front matter/bibliography, and the source's own statement instead of a sentence backed by another source. Returns the sentence, citations found (trail to the primary source), printed page number, and textSource. |
| [`citavi_find_text_in_pdf`](docs/TOOLS.md#citavi_find_text_in_pdf) | `Read-only` | Searches text in a reference's PDF (or matching fulltext sidecar) and returns pages, hits, and textSource (changes nothing). |
| [`citavi_highlight_in_pdf`](docs/TOOLS.md#citavi_highlight_in_pdf) | `Write` | Highlights the passage of an existing knowledge item in the PDF and links both (like in Citavi). |
| [`citavi_attach_file`](docs/TOOLS.md#citavi_attach_file) | `Write` | Attaches a local file (e.g. a PDF or text file) to a reference. |
| [`citavi_list_attachments`](docs/TOOLS.md#citavi_list_attachments) | `Read-only` | Lists attachments (PDFs, files, links) with their storage: local, cloud, linked or url. `availableLocally=false` with storage=cloud means the file exists only in the Citavi Cloud, e.g. because it was uploaded from another computer or by another person. |
| [`citavi_verify_attachments`](docs/TOOLS.md#citavi_verify_attachments) | `Read-only` | Checks every attachment: whether the linked path still exists on disk, whether a copied PDF is still in the project folder, and whether a cloud attachment is available locally. Reports broken paths that need fixing (e.g. a renamed folder) and cloud files that must be re-downloaded. |
| [`citavi_download_attachments`](docs/TOOLS.md#citavi_download_attachments) | `Write · Online` | Downloads attachments and stores them in a local folder, including from Citavi Cloud projects. Citavi downloads cloud files itself with your Citavi login (including files uploaded by other people or from other computers); the file is then copied to the target folder. Without a selection (no IDs, category or query) all PDFs of the project are downloaded. Result per file: downloaded, copied, already_there or not_available (with a note). |

### Fulltext Search & Index (6)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_search_fulltext`](docs/TOOLS.md#citavi_search_fulltext) | `Read-only` | Ranked fulltext passage search across indexed PDFs, sidecars, knowledge items, abstracts, and notes. With semantic search built (citavi_index_build semantic=true), passages are also found by meaning, across languages; hits then carry similarity and matchedBy, and the semantic block says how much of the project is covered. pinpoint is the exact sentence of a hit that answers the query: cite it with printedPage, and pass it with pdfPage to citavi_create_knowledge_item (highlight_in_pdf=true) to mark that place in the PDF. For multilingual projects, still supply query translations in queries[] (e.g. English, Turkish, Arabic). Quote Arabic and Turkish passages in their original language first and mark translations as such. Returns hits with page provenance, secondaryClaim warning, and a coverage summary. |
| [`citavi_suggest_citations_for_text`](docs/TOOLS.md#citavi_suggest_citations_for_text) | `Read-only` | Suggests candidate references from the project that could support a given paragraph/sentence. Runs the fulltext index with the text as the query, then groups hits by reference and returns ranked candidates with their top matching passages. Use with citavi_word_get_selection + citavi_word_cited_items for 'suggest supporting sources for the paragraph I selected in Word'. |
| [`citavi_get_passage`](docs/TOOLS.md#citavi_get_passage) | `Read-only` | Returns the full exact text of an indexed chunk by chunk_id plus neighbouring context chunks. |
| [`citavi_index_build`](docs/TOOLS.md#citavi_index_build) | `Read-only` | Builds or incrementally updates the local fulltext search index for the active Citavi project. semantic=true also switches on search by meaning for this project: the embedding model set in config.json (default: Ollama on this computer) embeds the passages in the background; can take hours, resumes after interruptions, progress in citavi_index_status. With "embeddings": "endpoint" the text of the sources is sent to that remote API and may cost money: ask the user before semantic=true. |
| [`citavi_index_status`](docs/TOOLS.md#citavi_index_status) | `Read-only` | Shows local fulltext index status, coverage, text sources (sidecar vs pdf), diagnostics, excluded files, build progress, and semantic search progress. |
| [`citavi_index_clear`](docs/TOOLS.md#citavi_index_clear) | `Read-only` | Deletes the local fulltext index files, including semantic embeddings, for the active project (does not modify the Citavi project). Requires confirm=true. |

### Word & Word Documents (9)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_word_status`](docs/TOOLS.md#citavi_word_status) | `Read-only` | Citavi Word Add-In and active Microsoft Word status: whether the Add-In is running, whether the open Citavi project is assigned to the active Word document, how many references and knowledge items are cited in it, and live Word info (open, version, document name/path). |
| [`citavi_word_cited_items`](docs/TOOLS.md#citavi_word_cited_items) | `Read-only` | References and knowledge items cited in the active Word document (PublicationReferences / PublicationKnowledgeItems of the Citavi Word Add-In). With include_uncited also lists project references and knowledge items that are not cited yet, optionally restricted to a category. |
| [`citavi_word_insert`](docs/TOOLS.md#citavi_word_insert) | `Write` | Inserts references, knowledge items, or categories into the active Word document at the cursor as real Citavi citations via the official Citavi Word Add-In (WordAddInBridge.InsertCitaviEntites). Nothing is inserted when Word or the Add-In is not running. |
| [`citavi_word_bibliography`](docs/TOOLS.md#citavi_word_bibliography) | `Read-only` | Bibliography details of the active Word document reported by the Citavi Word Add-In (GetBibliographyDetails): citation style, citation system, and the bibliography blocks. |
| [`citavi_docx_inspect`](docs/TOOLS.md#citavi_docx_inspect) | `Read-only` | Offline inspection of a .docx file (works while Word is closed): Citavi document properties (ProjectName, CitationStyle, InstantFormatting, SuppressBibliography, ...), all CitaviPlaceholder fields with their cited reference/knowledge item IDs, bibliography blocks, and the paragraph/heading context of every citation. |
| [`citavi_docx_audit`](docs/TOOLS.md#citavi_docx_audit) | `Read-only` | Audits a .docx file against the open Citavi project: citations whose reference IDs no longer exist in the project (broken/orphan citations), project references and knowledge items never cited in the document (optionally restricted to a category), and missing metadata fields on cited references. |
| [`citavi_word_get_selection`](docs/TOOLS.md#citavi_word_get_selection) | `Read-only` | Reads the active Word selection: selected text, enclosing paragraph, nearest heading, page number, and the Citavi citations in that paragraph (for flows like 'check the paragraph I selected in Word and suggest supporting sources from Citavi'). |
| [`citavi_word_get_outline`](docs/TOOLS.md#citavi_word_get_outline) | `Read-only` | Extracts the heading outline (Heading 1/2/3, ...) of the open Word document with the number of paragraphs and Citavi citations per section. |
| [`citavi_word_insert_text`](docs/TOOLS.md#citavi_word_insert_text) | `Write` | Types text at the current Word cursor and optionally inserts real Citavi citations right after it via the Citavi Word Add-In. Track Changes compatible: existing text is never overwritten, only appended at the collapsed cursor. |

### Tasks (4)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_tasks`](docs/TOOLS.md#citavi_list_tasks) | `Read-only` | Tasks of a reference or of the whole project. |
| [`citavi_create_task`](docs/TOOLS.md#citavi_create_task) | `Write` | Creates a task on a reference or in the project. |
| [`citavi_update_task`](docs/TOOLS.md#citavi_update_task) | `Write` | Changes a task, e.g. state='Done'. |
| [`citavi_delete_tasks`](docs/TOOLS.md#citavi_delete_tasks) | `Destructive (confirm=true)` | Deletes tasks. |

### Knowledge Organizer (3)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_organizer`](docs/TOOLS.md#citavi_list_organizer) | `Read-only` | Knowledge items of a category in knowledge organizer order (with subheadings). |
| [`citavi_reorder_knowledge_items`](docs/TOOLS.md#citavi_reorder_knowledge_items) | `Write` | Sets the order of knowledge items in a category (line of argument for writing). |
| [`citavi_add_subheading`](docs/TOOLS.md#citavi_add_subheading) | `Write` | Inserts a subheading into a category in the knowledge organizer. |

### Cross-References & Saved Searches (6)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_reference_links`](docs/TOOLS.md#citavi_list_reference_links) | `Read-only` | Cross-references of a reference (points to / is pointed to by). |
| [`citavi_link_references`](docs/TOOLS.md#citavi_link_references) | `Write` | Creates a cross-reference, e.g. when one source cites another (trail to the primary source). |
| [`citavi_delete_reference_links`](docs/TOOLS.md#citavi_delete_reference_links) | `Destructive (confirm=true)` | Deletes cross-references. |
| [`citavi_list_saved_searches`](docs/TOOLS.md#citavi_list_saved_searches) | `Read-only` | Saved searches of the project. |
| [`citavi_save_search`](docs/TOOLS.md#citavi_save_search) | `Write` | Saves a search (Citavi search syntax) for the user interface. |
| [`citavi_delete_saved_searches`](docs/TOOLS.md#citavi_delete_saved_searches) | `Destructive (confirm=true)` | Deletes saved searches. |

### Project Lists & Citation Styles (7)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_list_entries`](docs/TOOLS.md#citavi_list_entries) | `Read-only` | Persons, periodicals, publishers or series with reference counts (for maintenance and finding duplicates). |
| [`citavi_update_entry`](docs/TOOLS.md#citavi_update_entry) | `Write` | Corrects a list entry, e.g. {"FirstName": "Johann"} or {"Issn": "0020-7543"}. |
| [`citavi_merge_entries`](docs/TOOLS.md#citavi_merge_entries) | `Write` | Merges duplicate persons, periodicals, publishers or series (all references then point to the target). |
| [`citavi_delete_unused_entries`](docs/TOOLS.md#citavi_delete_unused_entries) | `Destructive (confirm=true)` | Deletes list entries that no reference uses. |
| [`citavi_get_citation_style`](docs/TOOLS.md#citavi_get_citation_style) | `Read-only` | Returns the project's current citation style. |
| [`citavi_list_citation_styles`](docs/TOOLS.md#citavi_list_citation_styles) | `Read-only` | Lists the citation styles Citavi knows (bundled, downloaded, custom). |
| [`citavi_set_citation_style`](docs/TOOLS.md#citavi_set_citation_style) | `Write` | Switches the active project's citation style. |

### Import, Export, Project Merge & API Diagnostics (7)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_import_file`](docs/TOOLS.md#citavi_import_file) | `Write` | Imports RIS or BibTeX into the project (authors, editors, periodical, publisher, DOI, ISBN, pages, abstract, keywords). Duplicates are skipped; with dry_run only show what would happen. |
| [`citavi_export_file`](docs/TOOLS.md#citavi_export_file) | `Read-only` | Exports references as RIS (Citavi's export filter) or BibTeX. |
| [`citavi_compare_projects`](docs/TOOLS.md#citavi_compare_projects) | `Read-only` | Compares two projects before merging: new references, references that already exist (DOI/ISBN/title+year), new knowledge items on existing references, categories of the source and category paths of the target. Then propose a category mapping (source -> own category) and let the user approve it. |
| [`citavi_merge_project`](docs/TOOLS.md#citavi_merge_project) | `Write` | Takes over another project into your own: new references completely (knowledge items with PDF highlights, PDFs, tasks, keywords, groups); for existing references only the new knowledge items (a missing PDF is copied along). Categories are NOT adopted but filed into your own structure via category_mapping. Check with dry_run=true first, then run with dry_run=false. |
| [`citavi_describe_type`](docs/TOOLS.md#citavi_describe_type) | `Read-only` | Diagnostics: shows properties and methods of a Citavi type (for development and troubleshooting). |
| [`citavi_find_members`](docs/TOOLS.md#citavi_find_members) | `Read-only` | Diagnostics: searches all Citavi types for properties/methods containing this name part. |
| [`citavi_inspect_object`](docs/TOOLS.md#citavi_inspect_object) | `Read-only` | Diagnostics: shows the internal structure of a knowledge item (including links to PDF highlights) or of an attachment (including highlights). Used to develop the PDF highlighting feature. |

### Parent Works, Attachment Care, Backup & PDF Markup (6)

| Tool | Mode | Description |
|---|---|---|
| [`citavi_set_parent_reference`](docs/TOOLS.md#citavi_set_parent_reference) | `Write` | Puts a contribution into its parent work, e.g. a book chapter or encyclopedia article into its book. The contribution must have a type that allows a parent (e.g. Contribution). Omit parent_id to detach. |
| [`citavi_import_pdf_annotations`](docs/TOOLS.md#citavi_import_pdf_annotations) | `Write` | Turns highlights and underlines made in other PDF programs (stored in the PDF file) into direct quotations linked to the PDF. Starts as a dry run that only lists what it finds; show that list, then call again with dry_run=false. Existing quotations are skipped, and so are passages that break the citation rules. |
| [`citavi_create_backup`](docs/TOOLS.md#citavi_create_backup) | `Write` | Creates a Citavi backup of a local project, e.g. before large changes. Holds the project database, not the attached files. |
| [`citavi_remove_attachment`](docs/TOOLS.md#citavi_remove_attachment) | `Destructive (confirm=true)` | Removes an attachment and its PDF highlights from a reference. Citavi may delete a file it had copied into the project. |
| [`citavi_rename_attachment`](docs/TOOLS.md#citavi_rename_attachment) | `Write` | Renames the file of an attachment. A linked file is renamed on disk too. The extension stays. |
| [`citavi_render_references`](docs/TOOLS.md#citavi_render_references) | `Read-only` | Shows references formatted with the project's current citation style, without inserting anything into Word. |

<!-- TOOLS-END -->

## Example Workflows

> **"Check Citavi status and list both open and known projects, then switch to my Dissertation cloud project."**
> Calls [`citavi_status`](docs/TOOLS.md#citavi_status), [`citavi_list_open_projects`](docs/TOOLS.md#citavi_list_open_projects), and [`citavi_open_project`](docs/TOOLS.md#citavi_open_project) / [`citavi_select_project`](docs/TOOLS.md#citavi_select_project).

> **"Import DOI `10.1038/nature14539` into `Methods > Foundation Models` after checking for duplicates."**
> Calls [`citavi_search_references`](docs/TOOLS.md#citavi_search_references) / [`citavi_find_duplicates`](docs/TOOLS.md#citavi_find_duplicates) and [`citavi_import_reference_by_identifier`](docs/TOOLS.md#citavi_import_reference_by_identifier).

> **"Read pages 1–5 of Miller (2024)'s attached PDF, verify the main finding passes citability rules, and save a highlighted indirect quotation."**
> Calls [`citavi_get_pdf_text`](docs/TOOLS.md#citavi_get_pdf_text), [`citavi_check_citability`](docs/TOOLS.md#citavi_check_citability), and [`citavi_create_knowledge_item`](docs/TOOLS.md#citavi_create_knowledge_item) with `highlight_in_pdf: true`.

> **"Find all cloud PDFs missing on this computer and download them into my thesis PDF folder."**
> Calls [`citavi_list_attachments`](docs/TOOLS.md#citavi_list_attachments) (`only_missing: true`) and [`citavi_download_attachments`](docs/TOOLS.md#citavi_download_attachments).

More examples in [docs/USAGE.md](docs/USAGE.md).

## Repository layout

```text
citavi-mcp/
├── addon/
│   ├── src/CitaviMcp.AddOn/         # Citavi add-on (HTTP /mcp & /rpc, UI menu, 99 MCP tools)
│   ├── src/CitaviMcp.Stdio/         # Standalone citavi-mcp.exe stdio-to-HTTP shim (.NET 4.8)
│   ├── tests/CitaviMcp.AddOn.Tests/  # Zero-dependency C# unit test suite
│   ├── ci-stubs/                    # Fake Citavi assemblies for CI compilation & testing
│   └── macro/StartCitaviMcp.cs      # Citavi macro launcher for Option C
├── scripts/                         # Build, install, IT-install, version-check, release, docs scripts
├── docs/                            # Tools reference, architecture, protocol, guides, citation rules, ADRs
└── CHANGELOG.md
```

## Documentation

- [Tools Reference (99 Tools)](docs/TOOLS.md)
- [Usage Examples](docs/USAGE.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Installation Guide](docs/INSTALLATION.md)
- [IT Offline Installation Guide](docs/IT-INSTALLATION.md)
- [Macro User Guide](docs/macro-guide/MACRO-GUIDE.md)
- [Bridge & MCP Protocol](docs/BRIDGE-PROTOCOL.md)
- [Citation Rules](docs/CITATION-RULES.md)
- [Development Guide](docs/DEVELOPMENT.md)
- [Maintaining & Releases](docs/MAINTAINING.md)
- [ADRs](docs/adr/)

## Author & License

Maintained by **Osman Durmaz** (`osmndrmz`). See [LICENSE](LICENSE).
