using System;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge.Commands
{
    internal static class ScheduleCommands
    {
        public static JToken ListSchedules(CommandContext ctx)
        {
            var schedules = new FilteredElementCollector(ctx.Document)
                .OfClass(typeof(ViewSchedule))
                .Cast<ViewSchedule>()
                .Where(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule && !s.IsInternalKeynoteSchedule)
                .OrderBy(s => s.Name)
                .Select(s => new JObject
                {
                    ["id"] = RevitJson.Id(s.Id),
                    ["name"] = s.Name,
                    ["category"] = Category.GetCategory(ctx.Document, s.Definition.CategoryId)?.Name,
                });

            return new JArray(schedules);
        }

        /// <summary>
        /// Liest den Tabellenkoerper einer Bauteilliste als Zeilen/Spalten aus.
        /// </summary>
        public static JToken GetScheduleData(CommandContext ctx)
        {
            var doc = ctx.Document;
            var limit = Math.Max(1, ctx.Int("limit", 500));
            ViewSchedule schedule = null;

            var idToken = ctx.Parameters["id"];
            if (idToken != null && idToken.Type != JTokenType.Null)
            {
                schedule = doc.GetElement(new ElementId(idToken.Value<long>())) as ViewSchedule;
            }
            else
            {
                var name = ctx.String("name");
                schedule = new FilteredElementCollector(doc)
                    .OfClass(typeof(ViewSchedule))
                    .Cast<ViewSchedule>()
                    .FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            }

            if (schedule == null)
            {
                throw new ArgumentException("Bauteilliste nicht gefunden. list_schedules zeigt alle verfuegbaren Listen.");
            }

            var body = schedule.GetTableData().GetSectionData(SectionType.Body);
            var rows = new JArray();
            var rowCount = Math.Min(body.NumberOfRows, limit);
            for (var r = 0; r < rowCount; r++)
            {
                var row = new JArray();
                for (var c = 0; c < body.NumberOfColumns; c++)
                {
                    row.Add(schedule.GetCellText(SectionType.Body, r, c));
                }

                rows.Add(row);
            }

            return new JObject
            {
                ["id"] = RevitJson.Id(schedule.Id),
                ["name"] = schedule.Name,
                ["totalRows"] = body.NumberOfRows,
                ["columns"] = body.NumberOfColumns,
                ["rows"] = rows,
            };
        }
    }
}
