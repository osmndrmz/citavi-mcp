<#
.SYNOPSIS
    Builds fake Citavi assemblies into -OutDir (default: addon\ci-stubs\out)
    so CitaviMcp.AddOn and its unit tests compile without a local Citavi install.
#>
[CmdletBinding()]
param(
    [string]$OutDir = "",
    [switch]$NoRestore
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$here = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $here "out"
}

$binStub = Join-Path $here "bin-stub"
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

$buildArgs = @(
    "build", (Join-Path $here "CitaviStubs.csproj"),
    "-c", "Release",
    "-o", $binStub,
    "--nologo",
    "-v", "q"
)
if ($NoRestore) { $buildArgs += "--no-restore" }

& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$citaviDll = Join-Path $binStub "Citavi.dll"
Copy-Item -LiteralPath $citaviDll -Destination (Join-Path $OutDir "Citavi.exe") -Force
Copy-Item -LiteralPath (Join-Path $binStub "Newtonsoft.Json.dll") -Destination (Join-Path $OutDir "Newtonsoft.Json.dll") -Force

foreach ($name in @("SwissAcademic", "SwissAcademic.Citavi", "SwissAcademic.Controls")) {
    Copy-Item -LiteralPath $citaviDll -Destination (Join-Path $OutDir "$name.dll") -Force
}

Write-Host "Stubs written to $OutDir"
