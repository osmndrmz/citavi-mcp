# Maintaining & Releasing

Checklist and maintenance notes for maintainers of **citavi-mcp**.

## Versioning

Version numbers live in two project files and must match:
- `addon/src/CitaviMcp.AddOn/CitaviMcp.AddOn.csproj` (`<Version>`)
- `addon/src/CitaviMcp.Stdio/CitaviMcp.Stdio.csproj` (`<Version>`)

Verify consistency at any time (and pass `-ExpectedVersion` during tagged releases):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-version.ps1
```

## Cutting a release

1. Update `<Version>` in both `.csproj` files (`CitaviMcp.AddOn.csproj` and `CitaviMcp.Stdio.csproj`).
2. Move entries in `CHANGELOG.md` from `## [Unreleased]` under a dated `## [X.Y.Z] - YYYY-MM-DD` heading.
3. Run verification against stubs or local Citavi:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\check-version.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File addon\ci-stubs\build-stubs.ps1 -OutDir addon\ci-stubs\out
dotnet run --project addon\tests\CitaviMcp.AddOn.Tests -c Release -p:CitaviDir="$PWD\addon\ci-stubs\out"
```

4. Build the release bundles (`dist/`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1
```

This creates:
- `dist/citavi-mcp-v<ver>-it-bundle.zip` (`CitaviMcp.AddOn.dll`, `citavi-mcp.exe`, `it-install.ps1`, `SHA256SUMS.txt`, `IT-INSTALLATION.pdf`/`.md`)
- `dist/citavi-mcp-v<ver>-macro.zip` (`CitaviMcp.AddOn.dll`, `citavi-mcp.exe`, `StartCitaviMcp.cs`, `install-macro.ps1`, `Setup.cmd`, `MACRO-GUIDE.pdf`/`.md`)
- Standalone `CitaviMcp.AddOn.dll`, `citavi-mcp.exe`, and `dist/SHA256SUMS.txt`

> `md2pdf.ps1` uses Pandoc + Chrome/Edge when installed. Pass `-SkipPdf` if building without Pandoc.

5. Clean temporary stub outputs (`addon/ci-stubs/out`, `addon/ci-stubs/bin-stub`) if present, tag (`git tag vX.Y.Z`), push, and upload `dist/` artifacts to the GitHub Release.
