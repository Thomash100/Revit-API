using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.UI;

namespace RevitMcp.Bridge
{
    /// <summary>
    /// Revit-Einstiegspunkt. Startet beim Revit-Start einen lokalen TCP-Server
    /// (nur 127.0.0.1), ueber den der MCP-Server Befehle an Revit sendet.
    /// </summary>
    public sealed class App : IExternalApplication
    {
        internal static BridgeConfig Config { get; private set; } = new BridgeConfig();
        internal static BridgeServer Server { get; private set; }
        internal static string LastError { get; private set; }

        public Result OnStartup(UIControlledApplication application)
        {
            try
            {
                var directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
                Config = BridgeConfig.Load(directory);

                var handler = new RevitRequestHandler();
                var externalEvent = ExternalEvent.Create(handler);
                var queue = new RevitRequestQueue(handler, externalEvent, TimeSpan.FromSeconds(Math.Max(5, Config.RequestTimeoutSeconds)));

                Server = new BridgeServer(Config.Port, queue);
                Server.Start();

                CreateRibbon(application);
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                return Result.Failed;
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            Server?.Stop();
            return Result.Succeeded;
        }

        private static void CreateRibbon(UIControlledApplication application)
        {
            try
            {
                var panel = application.CreateRibbonPanel("MCP");
                var data = new PushButtonData(
                    "RevitMcpStatus",
                    "MCP\nStatus",
                    Assembly.GetExecutingAssembly().Location,
                    typeof(StatusCommand).FullName)
                {
                    ToolTip = "Zeigt, ob die Revit-MCP-Bridge fuer Claude laeuft.",
                };
                panel.AddItem(data);
            }
            catch (Exception)
            {
                // Ribbon ist optional; die Bridge laeuft auch ohne Button.
            }
        }
    }
}
