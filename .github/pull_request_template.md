## Summary

<!-- What changed and why? -->

## Area

- [ ] Citavi add-on (`addon/src/CitaviMcp.AddOn`)
- [ ] Stdio shim (`addon/src/CitaviMcp.Stdio`)
- [ ] Unit tests (`addon/tests/CitaviMcp.AddOn.Tests`)
- [ ] Scripts / packaging (`scripts/`)
- [ ] Documentation (`docs/`, `README.md`)

## Checks before opening

- [ ] `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-version.ps1` passes
- [ ] `dotnet build addon/src/CitaviMcp.AddOn -c Release` and `dotnet build addon/src/CitaviMcp.Stdio -c Release` pass with zero warnings/errors
- [ ] `dotnet run --project addon/tests/CitaviMcp.AddOn.Tests -c Release` passes
- [ ] Tool annotations updated (`ToolHints.Read` / `Write` / `Destroy` / `WriteOnline`) and `confirm=true` enforced for destructive actions
- [ ] No hardcoded tokens, paths, or private files added (`.gitignore` respected)
- [ ] `CHANGELOG.md` updated under `[Unreleased]`
