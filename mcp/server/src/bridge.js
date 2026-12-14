import net from "node:net";

const DEFAULT_HOST = "127.0.0.1";
const DEFAULT_PORT = 48884;

let nextId = 1;

/**
 * Sendet einen Befehl an die RevitMcp.Bridge (Revit-Add-in) und liefert das Ergebnis.
 * Protokoll: eine JSON-Zeile pro Anfrage und Antwort.
 */
export function callRevit(command, params = {}, options = {}) {
  const host = options.host ?? process.env.REVIT_MCP_HOST ?? DEFAULT_HOST;
  const port = Number(options.port ?? process.env.REVIT_MCP_PORT ?? DEFAULT_PORT);
  const timeoutMs = Number(options.timeoutMs ?? process.env.REVIT_MCP_TIMEOUT_MS ?? 90000);
  const id = String(nextId++);

  return new Promise((resolve, reject) => {
    const socket = net.createConnection({ host, port });
    let buffer = "";
    let settled = false;

    const finish = (err, value) => {
      if (settled) return;
      settled = true;
      socket.destroy();
      if (err) reject(err);
      else resolve(value);
    };

    socket.setEncoding("utf8");
    socket.setTimeout(timeoutMs, () =>
      finish(new Error(`Zeitueberschreitung nach ${timeoutMs} ms. Ist in Revit ein Dialog offen oder laeuft ein Befehl?`)),
    );

    socket.on("connect", () => {
      socket.write(JSON.stringify({ id, command, params }) + "\n");
    });

    socket.on("data", (chunk) => {
      buffer += chunk;
      const newline = buffer.indexOf("\n");
      if (newline < 0) return;
      const line = buffer.slice(0, newline);
      let response;
      try {
        response = JSON.parse(line);
      } catch (e) {
        finish(new Error(`Ungueltige Antwort von Revit: ${e.message}`));
        return;
      }
      if (response.ok) finish(null, response.result);
      else finish(new Error(response.error ?? "Unbekannter Fehler in Revit."));
    });

    socket.on("error", (err) => {
      if (err.code === "ECONNREFUSED") {
        finish(
          new Error(
            `Keine Verbindung zu Revit auf ${host}:${port}. Laeuft Revit 2024 mit geladenem Add-in "Revit MCP Bridge"?`,
          ),
        );
      } else {
        finish(err);
      }
    });

    socket.on("close", () => finish(new Error("Verbindung zu Revit wurde ohne Antwort geschlossen.")));
  });
}
