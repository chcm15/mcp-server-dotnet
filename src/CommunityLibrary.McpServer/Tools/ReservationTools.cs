using System.ComponentModel;
using System.Globalization;
using CommunityLibrary.McpServer.Domain;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CommunityLibrary.McpServer.Tools;

[McpServerToolType]
public sealed class ReservationTools(
    LibraryStore store,
    ConfirmationTokenService confirmations,
    IOptions<LibraryServerOptions> options)
{
    private const string ConfirmationTokenDescription =
        "Token devolvido pela prévia. Omita na primeira chamada; envie só depois que o usuário concordar.";

    [McpServerTool(Name = "list_reader_reservations", Title = "Listar reservas do leitor",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Lista as reservas de um leitor, da mais recente para a mais antiga. Por padrão mostra só as ativas.")]
    public CallToolResult ListReaderReservations(
        [Description("Id do leitor. Ex.: 'leitor-001'.")]
        string readerId,
        [Description("Se true, inclui também as reservas canceladas.")]
        bool includeCancelled = false)
    {
        var reservations = store.GetReservationsForReader(Input.Required(readerId, nameof(readerId), "leitor-001"))
            .Where(r => includeCancelled || r.Status == ReservationStatus.Active)
            .ToList();

        var limit = options.Value.MaxPageSize;
        var items = reservations.Take(limit).Select(ToView).ToList();
        var truncated = reservations.Count > items.Count;

        List<string> notes = [];
        if (reservations.Count == 0)
        {
            notes.Add(includeCancelled
                ? "O leitor não tem reservas."
                : "O leitor não tem reservas ativas. Use includeCancelled=true para ver o histórico.");
        }

        if (truncated)
        {
            notes.Add($"Mostrando as {items.Count} reservas mais recentes de {reservations.Count}.");
        }

        return ToolResults.Success(new ReaderReservationsResult(readerId.Trim(), items, reservations.Count, truncated, notes));
    }

    [McpServerTool(Name = "create_reservation", Title = "Criar reserva",
        ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Reserva um exemplar disponível de um livro para um leitor, em duas etapas. " +
        "1) Chame sem confirmationToken: nada é gravado e você recebe uma prévia e um token. " +
        "2) Mostre a prévia ao usuário e, só se ele concordar, chame de novo com os mesmos argumentos e o token. " +
        "Repetir a chamada com a mesma idempotencyKey nunca cria uma segunda reserva.")]
    public CallToolResult CreateReservation(
        [Description("Id do leitor. Ex.: 'leitor-001'.")]
        string readerId,
        [Description("Id do livro. Ex.: 'livro-003'.")]
        string bookId,
        [Description("Chave que você gera uma vez para esta intenção de reserva (8 a 64 caracteres: letras, números, '-' ou '_'). Reutilize a mesma chave ao repetir ou confirmar a chamada.")]
        string idempotencyKey,
        [Description(ConfirmationTokenDescription)]
        string? confirmationToken = null)
    {
        readerId = Input.Required(readerId, nameof(readerId), "leitor-001");
        bookId = Input.Required(bookId, nameof(bookId), "livro-003");
        idempotencyKey = Input.IdempotencyKey(idempotencyKey);
        var operation = $"create_reservation|{readerId}|{bookId}|{idempotencyKey}";

        // Idempotency comes first: a retry of a call that already succeeded returns the same
        // reservation, even if its confirmation token was consumed by the first attempt.
        if (store.FindByIdempotencyKey(idempotencyKey, readerId, bookId) is { } existing)
        {
            return ToolResults.Success(new ReservationOutcome(
                OutcomeStatus.AlreadyCreated,
                $"Esta idempotencyKey já criou a reserva {existing.Id}. Nada novo foi gravado.",
                ToView(existing)));
        }

        if (string.IsNullOrWhiteSpace(confirmationToken))
        {
            var plan = store.PlanReservation(readerId, bookId);
            var issued = confirmations.Issue(operation);
            return ToolResults.Success(new ConfirmationRequired(
                OutcomeStatus.ConfirmationRequired,
                $"Reservar o exemplar {plan.CopyId} de \"{plan.Book.Title}\" para {plan.Reader.Id}, " +
                $"com retirada até {FormatDate(plan.PickupBy)}.",
                issued.Token,
                issued.ExpiresAt,
                "Nada foi reservado ainda. Mostre a prévia ao usuário; se ele concordar, chame create_reservation " +
                "com os mesmos argumentos e este confirmationToken."));
        }

        confirmations.Redeem(confirmationToken, operation);
        var creation = store.CreateReservation(readerId, bookId, idempotencyKey);
        return ToolResults.Success(new ReservationOutcome(
            creation.Replayed ? OutcomeStatus.AlreadyCreated : OutcomeStatus.Created,
            creation.Replayed
                ? $"Esta idempotencyKey já criou a reserva {creation.Reservation.Id}. Nada novo foi gravado."
                : $"Reserva {creation.Reservation.Id} criada. Retirada até {FormatDate(creation.Reservation.PickupBy)}.",
            ToView(creation.Reservation)));
    }

    [McpServerTool(Name = "cancel_reservation", Title = "Cancelar reserva",
        ReadOnly = false, Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Cancela uma reserva ativa e devolve o exemplar ao acervo, em duas etapas. " +
        "Sem confirmationToken, devolve a prévia e o token sem alterar nada; com o token, cancela. " +
        "Cancelar uma reserva já cancelada não muda nada.")]
    public CallToolResult CancelReservation(
        [Description("Id da reserva. Ex.: 'res-0001'.")]
        string reservationId,
        [Description(ConfirmationTokenDescription)]
        string? confirmationToken = null)
    {
        reservationId = Input.Required(reservationId, nameof(reservationId), "res-0001");
        var reservation = store.GetReservation(reservationId);
        var operation = $"cancel_reservation|{reservation.Id}";

        if (reservation.Status == ReservationStatus.Cancelled)
        {
            return ToolResults.Success(new ReservationOutcome(
                OutcomeStatus.AlreadyCancelled,
                $"A reserva {reservation.Id} já estava cancelada. Nada foi alterado.",
                ToView(reservation)));
        }

        if (string.IsNullOrWhiteSpace(confirmationToken))
        {
            var issued = confirmations.Issue(operation);
            var view = ToView(reservation);
            return ToolResults.Success(new ConfirmationRequired(
                OutcomeStatus.ConfirmationRequired,
                $"Cancelar a reserva {view.Id} de \"{view.BookTitle}\" do leitor {view.ReaderId}. " +
                $"O exemplar {view.CopyId} volta a ficar disponível para outras pessoas.",
                issued.Token,
                issued.ExpiresAt,
                "Nada foi cancelado ainda. Mostre a prévia ao usuário; se ele concordar, chame cancel_reservation " +
                "com o mesmo reservationId e este confirmationToken."));
        }

        confirmations.Redeem(confirmationToken, operation);
        var cancelled = store.CancelReservation(reservation.Id);
        return ToolResults.Success(new ReservationOutcome(
            OutcomeStatus.Cancelled,
            $"Reserva {cancelled.Id} cancelada.",
            ToView(cancelled)));
    }

    private ReservationView ToView(Reservation r) => new(
        r.Id, r.ReaderId, r.BookId, store.GetBook(r.BookId).Title, r.CopyId, r.Status, r.CreatedAt, r.PickupBy, r.CancelledAt);

    private static string FormatDate(DateTimeOffset value) =>
        value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
