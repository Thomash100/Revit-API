using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge.Commands
{
    internal static class ElementCommands
    {
        /// <summary>
        /// Elemente einer Kategorie abfragen, optional gefiltert nach Ebene und Parameterwert.
        /// </summary>
        public static JToken QueryElements(CommandContext ctx)
        {
            var doc = ctx.Document;
            var category = ResolveCategory(doc, ctx.String("category"));
            var levelName = ctx.String("level");
            var parameterName = ctx.String("parameterName");
            var parameterValue = ctx.String("parameterValue");
            var match = (ctx.String("match") ?? "equals").ToLowerInvariant();
            var limit = Math.Max(1, Math.Min(ctx.Int("limit", 100), 2000));
            var offset = Math.Max(0, ctx.Int("offset", 0));
            var includeTypes = ctx.Bool("includeTypes", false);
            var requested = (ctx.Parameters["parameters"] as JArray)?.Select(t => (string)t).ToList() ?? new List<string>();

            var collector = new FilteredElementCollector(doc).OfCategoryId(category.Id);
            collector = includeTypes ? collector.WhereElementIsElementType() : collector.WhereElementIsNotElementType();

            IEnumerable<Element> elements = collector;

            if (!string.IsNullOrWhiteSpace(levelName))
            {
                elements = elements.Where(e =>
                    string.Equals(RevitJson.GetLevel(doc, e)?.Name, levelName, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(parameterName))
            {
                elements = elements.Where(e =>
                {
                    var value = RevitJson.ParameterDisplayValue(RevitJson.FindParameter(doc, e, parameterName, out _));
                    switch (match)
                    {
                        case "contains":
                            return value != null && parameterValue != null &&
                                   value.IndexOf(parameterValue, StringComparison.OrdinalIgnoreCase) >= 0;
                        case "empty":
                            return string.IsNullOrWhiteSpace(value);
                        case "notempty":
                            return !string.IsNullOrWhiteSpace(value);
                        default:
                            return string.Equals(value ?? string.Empty, parameterValue ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                    }
                });
            }

            var list = elements.ToList();
            if (!string.IsNullOrWhiteSpace(parameterName) && !requested.Contains(parameterName))
            {
                requested.Add(parameterName);
            }

            return new JObject
            {
                ["category"] = category.Name,
                ["builtInCategory"] = category.BuiltInCategory.ToString(),
                ["total"] = list.Count,
                ["offset"] = offset,
                ["returned"] = Math.Max(0, Math.Min(limit, list.Count - offset)),
                ["elements"] = new JArray(list.Skip(offset).Take(limit).Select(e => RevitJson.ElementSummary(doc, e, requested))),
            };
        }

        /// <summary>
        /// Alle Parameter (Exemplar + Typ), Lage und BoundingBox eines Elements.
        /// </summary>
        public static JToken GetElement(CommandContext ctx)
        {
            var doc = ctx.Document;
            var element = ctx.ResolveElement();
            var json = RevitJson.ElementSummary(doc, element);

            var parameters = new JArray(element.Parameters
                .Cast<Parameter>()
                .OrderBy(p => p.Definition?.Name)
                .Select(p => RevitJson.ParameterJson(p, false)));

            var type = doc.GetElement(element.GetTypeId());
            if (type != null && ctx.Bool("includeTypeParameters", true))
            {
                foreach (var p in type.Parameters.Cast<Parameter>().OrderBy(p => p.Definition?.Name))
                {
                    parameters.Add(RevitJson.ParameterJson(p, true));
                }
            }

            json["parameters"] = parameters;

            switch (element.Location)
            {
                case LocationPoint lp:
                    json["location"] = new JObject { ["point"] = RevitJson.Point(lp.Point) };
                    break;
                case LocationCurve lc:
                    json["location"] = new JObject
                    {
                        ["start"] = RevitJson.Point(lc.Curve.GetEndPoint(0)),
                        ["end"] = RevitJson.Point(lc.Curve.GetEndPoint(1)),
                        ["lengthMeters"] = Math.Round(RevitJson.ToMeters(lc.Curve.Length), 4),
                    };
                    break;
            }

            var box = element.get_BoundingBox(null);
            if (box != null)
            {
                json["boundingBox"] = new JObject
                {
                    ["min"] = RevitJson.Point(box.Min),
                    ["max"] = RevitJson.Point(box.Max),
                };
            }

            return json;
        }

        public static JToken GetSelection(CommandContext ctx)
        {
            var doc = ctx.Document;
            var ids = ctx.UiDocument.Selection.GetElementIds();
            var limit = Math.Max(1, ctx.Int("limit", 200));
            var requested = (ctx.Parameters["parameters"] as JArray)?.Select(t => (string)t).ToList();

            return new JObject
            {
                ["total"] = ids.Count,
                ["elements"] = new JArray(ids
                    .Take(limit)
                    .Select(id => doc.GetElement(id))
                    .Where(e => e != null)
                    .Select(e => RevitJson.ElementSummary(doc, e, requested))),
            };
        }

        /// <summary>
        /// Markiert Elemente in der Revit-Oberflaeche (aendert das Modell nicht).
        /// </summary>
        public static JToken SelectElements(CommandContext ctx)
        {
            var doc = ctx.Document;
            var ids = (ctx.Parameters["ids"] as JArray ?? new JArray())
                .Select(t => new ElementId(t.Value<long>()))
                .Where(id => doc.GetElement(id) != null)
                .ToList();

            ctx.UiDocument.Selection.SetElementIds(ids);
            if (ids.Count > 0 && ctx.Bool("zoom", true))
            {
                try
                {
                    ctx.UiDocument.ShowElements(ids);
                }
                catch (Exception)
                {
                    // Nicht jede Ansicht kann die Elemente zeigen.
                }
            }

            return new JObject { ["selected"] = ids.Count };
        }

        /// <summary>
        /// Kategorie per BuiltInCategory ("OST_Walls", "Walls") oder per (lokalisiertem) Namen ("Waende") finden.
        /// </summary>
        internal static Category ResolveCategory(Document doc, string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Bitte 'category' angeben, z. B. OST_Walls, OST_DuctCurves oder den Kategorienamen aus Revit.");
            }

            var trimmed = name.Trim();
            var bicName = trimmed.StartsWith("OST_", StringComparison.OrdinalIgnoreCase) ? trimmed : "OST_" + trimmed;
            if (Enum.TryParse(bicName, true, out BuiltInCategory bic))
            {
                try
                {
                    var category = Category.GetCategory(doc, bic);
                    if (category != null)
                    {
                        return category;
                    }
                }
                catch (Exception)
                {
                    // Weiter mit Namenssuche.
                }
            }

            foreach (Category category in doc.Settings.Categories)
            {
                if (string.Equals(category.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return category;
                }

                foreach (Category sub in category.SubCategories)
                {
                    if (string.Equals(sub.Name, trimmed, StringComparison.OrdinalIgnoreCase))
                    {
                        return sub;
                    }
                }
            }

            throw new ArgumentException(
                $"Kategorie '{name}' nicht gefunden. Tipp: get_category_summary listet die Kategorien des Modells mit BuiltInCategory.");
        }
    }
}
