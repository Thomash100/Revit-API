using System;
using System.Globalization;
using Autodesk.Revit.DB;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge.Commands
{
    /// <summary>
    /// Modellveraendernde Befehle. Nur aktiv, wenn allowWrites in der Konfiguration true ist.
    /// </summary>
    internal static class WriteCommandsImpl
    {
        public static JToken SetParameterValue(CommandContext ctx)
        {
            var doc = ctx.Document;
            var element = ctx.ResolveElement();
            var parameterName = ctx.String("parameterName");
            var valueToken = ctx.Parameters["value"];
            if (string.IsNullOrWhiteSpace(parameterName))
            {
                throw new ArgumentException("Bitte 'parameterName' angeben.");
            }

            var parameter = RevitJson.FindParameter(doc, element, parameterName, out var isTypeParameter);
            if (parameter == null)
            {
                throw new ArgumentException($"Parameter '{parameterName}' nicht gefunden.");
            }

            if (parameter.IsReadOnly)
            {
                throw new InvalidOperationException($"Parameter '{parameterName}' ist schreibgeschuetzt.");
            }

            var oldValue = RevitJson.ParameterDisplayValue(parameter);
            var value = valueToken == null || valueToken.Type == JTokenType.Null ? string.Empty : valueToken.ToString();

            using (var transaction = new Transaction(doc, $"MCP: {parameterName} setzen"))
            {
                transaction.Start();
                var ok = Apply(parameter, value);
                if (!ok)
                {
                    transaction.RollBack();
                    throw new InvalidOperationException($"Wert '{value}' konnte nicht in '{parameterName}' ({parameter.StorageType}) geschrieben werden.");
                }

                transaction.Commit();
            }

            return new JObject
            {
                ["id"] = RevitJson.Id(element.Id),
                ["uniqueId"] = element.UniqueId,
                ["parameter"] = parameterName,
                ["typeParameter"] = isTypeParameter,
                ["oldValue"] = oldValue,
                ["newValue"] = RevitJson.ParameterDisplayValue(parameter),
            };
        }

        private static bool Apply(Parameter parameter, string value)
        {
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return parameter.Set(value);

                case StorageType.Integer:
                    var lowered = value.Trim().ToLowerInvariant();
                    if (lowered == "true" || lowered == "ja" || lowered == "yes")
                    {
                        return parameter.Set(1);
                    }

                    if (lowered == "false" || lowered == "nein" || lowered == "no")
                    {
                        return parameter.Set(0);
                    }

                    return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)
                        ? parameter.Set(i)
                        : parameter.SetValueString(value);

                case StorageType.Double:
                    // Wert in Projekteinheiten, z. B. "2,50" oder "250 mm".
                    return parameter.SetValueString(value);

                case StorageType.ElementId:
                    return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
                           && parameter.Set(new ElementId(id));

                default:
                    return false;
            }
        }
    }
}
