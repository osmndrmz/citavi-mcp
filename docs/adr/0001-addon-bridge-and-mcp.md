# ADR 0001: Citavi add-on as a bridge, MCP server as the interface to Claude

- **Status:** superseded by [ADR 0002](0002-native-csharp-mcp-and-stdio-shim.md)
- **Date:** 2026-11-02

> ADR = Architecture Decision Record. A short note on *why* something is built the way it is. New
> fundamental decisions get a new file with a running number; old ones are not deleted but, if necessary,
> marked as "superseded by ADR 000X".

## Context

Claude should operate Citavi in the background: create references, knowledge items, categories, PDFs,
citation style. Citavi offers no official API for external programs. The options are:

| Option | Assessment |
|---|---|
| A. Write directly into the SQLite project file | Dangerous while Citavi is running (cache, locks, corruption). No cloud projects. Reading would be fine. |
| B. Remote-control the user interface (simulate clicks) | Very fragile, slow, blocks the computer. |
| C. Citavi macros (C# macro editor) | Runs in the right context, but has to be started manually. No permanent operation. |
| D. **Citavi add-on with a local server** | Runs permanently inside Citavi, uses the real object model, changes are visible immediately. Needs building and installing. |

There are two ways to connect to Claude: a custom API or the **Model Context Protocol (MCP)**, the standard
through which Claude Desktop and Claude Code integrate tools.

## Decision

Option D with two separate parts:

1. **Bridge add-on (C#)** in Citavi: a small HTTP server on `127.0.0.1`, a generic RPC protocol, as little
   logic as necessary.
2. **MCP server (Python)** outside Citavi: tool descriptions for Claude, convenience functions
   (e.g. DOI import), easy to test and change without restarting Citavi.

## Consequences

- Good: Changes to the MCP part (descriptions, new combined tools) do not need a Citavi restart.
- Good: The MCP part can be tested automatically without Citavi (simulated bridge).
- Good: The bridge is independent of Claude and could be used by other tools as well.
- Bad: Two languages, two installation steps (the installation script combines them).
- Bad: Depends on Citavi's internal, undocumented object model. Mitigated by reflection and the diagnostic
  tool `describe_citavi_type`.
- Possible later: Option A as read-only access when Citavi is not running.
