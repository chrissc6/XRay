using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using XRay.Core;
using XRay.Mcp;

// Build the MCP server host
var builder = Host.CreateApplicationBuilder(args);

// Suppress logging to stderr (MCP uses stdio)
builder.Logging.ClearProviders();

// Register XRay services
builder.Services.AddXRay();

// Register MCP server with stdio transport
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

// Build and run
var app = builder.Build();
await app.RunAsync();
