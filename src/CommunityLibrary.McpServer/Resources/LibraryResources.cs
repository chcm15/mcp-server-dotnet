using System.ComponentModel;
using CommunityLibrary.McpServer.Domain;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;

namespace CommunityLibrary.McpServer.Resources;

[McpServerResourceType]
public sealed class LibraryResources
{
    public const string RulesUri = "biblioteca://regulamento";

    [McpServerResource(UriTemplate = RulesUri, Name = "regulamento", Title = "Regulamento da biblioteca", MimeType = "text/markdown")]
    [Description("Regras de reserva, prazos, limites e o fluxo de confirmação. Somente leitura. Leia antes de criar ou cancelar reservas.")]
    public static string GetRules(IOptions<LibraryServerOptions> options) =>
        LibraryRules.ToMarkdown(options.Value.ConfirmationTokenLifetime);
}
