#!/usr/bin/env node
import { McpServer } from "@modelcontextprotocol/sdk/server/mcp.js";
import { StdioServerTransport } from "@modelcontextprotocol/sdk/server/stdio.js";
import { registerTools } from "./tools.js";

const server = new McpServer({ name: "revit-2024", version: "0.1.0" });
registerTools(server);

await server.connect(new StdioServerTransport());
console.error("Revit MCP Server laeuft (stdio). Bridge:", process.env.REVIT_MCP_HOST ?? "127.0.0.1", process.env.REVIT_MCP_PORT ?? 48884);
