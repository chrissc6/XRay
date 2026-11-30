# XRay MCP Server

An MCP (Model Context Protocol) server that exposes XRay's file inspection capabilities to AI agents.

## What is MCP?

Model Context Protocol is an open standard that enables AI models to interact with external tools through a standardized JSON-RPC interface. Think of it as a "USB port" for AI tools - any AI that speaks MCP can connect to any MCP server.

## Available Tools

| Tool | Description |
|------|-------------|
| `xray_inspect` | Inspect a file and extract contents, metadata, and structure |
| `xray_scan` | Scan a directory and inspect all matching files |
| `xray_diff` | Compare two files and show differences |
| `xray_validate` | Validate a file against a ruleset |
| `xray_metadata` | Get file metadata only (fast inspection) |

## MCP Usage Audit Log

The MCP server records one small local JSONL entry per tool call at `%LOCALAPPDATA%\XRay\mcp-usage.jsonl`. Entries include the UTC time, tool name, duration, outcome, and file extension(s). File paths, names, and extracted contents are not recorded. The active log is capped at 1 MiB, with one previous log retained as `.1`.

Audit logging is controlled in code and is on by default. To disable it, change `AuditLoggingEnabled` in `McpUsageAudit.cs` to `false` and rebuild. There is no runtime command or environment-variable switch.

## Building

```bash
cd src/XRay.Mcp
dotnet build
```

## Running Standalone

```bash
dotnet run --project src/XRay.Mcp
```

The server communicates over stdio using the MCP protocol.

## Configuration

### Claude Desktop

Add to your `claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "xray": {
      "command": "dotnet",
      "args": ["C:/path/to/XRay.Mcp.dll"]
    }
  }
}
```

### VS Code (GitHub Copilot)

Add to your VS Code settings:

```json
{
  "mcp": {
    "servers": {
      "xray": {
        "command": "dotnet",
        "args": ["C:/path/to/XRay.Mcp.dll"]
      }
    }
  }
}
```

### MCP Inspector (Testing)

```bash
npx @anthropic-ai/mcp-inspector dotnet run --project src/XRay.Mcp
```

## Tool Examples

### xray_inspect

```json
{
  "path": "C:/Users/me/report.xlsx",
  "mode": "full",
  "enableOcr": false
}
```

**Modes:**
- `summary` - Quick overview (default)
- `full` - Complete extraction
- `metadata` - File properties only
- `text` - Text content only
- `tables` - Tabular data only
- `forensic` - Deep analysis

### xray_scan

```json
{
  "path": "C:/Users/me/documents",
  "recursive": true,
  "include": "*.pdf",
  "exclude": "node_modules,bin",
  "maxFiles": 50
}
```

### xray_diff

```json
{
  "file1": "C:/Users/me/old.xlsx",
  "file2": "C:/Users/me/new.xlsx"
}
```

### xray_validate

```json
{
  "path": "C:/Users/me/data.xlsx",
  "ruleset": "excel"
}
```

**Rulesets:**
- `basic` - Basic file validation
- `excel` - Excel-specific validation
- `document` - Document validation

### xray_metadata

```json
{
  "path": "C:/Users/me/mystery.bin"
}
```

## Architecture

```
AI Agent
    ↓ (MCP Protocol via stdio)
XRay.Mcp Server
    ↓ (Direct method calls)
XRay.Core Library
    ↓ (26+ extractors)
Files (PDF, Excel, Images, Archives, etc.)
```

## Dependencies

- .NET 8.0
- ModelContextProtocol SDK
- XRay.Core (file extraction library)
