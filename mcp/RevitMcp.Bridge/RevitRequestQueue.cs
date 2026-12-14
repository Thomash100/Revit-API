using System;
using System.Collections.Concurrent;
using System.Threading;
using Autodesk.Revit.UI;
using Newtonsoft.Json.Linq;

namespace RevitMcp.Bridge
{
    internal sealed class PendingRequest
    {
        public PendingRequest(string command, JObject parameters)
        {
            Command = command;
            Parameters = parameters;
        }

        public string Command { get; }

        public JObject Parameters { get; }

        public ManualResetEventSlim Done { get; } = new ManualResetEventSlim(false);

        public JToken Result { get; set; }

        public Exception Error { get; set; }

        /// <summary>0 = wartet, 1 = laeuft/erledigt, 2 = abgebrochen (Timeout).</summary>
        public int State;
    }

    /// <summary>
    /// Uebergibt Anfragen aus dem TCP-Thread an den Revit-Hauptthread (ExternalEvent)
    /// und wartet auf das Ergebnis.
    /// </summary>
    public sealed class RevitRequestQueue
    {
        private readonly RevitRequestHandler _handler;
        private readonly ExternalEvent _externalEvent;
        private readonly TimeSpan _timeout;

        public RevitRequestQueue(RevitRequestHandler handler, ExternalEvent externalEvent, TimeSpan timeout)
        {
            _handler = handler;
            _externalEvent = externalEvent;
            _timeout = timeout;
        }

        public JToken Execute(string command, JObject parameters)
        {
            var request = new PendingRequest(command, parameters);
            _handler.Enqueue(request);

            var raise = _externalEvent.Raise();
            if (raise != ExternalEventRequest.Accepted && raise != ExternalEventRequest.Pending)
            {
                throw new InvalidOperationException($"Revit hat die Anfrage abgelehnt ({raise}).");
            }

            if (!request.Done.Wait(_timeout))
            {
                if (Interlocked.CompareExchange(ref request.State, 2, 0) == 0)
                {
                    throw new TimeoutException(
                        "Revit hat nicht rechtzeitig geantwortet. Ist ein Dialog offen oder laeuft gerade ein Befehl? " +
                        "Revit bearbeitet Anfragen nur im Leerlauf.");
                }

                request.Done.Wait();
            }

            if (request.Error != null)
            {
                throw request.Error;
            }

            return request.Result;
        }
    }

    /// <summary>
    /// Laeuft im Revit-API-Kontext und arbeitet alle wartenden Anfragen ab.
    /// </summary>
    public sealed class RevitRequestHandler : IExternalEventHandler
    {
        private readonly ConcurrentQueue<PendingRequest> _requests = new ConcurrentQueue<PendingRequest>();

        internal void Enqueue(PendingRequest request) => _requests.Enqueue(request);

        public void Execute(UIApplication app)
        {
            while (_requests.TryDequeue(out var request))
            {
                if (Interlocked.CompareExchange(ref request.State, 1, 0) != 0)
                {
                    continue; // Bereits per Timeout abgebrochen.
                }

                try
                {
                    request.Result = CommandDispatcher.Dispatch(app, request.Command, request.Parameters);
                }
                catch (Exception ex)
                {
                    request.Error = ex;
                }
                finally
                {
                    request.Done.Set();
                }
            }
        }

        public string GetName() => "Revit MCP Bridge";
    }
}
