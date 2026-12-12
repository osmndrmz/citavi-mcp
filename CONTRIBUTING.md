# Contributing

Contributions are welcome: bug reports, ideas and pull requests.

## How a contribution works

1. For bugs or ideas, open an [issue](../../issues) first. There are templates for bugs and feature requests.
2. Fork the repository and create a branch, for example `feat/group-export` or `fix/pdf-highlight`.
3. Make your changes. Before the pull request, check locally:
   ```bash
   cd mcp-server && ruff check . && ruff format --check . && pytest
   ```
   For the add-on, also run `dotnet build bridge/src/CitaviMcp.Bridge` against an installed Citavi 6 or the
   CI stubs (see [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)).
4. Open a pull request against `main` and fill in the template, especially: how and on which Citavi version
   was it tested?
5. The automatic checks run after the maintainer approves them. Only what the maintainer has reviewed and
   found sensible is merged (squash merge).

## Rules

- Everything in the repository is written in English: code, comments, documentation, commit messages, issues.
- New bridge method: handler in `bridge/src/CitaviMcp.Bridge/Handlers`, entry in `docs/BRIDGE-PROTOCOL.md`,
  MCP tool in `mcp-server/src/citavi_mcp/server.py`, a mock in `mcp-server/tests/conftest.py` and a test.
- Call the Citavi API only through the reflection helpers in `Cv.cs`, so the add-on builds across Citavi
  versions. Apart from the add-on entry point, do not use Citavi types directly.
- The citation rules in [docs/CITATION-RULES.md](docs/CITATION-RULES.md) are not weakened.
- Record every change in `CHANGELOG.md` under *Unreleased*. Commits follow Conventional Commits
  (`feat(bridge): ...`, `fix(mcp): ...`, `docs: ...`).
- No real project data, names or credentials in code, tests, screenshots or issues.

By contributing you agree that your contribution is licensed under the project's [MIT license](LICENSE).
