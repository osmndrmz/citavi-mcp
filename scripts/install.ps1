<#
.SYNOPSIS
  Installs citavi-mcp on Windows: builds the Citavi add-on, copies it into
  Citavi's AddOns folder, installs the MCP server and registers it with Claude.

.EXAMPLE
  # From the repository root, in PowerShell (Citavi must be closed):
  powershell -ExecutionPolicy Bypass -File scripts\install.ps1

.EXAMPLE
  # Option C: start the bridge via a Citavi macro instead of the AddOns folder
  powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -Macro

.EXAMPLE
  # Non-default Citavi location:
  powershell -ExecutionPolicy Bypass -File scripts\install.ps1 -CitaviDir "D:\Citavi 6\bin"
#>
[CmdletBinding()]
param(
    [string]$CitaviDir,
    [switch]$SkipAddon,
    [switch]$Macro,
    [switch]$SkipMcp,
    [switch]$SkipClaudeDesktop
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot

function Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }

# --- 1. Locate Citavi ------------------------------------------------------------------------------
if (-not $CitaviDir) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Citavi 6\bin",
        "$env:ProgramFiles\Citavi 6\bin",
        "$env:ProgramFiles\Citavi 7\bin",
        "${env:ProgramFiles(x86)}\Citavi 7\bin"
    )
    $CitaviDir = $candidates | Where-Object { Test-Path (Join-Path $_ 'Citavi.exe') } | Select-Object -First 1
}
if (-not $CitaviDir -or -not (Test-Path (Join-Path $CitaviDir 'Citavi.exe'))) {
    throw "Citavi.exe not found. Please pass -CitaviDir (the folder that contains Citavi.exe)."
}
$addonsDir = Join-Path (Split-Path -Parent $CitaviDir) 'AddOns'
Write-Host "Citavi:  $CitaviDir"
Write-Host "AddOns:  $addonsDir"

# --- 2. Build and install the add-on ---------------------------------------------------------------
if (-not $SkipAddon) {
    if (Get-Process -Name Citavi -ErrorAction SilentlyContinue) {
        throw "Citavi is still running. Please close Citavi and run the script again."
    }
    # .NET may be installed per user (dotnet-install.ps1) and not be on PATH.
    $userDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet'
    if (Test-Path (Join-Path $userDotnet 'dotnet.exe')) { $env:PATH = "$userDotnet;$env:PATH" }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw ".NET SDK is missing. See docs/DEVELOPMENT.md."
    }

    Step "Building the Citavi add-on"
    $project = Join-Path $repo 'bridge\src\CitaviMcp.Bridge\CitaviMcp.Bridge.csproj'
    $out = Join-Path $repo 'bridge\out'
    dotnet build $project -c Release -o $out "-p:CitaviDir=$CitaviDir" --nologo
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }

    $dll = Join-Path $out 'CitaviMcp.Bridge.dll'
    if ($Macro) {
        # Option C: DLL + macro go to the user profile; the macro starts the bridge.
        $target = Join-Path $env:APPDATA 'citavi-mcp'
        Step "Copying the bridge and start macro to $target (user profile)"
        New-Item -ItemType Directory -Force -Path $target | Out-Null
        Copy-Item -Force $dll $target
        Copy-Item -Force (Join-Path $repo 'bridge\macro\StartCitaviMcpBridge.cs') $target
        Write-Host "After every Citavi start: Tools > Macro Editor (Alt+F11), open $target\StartCitaviMcpBridge.cs, run (F5)."
    }
    else {
        Step "Copying the add-on to $addonsDir (administrator rights required)"
        $copy = "New-Item -ItemType Directory -Force -Path '$addonsDir' | Out-Null; Copy-Item -Force '$dll' '$addonsDir'"
        Start-Process powershell -Verb RunAs -Wait -ArgumentList "-NoProfile", "-Command", $copy
        if (-not (Test-Path (Join-Path $addonsDir 'CitaviMcp.Bridge.dll'))) {
            throw "Copying to the AddOns folder failed (administrator rights needed). Alternative: option C with -Macro."
        }
    }
}

# --- 3. Install the MCP server ---------------------------------------------------------------------
if (-not $SkipMcp) {
    Step "Installing the MCP server (Python)"
    # A running MCP server (started by Claude Desktop / Claude Code) locks citavi-mcp.exe and python.exe.
    $running = Get-Process -Name citavi-mcp -ErrorAction SilentlyContinue
    if ($running) {
        throw "The MCP server is still running (Claude Desktop/Claude Code is open). Please quit Claude completely (also in the notification area next to the clock) and run the script again."
    }
    $py = Get-Command py -ErrorAction SilentlyContinue
    if (-not $py) { $py = Get-Command python -ErrorAction SilentlyContinue }
    if (-not $py) { throw "Python 3.10+ is missing. Download: https://www.python.org/downloads/ (tick 'Add python.exe to PATH')" }

    $venv = Join-Path $repo 'mcp-server\.venv'
    & $py.Source -m venv $venv
    & "$venv\Scripts\python.exe" -m pip install --upgrade pip --quiet
    & "$venv\Scripts\python.exe" -m pip install -e (Join-Path $repo 'mcp-server') --quiet
    $mcpExe = Join-Path $venv 'Scripts\citavi-mcp.exe'
    Write-Host "MCP server: $mcpExe"

    # --- 4. Register with Claude Desktop ----------------------------------------------------------
    if (-not $SkipClaudeDesktop) {
        Step "Registering the MCP server in Claude Desktop"
        $cfgPath = Join-Path $env:APPDATA 'Claude\claude_desktop_config.json'
        New-Item -ItemType Directory -Force -Path (Split-Path $cfgPath) | Out-Null
        $cfg = if (Test-Path $cfgPath) { Get-Content $cfgPath -Raw | ConvertFrom-Json } else { [pscustomobject]@{} }
        if (-not $cfg.PSObject.Properties['mcpServers']) {
            $cfg | Add-Member -NotePropertyName mcpServers -NotePropertyValue ([pscustomobject]@{})
        }
        $entry = [pscustomobject]@{ command = $mcpExe; args = @() }
        $cfg.mcpServers | Add-Member -Force -NotePropertyName citavi -NotePropertyValue $entry
        if (Test-Path $cfgPath) { Copy-Item $cfgPath "$cfgPath.bak" -Force }
        $cfg | ConvertTo-Json -Depth 20 | Set-Content -Path $cfgPath -Encoding UTF8
        Write-Host "Registered in $cfgPath (backup: .bak). Please restart Claude Desktop."
    }

    if (Get-Command claude -ErrorAction SilentlyContinue) {
        Write-Host "`nClaude Code found. Registration (optional):"
        Write-Host "  claude mcp add --scope user citavi -- `"$mcpExe`""
    }
}

Step "Done"
Write-Host "1. Start Citavi and open a project."
Write-Host "2. Ask Claude: 'Check the connection to Citavi.'"
Write-Host "Bridge log: $env:APPDATA\citavi-mcp\bridge.log"
