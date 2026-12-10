using System.Text.Json;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// The tool list and input schemas are the contract the model sees. These tests fail on any
/// accidental rename, new required argument or missing description.
/// </summary>
public sealed class ToolContractTests
{
    public static TheoryData<string, string[], string[]> ExpectedInputSchemas => new()
    {
        { "search_books", [], ["query", "subject", "audience", "onlyAvailable", "page", "pageSize"] },
        { "get_book", ["bookId"], ["bookId"] },
        { "list_reader_reservations", ["readerId"], ["readerId", "includeCancelled"] },
        { "create_reservation", ["readerId", "bookId", "idempotencyKey"], ["readerId", "bookId", "idempotencyKey", "confirmationToken"] },
        { "cancel_reservation", ["reservationId"], ["reservationId", "confirmationToken"] },
    };

    // name, readOnly, destructive, idempotent
    public static TheoryData<string, bool, bool, bool> ExpectedAnnotations => new()
    {
        { "search_books", true, false, true },
        { "get_book", true, false, true },
        { "list_reader_reservations", true, false, true },
        { "create_reservation", false, false, true },
        { "cancel_reservation", false, true, true },
    };

    [Fact]
    public async Task Server_exposes_exactly_the_five_tools()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var tools = await harness.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            ["cancel_reservation", "create_reservation", "get_book", "list_reader_reservations", "search_books"],
            tools.Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Description), $"{t.Name} has no description"));
        Assert.All(tools, t => Assert.False(string.IsNullOrWhiteSpace(t.ProtocolTool.Title), $"{t.Name} has no title"));
    }

    [Theory]
    [MemberData(nameof(ExpectedInputSchemas))]
    public async Task Input_schema_matches_contract(string toolName, string[] required, string[] properties)
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var tool = await FindToolAsync(harness, toolName);
        var schema = tool.ProtocolTool.InputSchema;

        Assert.Equal("object", schema.GetProperty("type").GetString());
        Assert.Equal(properties.Order(), schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(required.Order(), RequiredOf(schema).Order());

        // Every argument explains itself to the model.
        Assert.All(schema.GetProperty("properties").EnumerateObject(), p =>
            Assert.False(
                string.IsNullOrWhiteSpace(p.Value.TryGetProperty("description", out var d) ? d.GetString() : null),
                $"{toolName}.{p.Name} has no description"));
    }

    [Fact]
    public async Task Audience_argument_is_restricted_to_known_values()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var tool = await FindToolAsync(harness, "search_books");

        var audience = tool.ProtocolTool.InputSchema.GetProperty("properties").GetProperty("audience");
        var values = audience.GetProperty("enum").EnumerateArray()
            .Where(v => v.ValueKind == JsonValueKind.String)
            .Select(v => v.GetString());

        Assert.Equal(["adulto", "infantil", "juvenil"], values.Order());
    }

    [Theory]
    [MemberData(nameof(ExpectedAnnotations))]
    public async Task Annotations_describe_side_effects(string toolName, bool readOnly, bool destructive, bool idempotent)
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var annotations = (await FindToolAsync(harness, toolName)).ProtocolTool.Annotations;

        Assert.NotNull(annotations);
        Assert.Equal(readOnly, annotations.ReadOnlyHint);
        Assert.Equal(destructive, annotations.DestructiveHint);
        Assert.Equal(idempotent, annotations.IdempotentHint);
        Assert.False(annotations.OpenWorldHint);
    }

    [Fact]
    public async Task Server_reports_its_name_and_instructions()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        Assert.Equal(LibraryServerSetup.ServerName, harness.Client.ServerInfo?.Name);
        Assert.Contains("confirmationToken", harness.Client.ServerInstructions ?? string.Empty);
    }

    private static async Task<ModelContextProtocol.Client.McpClientTool> FindToolAsync(LibraryMcpHarness harness, string name)
    {
        var tools = await harness.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        return Assert.Single(tools, t => t.Name == name);
    }

    private static IEnumerable<string> RequiredOf(JsonElement schema) =>
        schema.TryGetProperty("required", out var required)
            ? required.EnumerateArray().Select(r => r.GetString()!)
            : [];
}
