using System.Text.Json.Serialization;

namespace CommunityLibrary.McpServer.Domain;

// Enum members are English identifiers; their JSON values are the Portuguese terms
// used in the seed data and shown to the model.

[JsonConverter(typeof(JsonStringEnumConverter<Audience>))]
public enum Audience
{
    [JsonStringEnumMemberName("infantil")] Children,
    [JsonStringEnumMemberName("juvenil")] YoungAdult,
    [JsonStringEnumMemberName("adulto")] Adult,
}

[JsonConverter(typeof(JsonStringEnumConverter<CopyStatus>))]
public enum CopyStatus
{
    [JsonStringEnumMemberName("disponivel")] Available,
    [JsonStringEnumMemberName("emprestado")] OnLoan,
    [JsonStringEnumMemberName("reservado")] Reserved,
    [JsonStringEnumMemberName("em_reparo")] InRepair,
}

[JsonConverter(typeof(JsonStringEnumConverter<ReaderStatus>))]
public enum ReaderStatus
{
    [JsonStringEnumMemberName("ativo")] Active,
    [JsonStringEnumMemberName("suspenso")] Suspended,
}

[JsonConverter(typeof(JsonStringEnumConverter<ReservationStatus>))]
public enum ReservationStatus
{
    [JsonStringEnumMemberName("ativa")] Active,
    [JsonStringEnumMemberName("cancelada")] Cancelled,
}

public sealed record BookCopy(string Id, CopyStatus Status);

public sealed record Book(
    string Id,
    string Title,
    string Subject,
    Audience Audience,
    int Year,
    int Pages,
    string Synopsis,
    IReadOnlyList<BookCopy> Copies)
{
    public int AvailableCopies => Copies.Count(c => c.Status == CopyStatus.Available);

    public Book WithCopyStatus(string copyId, CopyStatus status) => this with
    {
        Copies = [.. Copies.Select(c => c.Id == copyId ? c with { Status = status } : c)],
    };
}

public sealed record Reader(string Id, ReaderStatus Status);

public sealed record Reservation(
    string Id,
    string ReaderId,
    string BookId,
    string CopyId,
    ReservationStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset PickupBy,
    DateTimeOffset? CancelledAt = null);

public sealed record LibrarySeed(
    IReadOnlyList<Reader> Readers,
    IReadOnlyList<Book> Books,
    IReadOnlyList<Reservation> Reservations);

public sealed record BookQuery(string? Text, string? Subject, Audience? Audience, bool OnlyAvailable);

public sealed record ReservationPlan(Reader Reader, Book Book, string CopyId, DateTimeOffset PickupBy);

public sealed record ReservationCreation(Reservation Reservation, bool Replayed);
