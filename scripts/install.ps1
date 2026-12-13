<#
.SYNOPSIS
    Builds CitaviMcp.AddOn and CitaviMcp.Stdio and installs them into Citavi's AddOns folder.
    No Python installation is required.
#>
[CmdletBinding()]
param(
    [string]$CitaviDir = "",
    [switch]$SkipBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Resolve-CitaviBin([string]$explicit) {
    if (-not [string]::IsNullOrWhiteSpace($explicit)) {
        if (-not (Test-Path -LiteralPath (Join-Path $explicit "Citavi.exe"))) {
            throw "Citavi.exe not found in '$explicit'."
        }
        return $explicit
    }
    $candidates = @(
        "${env:ProgramFiles(x86)}\Citavi 6\bin",
        "${env:ProgramFiles}\Citavi 7\bin",
        "${env:ProgramFiles}\Citavi 6\bin"
    )
    foreach ($c in $candidates) {
        if (Test-Path -LiteralPath (Join-Path $c "Citavi.exe")) { return $c }
    }
    throw "Citavi installation not found. Pass -CitaviDir explicitly."
}

$repo = Split-Path -Parent $PSScriptRoot
$citaviBin = Resolve-CitaviBin $CitaviDir
$citaviRoot = Split-Path -Parent $citaviBin
$addonsDir = Join-Path $citaviRoot "AddOns"
$outDir = Join-Path $repo "addon\out"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    $dotnetDir = Join-Path $env:ProgramFiles "dotnet"
    if (Test-Path -LiteralPath (Join-Path $dotnetDir "dotnet.exe")) {
        $env:PATH = "$dotnetDir;$env:PATH"
    }
}

if (-not $SkipBuild) {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw ".NET SDK (dotnet) not found. Install .NET 8 SDK or use a pre-built release archive with -SkipBuild."
    }
    Write-Host "Building CitaviMcp.AddOn..."
    & dotnet build (Join-Path $repo "addon\src\CitaviMcp.AddOn") -c Release -o $outDir "-p:CitaviDir=$citaviBin" --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Add-on build failed." }

    Write-Host "Building CitaviMcp.Stdio (citavi-mcp.exe)..."
    & dotnet build (Join-Path $repo "addon\src\CitaviMcp.Stdio") -c Release -o $outDir --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Stdio shim build failed." }

    Write-Host "Building CitaviMcp.Index (citavi-index.exe)..."
    & dotnet build (Join-Path $repo "addon\src\CitaviMcp.Index") -c Release -o $outDir --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "Index daemon build failed." }
}

$dllPath = Join-Path $outDir "CitaviMcp.AddOn.dll"
$exePath = Join-Path $outDir "citavi-mcp.exe"
$indexExePath = Join-Path $outDir "citavi-index.exe"
if (-not (Test-Path -LiteralPath $dllPath) -or -not (Test-Path -LiteralPath $exePath) -or -not (Test-Path -LiteralPath $indexExePath)) {
    throw "Build outputs missing in $outDir. Re-run without -SkipBuild."
}

if (Get-Process Citavi -ErrorAction SilentlyContinue) {
    throw "Please close Citavi first so $addonsDir files are not locked."
}

try {
    New-Item -ItemType Directory -Path $addonsDir -Force | Out-Null
    Copy-Item -LiteralPath $dllPath -Destination (Join-Path $addonsDir "CitaviMcp.AddOn.dll") -Force
    Copy-Item -LiteralPath $exePath -Destination (Join-Path $addonsDir "citavi-mcp.exe") -Force
    Copy-Item -LiteralPath $indexExePath -Destination (Join-Path $addonsDir "citavi-index.exe") -Force
}
catch [System.UnauthorizedAccessException] {
    throw "Permission denied writing to '$addonsDir'. Re-run PowerShell as Administrator, or use scripts\install-macro.ps1 (Option C) for user-space installation."
}

Write-Host ""
Write-Host "Installed successfully into $addonsDir"
Write-Host "  - $(Join-Path $addonsDir 'CitaviMcp.AddOn.dll')"
Write-Host "  - $(Join-Path $addonsDir 'citavi-mcp.exe')"
Write-Host "  - $(Join-Path $addonsDir 'citavi-index.exe')"
Write-Host ""
Write-Host "Next steps:"
Write-Host "  1. Start Citavi and open a project."
Write-Host "  2. Open Tools > Citavi MCP and click Add next to your AI client (Claude Desktop, Claude Code, Antigravity, Gemini CLI, Codex, Cursor, VS Code, or Windsurf)."
