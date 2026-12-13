# Contributing

Thank you for helping improve **citavi-mcp**!

- **Language:** Please write code, comments, commit messages, tests, and documentation in English so contributors worldwide can collaborate.
- **No AI slop:** Every change — whether authored by a human or with an AI assistant — must be tested cleanly and reviewed against Citavi's behavior.

## Quick start for contributors

Prerequisites: [.NET 8 SDK](https://dotnet.microsoft.com/download) (builds `.NET Framework 4.8` targets).

```powershell
# Verify versions across .csproj files
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-version.ps1

# Build against local Citavi 6 / Citavi 7
dotnet build addon\src\CitaviMcp.AddOn -c Release
dotnet build addon\src\CitaviMcp.Stdio -c Release

# Or build & run C# unit tests against CI stubs (no Citavi install needed)
powershell -NoProfile -ExecutionPolicy Bypass -File addon\ci-stubs\build-stubs.ps1 -OutDir addon\ci-stubs\out
dotnet run --project addon\tests\CitaviMcp.AddOn.Tests -c Release -p:CitaviDir="$PWD\addon\ci-stubs\out"
```

See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for the bring-up checklist against a Citavi test project and tips for exploring Citavi's reflection-based object model.

## Pull requests

Please use the [PR checklist](.github/pull_request_template.md) before submitting:
- Add or update C# unit tests in `addon/tests/CitaviMcp.AddOn.Tests` for any new logic or tool changes.
- Verify no files compile with warnings, no secrets/tokens appear, and `CHANGELOG.md` is updated under `[Unreleased]`.
- Keep changes to Citavi's API resilient using `Cv.cs` reflection helpers when Citavi 6 vs Citavi 7 differ.
