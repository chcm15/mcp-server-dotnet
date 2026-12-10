namespace CommunityLibrary.McpServer;

/// <summary>Builds the two hosts the server can run in.</summary>
public static class ServerApp
{
    public const string DefaultHttpUrl = "http://localhost:5080";
    public const string McpPath = "/mcp";

    /// <summary>Default mode: JSON-RPC over stdin/stdout, launched by the MCP client.</summary>
    public static IHost BuildStdioHost(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            // MCP clients start the server from any folder; read appsettings.json next to the binary.
            ContentRootPath = AppContext.BaseDirectory,
        });

        // stdout carries the protocol, so every log line must go to stderr.
        builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);

        builder.Services
            .AddLibraryMcpServer(options => builder.Configuration.GetSection(LibraryServerOptions.SectionName).Bind(options))
            .WithStdioServerTransport();

        return builder.Build();
    }

    /// <summary>Optional mode: Streamable HTTP on localhost, handy for the MCP Inspector.</summary>
    public static WebApplication BuildHttpApp(string[] args, Action<WebApplicationBuilder>? customize = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.WebHost.UseUrls(builder.Configuration["urls"] ?? DefaultHttpUrl);

        builder.Services
            .AddLibraryMcpServer(options => builder.Configuration.GetSection(LibraryServerOptions.SectionName).Bind(options))
            // Stateless: no server-initiated requests are needed, and all state lives in the singleton store.
            .WithHttpTransport(http => http.Stateless = true);

        customize?.Invoke(builder);

        var app = builder.Build();
        app.MapMcp(McpPath);
        return app;
    }
}
