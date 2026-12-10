using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using ModelContextProtocol.Client;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// End-to-end checks of the two real transports. Neither opens a network socket: stdio talks
/// to a child process through pipes, and HTTP runs on the in-memory ASP.NET Core test server.
/// </summary>
public sealed class TransportTests
{
    [Fact]
    public async Task Stdio_process_lists_tools_and_answers_a_call()
    {
        var serverDll = Path.Combine(AppContext.BaseDirectory, "CommunityLibrary.McpServer.dll");
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = "biblioteca-stdio",
            Command = "dotnet",
            Arguments = [serverDll],
        });

        await using var client = await McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(5, tools.Count);

        var result = await client.CallToolAsync(
            "get_book",
            new Dictionary<string, object?> { ["bookId"] = "livro-001" },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("Horta em Pequenos Espaços", LibraryMcpHarness.TextOf(result));
    }

    [Fact]
    public async Task Streamable_http_lists_tools_and_answers_a_call()
    {
        await using var app = ServerApp.BuildHttpApp([], builder => builder.WebHost.UseTestServer());
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var http = app.GetTestClient();

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(http.BaseAddress!, ServerApp.McpPath),
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            http,
            ownsHttpClient: false);

        await using var client = await McpClient.CreateAsync(transport, cancellationToken: TestContext.Current.CancellationToken);

        var tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(5, tools.Count);

        var result = await client.CallToolAsync(
            "search_books",
            new Dictionary<string, object?> { ["subject"] = "jardinagem" },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("Compostagem Passo a Passo", LibraryMcpHarness.TextOf(result));
    }
}
