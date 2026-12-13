# Security Policy

## Local threat model

`citavi-mcp` runs strictly locally on your workstation:

- The Citavi add-on listens only on `127.0.0.1` (default port `8765`) and refuses non-loopback requests and non-local `Origin` headers.
- Every `/mcp` and `/rpc` request requires a per-machine `Authorization: Bearer <token>` generated on first startup and stored in `%APPDATA%\citavi-mcp\config.json`.
- Setting `"readOnly": true` in `%APPDATA%\citavi-mcp\config.json` blocks all write/delete commands while keeping read/search tools active.
- Destructive MCP tools (`citavi_delete_references`, `citavi_merge_duplicates`, `citavi_delete_category`, `citavi_delete_knowledge_items`, `citavi_delete_tasks`, `citavi_delete_reference_links`, `citavi_delete_keywords_or_groups`, `citavi_delete_saved_searches`, `citavi_delete_unused_entries`) declare `destructiveHint: true` and require `confirm: true`.

## Reporting a vulnerability

If you discover a security issue (for example token leakage, unintended network exposure, or unsafe path handling):

1. **Do not** open a public issue with exploit details or paste your token from `config.json`.
2. Open a private GitHub Security Advisory on the repository or contact the maintainer (`osmndrmz`).
3. Include affected component (`CitaviMcp.AddOn`, `CitaviMcp.Stdio`, or install scripts), Citavi version, and reproduction steps without sensitive personal project data or bearer tokens.

Check `%APPDATA%\citavi-mcp\citavi-mcp.log` when gathering diagnostics, and redact any personal file paths or project names if needed.
