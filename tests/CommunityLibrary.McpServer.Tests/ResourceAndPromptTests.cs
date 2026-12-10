using CommunityLibrary.McpServer.Domain;
using CommunityLibrary.McpServer.Resources;
using ModelContextProtocol.Protocol;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>Practice 5: a read-only rules resource and an example prompt.</summary>
public sealed class ResourceAndPromptTests
{
    [Fact]
    public async Task Rules_resource_is_listed_as_markdown()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var resources = await harness.Client.ListResourcesAsync(cancellationToken: TestContext.Current.CancellationToken);

        var rules = Assert.Single(resources);
        Assert.Equal(LibraryResources.RulesUri, rules.Uri);
        Assert.Equal("text/markdown", rules.MimeType);
    }

    [Fact]
    public async Task Rules_resource_states_the_limits_enforced_by_the_code()
    {
        await using var harness = await LibraryMcpHarness.StartAsync(o => o.ConfirmationTokenLifetime = TimeSpan.FromMinutes(5));

        var result = await harness.Client.ReadResourceAsync(LibraryResources.RulesUri, cancellationToken: TestContext.Current.CancellationToken);
        var text = Assert.IsType<TextResourceContents>(Assert.Single(result.Contents)).Text;

        Assert.Contains($"no máximo {LibraryRules.MaxActiveReservationsPerReader} reservas ativas", text);
        Assert.Contains($"{LibraryRules.PickupWindowDays} dias para retirar", text);
        Assert.Contains("vale por 5 minutos", text);
    }

    [Fact]
    public async Task Plan_reservation_prompt_guides_the_two_step_flow()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var prompts = await harness.Client.ListPromptsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var prompt = Assert.Single(prompts);
        Assert.Equal("plan_reservation", prompt.Name);

        var result = await harness.Client.GetPromptAsync(
            "plan_reservation",
            new Dictionary<string, object?> { ["readerId"] = "leitor-001", ["topic"] = "horta" },
            cancellationToken: TestContext.Current.CancellationToken);

        var message = Assert.Single(result.Messages);
        Assert.Equal(Role.User, message.Role);
        var text = Assert.IsType<TextContentBlock>(message.Content).Text;
        Assert.Contains("leitor-001", text);
        Assert.Contains("query=\"horta\"", text);
        Assert.Contains("confirmationToken", text);
        Assert.Contains(LibraryResources.RulesUri, text);
    }
}
