import { test } from "node:test";
import assert from "node:assert/strict";
import net from "node:net";
import { fileURLToPath } from "node:url";
import { Client } from "@modelcontextprotocol/sdk/client/index.js";
import { StdioClientTransport } from "@modelcontextprotocol/sdk/client/stdio.js";

// Simuliert die RevitMcp.Bridge (JSON-Zeilen-Protokoll).
function startFakeBridge() {
  const received = [];
  const server = net.createServer((socket) => {
    let buffer = "";
    socket.setEncoding("utf8");
    socket.on("data", (chunk) => {
      buffer += chunk;
      let idx;
      while ((idx = buffer.indexOf("\n")) >= 0) {
        const req = JSON.parse(buffer.slice(0, idx));
        buffer = buffer.slice(idx + 1);
        received.push(req);
        const response =
          req.command === "set_parameter_value"
            ? { id: req.id, ok: false, error: "Schreibzugriff ist gesperrt." }
            : { id: req.id, ok: true, result: { command: req.command, params: req.params } };
        socket.write(JSON.stringify(response) + "\n");
      }
    });
  });
  return new Promise((resolve) => server.listen(0, "127.0.0.1", () => resolve({ server, received })));
}

test("MCP-Server reicht Tool-Aufrufe an die Bridge weiter", async () => {
  const { server, received } = await startFakeBridge();
  const port = server.address().port;
  const transport = new StdioClientTransport({
    command: process.execPath,
    args: [fileURLToPath(new URL("../src/index.js", import.meta.url))],
    env: { ...process.env, REVIT_MCP_PORT: String(port) },
    stderr: "ignore",
  });
  const client = new Client({ name: "test", version: "0.0.0" });
  await client.connect(transport);

  try {
    const { tools } = await client.listTools();
    const names = tools.map((t) => t.name);
    assert.ok(names.includes("revit_query_elements"));
    assert.ok(names.includes("revit_set_parameter_value"));
    assert.equal(tools.find((t) => t.name === "revit_list_levels").annotations.readOnlyHint, true);

    const res = await client.callTool({
      name: "revit_query_elements",
      arguments: { category: "OST_DuctCurves", level: "EG", limit: 5 },
    });
    assert.ok(!res.isError);
    const payload = JSON.parse(res.content[0].text);
    assert.equal(payload.command, "query_elements");
    assert.deepEqual(payload.params, { category: "OST_DuctCurves", level: "EG", limit: 5 });

    const write = await client.callTool({
      name: "revit_set_parameter_value",
      arguments: { id: 1, parameterName: "Kommentare", value: "x" },
    });
    assert.equal(write.isError, true);
    assert.match(write.content[0].text, /gesperrt/);
    assert.equal(received.length, 2);
  } finally {
    await client.close();
    server.close();
  }
});

test("Klare Fehlermeldung, wenn Revit nicht laeuft", async () => {
  const { callRevit } = await import("../src/bridge.js");
  await assert.rejects(callRevit("ping", {}, { port: 1 }), /Keine Verbindung zu Revit/);
});
