using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;
using RevitMcp.Bridge.Commands;

namespace RevitMcp.Bridge
{
    /// <summary>
    /// Ordnet Befehlsnamen den Implementierungen zu. Laeuft immer im Revit-API-Kontext.
    /// </summary>
    internal static class CommandDispatcher
    {
        private static readonly Dictionary<string, Func<CommandContext, JToken>> ReadCommands =
            new Dictionary<string, Func<CommandContext, JToken>>(StringComparer.OrdinalIgnoreCase)
            {
                ["get_document_info"] = ModelCommands.GetDocumentInfo,
                ["list_levels"] = ModelCommands.ListLevels,
                ["list_views"] = ModelCommands.ListViews,
                ["get_category_summary"] = ModelCommands.GetCategorySummary,
                ["query_elements"] = ElementCommands.QueryElements,
                ["get_element"] = ElementCommands.GetElement,
                ["get_selection"] = ElementCommands.GetSelection,
                ["select_elements"] = ElementCommands.SelectElements,
                ["list_rooms"] = RoomCommands.ListRooms,
                ["list_schedules"] = ScheduleCommands.ListSchedules,
                ["get_schedule_data"] = ScheduleCommands.GetScheduleData,
            };

        private static readonly Dictionary<string, Func<CommandContext, JToken>> WriteCommands =
            new Dictionary<string, Func<CommandContext, JToken>>(StringComparer.OrdinalIgnoreCase)
            {
                ["set_parameter_value"] = WriteCommandsImpl.SetParameterValue,
            };

        public static JToken Dispatch(UIApplication app, string command, JObject parameters)
        {
            var context = new CommandContext(app, parameters ?? new JObject());

            if (ReadCommands.TryGetValue(command, out var read))
            {
                return read(context);
            }

            if (WriteCommands.TryGetValue(command, out var write))
            {
                if (!App.Config.AllowWrites)
                {
                    throw new InvalidOperationException(
                        "Schreibzugriff ist gesperrt. In RevitMcp.config.json \"allowWrites\": true setzen und Revit neu starten.");
                }

                return write(context);
            }

            throw new ArgumentException($"Unbekannter Befehl '{command}'.");
        }
    }

    internal sealed class CommandContext
    {
        public CommandContext(UIApplication app, JObject parameters)
        {
            App = app;
            Parameters = parameters;
        }

        public UIApplication App { get; }

        public JObject Parameters { get; }

        public UIDocument UiDocument =>
            App.ActiveUIDocument ?? throw new InvalidOperationException("In Revit ist kein Projekt geoeffnet.");

        public Document Document => UiDocument.Document;

        public string String(string name) => (string)Parameters[name];

        public int Int(string name, int fallback)
        {
            var token = Parameters[name];
            return token == null || token.Type == JTokenType.Null ? fallback : token.Value<int>();
        }

        public bool Bool(string name, bool fallback)
        {
            var token = Parameters[name];
            return token == null || token.Type == JTokenType.Null ? fallback : token.Value<bool>();
        }

        public Element ResolveElement()
        {
            var doc = Document;
            var uniqueId = String("uniqueId");
            if (!string.IsNullOrWhiteSpace(uniqueId))
            {
                return doc.GetElement(uniqueId) ?? throw new ArgumentException($"Kein Element mit UniqueId '{uniqueId}'.");
            }

            var idToken = Parameters["id"];
            if (idToken != null && idToken.Type != JTokenType.Null)
            {
                var id = new ElementId(idToken.Value<long>());
                return doc.GetElement(id) ?? throw new ArgumentException($"Kein Element mit Id {id.Value}.");
            }

            throw new ArgumentException("Bitte 'id' oder 'uniqueId' angeben.");
        }
    }
}
