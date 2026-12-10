using System.ComponentModel;
using CommunityLibrary.McpServer.Resources;
using ModelContextProtocol.Server;

namespace CommunityLibrary.McpServer.Prompts;

[McpServerPromptType]
public sealed class LibraryPrompts
{
    private const int MaxTopicLength = 80;

    [McpServerPrompt(Name = "plan_reservation", Title = "Planejar uma reserva")]
    [Description("Roteiro para ajudar um leitor a encontrar e reservar um livro, com confirmação explícita do usuário antes de gravar.")]
    public static string PlanReservation(
        [Description("Id do leitor. Ex.: 'leitor-001'.")]
        string readerId,
        [Description("Assunto de interesse, em poucas palavras. Ex.: 'horta' ou 'pães'.")]
        string topic)
    {
        var cleanTopic = topic.Trim();
        if (cleanTopic.Length > MaxTopicLength)
        {
            cleanTopic = cleanTopic[..MaxTopicLength];
        }

        return $"""
            Ajude o leitor {readerId.Trim()} a encontrar e reservar um livro sobre "{cleanTopic}".

            1. Leia o recurso {LibraryResources.RulesUri} para conhecer prazos e limites.
            2. Chame search_books com query="{cleanTopic}" e onlyAvailable=true. Se não vier nada, tente um termo mais amplo.
            3. Mostre até 3 opções com título e um resumo curto e pergunte qual o leitor prefere.
            4. Gere uma idempotencyKey nova e chame create_reservation sem confirmationToken para obter a prévia.
            5. Mostre a prévia ao usuário. Só chame create_reservation de novo, com o confirmationToken, depois de um "sim" explícito.
            6. Se alguma ferramenta devolver erro, explique o motivo em linguagem simples e siga a orientação do campo howToFix.
            """;
    }
}
