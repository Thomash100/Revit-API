using System;
using System.IO;
using Newtonsoft.Json;

namespace RevitMcp.Bridge
{
    /// <summary>
    /// Einstellungen aus RevitMcp.config.json neben der Add-in-DLL.
    /// </summary>
    public sealed class BridgeConfig
    {
        [JsonProperty("port")]
        public int Port { get; set; } = 48884;

        /// <summary>
        /// Wenn false, werden alle modellveraendernden Befehle abgelehnt.
        /// </summary>
        [JsonProperty("allowWrites")]
        public bool AllowWrites { get; set; }

        [JsonProperty("requestTimeoutSeconds")]
        public int RequestTimeoutSeconds { get; set; } = 60;

        public static BridgeConfig Load(string assemblyDirectory)
        {
            var path = Path.Combine(assemblyDirectory, "RevitMcp.config.json");
            if (!File.Exists(path))
            {
                return new BridgeConfig();
            }

            try
            {
                return JsonConvert.DeserializeObject<BridgeConfig>(File.ReadAllText(path)) ?? new BridgeConfig();
            }
            catch (Exception)
            {
                return new BridgeConfig();
            }
        }
    }
}
