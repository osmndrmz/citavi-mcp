<#
.SYNOPSIS
  Builds both release packages:
    citavi-mcp-<version>-AddOn.zip  options A and B: add-on in Citavi's AddOns folder (admin once), it-install.ps1
    citavi-mcp-<version>-Macro.zip  option C: bridge started by a Citavi macro in the user's Citavi session, Setup.cmd
  Both contain the add-on DLL with SHA256, an offline wheelhouse of the MCP server (Python 3.12, Windows x64)
  and the documentation.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\build-release.ps1 -OutDir D:\release
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutDir,
    [string]$CitaviDir = "${env:ProgramFiles(x86)}\Citavi 6\bin"
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { $env:PATH = "$env:ProgramFiles\dotnet;$env:PATH" }
$version = ([xml](Get-Content (Join-Path $repo 'bridge\src\CitaviMcp.Bridge\CitaviMcp.Bridge.csproj'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$common = Join-Path $env:TEMP ("citavi-mcp-common-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Force -Path "$common\AddOn", "$common\wheelhouse", "$common\docs" | Out-Null
dotnet build (Join-Path $repo 'bridge\src\CitaviMcp.Bridge') -c Release -o "$common\build" "-p:CitaviDir=$CitaviDir" --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Build failed." }
Copy-Item "$common\build\CitaviMcp.Bridge.dll" "$common\AddOn\"
Remove-Item -Recurse -Force "$common\build"
$hash = (Get-FileHash "$common\AddOn\CitaviMcp.Bridge.dll" -Algorithm SHA256).Hash
"$hash  CitaviMcp.Bridge.dll" | Set-Content "$common\AddOn\CitaviMcp.Bridge.dll.sha256" -Encoding ASCII
& py -3.12 -m pip wheel (Join-Path $repo 'mcp-server') -w "$common\wheelhouse" --quiet
if ($LASTEXITCODE -ne 0) { throw "Wheelhouse failed." }
# Pinned requirements with SHA256 for every wheel: pip install --require-hashes refuses any modified file.
$req = foreach ($w in Get-ChildItem "$common\wheelhouse" -Filter *.whl | Sort-Object Name) {
    $parts = $w.BaseName.Split('-')
    "{0}=={1} --hash=sha256:{2}" -f $parts[0], $parts[1], (Get-FileHash $w.FullName -Algorithm SHA256).Hash.ToLower()
}
$req | Set-Content "$common\wheelhouse\requirements.txt" -Encoding ASCII
Copy-Item (Join-Path $repo 'scripts\setup.py') $common
Copy-Item (Join-Path $repo 'docs\CITATION-RULES.md'), (Join-Path $repo 'docs\USAGE.md') "$common\docs\"
# Source of exactly this build, so IT can review it or rebuild the DLL.
Push-Location $repo
git archive --format=zip -o "$common\source.zip" HEAD
Pop-Location
& (Join-Path $PSScriptRoot 'md2pdf.ps1') -In (Join-Path $repo 'docs\IT-INSTALLATION.md') -Out "$common\docs\IT-Guide.pdf" -Meta "Version $version"
& (Join-Path $PSScriptRoot 'md2pdf.ps1') -In (Join-Path $repo 'docs\macro-guide\MACRO-GUIDE.md') -Out "$common\docs\Macro-Guide.pdf" -Meta "Version $version"

function Pack($name, [string[]]$files, [string[]]$docs) {
    $stage = "$common-$name"
    Copy-Item -Recurse $common $stage
    foreach ($f in $files) { Copy-Item (Join-Path $repo $f) $stage }
    foreach ($d in $docs) { Copy-Item (Join-Path $repo $d) "$stage\docs\" }
    $zip = Join-Path $OutDir "citavi-mcp-$version-$name.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path "$stage\*" -DestinationPath $zip
    Remove-Item -Recurse -Force $stage
    Write-Host "Package: $zip"
}

Pack 'AddOn' @('scripts\it-install.ps1', 'scripts\Connect-Claude.cmd') @('docs\IT-INSTALLATION.md', 'docs\INSTALLATION.md')
Pack 'Macro' @('scripts\Setup.cmd', 'bridge\macro\StartCitaviMcpBridge.cs') @('docs\INSTALLATION.md')
Remove-Item -Recurse -Force $common
$sums = Get-ChildItem $OutDir -Filter "citavi-mcp-$version-*.zip" | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash, $_.Name }
$sums += "$hash  CitaviMcp.Bridge.dll"
$sums | Set-Content (Join-Path $OutDir "SHA256SUMS-$version.txt") -Encoding ASCII
$sums | ForEach-Object { Write-Host $_ }
