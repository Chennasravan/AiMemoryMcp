using AiMemoryMcp.Api;
using AiMemoryMcp.Data;
using AiMemoryMcp.Tools;
using ModelContextProtocol.Server;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

// Initialize SQLite database on startup
DatabaseService.Initialize();

var apiPort = Environment.GetEnvironmentVariable("AIMEMORY_API_PORT") ?? "5100";

// --- REST API (runs on HTTP) ---
var webBuilder = WebApplication.CreateBuilder(args);
webBuilder.Logging.SetMinimumLevel(LogLevel.Warning);

webBuilder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var webApp = webBuilder.Build();
webApp.UseCors();
webApp.MapMemoryEndpoints();
webApp.Urls.Add($"http://localhost:{apiPort}");

// --- MCP Server (runs on stdio) ---
var mcpBuilder = Host.CreateApplicationBuilder(args);

mcpBuilder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Warning;
});

mcpBuilder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithTools<MemoryTools>();

var mcpHost = mcpBuilder.Build();

// Run both in parallel
await Task.WhenAll(
    webApp.RunAsync(),
    mcpHost.RunAsync()
);
