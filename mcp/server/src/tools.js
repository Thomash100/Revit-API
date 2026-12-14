import { z } from "zod";
import { callRevit } from "./bridge.js";

const elementRef = {
  id: z.number().int().optional().describe("Revit ElementId (Zahl)"),
  uniqueId: z.string().optional().describe("Revit UniqueId (bevorzugt, stabil)"),
};

/**
 * Tool-Definitionen. Jedes Tool reicht seine Argumente an den gleichnamigen Bridge-Befehl weiter.
 */
export const tools = [
  {
    name: "revit_ping",
    command: "ping",
    title: "Revit-Verbindung pruefen",
    description: "Prueft, ob Revit 2024 mit der MCP-Bridge erreichbar ist und ob Schreibzugriff erlaubt ist.",
    inputSchema: {},
    readOnly: true,
  },
  {
    name: "revit_get_document_info",
    command: "get_document_info",
    title: "Projektinformationen",
    description:
      "Aktives Revit-Dokument: Titel, Pfad, Revit-Version, Projektinformationen, aktive Ansicht und alle geoeffneten Dokumente.",
    inputSchema: {},
    readOnly: true,
  },
  {
    name: "revit_list_levels",
    command: "list_levels",
    title: "Ebenen auflisten",
    description: "Alle Ebenen des Modells mit Hoehe in Metern.",
    inputSchema: {},
    readOnly: true,
  },
  {
    name: "revit_list_views",
    command: "list_views",
    title: "Ansichten auflisten",
    description: "Ansichten des Modells (ohne Vorlagen), optional gefiltert nach ViewType, z. B. FloorPlan, ThreeD, Section, Schedule, DrawingSheet.",
    inputSchema: {
      viewType: z.string().optional().describe("Revit ViewType, z. B. FloorPlan"),
      limit: z.number().int().positive().optional(),
    },
    readOnly: true,
  },
  {
    name: "revit_get_category_summary",
    command: "get_category_summary",
    title: "Kategorien zaehlen",
    description:
      "Anzahl der Modellelemente je Kategorie, inklusive BuiltInCategory-Name (z. B. OST_DuctCurves). Guter Einstieg, um das Modell kennenzulernen.",
    inputSchema: {},
    readOnly: true,
  },
  {
    name: "revit_query_elements",
    command: "query_elements",
    title: "Elemente abfragen",
    description:
      "Elemente einer Kategorie abfragen, optional nach Ebene und Parameterwert gefiltert, mit Paging. " +
      "Kategorie als BuiltInCategory (OST_Walls, OST_DuctCurves, OST_PipeCurves, OST_MechanicalEquipment ...) oder Revit-Kategoriename.",
    inputSchema: {
      category: z.string().describe("z. B. OST_Walls oder 'Waende'"),
      level: z.string().optional().describe("Name der Ebene"),
      parameterName: z.string().optional().describe("Parameter, nach dem gefiltert wird"),
      parameterValue: z.string().optional().describe("Vergleichswert (Anzeigewert wie in Revit)"),
      match: z.enum(["equals", "contains", "empty", "notempty"]).optional(),
      parameters: z.array(z.string()).optional().describe("Zusaetzlich auszugebende Parameter je Element"),
      includeTypes: z.boolean().optional().describe("true = Typen statt Exemplare"),
      limit: z.number().int().positive().max(2000).optional().describe("Standard 100"),
      offset: z.number().int().min(0).optional(),
    },
    readOnly: true,
  },
  {
    name: "revit_get_element",
    command: "get_element",
    title: "Element-Details",
    description: "Alle Exemplar- und Typparameter, Lage (Meter) und BoundingBox eines Elements.",
    inputSchema: {
      ...elementRef,
      includeTypeParameters: z.boolean().optional(),
    },
    readOnly: true,
  },
  {
    name: "revit_get_selection",
    command: "get_selection",
    title: "Aktuelle Auswahl",
    description: "Die aktuell in Revit ausgewaehlten Elemente.",
    inputSchema: {
      parameters: z.array(z.string()).optional().describe("Zusaetzlich auszugebende Parameter"),
      limit: z.number().int().positive().optional(),
    },
    readOnly: true,
  },
  {
    name: "revit_select_elements",
    command: "select_elements",
    title: "Elemente markieren",
    description: "Markiert Elemente in der Revit-Oberflaeche und zoomt darauf. Aendert das Modell nicht.",
    inputSchema: {
      ids: z.array(z.number().int()).describe("ElementIds"),
      zoom: z.boolean().optional(),
    },
    readOnly: true,
  },
  {
    name: "revit_list_rooms",
    command: "list_rooms",
    title: "Raeume auflisten",
    description: "Raeume (kind=rooms) oder MEP-Raeume (kind=spaces) mit Nummer, Name, Ebene, Flaeche (m²) und Volumen (m³).",
    inputSchema: {
      kind: z.enum(["rooms", "spaces"]).optional(),
      level: z.string().optional(),
      limit: z.number().int().positive().optional(),
    },
    readOnly: true,
  },
  {
    name: "revit_list_schedules",
    command: "list_schedules",
    title: "Bauteillisten auflisten",
    description: "Alle Bauteillisten (Schedules) im Modell.",
    inputSchema: {},
    readOnly: true,
  },
  {
    name: "revit_get_schedule_data",
    command: "get_schedule_data",
    title: "Bauteilliste lesen",
    description: "Liest den Inhalt einer Bauteilliste als Tabelle (Zeilen x Spalten).",
    inputSchema: {
      id: z.number().int().optional(),
      name: z.string().optional(),
      limit: z.number().int().positive().optional().describe("Max. Zeilen, Standard 500"),
    },
    readOnly: true,
  },
  {
    name: "revit_set_parameter_value",
    command: "set_parameter_value",
    title: "Parameter schreiben",
    description:
      "Schreibt einen Parameterwert (Exemplar oder Typ) in einer eigenen Revit-Transaktion (mit Strg+Z rueckgaengig). " +
      "Zahlen in Projekteinheiten, z. B. '250 mm'. Nur aktiv, wenn allowWrites in RevitMcp.config.json true ist.",
    inputSchema: {
      ...elementRef,
      parameterName: z.string(),
      value: z.union([z.string(), z.number(), z.boolean()]),
    },
    readOnly: false,
  },
];

export function registerTools(server, call = callRevit) {
  for (const tool of tools) {
    server.registerTool(
      tool.name,
      {
        title: tool.title,
        description: tool.description,
        inputSchema: tool.inputSchema,
        annotations: { readOnlyHint: tool.readOnly, destructiveHint: !tool.readOnly, openWorldHint: false },
      },
      async (args) => {
        try {
          const result = await call(tool.command, args ?? {});
          return { content: [{ type: "text", text: JSON.stringify(result, null, 2) }] };
        } catch (err) {
          return { isError: true, content: [{ type: "text", text: `Fehler: ${err.message}` }] };
        }
      },
    );
  }
}
