using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge
{
    /// <summary>
    /// Lokaler TCP-Server. Protokoll: pro Zeile ein JSON-Objekt
    /// <c>{"id":"1","command":"get_document_info","params":{}}</c>,
    /// Antwort ebenfalls als eine JSON-Zeile
    /// <c>{"id":"1","ok":true,"result":{...}}</c> bzw. <c>{"id":"1","ok":false,"error":"..."}</c>.
    /// Der Server bindet ausschliesslich an 127.0.0.1.
    /// </summary>
    public sealed class BridgeServer
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private readonly int _port;
        private readonly RevitRequestQueue _queue;
        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private int _handledRequests;

        public BridgeServer(int port, RevitRequestQueue queue)
        {
            _port = port;
            _queue = queue;
        }

        public bool IsRunning { get; private set; }

        public string LastError { get; private set; }

        public int HandledRequests => _handledRequests;

        public void Start()
        {
            _cts = new CancellationTokenSource();
            _listener = new TcpListener(IPAddress.Loopback, _port);
            _listener.Start();
            IsRunning = true;

            var thread = new Thread(() => AcceptLoop(_cts.Token))
            {
                IsBackground = true,
                Name = "RevitMcp.Bridge.Accept",
            };
            thread.Start();
        }

        public void Stop()
        {
            IsRunning = false;
            try
            {
                _cts?.Cancel();
                _listener?.Stop();
            }
            catch (Exception)
            {
                // Beim Herunterfahren ignorieren.
            }
        }

        private void AcceptLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception ex)
                {
                    if (!token.IsCancellationRequested)
                    {
                        LastError = ex.Message;
                    }

                    break;
                }

                Task.Run(() => HandleClient(client, token));
            }

            IsRunning = false;
        }

        private void HandleClient(TcpClient client, CancellationToken token)
        {
            using (client)
            using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, Utf8NoBom))
            using (var writer = new StreamWriter(stream, Utf8NoBom) { AutoFlush = true, NewLine = "\n" })
            {
                try
                {
                    string line;
                    while (!token.IsCancellationRequested && (line = reader.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line))
                        {
                            continue;
                        }

                        var response = Process(line);
                        writer.WriteLine(response.ToString(Formatting.None));
                        Interlocked.Increment(ref _handledRequests);
                    }
                }
                catch (IOException)
                {
                    // Client hat die Verbindung geschlossen.
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }
            }
        }

        private JObject Process(string line)
        {
            string id = null;
            try
            {
                var request = JObject.Parse(line);
                id = (string)request["id"];
                var command = (string)request["command"];
                var parameters = request["params"] as JObject ?? new JObject();

                if (string.IsNullOrWhiteSpace(command))
                {
                    return Error(id, "Feld 'command' fehlt.");
                }

                if (command == "ping")
                {
                    return Ok(id, new JObject
                    {
                        ["bridge"] = "RevitMcp.Bridge",
                        ["version"] = typeof(BridgeServer).Assembly.GetName().Version.ToString(),
                        ["allowWrites"] = App.Config.AllowWrites,
                    });
                }

                var result = _queue.Execute(command, parameters);
                return Ok(id, result);
            }
            catch (Exception ex)
            {
                return Error(id, ex.Message);
            }
        }

        private static JObject Ok(string id, JToken result) => new JObject
        {
            ["id"] = id,
            ["ok"] = true,
            ["result"] = result ?? JValue.CreateNull(),
        };

        private static JObject Error(string id, string message) => new JObject
        {
            ["id"] = id,
            ["ok"] = false,
            ["error"] = message,
        };
    }
}
