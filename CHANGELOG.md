# Changelog

All notable changes to this project. Format after [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
versioning after [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- The add-on's own screens (menu, search tab, index window, messages) appear in the language of Citavi's interface: Turkish, German, French, Italian, Spanish, Portuguese and Polish besides English, also when the language is switched while Citavi is open. The new setting `language` picks one regardless of Citavi ([docs/USAGE.md](docs/USAGE.md#language-of-the-screens)). Tool names, tool descriptions, tool errors and the log stay English.
- Semantic search across languages (ADR 0003, Phase 3): `citavi_index_build semantic=true` embeds passages through a local or remote OpenAI-compatible API; `citavi_search_fulltext` combines words and meaning (`mode`), and reports `similarity`, `matchedBy` and coverage. New settings `embeddings`, `embeddingUrl`, `embeddingModel`, `embeddingApiKey` ([docs/USAGE.md](docs/USAGE.md#semantic-search)).
- Fulltext / Semantic tab in Citavi's own search window (`SearchTab.cs`), next to quick search, extended search and saved searches. It replaces the separate Fulltext Search window: the menu entry and the toolbar button open the tab. It offers words, meaning or both.
- Citations to the exact place: `citavi_search_fulltext` returns `pinpoint`, the verbatim sentence of a hit that answers the query, and PDF search and highlighting now find Arabic passages word by word where PDFTron's own search misses them.
- Native **Tools > Citavi MCP** submenu inside Citavi project windows (`ToolsMenu.cs`, `ClientIntegrations.cs`) with auto-detection and one-click Add/Update/Remove for installed AI clients (Claude Desktop including Store/MSIX, Claude Code, Antigravity, Gemini CLI, Codex, Cursor, VS Code, Windsurf).
- Custom embedded PNG/SVG icon assets (`Assets/Icons/`, `MenuIcons.cs`) exposed both in Citavi's **Tools > Citavi MCP** menu and in MCP `serverInfo.icons`.
- Standalone zero-dependency `.NET Framework 4.8` stdio shim `citavi-mcp.exe` (`addon/src/CitaviMcp.Stdio`) with BOM-less UTF-8 stdio, Citavi auto-start, MSIX `%APPDATA%` fallback, and `DELETE /mcp` cleanup.
- Microsoft Word integration (9 tools, `Mcp/Tools/WordTools.cs`, `Handlers/WordHandlers.cs`, `Mcp/Logic/DocxCitaviReader.cs`): live status, cited/uncited items, citation insertion, and bibliography details through the official Citavi Word Add-In (`WordAddInBridge`); live Word COM reading and text+citation insertion (`citavi_word_get_selection`, `citavi_word_get_outline`, `citavi_word_insert_text`, Track Changes compatible); and offline `.docx` inspection/audit without Word (`citavi_docx_inspect`, `citavi_docx_audit` — broken citations, uncited references, missing metadata).
- All 84 MCP tools implemented natively inside `CitaviMcp.AddOn.dll` (`Mcp/Logic/Citability.cs`, `Crossref.cs`, `BibIo.cs`, `ProjectMerge.cs`, and `Mcp/Tools/*.cs`).
- Zero-dependency C# unit test suite (`addon/tests/CitaviMcp.AddOn.Tests`) and PowerShell build/stub/install helpers (`addon/ci-stubs/build-stubs.ps1`, `scripts/check-version.ps1`, `scripts/install-macro.ps1`).
- Generated [docs/TOOLS.md](docs/TOOLS.md) (all 84 MCP tools with parameters, defaults, enums, and mode badges) and [`scripts/generate-tools-doc.ps1`](scripts/generate-tools-doc.ps1), plus enriched `README.md` tool tables.
- [ADR 0002](docs/adr/0002-native-csharp-mcp-and-stdio-shim.md) documenting the native C# architecture.
- `citavi_index_build exclude_files` keeps single attachments of a reference out of the fulltext index, for example volumes whose text layer is bad; `include_files` takes them back. The choice is remembered for later builds, also after `citavi_index_clear`, and `citavi_index_status` lists it as `excludedFiles`.

### Changed
- "Open in Citavi" marks every occurrence of the search words on the PDF page, now also in Arabic, scrolls to the one that belongs to the result, and marks the passage itself when it was found by meaning. The passage stays visible in a small search window.
- Fulltext index: a PDF whose text layer contains code points that are no characters (U+FFFF, unpaired surrogates) no longer makes the build fail and the saved index unreadable.
- A failing command of the Citavi MCP menu shows its error and writes it to `citavi-mcp.log`. Before, Citavi hid the error and claimed that a command such as `CitaviMcp.Status` does not exist.
- Errors inside `citavi-index.exe` are written to `citavi-mcp.log` with their stack trace, and an index build no longer changes the lookup tables that running searches use.
- Fulltext index: body text that merely starts with a word such as "ملحق", and chapter bibliographies in the first half of a source, no longer hide all following pages from the default search. Existing indexes are rebuilt on the next `citavi_index_build`.
- Fixed `citavi_status` and status dialog to report the true Citavi application version (`citaviVersion`), separate `addonVersion`, and attribution (`Osman Durmaz`), and removed legacy `"bridge"` terminology from UI surfaces.
- Standardized all 84 MCP tool identifiers on the `citavi_` prefix (`citavi_*`) to prevent naming collisions alongside other MCP servers.
- MCP server identity reported as `"Citavi"` (`serverInfo.name` and client configuration key).
- Updated build, install, IT offline bundle, macro setup, CI workflows, and all documentation for zero-Python 2-file deployment (`CitaviMcp.AddOn.dll` + `citavi-mcp.exe`).
- Settings and log files standardized on `%APPDATA%\citavi-mcp\config.json` and `citavi-mcp.log`.

### Removed
- Removed the legacy Python MCP server (`mcp-server/`), Python wheelhouse build/install steps, `scripts/setup.py`, `scripts/Connect-Claude.cmd`, and `scripts/check_version.py`.

## [0.5.0] - 2026-12-13

### Added
- Duplicate detection and merge: `references.duplicates` (Citavi's comparer) and `references.merge` (`confirm=true`, clones knowledge items, attachments and tasks, deletes duplicates only when Citavi's copy count matches).
- Knowledge item and PDF tools (`knowledge_items.*`, `attachments.*`, `pdf.text`, `pdf.findText`, `pdf.highlight`, `check_citability`, cross-references, project merge).
- Standalone IT offline bundle (`it-install.ps1`) and user-space macro package (`Setup.cmd`, `StartCitaviMcp.cs`).

### Changed
- Hardened `citavi_mcp` against edge cases in cloud projects, PDF coordinate encoding, and large knowledge-item lists.
