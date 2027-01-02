# MCP Tools Reference (99 Tools)

> Generated directly from `CitaviMcp.AddOn.dll` via [`scripts/generate-tools-doc.ps1`](../scripts/generate-tools-doc.ps1). Re-run after adding or modifying any tool.

## Mode Legend

| Mode | Behavior |
|---|---|
| `Read-only` | Reads Citavi data or files without modifying the project; safe when `readOnly: true`. |
| `Write` | Modifies the open Citavi project cleanly inside the UI thread. |
| `Write · Online` | Contacts external/cloud services (e.g. Crossref, Citavi identifier lookup, or Citavi Cloud). |
| `Destructive (confirm=true)` | Deletes or merges entities; blocked unless `confirm: true` is explicitly passed after user approval. |

## Contents

- [Projects & Status (5)](#projects--status-5)
- [References & Identifiers (10)](#references--identifiers-10)
- [Duplicates (2)](#duplicates-2)
- [Categories & Outline (12)](#categories--outline-12)
- [Keywords & Groups (8)](#keywords--groups-8)
- [Knowledge Items & Thoughts (6)](#knowledge-items--thoughts-6)
- [PDFs, Citability & Attachments (8)](#pdfs-citability--attachments-8)
- [Fulltext Search & Index (6)](#fulltext-search--index-6)
- [Word & Word Documents (9)](#word--word-documents-9)
- [Tasks (4)](#tasks-4)
- [Knowledge Organizer (3)](#knowledge-organizer-3)
- [Cross-References & Saved Searches (6)](#cross-references--saved-searches-6)
- [Project Lists & Citation Styles (7)](#project-lists--citation-styles-7)
- [Import, Export, Project Merge & API Diagnostics (7)](#import-export-project-merge--api-diagnostics-7)
- [Parent Works, Attachment Care, Backup & PDF Markup (6)](#parent-works-attachment-care-backup--pdf-markup-6)

---

## Projects & Status (5)

### `citavi_status`

**Mode:** `Read-only`

Checks the connection to Citavi and returns name, type and size of the active project.

_No parameters._

### `citavi_list_open_projects`

**Mode:** `Read-only`

Lists the open Citavi projects (open, the active one is marked) and all projects from Citavi's project list (known) that can be opened with citavi_open_project.

_No parameters._

### `citavi_open_project`

**Mode:** `Write`

Opens a Citavi project (local or cloud) without a click in Citavi and selects it for all following tools. Also works when only the start window is open in Citavi.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `name` | `string` | Yes | — | Project name as listed under known in citavi_list_open_projects |

### `citavi_select_project`

**Mode:** `Write`

Sets which Citavi project all following tools work with.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `name` | `string` | No | — | Project name; empty = always the most recently active Citavi window. Projects that are not open but are in the project list are opened automatically. |

### `citavi_create_project`

**Mode:** `Write`

Creates a new Citavi project (default: cloud project) and opens it. Only after asking the user.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `name` | `string` | Yes | — | — |
| `project_type` | `string` | No | `cloud` | Allowed: `cloud` \| `local`. |
| `folder` | `string` | No | — | Only for local: parent folder. Default is Citavi's project folder (Documents\Citavi 6\Projects). |

---

## References & Identifiers (10)

### `citavi_list_reference_types`

**Mode:** `Read-only`

Lists the reference types available in Citavi (for citavi_create_reference, field `type`).

_No parameters._

### `citavi_search_references`

**Mode:** `Read-only`

Searches references in the active Citavi project. All search terms must match.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `query` | `string` | No | — | Search terms (title, author, year, DOI, ISBN, keyword) |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `limit` | `integer` | No | `25` | Range: 1..200. |

### `citavi_get_reference`

**Mode:** `Read-only`

Returns all details of a reference, including categories, keywords and attachments (locations).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |

### `citavi_create_reference`

**Mode:** `Write`

Creates a new reference in the active Citavi project. Check for duplicates with citavi_search_references first.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `title` | `string` | Yes | — | — |
| `reference_type` | `string` | No | `JournalArticle` | Reference type, e.g. JournalArticle, Book, Contribution |
| `authors` | `string[]` | No | — | "Last name, First name" or "First name Last name" |
| `editors` | `string[]` | No | — | "Last name, First name" or "First name Last name" |
| `organizations` | `string[]` | No | — | Organizations / institutions (e.g. university for a Thesis; stored as-is in Citavi's Persons & Organizations list) |
| `translators` | `string[]` | No | — | "Last name, First name" or "First name Last name" |
| `collaborators` | `string[]` | No | — | Collaborators / thesis supervisors ("Last name, First name" or "First name Last name") |
| `others_involved` | `string[]` | No | — | "Last name, First name" or "First name Last name" |
| `year` | `string` | No | — | — |
| `periodical` | `string` | No | — | Periodical (for journal articles) |
| `series_title` | `string` | No | — | Series title (from Citavi's Series Titles list) |
| `publishers` | `string[]` | No | — | — |
| `abstract` | `string` | No | — | — |
| `keywords` | `string[]` | No | — | — |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `fields` | `object` | No | — | Further Citavi fields, e.g. {'Doi': '...', 'Volume': '12', 'PageRange': '1-10', 'PlaceOfPublication': 'Aachen', 'Isbn': '...', 'Subtitle': '...'} |

### `citavi_update_reference`

**Mode:** `Write`

Changes an existing reference.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `fields` | `object` | No | — | Citavi fields to change, e.g. {'Year': '2021'} |
| `authors` | `string[]` | No | — | Replaces the author list completely |
| `editors` | `string[]` | No | — | Replaces the editor list completely |
| `organizations` | `string[]` | No | — | Replaces the organizations/institutions list completely (e.g. university for a Thesis) |
| `translators` | `string[]` | No | — | Replaces the translator list completely |
| `collaborators` | `string[]` | No | — | Replaces the collaborator / thesis supervisor list completely |
| `others_involved` | `string[]` | No | — | Replaces the others-involved list completely |
| `periodical` | `string` | No | — | — |
| `series_title` | `string` | No | — | Series title (pass empty string to clear) |
| `publishers` | `string[]` | No | — | Replaces the publisher list completely |
| `abstract` | `string` | No | — | — |
| `keywords` | `string[]` | No | — | Are added |
| `categories` | `string[]` | No | — | Are added |

### `citavi_import_reference_by_identifier`

**Mode:** `Write · Online`

Creates a reference through Citavi's own lookup (like 'ISBN, DOI, other ID' in Citavi). Preferred over citavi_import_reference_by_doi; an existing DOI/ISBN is recognized.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `identifier` | `string` | Yes | — | DOI, ISBN, PubMed ID or arXiv ID |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `keywords` | `string[]` | No | — | — |
| `groups` | `string[]` | No | — | — |
| `allow_duplicate` | `boolean` | No | `false` | — |

### `citavi_import_reference_by_doi`

**Mode:** `Write · Online`

Fetches the metadata for a DOI from Crossref and creates the reference in Citavi.



If the DOI already exists in the project, the existing reference is returned (unless allow_duplicate=true).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `doi` | `string` | Yes | — | — |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `keywords` | `string[]` | No | — | — |
| `allow_duplicate` | `boolean` | No | `false` | — |

### `citavi_enrich_reference`

**Mode:** `Write · Online`

Fills missing metadata on an existing reference by re-fetching from Crossref via its DOI. Only fields that are currently empty are overwritten (no clobbering). Use dry_run=true to preview the diff. Returns the before/after values and the fields that changed.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `fields` | `string[]` | No | — | Only fill these fields (keys like title/year/doi/abstract/pages/publisher/periodical/authors). Default: all missing. |
| `overwrite` | `boolean` | No | `false` | True = also overwrite fields that already have a value (default: false) |
| `dry_run` | `boolean` | No | `false` | True = report what would change without writing |

### `citavi_find_incomplete`

**Mode:** `Read-only`

Reports references whose essential metadata is missing (useful before export, bibliography generation, or enrichment). Default fields: title, year, authors, doi. Known field keys: title, year, authors, editors, persons, doi, isbn, abstract, pages, periodical, publisher, keywords, categories, attachment, language.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `fields` | `string[]` | No | — | Fields that must be present. Default: ['title','year','authors','doi'] |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `reference_ids` | `string[]` | No | — | Only check these references |
| `reference_type` | `string` | No | — | Only check references of this type (e.g. JournalArticle, Book) |
| `limit` | `integer` | No | `500` | Range: 1..2000. |

### `citavi_delete_references`

**Mode:** `Destructive (confirm=true)`

Deletes references together with their knowledge items and attachments from the project.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_ids` | `string[]` | Yes | — | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

---

## Duplicates (2)

### `citavi_find_duplicates`

**Mode:** `Read-only`

Duplicate check across the whole project: same DOI, ISBN, title+year, and Citavi's own duplicate comparison.

_No parameters._

### `citavi_merge_duplicates`

**Mode:** `Destructive (confirm=true)`

Merges duplicates: knowledge items with PDF highlights, attachments, tasks, categories, keywords, groups and fields move to the kept reference; the duplicate is deleted only when everything has arrived.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `keep_id` | `string` | Yes | — | Reference to keep (usually the one with more knowledge items/categories) |
| `duplicate_ids` | `string[]` | Yes | — | — |
| `override_data` | `boolean` | No | `false` | True: fields of the duplicate overwrite the kept reference |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

---

## Categories & Outline (12)

### `citavi_list_categories`

**Mode:** `Read-only`

Returns the project's category system as a tree.

_No parameters._

### `citavi_create_category`

**Mode:** `Write`

Creates a category (missing parent categories are created too).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |

### `citavi_assign_categories`

**Mode:** `Write`

Assigns categories to references and/or knowledge items (or removes the assignment).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `categories` | `string[]` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `reference_ids` | `string[]` | No | — | — |
| `knowledge_item_ids` | `string[]` | No | — | — |
| `remove` | `boolean` | No | `false` | True = remove the assignment instead of adding it |

### `citavi_set_categories`

**Mode:** `Write`

Replaces the categories of references/knowledge items (re-filing). Missing categories are created.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `categories` | `string[]` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `reference_ids` | `string[]` | No | — | — |
| `knowledge_item_ids` | `string[]` | No | — | — |

### `citavi_rename_category`

**Mode:** `Write`

Renames a category. Assignments are kept.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `new_name` | `string` | Yes | — | — |

### `citavi_move_category`

**Mode:** `Write`

Moves a category with its subcategories, references and knowledge items to another place in the tree (promote/demote, other parent category, order).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `new_parent` | `string` | No | — | New parent category as a path; "" = top level; omit = same parent |
| `after` | `string` | No | — | Name of the sibling category to move behind |
| `position` | `string` | No | — | Allowed: `first` \| `last`. |

### `citavi_reorder_categories`

**Mode:** `Write`

Sets the order of the subcategories (changes the outline numbers).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `order` | `string[]` | Yes | — | Names of the subcategories in the desired order |
| `parent` | `string` | No | — | Parent category as a path; empty = top level |

### `citavi_sort_categories`

**Mode:** `Write`

Sorts subcategories alphabetically.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `parent` | `string` | No | — | — |
| `recursive` | `boolean` | No | `false` | — |

### `citavi_merge_categories`

**Mode:** `Write`

Merges one category into another: references, knowledge items and subcategories move along, the source category disappears.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `source` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `target` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |

### `citavi_delete_category`

**Mode:** `Destructive (confirm=true)`

Deletes a category. References and knowledge items are kept and only lose this category (or move to merge_into).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `merge_into` | `string` | No | — | Move the contents into this category first |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

### `citavi_list_category_contents`

**Mode:** `Read-only`

References and knowledge items of a category, e.g. before restructuring the category tree.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `include_subcategories` | `boolean` | No | `false` | — |
| `limit` | `integer` | No | `200` | — |

### `citavi_list_uncategorized`

**Mode:** `Read-only`

References and knowledge items without a category.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `limit` | `integer` | No | `200` | — |

---

## Keywords & Groups (8)

### `citavi_list_keywords`

**Mode:** `Read-only`

Lists all keywords of the project.

_No parameters._

### `citavi_assign_keywords`

**Mode:** `Write`

Assigns keywords to references and/or knowledge items (or removes them).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `keywords` | `string[]` | Yes | — | — |
| `reference_ids` | `string[]` | No | — | — |
| `knowledge_item_ids` | `string[]` | No | — | — |
| `remove` | `boolean` | No | `false` | — |

### `citavi_keyword_usage`

**Mode:** `Read-only`

All keywords with the number of assigned references and knowledge items.

_No parameters._

### `citavi_list_groups`

**Mode:** `Read-only`

All groups with the number of assigned references and knowledge items.

_No parameters._

### `citavi_assign_groups`

**Mode:** `Write`

Assigns references/knowledge items to groups (missing groups are created) or removes them (remove=true).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `groups` | `string[]` | Yes | — | — |
| `reference_ids` | `string[]` | No | — | — |
| `knowledge_item_ids` | `string[]` | No | — | — |
| `remove` | `boolean` | No | `false` | — |

### `citavi_rename_keyword_or_group`

**Mode:** `Write`

Renames a keyword or a group.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `keyword` \| `group`. |
| `name` | `string` | Yes | — | — |
| `new_name` | `string` | Yes | — | — |

### `citavi_merge_keywords_or_groups`

**Mode:** `Write`

Merges keywords or groups (assignments move to the target, sources disappear).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `keyword` \| `group`. |
| `sources` | `string[]` | Yes | — | — |
| `target` | `string` | Yes | — | — |

### `citavi_delete_keywords_or_groups`

**Mode:** `Destructive (confirm=true)`

Deletes keywords or groups; the assignments are dropped, references and knowledge items are kept.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `keyword` \| `group`. |
| `names` | `string[]` | Yes | — | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

---

## Knowledge Items & Thoughts (6)

### `citavi_list_knowledge_items`

**Mode:** `Read-only`

Lists knowledge items (quotations, summaries, comments), optionally filtered.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | No | — | — |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `query` | `string` | No | — | — |
| `limit` | `integer` | No | `50` | Range: 1..500. |

### `citavi_create_knowledge_item`

**Mode:** `Write`

Creates a knowledge item for a reference, optionally with a highlight in the PDF (like highlighting in Citavi).



The citation rules (docs/CITATION-RULES.md) are checked automatically for quotations and summaries with a PDF passage: main text only, no abstract, no sentence backed by another source. Violations create nothing.

Without page_range, the printed page number of the passage is entered.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `text` | `string` | Yes | — | — |
| `knowledge_type` | `string` | No | `direct` | Allowed: `direct` \| `indirect` \| `summary` \| `comment`. |
| `core_statement` | `string` | No | — | Core statement (short heading) |
| `page_range` | `string` | No | — | Page range, e.g. "12" or "12-14" |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `keywords` | `string[]` | No | — | — |
| `highlight_in_pdf` | `boolean` | No | `false` | True = highlight the passage in the reference's PDF and link it to the knowledge item |
| `pdf_search_text` | `string` | No | — | Text to highlight in the PDF if it differs from the quotation text (e.g. when abridged) |
| `pdf_page` | `integer` | No | — | Page in the PDF (PDF page number) to narrow the search |
| `location_id` | `string` | No | — | Attachment (locationId from citavi_list_attachments, or the locationId part of a citavi_search_fulltext chunkId) for references with several PDFs, e.g. one per volume. Default: the first PDF. |
| `groups` | `string[]` | No | — | — |
| `citability_override` | `string` | No | — | Only with the user's explicit approval: reason why a passage flagged as not citable is created anyway. Otherwise leave empty. |
| `if_highlight_fails` | `string` | No | `abort` | When highlight_in_pdf=true and the text is not found in the PDF text layer (common on scans with a sidecar): abort (default, creates nothing) or create_without (creates the item with the sidecar's page range and a warning). Allowed: `abort` \| `create_without`. |

### `citavi_update_knowledge_item`

**Mode:** `Write`

Changes an existing knowledge item.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `knowledge_item_id` | `string` | Yes | — | — |
| `text` | `string` | No | — | — |
| `core_statement` | `string` | No | — | — |
| `page_range` | `string` | No | — | — |
| `categories` | `string[]` | No | — | Are added |
| `keywords` | `string[]` | No | — | Are added |

### `citavi_delete_knowledge_items`

**Mode:** `Destructive (confirm=true)`

Deletes knowledge items or thoughts, optionally together with their PDF highlight.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `knowledge_item_ids` | `string[]` | Yes | — | — |
| `remove_highlights` | `boolean` | No | `true` | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

### `citavi_list_thoughts`

**Mode:** `Read-only`

Thoughts (knowledge items without a reference).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `query` | `string` | No | — | — |
| `limit` | `integer` | No | `100` | — |

### `citavi_create_thought`

**Mode:** `Write`

Creates a thought (your own idea without a source).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `core_statement` | `string` | Yes | — | — |
| `text` | `string` | No | — | — |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `keywords` | `string[]` | No | — | — |
| `groups` | `string[]` | No | — | — |

---

## PDFs, Citability & Attachments (8)

### `citavi_get_pdf_text`

**Mode:** `Read-only`

Text of a reference's PDF, page by page (from a matching fulltext sidecar if present, otherwise the PDF's text layer), including textSource and printed page number. For reading a source completely once (workflow in docs/CITATION-RULES.md).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `from_page` | `integer` | No | `1` | PDF page Minimum: 1. |
| `to_page` | `integer` | No | `0` | PDF page, 0 = to the end Minimum: 0. |
| `location_id` | `string` | No | — | Attachment (locationId from citavi_list_attachments, or the locationId part of a citavi_search_fulltext chunkId) for references with several PDFs, e.g. one per volume. Can also be passed as "<id>/<locationId>" in the id parameter. Default: the first PDF. |

### `citavi_check_citability`

**Mode:** `Read-only`

Checks a passage against the citation rules (using the fulltext sidecar if present, else the PDF text layer): main text instead of abstract/front matter/bibliography, and the source's own statement instead of a sentence backed by another source. Returns the sentence, citations found (trail to the primary source), printed page number, and textSource.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `passage` | `string` | Yes | — | Exact wording of the passage in the PDF |
| `pdf_page` | `integer` | No | — | — |
| `location_id` | `string` | No | — | Attachment (locationId from citavi_list_attachments, or the locationId part of a citavi_search_fulltext chunkId) for references with several PDFs, e.g. one per volume. Can also be passed as "<id>/<locationId>" in the id parameter. Default: the first PDF. |

### `citavi_find_text_in_pdf`

**Mode:** `Read-only`

Searches text in a reference's PDF (or matching fulltext sidecar) and returns pages, hits, and textSource (changes nothing).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `text` | `string` | Yes | — | — |
| `page` | `integer` | No | — | — |
| `limit` | `integer` | No | `20` | Range: 1..100. |
| `location_id` | `string` | No | — | Attachment (locationId from citavi_list_attachments, or the locationId part of a citavi_search_fulltext chunkId) for references with several PDFs, e.g. one per volume. Can also be passed as "<id>/<locationId>" in the id parameter. Default: the first PDF. |

### `citavi_highlight_in_pdf`

**Mode:** `Write`

Highlights the passage of an existing knowledge item in the PDF and links both (like in Citavi).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `knowledge_item_id` | `string` | Yes | — | — |
| `text` | `string` | No | — | Text to highlight; empty = text of the knowledge item |
| `page` | `integer` | No | — | PDF page number to narrow the search |
| `occurrence` | `integer` | No | `1` | Which match, if the text occurs several times Minimum: 1. |
| `color` | `string` | No | — | Color as #RRGGBB (omit to use highlightColors / defaultHighlightColor from config.json, default yellow) |
| `location_id` | `string` | No | — | Attachment (locationId from citavi_list_attachments, or the locationId part of a citavi_search_fulltext chunkId) for references with several PDFs, e.g. one per volume. Can also be passed as "<id>/<locationId>" in the id parameter. Default: the first PDF. |

### `citavi_attach_file`

**Mode:** `Write`

Attaches a local file (e.g. a PDF or text file) to a reference.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `path` | `string` | Yes | — | Absolute Windows path, e.g. C:\Users\...\paper.pdf |
| `mode` | `string` | No | `auto` | auto (default) = uses defaultAttachMode from config.json (or auto-detects per project: link if existing local attachments are mostly linked, otherwise copy); link = link in place without copying; copy = copy into project attachments (cloud: upload); move = move into project attachments Allowed: `auto` \| `link` \| `copy` \| `move`. |
| `notes` | `string` | No | — | — |

### `citavi_list_attachments`

**Mode:** `Read-only`

Lists attachments (PDFs, files, links) with their storage: local, cloud, linked or url.



`availableLocally=false` with storage=cloud means the file exists only in the Citavi Cloud, e.g. because it was uploaded from another computer or by another person.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_ids` | `string[]` | No | — | — |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `query` | `string` | No | — | Filter on title/short title |
| `only_missing` | `boolean` | No | `false` | Only files that are still missing on this computer |
| `only_pdf` | `boolean` | No | `false` | — |
| `limit` | `integer` | No | `500` | Range: 1..2000. |

### `citavi_verify_attachments`

**Mode:** `Read-only`

Checks every attachment: whether the linked path still exists on disk, whether a copied PDF is still in the project folder, and whether a cloud attachment is available locally. Reports broken paths that need fixing (e.g. a renamed folder) and cloud files that must be re-downloaded.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_ids` | `string[]` | No | — | — |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `only_broken` | `boolean` | No | `true` | Only return attachments with a problem (default: true) |
| `only_pdf` | `boolean` | No | `false` | — |
| `limit` | `integer` | No | `2000` | Range: 1..5000. |

### `citavi_download_attachments`

**Mode:** `Write · Online`

Downloads attachments and stores them in a local folder, including from Citavi Cloud projects.



Citavi downloads cloud files itself with your Citavi login (including files uploaded by other people or from other computers); the file is then copied to the target folder.

Without a selection (no IDs, category or query) all PDFs of the project are downloaded.

Result per file: downloaded, copied, already_there or not_available (with a note).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_ids` | `string[]` | No | — | — |
| `location_ids` | `string[]` | No | — | Individual attachments (locationId from citavi_list_attachments) |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `query` | `string` | No | — | — |
| `target_folder` | `string` | No | — | Target folder, e.g. C:\Users\...\Thesis\PDFs. Empty = default folder from config.json (Documents\citavi-mcp\Downloads) |
| `naming` | `string` | No | — | citation = 'Author Year - Title.pdf', original = file name as in Citavi (omit to use defaultDownloadNaming from config.json, default 'citation') Allowed: `citation` \| `original`. |
| `only_pdf` | `boolean` | No | `true` | — |
| `overwrite` | `boolean` | No | `false` | — |
| `timeout_seconds` | `integer` | No | `300` | Range: 10..3600. |
| `limit` | `integer` | No | `200` | Range: 1..1000. |

---

## Fulltext Search & Index (6)

### `citavi_search_fulltext`

**Mode:** `Read-only`

Ranked fulltext passage search across indexed PDFs, sidecars, knowledge items, abstracts, and notes. With semantic search built (citavi_index_build semantic=true), passages are also found by meaning, across languages; hits then carry similarity and matchedBy, and the semantic block says how much of the project is covered. pinpoint is the exact sentence of a hit that answers the query: cite it with printedPage, and pass it with pdfPage to citavi_create_knowledge_item (highlight_in_pdf=true) to mark that place in the PDF. For multilingual projects, still supply query translations in queries[] (e.g. English, Turkish, Arabic). Quote Arabic and Turkish passages in their original language first and mark translations as such. Returns hits with page provenance, secondaryClaim warning, and a coverage summary.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `query` | `string` | No | — | Search query |
| `queries` | `string[]` | No | — | Optional query variants or translations across the project's languages |
| `mode` | `string` | No | `auto` | auto = words and meaning combined where available; semantic = meaning only Allowed: `auto` \| `lexical` \| `semantic`. |
| `reference_ids` | `string[]` | No | — | — |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `keywords` | `string[]` | No | — | — |
| `language` | `string` | No | — | Filter by detected language (en, tr, ar, de) |
| `source_types` | `string[]` | No | — | Filter by sourceType: page, knowledge, abstract, note |
| `sections` | `string[]` | No | — | Sections to include (default: main, knowledge, abstract; add references or appendix if needed) |
| `limit` | `integer` | No | `10` | Range: 1..50. |
| `per_reference_limit` | `integer` | No | `0` | Max hits per reference (0 = unlimited) Range: 0..20. |
| `context` | `integer` | No | `0` | Neighbouring chunks before and after each hit Range: 0..3. |

### `citavi_suggest_citations_for_text`

**Mode:** `Read-only`

Suggests candidate references from the project that could support a given paragraph/sentence. Runs the fulltext index with the text as the query, then groups hits by reference and returns ranked candidates with their top matching passages. Use with citavi_word_get_selection + citavi_word_cited_items for 'suggest supporting sources for the paragraph I selected in Word'.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `text` | `string` | Yes | — | Paragraph or sentence to find supporting references for |
| `translations` | `string[]` | No | — | Optional translations of the text (for multilingual projects) |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `exclude_reference_ids` | `string[]` | No | — | References to exclude (e.g. already cited in Word) |
| `language` | `string` | No | — | Filter by detected language (en, tr, ar, de) |
| `limit` | `integer` | No | `8` | Max candidate references to return Range: 1..30. |
| `passages_per_reference` | `integer` | No | `2` | Range: 1..5. |

### `citavi_get_passage`

**Mode:** `Read-only`

Returns the full exact text of an indexed chunk by chunk_id plus neighbouring context chunks.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `chunk_id` | `string` | Yes | — | — |
| `window` | `integer` | No | `1` | Number of neighbouring chunks before and after Range: 0..5. |

### `citavi_index_build`

**Mode:** `Read-only`

Builds or incrementally updates the local fulltext search index for the active Citavi project. semantic=true also switches on search by meaning for this project: the embedding model set in config.json (default: Ollama on this computer) embeds the passages in the background; can take hours, resumes after interruptions, progress in citavi_index_status. With "embeddings": "endpoint" the text of the sources is sent to that remote API and may cost money: ask the user before semantic=true.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `semantic` | `boolean` | No | `false` | True = switch on semantic search for this project; later builds keep it up to date |
| `force` | `boolean` | No | `false` | True = rebuild all references even if unchanged |
| `reference_ids` | `string[]` | No | — | — |
| `category` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `exclude_files` | `string[]` | No | — | locationIds (citavi_list_attachments) of files whose text stays out of the index, e.g. volumes with a bad text layer; remembered for later builds. Without reference_ids only the references of these files are built |
| `include_files` | `string[]` | No | — | locationIds of excluded files to index again |
| `wait_seconds` | `integer` | No | `10` | Seconds to wait for completion before returning progress Range: 0..300. |

### `citavi_index_status`

**Mode:** `Read-only`

Shows local fulltext index status, coverage, text sources (sidecar vs pdf), diagnostics, excluded files, build progress, and semantic search progress.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | No | — | Optional single reference ID to inspect |
| `include_references` | `boolean` | No | `false` | True = list status for every reference |

### `citavi_index_clear`

**Mode:** `Read-only`

Deletes the local fulltext index files, including semantic embeddings, for the active project (does not modify the Citavi project). Requires confirm=true.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

---

## Word & Word Documents (9)

### `citavi_word_status`

**Mode:** `Read-only`

Citavi Word Add-In and active Microsoft Word status: whether the Add-In is running, whether the open Citavi project is assigned to the active Word document, how many references and knowledge items are cited in it, and live Word info (open, version, document name/path).

_No parameters._

### `citavi_word_cited_items`

**Mode:** `Read-only`

References and knowledge items cited in the active Word document (PublicationReferences / PublicationKnowledgeItems of the Citavi Word Add-In). With include_uncited also lists project references and knowledge items that are not cited yet, optionally restricted to a category.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `include_uncited` | `boolean` | No | `false` | Also list project references/knowledge items not cited in the document |
| `category_path` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `limit` | `integer` | No | `200` | Maximum number of uncited entries per list |

### `citavi_word_insert`

**Mode:** `Write`

Inserts references, knowledge items, or categories into the active Word document at the cursor as real Citavi citations via the official Citavi Word Add-In (WordAddInBridge.InsertCitaviEntites). Nothing is inserted when Word or the Add-In is not running.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_ids` | `string[]` | No | — | Reference IDs to cite |
| `knowledge_item_ids` | `string[]` | No | — | Knowledge item IDs to cite |
| `category_ids` | `string[]` | No | — | Category IDs (GUIDs) to cite |
| `as_footnote` | `boolean` | No | `false` | Insert as footnote citations instead of in-text |
| `include_subheading` | `boolean` | No | `false` | Include the knowledge organizer subheading |
| `override_placeholders` | `string` | No | — | Placeholder IDs to override instead of inserting anew |

### `citavi_word_bibliography`

**Mode:** `Read-only`

Bibliography details of the active Word document reported by the Citavi Word Add-In (GetBibliographyDetails): citation style, citation system, and the bibliography blocks.

_No parameters._

### `citavi_docx_inspect`

**Mode:** `Read-only`

Offline inspection of a .docx file (works while Word is closed): Citavi document properties (ProjectName, CitationStyle, InstantFormatting, SuppressBibliography, ...), all CitaviPlaceholder fields with their cited reference/knowledge item IDs, bibliography blocks, and the paragraph/heading context of every citation.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Absolute path to the .docx file, e.g. C:\Users\...\thesis.docx |

### `citavi_docx_audit`

**Mode:** `Read-only`

Audits a .docx file against the open Citavi project: citations whose reference IDs no longer exist in the project (broken/orphan citations), project references and knowledge items never cited in the document (optionally restricted to a category), and missing metadata fields on cited references.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Absolute path to the .docx file, e.g. C:\Users\...\thesis.docx |
| `category_filter` | `string` | No | — | Only report uncited references/knowledge items of this category |

### `citavi_word_get_selection`

**Mode:** `Read-only`

Reads the active Word selection: selected text, enclosing paragraph, nearest heading, page number, and the Citavi citations in that paragraph (for flows like 'check the paragraph I selected in Word and suggest supporting sources from Citavi').

_No parameters._

### `citavi_word_get_outline`

**Mode:** `Read-only`

Extracts the heading outline (Heading 1/2/3, ...) of the open Word document with the number of paragraphs and Citavi citations per section.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `max_paragraphs` | `integer` | No | `2500` | Maximum number of paragraphs to scan |

### `citavi_word_insert_text`

**Mode:** `Write`

Types text at the current Word cursor and optionally inserts real Citavi citations right after it via the Citavi Word Add-In. Track Changes compatible: existing text is never overwritten, only appended at the collapsed cursor.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `text` | `string` | No | — | Text to type at the cursor |
| `as_footnote` | `boolean` | No | `false` | Insert the citations as footnotes |
| `add_space_before_citation` | `boolean` | No | `true` | Type a space between text and citation |
| `reference_ids` | `string[]` | No | — | Reference IDs to cite after the text |
| `knowledge_item_ids` | `string[]` | No | — | Knowledge item IDs to cite after the text |
| `category_ids` | `string[]` | No | — | Category IDs (GUIDs) to cite after the text |

---

## Tasks (4)

### `citavi_list_tasks`

**Mode:** `Read-only`

Tasks of a reference or of the whole project.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | No | — | — |
| `include_done` | `boolean` | No | `false` | — |

### `citavi_create_task`

**Mode:** `Write`

Creates a task on a reference or in the project.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `name` | `string` | Yes | — | — |
| `reference_id` | `string` | No | — | Reference; empty = project task |
| `due_date` | `string` | No | — | yyyy-mm-dd |
| `importance` | `string` | No | — | Allowed: `Low` \| `Middle` \| `High`. |
| `state` | `string` | No | — | Allowed: `NotStarted` \| `Started` \| `Advanced` \| `Done`. |
| `notes` | `string` | No | — | — |

### `citavi_update_task`

**Mode:** `Write`

Changes a task, e.g. state='Done'.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `task_id` | `string` | Yes | — | — |
| `name` | `string` | No | — | — |
| `due_date` | `string` | No | — | — |
| `importance` | `string` | No | — | Allowed: `Low` \| `Middle` \| `High`. |
| `state` | `string` | No | — | Allowed: `NotStarted` \| `Started` \| `Advanced` \| `Done`. |
| `notes` | `string` | No | — | — |

### `citavi_delete_tasks`

**Mode:** `Destructive (confirm=true)`

Deletes tasks.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `task_ids` | `string[]` | Yes | — | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

---

## Knowledge Organizer (3)

### `citavi_list_organizer`

**Mode:** `Read-only`

Knowledge items of a category in knowledge organizer order (with subheadings).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |

### `citavi_reorder_knowledge_items`

**Mode:** `Write`

Sets the order of knowledge items in a category (line of argument for writing).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `order` | `string[]` | Yes | — | — |

### `citavi_add_subheading`

**Mode:** `Write`

Inserts a subheading into a category in the knowledge organizer.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `text` | `string` | Yes | — | — |
| `after_knowledge_item_id` | `string` | No | — | — |

---

## Cross-References & Saved Searches (6)

### `citavi_list_reference_links`

**Mode:** `Read-only`

Cross-references of a reference (points to / is pointed to by).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |

### `citavi_link_references`

**Mode:** `Write`

Creates a cross-reference, e.g. when one source cites another (trail to the primary source).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `source_id` | `string` | Yes | — | Reference that points |
| `target_id` | `string` | Yes | — | Reference that is pointed to |
| `relation` | `string` | No | — | Allowed: `Neutral` \| `SomewhatPositive` \| `Positive` \| `SomewhatNegative` \| `Negative`. |
| `notes` | `string` | No | — | — |
| `pages` | `string` | No | — | Location in the pointing reference |

### `citavi_delete_reference_links`

**Mode:** `Destructive (confirm=true)`

Deletes cross-references.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `link_ids` | `string[]` | Yes | — | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

### `citavi_list_saved_searches`

**Mode:** `Read-only`

Saved searches of the project.

_No parameters._

### `citavi_save_search`

**Mode:** `Write`

Saves a search (Citavi search syntax) for the user interface.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `name` | `string` | Yes | — | — |
| `query` | `string` | Yes | — | — |
| `match_case` | `boolean` | No | `false` | — |
| `match_whole_word` | `boolean` | No | `false` | — |

### `citavi_delete_saved_searches`

**Mode:** `Destructive (confirm=true)`

Deletes saved searches.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `names` | `string[]` | Yes | — | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

---

## Project Lists & Citation Styles (7)

### `citavi_list_entries`

**Mode:** `Read-only`

Persons, periodicals, publishers or series with reference counts (for maintenance and finding duplicates).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `persons` \| `periodicals` \| `publishers` \| `seriesTitles`. |
| `query` | `string` | No | — | — |
| `only_unused` | `boolean` | No | `false` | — |
| `limit` | `integer` | No | `500` | — |

### `citavi_update_entry`

**Mode:** `Write`

Corrects a list entry, e.g. {"FirstName": "Johann"} or {"Issn": "0020-7543"}.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `persons` \| `periodicals` \| `publishers` \| `seriesTitles`. |
| `entry_id` | `string` | Yes | — | — |
| `fields` | `object` | Yes | — | — |

### `citavi_merge_entries`

**Mode:** `Write`

Merges duplicate persons, periodicals, publishers or series (all references then point to the target).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `persons` \| `periodicals` \| `publishers` \| `seriesTitles`. |
| `target_id` | `string` | Yes | — | — |
| `source_ids` | `string[]` | Yes | — | — |

### `citavi_delete_unused_entries`

**Mode:** `Destructive (confirm=true)`

Deletes list entries that no reference uses.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `kind` | `string` | Yes | — | Allowed: `persons` \| `periodicals` \| `publishers` \| `seriesTitles`. |
| `entry_ids` | `string[]` | No | — | — |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

### `citavi_get_citation_style`

**Mode:** `Read-only`

Returns the project's current citation style.

_No parameters._

### `citavi_list_citation_styles`

**Mode:** `Read-only`

Lists the citation styles Citavi knows (bundled, downloaded, custom).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `query` | `string` | No | — | Part of the name, e.g. 'DIN' or 'APA' |

### `citavi_set_citation_style`

**Mode:** `Write`

Switches the active project's citation style.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `name` | `string` | No | — | Name (or unique part of it) from citavi_list_citation_styles |
| `style_id` | `string` | No | — | id from citavi_list_citation_styles |

---

## Import, Export, Project Merge & API Diagnostics (7)

### `citavi_import_file`

**Mode:** `Write`

Imports RIS or BibTeX into the project (authors, editors, periodical, publisher, DOI, ISBN, pages, abstract, keywords). Duplicates are skipped; with dry_run only show what would happen.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | Path to a .ris or .bib file |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `keywords` | `string[]` | No | — | — |
| `groups` | `string[]` | No | — | — |
| `skip_duplicates` | `boolean` | No | `true` | Skip references with the same DOI/ISBN/title+year |
| `dry_run` | `boolean` | No | `false` | — |

### `citavi_export_file`

**Mode:** `Read-only`

Exports references as RIS (Citavi's export filter) or BibTeX.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `path` | `string` | Yes | — | — |
| `file_format` | `string` | No | `ris` | Allowed: `ris` \| `bibtex`. |
| `reference_ids` | `string[]` | No | — | — |
| `category_path` | `string` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |

### `citavi_compare_projects`

**Mode:** `Read-only`

Compares two projects before merging: new references, references that already exist (DOI/ISBN/title+year), new knowledge items on existing references, categories of the source and category paths of the target.

Then propose a category mapping (source -> own category) and let the user approve it.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `source_project` | `string` | Yes | — | Project to take over from (e.g. the shared research assistant project) |
| `target_project` | `string` | Yes | — | Your own project to merge into |

### `citavi_merge_project`

**Mode:** `Write`

Takes over another project into your own: new references completely (knowledge items with PDF highlights, PDFs, tasks, keywords, groups); for existing references only the new knowledge items (a missing PDF is copied along). Categories are NOT adopted but filed into your own structure via category_mapping.

Check with dry_run=true first, then run with dry_run=false.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `source_project` | `string` | Yes | — | — |
| `target_project` | `string` | Yes | — | — |
| `category_mapping` | `object` | Yes | — | Source category (path) -> target category/categories in your own project; None/'' = deliberately omit the category. Missing target categories are created. |
| `reference_ids` | `string[]` | No | — | Take over only these source references; empty = all from citavi_compare_projects |
| `copy_attachments` | `boolean` | No | `true` | — |
| `dry_run` | `boolean` | No | `true` | True: only show what would happen |

### `citavi_describe_type`

**Mode:** `Read-only`

Diagnostics: shows properties and methods of a Citavi type (for development and troubleshooting).

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `type_name` | `string` | Yes | — | e.g. Reference, KnowledgeItem |

### `citavi_find_members`

**Mode:** `Read-only`

Diagnostics: searches all Citavi types for properties/methods containing this name part.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `pattern` | `string` | Yes | — | Part of a name, e.g. Download |

### `citavi_inspect_object`

**Mode:** `Read-only`

Diagnostics: shows the internal structure of a knowledge item (including links to PDF highlights) or of an attachment (including highlights). Used to develop the PDF highlighting feature.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `knowledge_item_id` | `string` | No | — | — |
| `location_id` | `string` | No | — | locationId of an attachment from citavi_list_attachments |
| `depth` | `integer` | No | `3` | Range: 1..5. |

---

## Parent Works, Attachment Care, Backup & PDF Markup (6)

### `citavi_set_parent_reference`

**Mode:** `Write`

Puts a contribution into its parent work, e.g. a book chapter or encyclopedia article into its book. The contribution must have a type that allows a parent (e.g. Contribution). Omit parent_id to detach.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | The part (chapter, article) |
| `parent_id` | `string` | No | — | The work that contains it; omit to detach |

### `citavi_import_pdf_annotations`

**Mode:** `Write`

Turns highlights and underlines made in other PDF programs (stored in the PDF file) into direct quotations linked to the PDF. Starts as a dry run that only lists what it finds; show that list, then call again with dry_run=false. Existing quotations are skipped, and so are passages that break the citation rules.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `location_id` | `string` | No | — | Attachment for references with several PDFs. Default: the first PDF. |
| `dry_run` | `boolean` | No | `true` | Only list, create nothing |
| `categories` | `string[]` | No | — | Category path, levels separated by ">", e.g. "Chapter 2 > Methods" |
| `include_uncitable` | `boolean` | No | `false` | Also import passages that break the citation rules; only if the user asks |

### `citavi_create_backup`

**Mode:** `Write`

Creates a Citavi backup of a local project, e.g. before large changes. Holds the project database, not the attached files.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `folder` | `string` | No | — | Target folder. Default: 'citavi-mcp backups' in Documents (the last 10 are kept). |

### `citavi_remove_attachment`

**Mode:** `Destructive (confirm=true)`

Removes an attachment and its PDF highlights from a reference. Citavi may delete a file it had copied into the project.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `location_id` | `string` | Yes | — | locationId from citavi_list_attachments |
| `confirm` | `boolean` | No | `false` | Set to true only after the user has explicitly agreed. Nothing happens without true. |

### `citavi_rename_attachment`

**Mode:** `Write`

Renames the file of an attachment. A linked file is renamed on disk too. The extension stays.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_id` | `string` | Yes | — | — |
| `location_id` | `string` | Yes | — | locationId from citavi_list_attachments |
| `file_name` | `string` | Yes | — | New file name without folders |

### `citavi_render_references`

**Mode:** `Read-only`

Shows references formatted with the project's current citation style, without inserting anything into Word.

| Parameter | Type | Required | Default | Description |
|---|---|---|---|---|
| `reference_ids` | `string[]` | Yes | — | 1 to 50 references |

