using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;
using XRay.Core;
using XRay.Mcp;

// Build the MCP server host
var builder = Host.CreateApplicationBuilder(args);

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
