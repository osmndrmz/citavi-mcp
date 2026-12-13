<#
.SYNOPSIS
    Builds release archives for Citavi MCP (IT bundle + user-space macro bundle) and SHA256SUMS.txt.
    Zero Python dependencies.
#>
[CmdletBinding()]
param(
    [string]$CitaviDir = "",
    [switch]$SkipPdf
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repo = Split-Path -Parent $PSScriptRoot
& (Join-Path $PSScriptRoot "check-version.ps1")

[xml]$csproj = Get-Content -LiteralPath (Join-Path $repo "addon\src\CitaviMcp.AddOn\CitaviMcp.AddOn.csproj") -Encoding UTF8
$version = ($csproj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1).Trim()

$outDir = Join-Path $repo "addon\out"
$distDir = Join-Path $repo "dist"
if (Test-Path -LiteralPath $distDir) { Remove-Item -LiteralPath $distDir -Recurse -Force }
New-Item -ItemType Directory -Path $distDir -Force | Out-Null

$addonArgs = @("build", (Join-Path $repo "addon\src\CitaviMcp.AddOn"), "-c", "Release", "-o", $outDir, "--nologo", "-v", "q")
if (-not [string]::IsNullOrWhiteSpace($CitaviDir)) { $addonArgs += "-p:CitaviDir=$CitaviDir" }
& dotnet @addonArgs
if ($LASTEXITCODE -ne 0) { throw "CitaviMcp.AddOn build failed." }

& dotnet build (Join-Path $repo "addon\src\CitaviMcp.Stdio") -c Release -o $outDir --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "CitaviMcp.Stdio build failed." }

& dotnet build (Join-Path $repo "addon\src\CitaviMcp.Index") -c Release -o $outDir --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "CitaviMcp.Index build failed." }

$dll = Join-Path $outDir "CitaviMcp.AddOn.dll"
$exe = Join-Path $outDir "citavi-mcp.exe"
$indexExe = Join-Path $outDir "citavi-index.exe"

function Write-Sha256File([string[]]$files, [string]$destPath) {
    $lines = foreach ($f in $files) {
        $hash = (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $f)"
    }
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($destPath, ($lines -join "`n") + "`n", $utf8NoBom)
}

function Try-BuildGuidePdf([string]$mdPath, [string]$pdfOut) {
    if ($SkipPdf) { return $false }
    $hasPandoc = $null -ne (Get-Command pandoc -ErrorAction SilentlyContinue)
    $hasBrowser = @("$env:ProgramFiles\Google\Chrome\Application\chrome.exe", "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($hasPandoc -and $hasBrowser) {
        & (Join-Path $PSScriptRoot "md2pdf.ps1") -In $mdPath -Out $pdfOut -Meta "Version $version"
        return $true
    }
    Write-Warning "Pandoc/Chrome/Edge not available; bundling Markdown guide instead of PDF for $(Split-Path -Leaf $mdPath)."
    return $false
}

# 1) IT bundle
$itStage = Join-Path $distDir "stage-it"
New-Item -ItemType Directory -Path $itStage -Force | Out-Null
Copy-Item -LiteralPath $dll -Destination $itStage -Force
Copy-Item -LiteralPath $exe -Destination $itStage -Force
Copy-Item -LiteralPath $indexExe -Destination $itStage -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "it-install.ps1") -Destination $itStage -Force
$itDocMd = Join-Path $repo "docs\IT-INSTALLATION.md"
$itPdf = Join-Path $itStage "IT-INSTALLATION.pdf"
if (-not (Try-BuildGuidePdf $itDocMd $itPdf)) {
    Copy-Item -LiteralPath $itDocMd -Destination $itStage -Force
}
Write-Sha256File @((Join-Path $itStage "CitaviMcp.AddOn.dll"), (Join-Path $itStage "citavi-mcp.exe"), (Join-Path $itStage "citavi-index.exe")) (Join-Path $itStage "SHA256SUMS.txt")
$itZip = Join-Path $distDir "citavi-mcp-v$version-it-bundle.zip"
Compress-Archive -Path (Join-Path $itStage "*") -DestinationPath $itZip -Force

# 2) Macro bundle
$macroStage = Join-Path $distDir "stage-macro"
New-Item -ItemType Directory -Path $macroStage -Force | Out-Null
Copy-Item -LiteralPath $dll -Destination $macroStage -Force
Copy-Item -LiteralPath $exe -Destination $macroStage -Force
Copy-Item -LiteralPath $indexExe -Destination $macroStage -Force
Copy-Item -LiteralPath (Join-Path $repo "addon\macro\StartCitaviMcp.cs") -Destination $macroStage -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "install-macro.ps1") -Destination $macroStage -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "Setup.cmd") -Destination $macroStage -Force
$macroDocMd = Join-Path $repo "docs\macro-guide\MACRO-GUIDE.md"
$macroPdf = Join-Path $macroStage "MACRO-GUIDE.pdf"
if (-not (Try-BuildGuidePdf $macroDocMd $macroPdf)) {
    Copy-Item -LiteralPath $macroDocMd -Destination $macroStage -Force
}
$macroZip = Join-Path $distDir "citavi-mcp-v$version-macro.zip"
Compress-Archive -Path (Join-Path $macroStage "*") -DestinationPath $macroZip -Force

Remove-Item -LiteralPath $itStage, $macroStage -Recurse -Force

# Standalone binaries alongside archives + top-level SHA256SUMS.txt
Copy-Item -LiteralPath $dll -Destination $distDir -Force
Copy-Item -LiteralPath $exe -Destination $distDir -Force
Copy-Item -LiteralPath $indexExe -Destination $distDir -Force
Write-Sha256File @($itZip, $macroZip, (Join-Path $distDir "CitaviMcp.AddOn.dll"), (Join-Path $distDir "citavi-mcp.exe"), (Join-Path $distDir "citavi-index.exe")) (Join-Path $distDir "SHA256SUMS.txt")

Write-Host "Release artifacts written to $distDir"
