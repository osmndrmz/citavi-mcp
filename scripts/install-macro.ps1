<#
.SYNOPSIS
    User-space macro installer for machines without write access to Citavi's AddOns folder.
    Copies CitaviMcp.AddOn.dll, citavi-mcp.exe and StartCitaviMcp.cs into %APPDATA%\citavi-mcp
    and optionally configures Claude Desktop to launch citavi-mcp.exe (zero Python required).
#>
[CmdletBinding()]
param(
    [switch]$ConfigureClaude
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$targetDir = Join-Path $env:APPDATA "citavi-mcp"
New-Item -ItemType Directory -Path $targetDir -Force | Out-Null

function Resolve-PackageFile([string]$name, [string[]]$candidates) {
    foreach ($p in $candidates) {
        if (Test-Path -LiteralPath $p) { return $p }
    }
    throw "Required file '$name' was not found alongside this script or in addon build outputs."
}

$repo = Split-Path -Parent $PSScriptRoot
$dllSrc = Resolve-PackageFile "CitaviMcp.AddOn.dll" @(
    (Join-Path $PSScriptRoot "CitaviMcp.AddOn.dll"),
    (Join-Path $repo "addon\out\CitaviMcp.AddOn.dll")
)
$exeSrc = Resolve-PackageFile "citavi-mcp.exe" @(
    (Join-Path $PSScriptRoot "citavi-mcp.exe"),
    (Join-Path $repo "addon\out\citavi-mcp.exe")
)
$indexSrc = Resolve-PackageFile "citavi-index.exe" @(
    (Join-Path $PSScriptRoot "citavi-index.exe"),
    (Join-Path $repo "addon\out\citavi-index.exe")
)
$macroSrc = Resolve-PackageFile "StartCitaviMcp.cs" @(
    (Join-Path $PSScriptRoot "StartCitaviMcp.cs"),
    (Join-Path $repo "addon\macro\StartCitaviMcp.cs")
)

$dllDst = Join-Path $targetDir "CitaviMcp.AddOn.dll"
$exeDst = Join-Path $targetDir "citavi-mcp.exe"
$indexDst = Join-Path $targetDir "citavi-index.exe"
$macroDst = Join-Path $targetDir "StartCitaviMcp.cs"

Copy-Item -LiteralPath $dllSrc -Destination $dllDst -Force
Copy-Item -LiteralPath $exeSrc -Destination $exeDst -Force
Copy-Item -LiteralPath $indexSrc -Destination $indexDst -Force
Copy-Item -LiteralPath $macroSrc -Destination $macroDst -Force

Write-Host "Installed macro files into $targetDir"
Write-Host "  - $dllDst"
Write-Host "  - $exeDst"
Write-Host "  - $indexDst"
Write-Host "  - $macroDst"

function Find-ClaudeDesktopConfig {
    $claudeData = Join-Path $env:LOCALAPPDATA "Claude-Data"
    if (Test-Path -LiteralPath $claudeData) {
        $dirs = @(Get-ChildItem -LiteralPath $claudeData -Directory -Filter "claude_*" -ErrorAction SilentlyContinue)
        foreach ($d in $dirs) {
            $cfg = Join-Path $d.FullName "claude_desktop_config.json"
            if (Test-Path -LiteralPath $cfg) { return $cfg }
        }
        if ($dirs.Count -gt 0) {
            return (Join-Path $dirs[0].FullName "claude_desktop_config.json")
        }
    }

    $packages = Join-Path $env:LOCALAPPDATA "Packages"
    if (Test-Path -LiteralPath $packages) {
        $pkgs = @(Get-ChildItem -LiteralPath $packages -Directory -Filter "Claude_*" -ErrorAction SilentlyContinue)
        foreach ($p in $pkgs) {
            $cfg = Join-Path $p.FullName "LocalCache\Roaming\Claude\claude_desktop_config.json"
            if (Test-Path -LiteralPath $cfg) { return $cfg }
        }
    }

    $roamingCfg = Join-Path $env:APPDATA "Claude\claude_desktop_config.json"
    if (Test-Path -LiteralPath (Split-Path -Parent $roamingCfg)) {
        return $roamingCfg
    }
    return $null
}

$claudeCfg = Find-ClaudeDesktopConfig
if ($claudeCfg -and ($ConfigureClaude -or -not $PSBoundParameters.ContainsKey("ConfigureClaude"))) {
    $cfgDir = Split-Path -Parent $claudeCfg
    New-Item -ItemType Directory -Path $cfgDir -Force | Out-Null

    if (Test-Path -LiteralPath $claudeCfg) {
        Copy-Item -LiteralPath $claudeCfg -Destination ($claudeCfg + ".bak") -Force
        $raw = Get-Content -LiteralPath $claudeCfg -Raw -Encoding UTF8
        $json = if ([string]::IsNullOrWhiteSpace($raw)) { @{} } else { $raw | ConvertFrom-Json }
    } else {
        $json = [pscustomobject]@{}
    }

    if (-not ($json.PSObject.Properties.Name -contains "mcpServers") -or $null -eq $json.mcpServers) {
        $json | Add-Member -NotePropertyName "mcpServers" -NotePropertyValue ([pscustomobject]@{}) -Force
    }

    if ($json.mcpServers.PSObject.Properties.Name -contains "citavi") {
        $json.mcpServers.PSObject.Properties.Remove("citavi")
    }
    $entry = [pscustomobject]@{ command = $exeDst }
    $json.mcpServers | Add-Member -NotePropertyName "Citavi" -NotePropertyValue $entry -Force

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($claudeCfg, ($json | ConvertTo-Json -Depth 16) + [Environment]::NewLine, $utf8NoBom)
    Write-Host "Updated Claude Desktop configuration: $claudeCfg"
} else {
    Write-Host "No Claude Desktop config updated automatically. Point your MCP client to:"
    Write-Host "  command: $exeDst"
}

Write-Host ""
Write-Host "Next steps in Citavi:"
Write-Host "  1. Open Citavi and press Alt+F11 (Tools > Macro Editor)."
Write-Host "  2. Open $macroDst and press F5 to start Citavi MCP for this session."
Write-Host "  3. Restart Claude Desktop (or open Tools > Citavi MCP to configure other AI clients)."
