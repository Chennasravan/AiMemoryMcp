using AiMemoryMcp.Api;
using AiMemoryMcp.Data;
using AiMemoryMcp.Tools;
using ModelContextProtocol.Server;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

namespace AiMemoryMcp;

public static class AiMemoryServer
{
    public static async Task Main(string[] args)
    {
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

        // Run both in parallel; if the HTTP API fails (e.g. port in use), keep MCP running
        var webTask = Task.Run(async () =>
        {
            try
            {
                await webApp.RunAsync();
            }
            catch (IOException)
            {
                // Port already in use — another instance is serving the REST API
            }
        });

        await Task.WhenAll(
            webTask,
            mcpHost.RunAsync()
        );
    }
}
