using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace RevitMcp.Bridge
{
    [Transaction(TransactionMode.ReadOnly)]
    public sealed class StatusCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            var server = App.Server;
            var text = server != null && server.IsRunning
                ? $"Bridge laeuft auf 127.0.0.1:{App.Config.Port}\n" +
                  $"Schreibzugriff: {(App.Config.AllowWrites ? "erlaubt" : "gesperrt (nur lesen)")}\n" +
                  $"Bearbeitete Anfragen: {server.HandledRequests}"
                : $"Bridge laeuft nicht.\n{App.LastError ?? server?.LastError ?? string.Empty}";

            TaskDialog.Show("Revit MCP Bridge", text);
            return Result.Succeeded;
        }
    }
}
