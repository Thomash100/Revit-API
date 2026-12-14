using System;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge.Commands
{
    internal static class ModelCommands
    {
        public static JToken GetDocumentInfo(CommandContext ctx)
        {
            var doc = ctx.Document;
            var info = doc.ProjectInformation;
            var activeView = ctx.UiDocument.ActiveView;

            var openDocuments = new JArray();
            foreach (Document d in ctx.App.Application.Documents)
            {
                openDocuments.Add(new JObject
                {
                    ["title"] = d.Title,
                    ["path"] = d.PathName,
                    ["isLinked"] = d.IsLinked,
                    ["isFamily"] = d.IsFamilyDocument,
                });
            }

            return new JObject
            {
                ["revitVersion"] = ctx.App.Application.VersionNumber,
                ["revitBuild"] = ctx.App.Application.VersionBuild,
                ["language"] = ctx.App.Application.Language.ToString(),
                ["title"] = doc.Title,
                ["path"] = doc.PathName,
                ["isWorkshared"] = doc.IsWorkshared,
                ["isFamilyDocument"] = doc.IsFamilyDocument,
                ["activeView"] = activeView != null ? $"{activeView.ViewType}: {activeView.Name}" : null,
                ["projectInformation"] = info == null
                    ? null
                    : new JObject
                    {
                        ["name"] = info.Name,
                        ["number"] = info.Number,
                        ["clientName"] = info.ClientName,
                        ["address"] = info.Address,
                        ["status"] = info.Status,
                        ["issueDate"] = info.IssueDate,
                        ["buildingName"] = info.BuildingName,
                        ["author"] = info.Author,
                    },
                ["openDocuments"] = openDocuments,
                ["allowWrites"] = App.Config.AllowWrites,
            };
        }

        public static JToken ListLevels(CommandContext ctx)
        {
            var doc = ctx.Document;
            var levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .Select(l => new JObject
                {
                    ["id"] = RevitJson.Id(l.Id),
                    ["uniqueId"] = l.UniqueId,
                    ["name"] = l.Name,
                    ["elevationMeters"] = Math.Round(RevitJson.ToMeters(l.Elevation), 4),
                });

            return new JArray(levels);
        }

        public static JToken ListViews(CommandContext ctx)
        {
            var doc = ctx.Document;
            var filter = ctx.String("viewType");
            var limit = ctx.Int("limit", 500);

            var views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate)
                .Where(v => string.IsNullOrWhiteSpace(filter) ||
                            string.Equals(v.ViewType.ToString(), filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(v => v.ViewType.ToString())
                .ThenBy(v => v.Name)
                .Take(limit)
                .Select(v => new JObject
                {
                    ["id"] = RevitJson.Id(v.Id),
                    ["name"] = v.Name,
                    ["viewType"] = v.ViewType.ToString(),
                    ["level"] = v.GenLevel?.Name,
                });

            return new JArray(views);
        }

        public static JToken GetCategorySummary(CommandContext ctx)
        {
            var doc = ctx.Document;
            var counts = new FilteredElementCollector(doc)
                .WhereElementIsNotElementType()
                .Where(e => e.Category != null && e.Category.CategoryType == CategoryType.Model)
                .GroupBy(e => new { e.Category.Name, Bic = e.Category.BuiltInCategory.ToString() })
                .OrderByDescending(g => g.Count())
                .Select(g => new JObject
                {
                    ["category"] = g.Key.Name,
                    ["builtInCategory"] = g.Key.Bic,
                    ["count"] = g.Count(),
                });

            return new JArray(counts);
        }
    }
}
