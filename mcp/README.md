# Revit MCP – Claude-Zugang fuer Revit 2024

Damit kann Claude (Claude Desktop oder Claude Code) direkt mit einem laufenden **Revit 2024** arbeiten: Modell abfragen, Elemente und Parameter lesen, Bauteillisten auslesen, Elemente markieren und – wenn freigeschaltet – Parameter schreiben.

```text
Claude Desktop / Claude Code
        │  MCP (stdio)
        ▼
revit-mcp-server.mjs   (Node.js, mcp/server)
        │  TCP 127.0.0.1:48884, eine JSON-Zeile pro Anfrage
        ▼
RevitMcp.Bridge.dll    (Revit-2024-Add-in, .NET Framework 4.8, mcp/RevitMcp.Bridge)
        │  ExternalEvent → Revit-API im Hauptthread
        ▼
Revit 2024 (aktives Dokument)
```

Die Bridge lauscht nur auf `127.0.0.1`, ist also von anderen Rechnern nicht erreichbar. Standardmaessig ist sie **nur lesend**.

## Voraussetzungen

- Windows mit Revit 2024
- [Node.js](https://nodejs.org) 18 oder neuer (`winget install OpenJS.NodeJS.LTS`)
- Claude Desktop und/oder Claude Code

## Installation

### Variante A: fertiges Paket (empfohlen)

1. Den Ordner `RevitMcp-2024` (enthaelt `addin\`, `server\`, `install-revit2024.ps1`) auf den Rechner kopieren. Er entsteht als Build-Artefakt des GitHub-Workflows `revit-mcp` oder liegt im Projektordner.
2. Revit schliessen.
3. PowerShell in diesem Ordner oeffnen und ausfuehren:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install-revit2024.ps1
   ```

   Mit Schreibzugriff (Parameter setzen erlaubt):

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install-revit2024.ps1 -AllowWrites
   ```

4. Revit 2024 starten. Beim Sicherheitshinweis zum unsignierten Add-in **"Immer laden"** waehlen. Im Menueband erscheint die Registerkarte **Zusatzmodule → MCP → MCP Status**.
5. Claude Desktop vollstaendig beenden (auch das Symbol im Infobereich) und neu starten. Unter *Einstellungen → Entwickler* bzw. im Werkzeug-Menue erscheint der Server **revit**.

### Variante B: aus dem Repository bauen

```powershell
dotnet build mcp\RevitMcp.Bridge\RevitMcp.Bridge.csproj -c Release
cd mcp\server
npm install
npm run bundle
cd ..\scripts
powershell -ExecutionPolicy Bypass -File .\install-revit2024.ps1
```

Benoetigt das .NET 8 SDK; die Revit-API-Referenzen kommen als NuGet-Paket (`Nice3point.Revit.Api.*` 2024), Revit muss zum Bauen nicht installiert sein.

### Was das Skript macht

| Ziel | Inhalt |
| --- | --- |
| `%APPDATA%\Autodesk\Revit\Addins\2024\RevitMcp.addin` | Add-in-Manifest |
| `%APPDATA%\Autodesk\Revit\Addins\2024\RevitMcp\` | `RevitMcp.Bridge.dll`, `Newtonsoft.Json.dll`, `RevitMcp.config.json` |
| `%LOCALAPPDATA%\RevitMcp\server\revit-mcp-server.mjs` | MCP-Server (eine Datei, keine npm-Installation noetig) |
| `%APPDATA%\Claude\claude_desktop_config.json` | Eintrag `mcpServers.revit` (vorher wird eine `.bak`-Sicherung angelegt) |

### Claude Desktop manuell konfigurieren

Falls das Skript die Konfiguration nicht anpassen soll (`-SkipClaudeDesktop`), in `%APPDATA%\Claude\claude_desktop_config.json` eintragen:

```json
{
  "mcpServers": {
    "revit": {
      "command": "C:\\Program Files\\nodejs\\node.exe",
      "args": ["C:\\Users\\<NAME>\\AppData\\Local\\RevitMcp\\server\\revit-mcp-server.mjs"],
      "env": { "REVIT_MCP_PORT": "48884" }
    }
  }
}
```

### Claude Code

```powershell
claude mcp add revit --scope user -e REVIT_MCP_PORT=48884 -- "C:\Program Files\nodejs\node.exe" "%LOCALAPPDATA%\RevitMcp\server\revit-mcp-server.mjs"
```

Das Installationsskript gibt diesen Befehl am Ende mit den richtigen Pfaden aus.

## Verfuegbare Werkzeuge

| Werkzeug | Zweck |
| --- | --- |
| `revit_ping` | Verbindung pruefen |
| `revit_get_document_info` | Projektinfos, Pfad, Revit-Version, aktive Ansicht, offene Dokumente |
| `revit_list_levels` | Ebenen mit Hoehe in m |
| `revit_list_views` | Ansichten, optional nach Typ |
| `revit_get_category_summary` | Elementanzahl je Kategorie inkl. `OST_*`-Namen |
| `revit_query_elements` | Elemente einer Kategorie, Filter nach Ebene/Parameter, Paging |
| `revit_get_element` | Alle Exemplar- und Typparameter, Lage, BoundingBox |
| `revit_get_selection` | Aktuelle Auswahl in Revit |
| `revit_select_elements` | Elemente in Revit markieren und hinzoomen |
| `revit_list_rooms` | Raeume oder MEP-Raeume mit Flaeche (m²) und Volumen (m³) |
| `revit_list_schedules` / `revit_get_schedule_data` | Bauteillisten auflisten und als Tabelle lesen |
| `revit_set_parameter_value` | Parameter schreiben (nur mit `allowWrites: true`, eine Transaktion, mit Strg+Z rueckgaengig) |

Kategorien koennen als BuiltInCategory (`OST_DuctCurves`, `OST_PipeCurves`, `OST_MechanicalEquipment`, `OST_Walls` …) oder mit dem Namen aus der deutschen Revit-Oberflaeche angegeben werden.

Beispiel-Prompts:

- "Welche Kategorien gibt es im aktiven Revit-Modell und wie viele Elemente?"
- "Liste alle MEP-Raeume im EG mit Flaeche."
- "Zeige alle Luftkanaele auf Ebene 01, deren Parameter 'Systemname' leer ist, und markiere sie in Revit."

## Konfiguration

`%APPDATA%\Autodesk\Revit\Addins\2024\RevitMcp\RevitMcp.config.json`:

```json
{
  "port": 48884,
  "allowWrites": false,
  "requestTimeoutSeconds": 60
}
```

Aenderungen wirken nach einem Revit-Neustart. Bei geaendertem Port auch `REVIT_MCP_PORT` in der Claude-Konfiguration anpassen.

## Fehlerbehebung

- **"Keine Verbindung zu Revit auf 127.0.0.1:48884"**: Revit laeuft nicht, das Add-in wurde nicht geladen (Sicherheitsabfrage abgelehnt?) oder der Port ist belegt. In Revit *Zusatzmodule → MCP Status* pruefen.
- **"Zeitueberschreitung"**: Revit bearbeitet externe Anfragen nur im Leerlauf. Offene Dialoge schliessen bzw. laufende Befehle beenden (Esc).
- **"In Revit ist kein Projekt geoeffnet"**: Ein Projekt oeffnen; die Bridge arbeitet immer mit dem aktiven Dokument.
- **Server erscheint nicht in Claude Desktop**: Claude Desktop ganz beenden und neu starten; Logs unter `%APPDATA%\Claude\logs\mcp-server-revit.log`.

## Deinstallation

```powershell
powershell -ExecutionPolicy Bypass -File .\uninstall-revit2024.ps1
```

## Entwicklung

```bash
dotnet build mcp/RevitMcp.Bridge/RevitMcp.Bridge.csproj -c Release
cd mcp/server && npm install && npm test && npm run bundle
```

Neue Befehle: Implementierung unter `RevitMcp.Bridge/Commands/`, Eintrag in `CommandDispatcher` (lesend oder schreibend) und passendes Tool in `server/src/tools.js`.
