using System;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Mechanical;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge.Commands
{
    internal static class RoomCommands
    {
        /// <summary>
        /// Raeume (Architektur) oder MEP-Raeume ("spaces") mit Nummer, Name, Ebene, Flaeche und Volumen.
        /// </summary>
        public static JToken ListRooms(CommandContext ctx)
        {
            var doc = ctx.Document;
            var kind = (ctx.String("kind") ?? "rooms").ToLowerInvariant();
            var levelName = ctx.String("level");
            var limit = Math.Max(1, ctx.Int("limit", 1000));
            var bic = kind == "spaces" ? BuiltInCategory.OST_MEPSpaces : BuiltInCategory.OST_Rooms;

            var rooms = new FilteredElementCollector(doc)
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .Cast<SpatialElement>()
                .Where(r => string.IsNullOrWhiteSpace(levelName) ||
                            string.Equals(r.Level?.Name, levelName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            var result = rooms
                .OrderBy(r => r.Level?.Elevation ?? 0)
                .ThenBy(r => r.Number)
                .Take(limit)
                .Select(r =>
                {
                    double volume = r is Room room ? room.Volume : r is Space space ? space.Volume : 0;
                    return new JObject
                    {
                        ["id"] = RevitJson.Id(r.Id),
                        ["uniqueId"] = r.UniqueId,
                        ["number"] = r.Number,
                        ["name"] = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name,
                        ["level"] = r.Level?.Name,
                        ["areaSquareMeters"] = Math.Round(RevitJson.ToSquareMeters(r.Area), 3),
                        ["volumeCubicMeters"] = Math.Round(RevitJson.ToCubicMeters(volume), 3),
                        ["placed"] = r.Location != null,
                        ["enclosed"] = r.Area > 0,
                    };
                });

            return new JObject
            {
                ["kind"] = kind == "spaces" ? "spaces" : "rooms",
                ["total"] = rooms.Count,
                ["items"] = new JArray(result),
            };
        }
    }
}
