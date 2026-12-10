using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace CommunityLibrary.McpServer.Domain;

/// <summary>
/// In-memory catalog and reservations. Every read and write goes through one lock and
/// returns immutable records, so callers always see a consistent snapshot.
/// </summary>
public sealed class LibraryStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Book> _books;
    private readonly Dictionary<string, Reader> _readers;
    private readonly Dictionary<string, Reservation> _reservations;
    private readonly Dictionary<string, IdempotencyEntry> _idempotencyKeys = new(StringComparer.Ordinal);
    private readonly TimeProvider _time;
    private readonly LibraryServerOptions _options;
    private int _lastReservationNumber;

    public LibraryStore(LibrarySeed seed, TimeProvider time, IOptions<LibraryServerOptions> options)
    {
        _books = seed.Books.ToDictionary(b => b.Id, StringComparer.OrdinalIgnoreCase);
        _readers = seed.Readers.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        _reservations = seed.Reservations.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);
        _lastReservationNumber = seed.Reservations
            .Select(r => int.TryParse(r.Id.AsSpan(r.Id.LastIndexOf('-') + 1), out var n) ? n : 0)
            .DefaultIfEmpty(0)
            .Max();
        _time = time;
        _options = options.Value;
    }

    public static LibrarySeed LoadEmbeddedSeed()
    {
        using var stream = typeof(LibraryStore).Assembly.GetManifestResourceStream("library-seed.json")
            ?? throw new InvalidOperationException("Embedded resource 'library-seed.json' not found.");
        return JsonSerializer.Deserialize<LibrarySeed>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Seed file is empty.");
    }

    public async Task<IReadOnlyList<Book>> SearchBooksAsync(BookQuery query, CancellationToken cancellationToken)
    {
        if (_options.SimulatedSearchLatency > TimeSpan.Zero)
        {
            // Stands in for a slow database or remote catalog.
            await Task.Delay(_options.SimulatedSearchLatency, cancellationToken);
        }

        var text = Fold(query.Text);
        var subject = Fold(query.Subject)?.Replace(' ', '_');

        lock (_gate)
        {
            return [.. _books.Values
                .Where(b => text is null || Fold($"{b.Title} {b.Subject} {TextTrimmer.StripHtml(b.Synopsis)}")!.Contains(text, StringComparison.Ordinal))
                .Where(b => subject is null || Fold(b.Subject) == subject)
                .Where(b => query.Audience is null || b.Audience == query.Audience)
                .Where(b => !query.OnlyAvailable || b.AvailableCopies > 0)
                .OrderBy(b => b.Title, StringComparer.InvariantCultureIgnoreCase)];
        }
    }

    public IReadOnlyList<string> GetSubjects()
    {
        lock (_gate)
        {
            return [.. _books.Values.Select(b => b.Subject).Distinct().Order(StringComparer.Ordinal)];
        }
    }

    public Book GetBook(string bookId)
    {
        lock (_gate)
        {
            return FindBook(bookId);
        }
    }

    public IReadOnlyList<Reservation> GetReservationsForReader(string readerId)
    {
        lock (_gate)
        {
            var reader = FindReader(readerId);
            return [.. _reservations.Values
                .Where(r => r.ReaderId.Equals(reader.Id, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(r => r.CreatedAt)];
        }
    }

    public Reservation GetReservation(string reservationId)
    {
        lock (_gate)
        {
            return FindReservation(reservationId);
        }
    }

    /// <summary>Checks every business rule without changing anything. Used to build the preview.</summary>
    public ReservationPlan PlanReservation(string readerId, string bookId)
    {
        lock (_gate)
        {
            return CheckReservationRules(readerId, bookId);
        }
    }

    /// <summary>
    /// Returns the reservation already created with this idempotency key, or null when the key is new.
    /// Throws when the key was used for a different reader or book.
    /// </summary>
    public Reservation? FindByIdempotencyKey(string idempotencyKey, string readerId, string bookId)
    {
        lock (_gate)
        {
            return FindReplay(idempotencyKey, readerId, bookId);
        }
    }

    public ReservationCreation CreateReservation(string readerId, string bookId, string idempotencyKey)
    {
        lock (_gate)
        {
            // Checked again inside the same lock as the write, so two concurrent calls with
            // the same key can never create two reservations.
            if (FindReplay(idempotencyKey, readerId, bookId) is { } existing)
            {
                return new ReservationCreation(existing, Replayed: true);
            }

            var plan = CheckReservationRules(readerId, bookId);
            var reservation = new Reservation(
                Id: $"res-{++_lastReservationNumber:D4}",
                ReaderId: plan.Reader.Id,
                BookId: plan.Book.Id,
                CopyId: plan.CopyId,
                Status: ReservationStatus.Active,
                CreatedAt: _time.GetUtcNow(),
                PickupBy: plan.PickupBy);

            _reservations.Add(reservation.Id, reservation);
            _books[plan.Book.Id] = plan.Book.WithCopyStatus(plan.CopyId, CopyStatus.Reserved);
            _idempotencyKeys.Add(idempotencyKey, new IdempotencyEntry(plan.Reader.Id, plan.Book.Id, reservation.Id));
            return new ReservationCreation(reservation, Replayed: false);
        }
    }

    /// <summary>Cancels an active reservation. Cancelling an already cancelled one changes nothing.</summary>
    public Reservation CancelReservation(string reservationId)
    {
        lock (_gate)
        {
            var reservation = FindReservation(reservationId);
            if (reservation.Status == ReservationStatus.Cancelled)
            {
                return reservation;
            }

            var cancelled = reservation with { Status = ReservationStatus.Cancelled, CancelledAt = _time.GetUtcNow() };
            _reservations[reservation.Id] = cancelled;
            var book = _books[reservation.BookId];
            _books[book.Id] = book.WithCopyStatus(reservation.CopyId, CopyStatus.Available);
            return cancelled;
        }
    }

    private ReservationPlan CheckReservationRules(string readerId, string bookId)
    {
        var reader = FindReader(readerId);
        if (reader.Status == ReaderStatus.Suspended)
        {
            throw new LibraryException(
                ErrorCodes.ReaderSuspended,
                $"O leitor {reader.Id} está com o cadastro suspenso e não pode fazer reservas.",
                "Explique ao usuário que ele precisa regularizar o cadastro no balcão. Não tente reservar em nome de outro leitor.");
        }

        var book = FindBook(bookId);
        var active = _reservations.Values
            .Where(r => r.ReaderId == reader.Id && r.Status == ReservationStatus.Active)
            .ToList();

        if (active.Any(r => r.BookId == book.Id))
        {
            throw new LibraryException(
                ErrorCodes.DuplicateReservation,
                $"O leitor {reader.Id} já tem uma reserva ativa para \"{book.Title}\".",
                "Use list_reader_reservations para mostrar a reserva existente ao usuário.");
        }

        if (active.Count >= LibraryRules.MaxActiveReservationsPerReader)
        {
            throw new LibraryException(
                ErrorCodes.ReservationLimitReached,
                $"O leitor {reader.Id} já tem {active.Count} reservas ativas, o máximo permitido.",
                "Pergunte ao usuário se ele quer cancelar uma reserva com cancel_reservation antes de criar outra.");
        }

        var copy = book.Copies.FirstOrDefault(c => c.Status == CopyStatus.Available)
            ?? throw new LibraryException(
                ErrorCodes.NoCopyAvailable,
                $"Nenhum exemplar de \"{book.Title}\" está disponível agora.",
                "Use search_books com onlyAvailable=true para sugerir alternativas parecidas.");

        return new ReservationPlan(reader, book, copy.Id, _time.GetUtcNow().AddDays(LibraryRules.PickupWindowDays));
    }

    private Reservation? FindReplay(string idempotencyKey, string readerId, string bookId)
    {
        if (!_idempotencyKeys.TryGetValue(idempotencyKey, out var entry))
        {
            return null;
        }

        if (!entry.ReaderId.Equals(readerId, StringComparison.OrdinalIgnoreCase)
            || !entry.BookId.Equals(bookId, StringComparison.OrdinalIgnoreCase))
        {
            throw new LibraryException(
                ErrorCodes.IdempotencyKeyConflict,
                $"A idempotencyKey '{idempotencyKey}' já foi usada para outra reserva ({entry.ReservationId}).",
                "Gere uma idempotencyKey nova para cada intenção de reserva diferente.");
        }

        return _reservations[entry.ReservationId];
    }

    private Book FindBook(string bookId) =>
        _books.GetValueOrDefault(bookId) ?? throw new LibraryException(
            ErrorCodes.BookNotFound,
            $"Livro '{bookId}' não encontrado.",
            "Use search_books para descobrir o id correto (formato 'livro-001').");

    private Reader FindReader(string readerId) =>
        _readers.GetValueOrDefault(readerId) ?? throw new LibraryException(
            ErrorCodes.ReaderNotFound,
            $"Leitor '{readerId}' não encontrado.",
            "Confira o id com o usuário (formato 'leitor-001').");

    private Reservation FindReservation(string reservationId) =>
        _reservations.GetValueOrDefault(reservationId) ?? throw new LibraryException(
            ErrorCodes.ReservationNotFound,
            $"Reserva '{reservationId}' não encontrada.",
            "Use list_reader_reservations para ver os ids das reservas do leitor.");

    /// <summary>Lower-case and accent-free version of the text, so "agua" finds "Água".</summary>
    private static string? Fold(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var decomposed = value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    private sealed record IdempotencyEntry(string ReaderId, string BookId, string ReservationId);
}
