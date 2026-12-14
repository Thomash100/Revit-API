using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge
{
    /// <summary>
    /// Hilfsfunktionen, um Revit-Objekte in JSON zu ueberfuehren und Parameter aufzuloesen.
    /// </summary>
    internal static class RevitJson
    {
        public static long Id(ElementId id) => id?.Value ?? -1;

        public static JObject ElementSummary(Document doc, Element element, IEnumerable<string> parameterNames = null)
        {
            var json = new JObject
            {
                ["id"] = Id(element.Id),
                ["uniqueId"] = element.UniqueId,
                ["name"] = element.Name,
                ["category"] = element.Category?.Name,
                ["builtInCategory"] = element.Category != null ? element.Category.BuiltInCategory.ToString() : null,
            };

            if (element is FamilyInstance fi && fi.Symbol != null)
            {
                json["family"] = fi.Symbol.FamilyName;
                json["type"] = fi.Symbol.Name;
            }
            else
            {
                var type = doc.GetElement(element.GetTypeId()) as ElementType;
                if (type != null)
                {
                    json["family"] = type.FamilyName;
                    json["type"] = type.Name;
                }
            }

            var level = GetLevel(doc, element);
            if (level != null)
            {
                json["level"] = level.Name;
            }

            if (parameterNames != null)
            {
                var values = new JObject();
                foreach (var name in parameterNames.Where(n => !string.IsNullOrWhiteSpace(n)))
                {
                    var parameter = FindParameter(doc, element, name, out _);
                    values[name] = parameter != null ? ParameterDisplayValue(parameter) : null;
                }

                json["parameters"] = values;
            }

            return json;
        }

        public static Level GetLevel(Document doc, Element element)
        {
            if (element.LevelId != null && element.LevelId != ElementId.InvalidElementId)
            {
                return doc.GetElement(element.LevelId) as Level;
            }

            foreach (var bip in new[]
                     {
                         BuiltInParameter.FAMILY_LEVEL_PARAM,
                         BuiltInParameter.RBS_START_LEVEL_PARAM,
                         BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM,
                         BuiltInParameter.SCHEDULE_LEVEL_PARAM,
                         BuiltInParameter.LEVEL_PARAM,
                     })
            {
                var parameter = element.get_Parameter(bip);
                if (parameter != null && parameter.StorageType == StorageType.ElementId)
                {
                    var level = doc.GetElement(parameter.AsElementId()) as Level;
                    if (level != null)
                    {
                        return level;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Sucht einen Parameter per Name zuerst am Exemplar, dann am Typ.
        /// </summary>
        public static Parameter FindParameter(Document doc, Element element, string name, out bool isTypeParameter)
        {
            isTypeParameter = false;
            var parameter = element.LookupParameter(name);
            if (parameter != null)
            {
                return parameter;
            }

            var type = doc.GetElement(element.GetTypeId());
            parameter = type?.LookupParameter(name);
            isTypeParameter = parameter != null;
            return parameter;
        }

        public static string ParameterDisplayValue(Parameter parameter)
        {
            if (parameter == null || !parameter.HasValue)
            {
                return null;
            }

            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return parameter.AsString();
                case StorageType.ElementId:
                    return parameter.AsValueString() ?? Id(parameter.AsElementId()).ToString();
                default:
                    return parameter.AsValueString() ?? RawValue(parameter)?.ToString();
            }
        }

        public static JToken RawValue(Parameter parameter)
        {
            if (parameter == null || !parameter.HasValue)
            {
                return JValue.CreateNull();
            }

            switch (parameter.StorageType)
            {
                case StorageType.Double:
                    return parameter.AsDouble();
                case StorageType.Integer:
                    return parameter.AsInteger();
                case StorageType.ElementId:
                    return Id(parameter.AsElementId());
                case StorageType.String:
                    return parameter.AsString();
                default:
                    return JValue.CreateNull();
            }
        }

        public static JObject ParameterJson(Parameter parameter, bool isTypeParameter)
        {
            return new JObject
            {
                ["name"] = parameter.Definition?.Name,
                ["value"] = ParameterDisplayValue(parameter),
                ["raw"] = RawValue(parameter),
                ["storageType"] = parameter.StorageType.ToString(),
                ["readOnly"] = parameter.IsReadOnly,
                ["shared"] = parameter.IsShared,
                ["typeParameter"] = isTypeParameter,
                ["group"] = SafeGroupLabel(parameter),
            };
        }

        private static string SafeGroupLabel(Parameter parameter)
        {
            try
            {
                var groupId = parameter.Definition?.GetGroupTypeId();
                return groupId == null || string.IsNullOrEmpty(groupId.TypeId) ? null : LabelUtils.GetLabelForGroup(groupId);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static double ToMeters(double internalFeet) =>
            UnitUtils.ConvertFromInternalUnits(internalFeet, UnitTypeId.Meters);

        public static double ToSquareMeters(double internalSquareFeet) =>
            UnitUtils.ConvertFromInternalUnits(internalSquareFeet, UnitTypeId.SquareMeters);

        public static double ToCubicMeters(double internalCubicFeet) =>
            UnitUtils.ConvertFromInternalUnits(internalCubicFeet, UnitTypeId.CubicMeters);

        public static JObject Point(XYZ point) => point == null
            ? null
            : new JObject
            {
                ["x"] = Math.Round(ToMeters(point.X), 4),
                ["y"] = Math.Round(ToMeters(point.Y), 4),
                ["z"] = Math.Round(ToMeters(point.Z), 4),
            };
    }
}
