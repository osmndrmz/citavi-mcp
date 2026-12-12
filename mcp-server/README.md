# citavi-mcp

MCP server that lets Claude work with a running Citavi. It talks to the Citavi add-on
`CitaviMcp.Bridge` (see `../bridge`) over `http://127.0.0.1:8765`.

Installation and setup: see [`docs/INSTALLATION.md`](../docs/INSTALLATION.md).

```bash
pip install -e ".[dev]"   # development
pytest                    # tests (run without Citavi, against a simulated bridge)
citavi-mcp                # start the server (stdio), normally Claude starts it itself
```
