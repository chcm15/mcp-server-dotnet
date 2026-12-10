using CommunityLibrary.McpServer.Domain;

namespace CommunityLibrary.McpServer.Tools;

// Shapes returned to the model. Kept separate from the domain records so the
// tool contract only changes on purpose.

public sealed record BookSummary(
    string Id,
    string Title,
    string Subject,
    Audience Audience,
    int Year,
    int AvailableCopies,
    string Synopsis,
    bool SynopsisTruncated);

public sealed record SearchBooksResult(
    IReadOnlyList<BookSummary> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages,
    bool HasMore,
    int? NextPage,
    IReadOnlyList<string> Notes);

public sealed record BookDetails(
    string Id,
    string Title,
    string Subject,
    Audience Audience,
    int Year,
    int Pages,
    string Synopsis,
    bool SynopsisTruncated,
    int AvailableCopies,
    IReadOnlyList<BookCopy> Copies,
    IReadOnlyList<string> Notes);

public sealed record ReservationView(
    string Id,
    string ReaderId,
    string BookId,
    string BookTitle,
    string CopyId,
    ReservationStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset PickupBy,
    DateTimeOffset? CancelledAt);

public sealed record ReaderReservationsResult(
    string ReaderId,
    IReadOnlyList<ReservationView> Items,
    int TotalItems,
    bool Truncated,
    IReadOnlyList<string> Notes);

/// <summary>First step of a two-step action: nothing changed yet.</summary>
public sealed record ConfirmationRequired(
    string Status,
    string Preview,
    string ConfirmationToken,
    DateTimeOffset ExpiresAt,
    string NextStep);

public sealed record ReservationOutcome(string Status, string Message, ReservationView Reservation);

public static class OutcomeStatus
{
    public const string ConfirmationRequired = "confirmacao_necessaria";
    public const string Created = "criada";
    public const string AlreadyCreated = "ja_existia";
    public const string Cancelled = "cancelada";
    public const string AlreadyCancelled = "ja_cancelada";
}
