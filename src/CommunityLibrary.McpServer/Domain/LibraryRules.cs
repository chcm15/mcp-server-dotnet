namespace CommunityLibrary.McpServer.Domain;

/// <summary>
/// Business limits enforced by <see cref="LibraryStore"/>. The rules resource is generated
/// from the same constants, so the text the model reads never drifts from the code.
/// </summary>
public static class LibraryRules
{
    public const int MaxActiveReservationsPerReader = 3;
    public const int PickupWindowDays = 3;

    public static string ToMarkdown(TimeSpan confirmationTokenLifetime) => $"""
        # Regulamento da biblioteca comunitária

        Documento fictício, criado só para demonstração.

        ## Reservas

        - Cada leitor pode ter no máximo {MaxActiveReservationsPerReader} reservas ativas ao mesmo tempo.
        - Cada reserva separa um exemplar disponível. O leitor tem {PickupWindowDays} dias para retirar o exemplar no balcão.
        - Não é possível reservar de novo um livro que o leitor já tem reservado.
        - Leitores com cadastro suspenso não podem fazer reservas.

        ## Cancelamento

        - Uma reserva ativa pode ser cancelada a qualquer momento. O exemplar volta a ficar disponível na hora.
        - Cancelar uma reserva já cancelada não tem efeito.

        ## Confirmação de ações

        - Criar e cancelar reservas acontece em duas etapas: primeiro uma prévia com um token, depois a confirmação com esse token.
        - O token vale por {confirmationTokenLifetime.TotalMinutes:0} minutos, serve uma única vez e só confirma a ação exata da prévia.
        - Repetir a criação com a mesma chave de idempotência devolve a reserva já criada, sem duplicar.
        """;
}
