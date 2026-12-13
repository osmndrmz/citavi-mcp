<#
.SYNOPSIS
    Checks that all project versions match across C# .csproj files (and optional release tag).
#>
[CmdletBinding()]
param(
    [string]$ExpectedVersion = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repo = Split-Path -Parent $PSScriptRoot
$projects = @(
    (Join-Path $repo "addon\src\CitaviMcp.AddOn\CitaviMcp.AddOn.csproj"),
    (Join-Path $repo "addon\src\CitaviMcp.Stdio\CitaviMcp.Stdio.csproj"),
    (Join-Path $repo "addon\src\CitaviMcp.Index\CitaviMcp.Index.csproj")
)

$versions = @{}
foreach ($proj in $projects) {
    if (-not (Test-Path -LiteralPath $proj)) {
        throw "Missing project file: $proj"
    }
    [xml]$xml = Get-Content -LiteralPath $proj -Encoding UTF8
    $ver = ($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($ver)) {
        throw "No <Version> element found in $proj"
    }
    $versions[$proj] = $ver.Trim()
}

$unique = @($versions.Values | Select-Object -Unique)
if ($unique.Count -ne 1) {
    $details = ($versions.GetEnumerator() | ForEach-Object { "$($_.Key): $($_.Value)" }) -join "; "
    throw "Version mismatch across C# projects: $details"
}

$current = $unique[0]
if (-not [string]::IsNullOrWhiteSpace($ExpectedVersion)) {
    $expected = $ExpectedVersion.Trim().TrimStart('v')
    if ($current -ne $expected) {
        throw "Expected version '$expected' but C# projects declare '$current'."
    }
}

Write-Host "Version OK: $current"
