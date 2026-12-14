<#
.SYNOPSIS
  Entfernt die Revit MCP Bridge und den Eintrag "revit" aus der Claude-Desktop-Konfiguration.
#>
[CmdletBinding()]
param([string]$RevitVersion = "2024")

$ErrorActionPreference = "Stop"
$utf8NoBom = New-Object System.Text.UTF8Encoding $false
$addinsRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitVersion"

Remove-Item (Join-Path $addinsRoot "RevitMcp.addin") -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $addinsRoot "RevitMcp") -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:LOCALAPPDATA "RevitMcp") -Recurse -Force -ErrorAction SilentlyContinue

$candidates = @(Join-Path $env:APPDATA "Claude\claude_desktop_config.json")
$candidates += Get-ChildItem (Join-Path $env:LOCALAPPDATA "Packages") -Directory -Filter "Claude_*" -ErrorAction SilentlyContinue |
    ForEach-Object { Join-Path $_.FullName "LocalCache\Roaming\Claude\claude_desktop_config.json" }

foreach ($cfgPath in $candidates | Where-Object { Test-Path $_ }) {
    $cfg = Get-Content $cfgPath -Raw | ConvertFrom-Json
    if ($cfg.mcpServers -and ($cfg.mcpServers.PSObject.Properties.Name -contains "revit")) {
        $cfg.mcpServers.PSObject.Properties.Remove("revit")
        [System.IO.File]::WriteAllText($cfgPath, ($cfg | ConvertTo-Json -Depth 32), $utf8NoBom)
        Write-Host "Eintrag 'revit' entfernt aus $cfgPath"
    }
}

Write-Host "Revit MCP Bridge deinstalliert. Revit und Claude Desktop neu starten." -ForegroundColor Green
