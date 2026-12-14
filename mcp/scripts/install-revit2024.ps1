<#
.SYNOPSIS
  Installiert die Revit MCP Bridge fuer Revit 2024 und traegt den MCP-Server in Claude Desktop ein.

.DESCRIPTION
  1. Kopiert das Add-in nach %APPDATA%\Autodesk\Revit\Addins\2024\RevitMcp\ und legt das Manifest RevitMcp.addin an.
  2. Kopiert den MCP-Server nach %LOCALAPPDATA%\RevitMcp\server\.
  3. Traegt den Server "revit" in claude_desktop_config.json ein (vorher Sicherung).
  Funktioniert aus dem entpackten Paket (Ordner addin\ und server\) oder direkt aus dem Repository
  (nach "dotnet build -c Release" und "npm run bundle").

.PARAMETER AllowWrites
  Erlaubt modellveraendernde Befehle (Parameter schreiben). Standard: nur lesen.

.PARAMETER RevitVersion
  Standard 2024.

.PARAMETER SkipClaudeDesktop
  Claude-Desktop-Konfiguration nicht anfassen.
#>
[CmdletBinding()]
param(
    [switch]$AllowWrites,
    [string]$RevitVersion = "2024",
    [int]$Port = 48884,
    [switch]$SkipClaudeDesktop
)

$ErrorActionPreference = "Stop"
$utf8NoBom = New-Object System.Text.UTF8Encoding $false

function Write-Step($text) { Write-Host "==> $text" -ForegroundColor Cyan }

# --- Quellen finden ---------------------------------------------------------
$root = $PSScriptRoot
$addinSource = @(
    (Join-Path $root "addin"),
    (Join-Path $root "..\RevitMcp.Bridge\bin\Release\net48")
) | Where-Object { Test-Path (Join-Path $_ "RevitMcp.Bridge.dll") } | Select-Object -First 1

$serverSource = @(
    (Join-Path $root "server\revit-mcp-server.mjs"),
    (Join-Path $root "..\server\dist\revit-mcp-server.mjs")
) | Where-Object { Test-Path $_ } | Select-Object -First 1

if (-not $addinSource) {
    throw "RevitMcp.Bridge.dll nicht gefunden. Im Repository zuerst 'dotnet build mcp\RevitMcp.Bridge -c Release' ausfuehren."
}
if (-not $serverSource) {
    throw "revit-mcp-server.mjs nicht gefunden. Im Repository zuerst in mcp\server 'npm install' und 'npm run bundle' ausfuehren."
}

# --- Add-in installieren ----------------------------------------------------
$addinsRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"
$addinTarget = Join-Path $addinsRoot "RevitMcp"
Write-Step "Add-in nach $addinTarget kopieren"

if (Get-Process -Name "Revit" -ErrorAction SilentlyContinue) {
    Write-Warning "Revit laeuft gerade. Bitte nach der Installation Revit neu starten (gesperrte DLLs koennen das Kopieren verhindern)."
}

New-Item -ItemType Directory -Force -Path $addinTarget | Out-Null
foreach ($file in @("RevitMcp.Bridge.dll", "RevitMcp.Bridge.pdb", "Newtonsoft.Json.dll")) {
    $src = Join-Path $addinSource $file
    if (Test-Path $src) { Copy-Item $src -Destination $addinTarget -Force }
}

$configPath = Join-Path $addinTarget "RevitMcp.config.json"
$config = [ordered]@{ port = $Port; allowWrites = $false; requestTimeoutSeconds = 60 }
if (Test-Path $configPath) {
    $existing = Get-Content $configPath -Raw | ConvertFrom-Json
    if ($null -ne $existing.allowWrites) { $config.allowWrites = [bool]$existing.allowWrites }
    if ($null -ne $existing.requestTimeoutSeconds) { $config.requestTimeoutSeconds = [int]$existing.requestTimeoutSeconds }
    if (-not $PSBoundParameters.ContainsKey("Port") -and $null -ne $existing.port) { $config.port = [int]$existing.port }
}
if ($AllowWrites) { $config.allowWrites = $true }
[System.IO.File]::WriteAllText($configPath, ($config | ConvertTo-Json), $utf8NoBom)

Get-ChildItem $addinTarget -File | Unblock-File

