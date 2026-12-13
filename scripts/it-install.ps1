<#
.SYNOPSIS
    Offline IT installer for Citavi MCP (Citavi 6 / Citavi 7).
    Installs CitaviMcp.AddOn.dll and citavi-mcp.exe into Citavi's AddOns folder without Python or network access.
    Optional SHA256 verification against SHA256SUMS.txt placed beside this script.
#>
[CmdletBinding()]
param(
    [string]$CitaviDir = "",
    [switch]$SkipHashCheck
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Warning "Not running elevated. Installation into Program Files requires Administrator rights unless AddOns permissions were delegated."
}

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

$bundleDir = $PSScriptRoot
$dllSrc = Join-Path $bundleDir "CitaviMcp.AddOn.dll"
$exeSrc = Join-Path $bundleDir "citavi-mcp.exe"
$indexSrc = Join-Path $bundleDir "citavi-index.exe"

if (-not (Test-Path -LiteralPath $dllSrc) -or -not (Test-Path -LiteralPath $exeSrc) -or -not (Test-Path -LiteralPath $indexSrc)) {
    $fallbackOut = Join-Path (Split-Path -Parent $bundleDir) "addon\out"
    if (Test-Path -LiteralPath (Join-Path $fallbackOut "CitaviMcp.AddOn.dll")) {
        $dllSrc = Join-Path $fallbackOut "CitaviMcp.AddOn.dll"
        $exeSrc = Join-Path $fallbackOut "citavi-mcp.exe"
        $indexSrc = Join-Path $fallbackOut "citavi-index.exe"
    } else {
        throw "CitaviMcp.AddOn.dll, citavi-mcp.exe and citavi-index.exe must be in '$bundleDir'."
    }
}

$sumsFile = Join-Path $bundleDir "SHA256SUMS.txt"
if (-not $SkipHashCheck -and (Test-Path -LiteralPath $sumsFile)) {
    $expected = @{}
    foreach ($line in Get-Content -LiteralPath $sumsFile -Encoding UTF8) {
        if ($line -match '^\s*([0-9a-fA-F]{64})\s+\*?(.+?)\s*$') {
            $expected[(Split-Path -Leaf $Matches[2])] = $Matches[1].ToLowerInvariant()
        }
    }
    foreach ($file in @($dllSrc, $exeSrc, $indexSrc)) {
        $leaf = Split-Path -Leaf $file
        if ($expected.ContainsKey($leaf)) {
            $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($actual -ne $expected[$leaf]) {
                throw "SHA256 mismatch for $leaf (expected $($expected[$leaf]), got $actual)."
            }
            Write-Host "SHA256 verified: $leaf"
        }
    }
}

if (Get-Process Citavi -ErrorAction SilentlyContinue) {
    throw "Citavi is currently running. Close Citavi before running IT installation."
}

$citaviBin = Resolve-CitaviBin $CitaviDir
$addonsDir = Join-Path (Split-Path -Parent $citaviBin) "AddOns"
New-Item -ItemType Directory -Path $addonsDir -Force | Out-Null

Copy-Item -LiteralPath $dllSrc -Destination (Join-Path $addonsDir "CitaviMcp.AddOn.dll") -Force
Copy-Item -LiteralPath $exeSrc -Destination (Join-Path $addonsDir "citavi-mcp.exe") -Force
Copy-Item -LiteralPath $indexSrc -Destination (Join-Path $addonsDir "citavi-index.exe") -Force

Write-Host ""
Write-Host "Citavi MCP installed into: $addonsDir"
Write-Host "Standard users can now open Citavi > Tools > Citavi MCP to connect their AI client in one click (user-space only; no admin rights needed)."
