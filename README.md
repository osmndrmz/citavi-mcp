# citavi-mcp

Claude works directly in your running **Citavi**: create references, record knowledge items, assign categories and
keywords, attach PDFs, set the citation style. Everything happens in the background while Citavi is open, and is
immediately visible in the Citavi interface.

> **Status:** v0.5, in use with Citavi 6.20 and cloud projects. Verified on a real Citavi: opening and creating
> projects without a click, creating references by DOI, ISBN, RIS and BibTeX, uploading and reading PDFs,
> knowledge items with a highlight in the PDF, restructuring the category tree, merging duplicates, merging two
> cloud projects. Not tested: Citavi DBServer, Citavi 7. Open points are in the [issue list](../../issues).

## How it works

```
 Claude (Desktop / Code)
        │  MCP (stdio)
        ▼
 citavi-mcp            Python, runs locally on your computer
        │  HTTP, 127.0.0.1 only, with token
        ▼
 CitaviMcp.Bridge      C# add-on, runs inside Citavi
        │  Citavi object model (like a click in the interface)
        ▼
 Your Citavi project
```

Why this way? See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) and the decision
[ADR 0001](docs/adr/0001-addon-bridge-and-mcp.md).

## What Claude can do with it

| Area | Tools (MCP tools) |
|---|---|
| Connection & projects | `citavi_status`, `list_open_projects`, `open_project`, `select_project`, `create_project` (local and cloud projects, open and create without a click) |
| References | `search_references`, `get_reference`, `create_reference`, `update_reference`, `import_reference_by_identifier` (DOI, ISBN, PMID, arXiv through Citavi), `import_reference_by_doi` (Crossref), `list_reference_types`, `delete_references` |
| Duplicates | `find_duplicates` (DOI, ISBN, title+year, Citavi's duplicate comparison), `merge_duplicates` (knowledge items, highlights, PDFs and tasks move along) |
| Category tree | `list_categories`, `create_category`, `rename_category`, `move_category`, `reorder_categories`, `sort_categories`, `merge_categories`, `delete_category`, `list_category_contents`, `assign_categories`, `set_categories`, `list_uncategorized` |
| Keywords & groups | `list_keywords`, `keyword_usage`, `assign_keywords`, `list_groups`, `assign_groups`, `rename_keyword_or_group`, `merge_keywords_or_groups`, `delete_keywords_or_groups` |
| Knowledge items & thoughts | `list_knowledge_items`, `create_knowledge_item` (optionally with a highlight in the PDF), `update_knowledge_item`, `delete_knowledge_items`, `list_thoughts`, `create_thought` |
| Tasks | `list_tasks`, `create_task`, `update_task`, `delete_tasks` |
| Taking over a project | `compare_projects`, `merge_project` (e.g. a shared research assistant project; your own categories stay, assignment through a mapping) |
| Evaluating sources | `get_pdf_text`, `check_citability` (citation rules from [docs/CITATION-RULES.md](docs/CITATION-RULES.md), applied automatically in `create_knowledge_item`) |
| RIS and BibTeX | `import_file` (with duplicate check), `export_file` |
| Cross-references | `list_reference_links`, `link_references`, `delete_reference_links` |
| Knowledge organizer | `list_organizer`, `reorder_knowledge_items`, `add_subheading` |
| Saved searches | `list_saved_searches`, `save_search`, `delete_saved_searches` |
| Maintaining lists | `list_entries`, `update_entry`, `merge_entries`, `delete_unused_entries` (persons, periodicals, publishers, series) |
| PDF highlights | `highlight_in_pdf`, `find_text_in_pdf` |
| PDFs / files | `attach_file`, `list_attachments`, `download_attachments` (also saves cloud PDFs from other people/computers locally) |
| Citation style | `get_citation_style`, `list_citation_styles`, `set_citation_style` (experimental) |
| Diagnostics | `describe_citavi_type`, `find_citavi_members` |

Deleting and merging require `confirm=True` and only run after the user agrees.

## Which option fits you?

There are three ways to install citavi-mcp. All three offer the same functions. The ready-made packages are under
[Releases](../../releases); the source code is not needed for installing.

| | Option A: add-on on your own computer | Option B: add-on on a work computer | Option C: Citavi macro on a work computer |
|---|---|---|---|
| **Who is needed** | nobody, you install it yourself with your admin rights | the IT of your institution for the one-time installation of the add-on | nobody, you set it up yourself |
| **Start of the connection** | automatic with Citavi | automatic with Citavi | restarted in every Citavi session through the macro (Alt+F11, open file, F5), about 1 minute |
| **Package** | `citavi-mcp-<version>-AddOn.zip` | `citavi-mcp-<version>-AddOn.zip` | `citavi-mcp-<version>-Macro.zip` |
| **Guide** | [Option A](docs/INSTALLATION.md#option-a-add-on-on-your-own-computer) | [Guide for IT](docs/IT-INSTALLATION.md) (as a PDF in the package) | [Macro guide](docs/macro-guide/MACRO-GUIDE.md) (as a PDF in the package) |

**Important for option C:** The connection only runs while Citavi is open. After every restart of Citavi, the macro
has to be started again. With options A and B it starts by itself.

Option C uses the macro feature Citavi offers every user and installs nothing in program folders. It is suited for
trying things out and for computers where the add-on is not installed yet. For permanent use on work computers,
option B is intended, in agreement with IT. Before using it on a work computer, please clarify whether Citavi
macros and Claude may be used under your institution's rules.

Required for all options: Windows, Citavi 6 Desktop, Python 3.12 and Claude Desktop or Claude Code. Then start
Citavi and ask Claude: *"Check the connection to Citavi."*

**Usage with examples: [docs/USAGE.md](docs/USAGE.md).** Binding rules for quotations:
[docs/CITATION-RULES.md](docs/CITATION-RULES.md).

Developers build from the source with `scripts\install.ps1` (needs the .NET SDK 8) and packages with
`scripts\build-release.ps1`, see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Repository layout

| Folder | Content |
|---|---|
| `bridge/` | Citavi add-on (C#, .NET Framework 4.8) |
| `mcp-server/` | MCP server for Claude (Python) |
| `scripts/` | Installation and packaging scripts for Windows |
| `docs/` | Usage, architecture, installation, protocol, maintainer notes, decisions (ADR) |
| `.github/` | Templates for issues and pull requests, automatic tests (CI) |

## Roadmap

Planning is tracked as [issues](../../issues) on GitHub. Rough order:

1. **Verification:** test the add-on on more Citavi versions (Citavi 7, DBServer), correct API differences.
2. **Reading without a running Citavi:** read access directly from the project file.
3. **Configurable citation rules** for other disciplines and languages.

## Contributing

Contributions are welcome. Bugs and ideas as an [issue](../../issues), changes as a pull request from a fork.
The process is in [CONTRIBUTING.md](CONTRIBUTING.md); please report security vulnerabilities confidentially
according to [SECURITY.md](SECURITY.md). Only what the maintainer has reviewed is merged. How the project uses
GitHub is described in [docs/MAINTAINING.md](docs/MAINTAINING.md), changes per version in
[CHANGELOG.md](CHANGELOG.md).

## License and notice

[MIT license](LICENSE). Use at your own risk; before the first productive use, make a **backup of your Citavi
project**.

Citavi is a product of Lumivero, Claude is a product of Anthropic. This project is independent and not affiliated
with Lumivero or Anthropic. The add-on uses Citavi's internal object model, which is not officially documented.