$manifestPath = Join-Path $addinsRoot "RevitMcp.addin"
$dllPath = Join-Path $addinTarget "RevitMcp.Bridge.dll"
$manifest = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>Revit MCP Bridge</Name>
    <Assembly>$dllPath</Assembly>
    <AddInId>6E1B0B7A-3C2F-4F1C-9B7E-5A2D4C8E9F10</AddInId>
    <FullClassName>RevitMcp.Bridge.App</FullClassName>
    <VendorId>THOMASH100</VendorId>
    <VendorDescription>Revit MCP Bridge fuer Claude</VendorDescription>
  </AddIn>
</RevitAddIns>
"@
[System.IO.File]::WriteAllText($manifestPath, $manifest, $utf8NoBom)
Write-Host "    Manifest: $manifestPath"
Write-Host "    Schreibzugriff: $(if ($config.allowWrites) { 'erlaubt' } else { 'gesperrt (nur lesen)' })"

# --- MCP-Server installieren ------------------------------------------------
$serverTarget = Join-Path $env:LOCALAPPDATA "RevitMcp\server"
Write-Step "MCP-Server nach $serverTarget kopieren"
New-Item -ItemType Directory -Force -Path $serverTarget | Out-Null
Copy-Item $serverSource -Destination (Join-Path $serverTarget "revit-mcp-server.mjs") -Force
$serverPath = Join-Path $serverTarget "revit-mcp-server.mjs"
Unblock-File $serverPath

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) {
    Write-Warning "Node.js wurde nicht gefunden. Bitte Node.js LTS installieren (z. B. 'winget install OpenJS.NodeJS.LTS') und das Skript erneut ausfuehren."
    $nodePath = "node"
} else {
    $nodePath = $node.Source
    Write-Host "    Node.js: $nodePath ($(& $nodePath --version))"
}

# --- Claude Desktop konfigurieren ------------------------------------------
if (-not $SkipClaudeDesktop) {
    $candidates = @(Join-Path $env:APPDATA "Claude\claude_desktop_config.json")
    $candidates += Get-ChildItem (Join-Path $env:LOCALAPPDATA "Packages") -Directory -Filter "Claude_*" -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName "LocalCache\Roaming\Claude\claude_desktop_config.json" }
    $targets = @($candidates | Where-Object { Test-Path (Split-Path $_ -Parent) })
    if ($targets.Count -eq 0) { $targets = @($candidates[0]) }

    foreach ($cfgPath in $targets) {
        Write-Step "Claude Desktop konfigurieren: $cfgPath"
        New-Item -ItemType Directory -Force -Path (Split-Path $cfgPath -Parent) | Out-Null
        if (Test-Path $cfgPath) {
            Copy-Item $cfgPath "$cfgPath.bak-$(Get-Date -Format yyyyMMdd-HHmmss)" -Force
            $raw = Get-Content $cfgPath -Raw
            $cfg = if ([string]::IsNullOrWhiteSpace($raw)) { [pscustomobject]@{} } else { $raw | ConvertFrom-Json }
        } else {
            $cfg = [pscustomobject]@{}
        }

        if (-not ($cfg.PSObject.Properties.Name -contains "mcpServers")) {
            $cfg | Add-Member -NotePropertyName mcpServers -NotePropertyValue ([pscustomobject]@{})
        }

        $entry = [pscustomobject]@{
            command = $nodePath
            args    = @($serverPath)
            env     = [pscustomobject]@{ REVIT_MCP_PORT = "$($config.port)" }
        }
        $cfg.mcpServers | Add-Member -NotePropertyName "revit" -NotePropertyValue $entry -Force
        [System.IO.File]::WriteAllText($cfgPath, ($cfg | ConvertTo-Json -Depth 32), $utf8NoBom)
    }
}

Write-Host ""
Write-Host "Fertig." -ForegroundColor Green
Write-Host "1. Revit $RevitVersion (neu) starten und beim Sicherheitshinweis 'Immer laden' waehlen."
Write-Host "2. Claude Desktop komplett beenden (auch im Infobereich) und neu starten."
Write-Host "3. Fuer Claude Code zusaetzlich:"
Write-Host "   claude mcp add revit --scope user -e REVIT_MCP_PORT=$($config.port) -- `"$nodePath`" `"$serverPath`""
