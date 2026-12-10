using CommunityLibrary.McpServer.Domain;
using CommunityLibrary.McpServer.Tools;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// Practice 3: tools that change data need a confirmation token returned by a previous preview
/// call. The token is single use, expires and only confirms the exact arguments of the preview.
/// </summary>
public sealed class ConfirmationTests
{
    private static object NewReservation(string? confirmationToken = null) =>
        new { readerId = "leitor-001", bookId = "livro-003", idempotencyKey = "pedido-0000001", confirmationToken };

    [Fact]
    public async Task First_call_only_previews_and_changes_nothing()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var preview = await harness.CallOkAsync("create_reservation", NewReservation());

        Assert.Equal(OutcomeStatus.ConfirmationRequired, preview.GetProperty("status").GetString());
        Assert.StartsWith("conf_", preview.GetProperty("confirmationToken").GetString());
        Assert.Contains("Compostagem Passo a Passo", preview.GetProperty("preview").GetString());

        var reservations = await harness.CallOkAsync("list_reader_reservations", new { readerId = "leitor-001" });
        Assert.Equal(0, reservations.GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task Second_call_with_the_token_creates_the_reservation()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var token = await PreviewTokenAsync(harness);

        var created = await harness.CallOkAsync("create_reservation", NewReservation(token));

        Assert.Equal(OutcomeStatus.Created, created.GetProperty("status").GetString());
        var reservation = created.GetProperty("reservation");
        Assert.Equal("res-0007", reservation.GetProperty("id").GetString());
        Assert.Equal("ativa", reservation.GetProperty("status").GetString());
        Assert.Equal(LibraryMcpHarness.StartTime.AddDays(LibraryRules.PickupWindowDays), reservation.GetProperty("pickupBy").GetDateTimeOffset());

        var book = await harness.CallOkAsync("get_book", new { bookId = "livro-003" });
        Assert.Equal(1, book.GetProperty("availableCopies").GetInt32());
    }

    [Fact]
    public async Task Made_up_token_is_rejected()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("create_reservation", NewReservation("conf_inventado"));

        Assert.Equal(ErrorCodes.ConfirmationTokenInvalid, error.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Token_for_other_arguments_is_rejected()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var token = await PreviewTokenAsync(harness);

        var error = await harness.CallErrorAsync("create_reservation",
            new { readerId = "leitor-001", bookId = "livro-009", idempotencyKey = "pedido-0000001", confirmationToken = token });

        Assert.Equal(ErrorCodes.ConfirmationTokenMismatch, error.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Expired_token_is_rejected()
    {
        await using var harness = await LibraryMcpHarness.StartAsync(o => o.ConfirmationTokenLifetime = TimeSpan.FromMinutes(5));
        var token = await PreviewTokenAsync(harness);

        harness.Time.Advance(TimeSpan.FromMinutes(6));
        var error = await harness.CallErrorAsync("create_reservation", NewReservation(token));

        Assert.Equal(ErrorCodes.ConfirmationTokenExpired, error.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Token_works_only_once()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var token = await PreviewTokenAsync(harness);
        await harness.CallOkAsync("create_reservation", NewReservation(token));

        // Same token, new idempotency key: the token is gone, so nothing is created.
        var error = await harness.CallErrorAsync("create_reservation",
            new { readerId = "leitor-001", bookId = "livro-003", idempotencyKey = "pedido-0000002", confirmationToken = token });

        Assert.Equal(ErrorCodes.ConfirmationTokenInvalid, error.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Cancel_also_requires_confirmation()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var preview = await harness.CallOkAsync("cancel_reservation", new { reservationId = "res-0001" });
        Assert.Equal(OutcomeStatus.ConfirmationRequired, preview.GetProperty("status").GetString());
        var stillActive = await harness.CallOkAsync("list_reader_reservations", new { readerId = "leitor-002" });
        Assert.Equal(2, stillActive.GetProperty("totalItems").GetInt32());

        var token = preview.GetProperty("confirmationToken").GetString();
        var cancelled = await harness.CallOkAsync("cancel_reservation", new { reservationId = "res-0001", confirmationToken = token });

        Assert.Equal(OutcomeStatus.Cancelled, cancelled.GetProperty("status").GetString());
        var book = await harness.CallOkAsync("get_book", new { bookId = "livro-005" });
        Assert.Equal(1, book.GetProperty("availableCopies").GetInt32());
    }

    [Fact]
    public async Task Cancelling_twice_changes_nothing()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var result = await harness.CallOkAsync("cancel_reservation", new { reservationId = "res-0003" });

        Assert.Equal(OutcomeStatus.AlreadyCancelled, result.GetProperty("status").GetString());
    }

    private static async Task<string> PreviewTokenAsync(LibraryMcpHarness harness)
    {
        var preview = await harness.CallOkAsync("create_reservation", NewReservation());
        return preview.GetProperty("confirmationToken").GetString()!;
    }
}
