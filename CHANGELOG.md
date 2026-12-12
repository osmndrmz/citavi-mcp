# Changelog

All notable changes to this project. Format after [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
versioning after [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.5.0] - 2026-12-13

First release as **citavi-mcp**.

### Changed
- Project renamed to citavi-mcp: add-on `CitaviMcp.Bridge`, settings folder `%APPDATA%\citavi-mcp`, default
  download folder `Documents\citavi-mcp\Downloads`, packages `citavi-mcp-<version>-AddOn.zip` and `-Macro.zip`.
- Everything is in English now: code messages, tool descriptions and instructions for Claude, documentation,
  scripts, issue and pull request templates. Installation options are called A, B and C.
- Setup script is `setup.py` (`--mode macro|user`, `--no-claude`), started through `Setup.cmd` and `Connect-Claude.cmd`.
- Citation rules are in `docs/CITATION-RULES.md` and no longer refer to a specific thesis project. They recognize
  English and German papers.
- One version number: the MCP server reads it from `citavi_mcp.__version__`.

### Removed
- Screenshots of the macro guide (they showed a localized Citavi and local names); the guide is text-only until
  new screenshots are made.

### Functionality
- Citavi add-on with a local HTTP server (localhost only, token) inside the Citavi process; MCP server for Claude
  with 75 tools.
- References, categories, keywords, groups, knowledge items with highlights in the PDF, thoughts, tasks,
  attachments (including cloud PDFs from other people/computers), citation style, duplicate check and merge,
  taking over another project with a category mapping, RIS/BibTeX import and export, cross-references,
  knowledge organizer, saved searches, maintaining lists of persons, periodicals, publishers and series.
- Opening and creating local and cloud projects without a click; the MCP server starts Citavi itself if it is not
  running (`CITAVI_AUTOSTART=0` turns this off).
- Citation rules enforced automatically: main text only, no abstract, no sentence backed by another source.
- Read-only mode (`"readOnly": true` in `bridge.json`); deleting and merging need `confirm=true`.
- Three installation options with ready-made packages: add-on on your own computer, add-on on a work computer
  (installed by IT, offline, SHA256-checked), Citavi macro.
