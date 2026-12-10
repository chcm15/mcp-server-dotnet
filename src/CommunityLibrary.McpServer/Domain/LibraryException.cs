namespace CommunityLibrary.McpServer.Domain;

/// <summary>
/// A business or validation failure that the model can act on. The call-tool filter turns it
/// into a tool result with <c>isError: true</c> instead of a protocol error.
/// </summary>
public sealed class LibraryException(string code, string message, string? howToFix = null) : Exception(message)
{
    public string Code { get; } = code;

    public string? HowToFix { get; } = howToFix;
}

/// <summary>Stable error codes returned to the client. Values are Portuguese, like the data.</summary>
public static class ErrorCodes
{
    public const string InvalidArgument = "argumento_invalido";
    public const string PageOutOfRange = "pagina_inexistente";
    public const string BookNotFound = "livro_nao_encontrado";
    public const string ReaderNotFound = "leitor_nao_encontrado";
    public const string ReservationNotFound = "reserva_nao_encontrada";
    public const string ReaderSuspended = "leitor_suspenso";
    public const string ReservationLimitReached = "limite_de_reservas";
    public const string DuplicateReservation = "reserva_duplicada";
    public const string NoCopyAvailable = "sem_exemplar_disponivel";
    public const string IdempotencyKeyConflict = "chave_de_idempotencia_em_uso";
    public const string ConfirmationTokenInvalid = "token_de_confirmacao_invalido";
    public const string ConfirmationTokenExpired = "token_de_confirmacao_expirado";
    public const string ConfirmationTokenMismatch = "token_de_confirmacao_nao_confere";
    public const string Timeout = "tempo_esgotado";
    public const string Internal = "erro_interno";
}
