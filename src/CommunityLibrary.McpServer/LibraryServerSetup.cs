using CommunityLibrary.McpServer.Domain;
using CommunityLibrary.McpServer.Prompts;
using CommunityLibrary.McpServer.Resources;
using CommunityLibrary.McpServer.Tools;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Protocol;

namespace CommunityLibrary.McpServer;

/// <summary>
/// Single place that wires the MCP server. Program.cs and the tests call it and only
/// choose the transport (stdio, Streamable HTTP or in-memory streams).
/// </summary>
public static class LibraryServerSetup
{
    public const string ServerName = "biblioteca-comunitaria";

    public static IMcpServerBuilder AddLibraryMcpServer(
        this IServiceCollection services,
        Action<LibraryServerOptions>? configure = null)
    {
        var options = services.AddOptions<LibraryServerOptions>();
        if (configure is not null)
        {
            options.Configure(configure);
        }

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(_ => LibraryStore.LoadEmbeddedSeed());
        services.TryAddSingleton<LibraryStore>();
        services.TryAddSingleton<ConfirmationTokenService>();

        return services
            .AddMcpServer(server =>
            {
                server.ServerInfo = new Implementation { Name = ServerName, Version = "0.1.0" };
                server.ServerInstructions =
                    "Biblioteca comunitária fictícia, com dados sintéticos. Consulte o acervo com search_books e get_book. " +
                    "Criar e cancelar reservas exige duas chamadas: a primeira devolve uma prévia e um confirmationToken; " +
                    "só repita com o token depois que o usuário concordar. Regras em " + LibraryResources.RulesUri + ".";
            })
            .WithTools<CatalogTools>()
            .WithTools<ReservationTools>()
            .WithResources<LibraryResources>()
            .WithPrompts<LibraryPrompts>()
            .WithRequestFilters(filters => filters.AddCallToolFilter(ToolCallGuard.Wrap));
    }
}
