using System.IO.Pipelines;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// Runs the real server configuration in memory and connects the SDK's own MCP client to it
/// through two pipes. Each test gets a fresh store, clock and session.
/// </summary>
public sealed class LibraryMcpHarness : IAsyncDisposable
{
    public static readonly DateTimeOffset StartTime = new(2026, 12, 7, 13, 0, 0, TimeSpan.Zero);

    private readonly ServiceProvider _services;
    private readonly CancellationTokenSource _stop;
    private readonly Task _serverRun;

    private LibraryMcpHarness(ServiceProvider services, CancellationTokenSource stop, Task serverRun, McpClient client, FakeTimeProvider time)
    {
        _services = services;
        _stop = stop;
        _serverRun = serverRun;
        Client = client;
        Time = time;
    }

    public McpClient Client { get; }

    public FakeTimeProvider Time { get; }

    public static async Task<LibraryMcpHarness> StartAsync(Action<LibraryServerOptions>? configure = null)
    {
        var time = new FakeTimeProvider(StartTime);
        Pipe clientToServer = new(), serverToClient = new();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(time);
        services.AddLibraryMcpServer(configure)
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream());

        var provider = services.BuildServiceProvider();
        var stop = new CancellationTokenSource();
        var serverRun = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>().RunAsync(stop.Token);

        var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: TestContext.Current.CancellationToken);

        return new LibraryMcpHarness(provider, stop, serverRun, client, time);
    }

    public Task<CallToolResult> CallAsync(string tool, object? arguments = null) =>
        Client.CallToolAsync(tool, ToArguments(arguments), cancellationToken: TestContext.Current.CancellationToken).AsTask();

    /// <summary>Calls a tool that must succeed and returns its JSON payload.</summary>
    public async Task<JsonElement> CallOkAsync(string tool, object? arguments = null)
    {
        var result = await CallAsync(tool, arguments);
        Assert.True(result.IsError is not true, $"{tool} failed: {TextOf(result)}");
        return JsonOf(result);
    }

    /// <summary>Calls a tool that must fail with a tool error (isError) and returns the error payload.</summary>
    public async Task<JsonElement> CallErrorAsync(string tool, object? arguments = null)
    {
        var result = await CallAsync(tool, arguments);
        Assert.True(result.IsError, $"{tool} should have failed: {TextOf(result)}");
        return JsonOf(result);
    }

    public static string TextOf(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    public static JsonElement JsonOf(CallToolResult result) =>
        JsonDocument.Parse(TextOf(result)).RootElement.Clone();

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        await _stop.CancelAsync();
        try
        {
            await _serverRun;
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown.
        }

        await _services.DisposeAsync();
        _stop.Dispose();
    }

    private static Dictionary<string, object?>? ToArguments(object? arguments) =>
        arguments is null
            ? null
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(arguments));
}
