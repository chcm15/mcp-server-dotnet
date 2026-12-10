using System.Diagnostics;
using CommunityLibrary.McpServer.Domain;
using CommunityLibrary.McpServer.Tools;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// Practice 4: every call has a timeout, and creating a reservation is idempotent through
/// an idempotency key chosen by the client.
/// </summary>
public sealed class IdempotencyAndTimeoutTests
{
    [Fact]
    public async Task Retrying_with_the_same_key_returns_the_same_reservation()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        var first = await CreateConfirmedAsync(harness, "leitor-001", "livro-003", "tentativa-0000001");

        // A retry after a lost response: same arguments, same (already used) token.
        var retry = await harness.CallOkAsync("create_reservation", new
        {
            readerId = "leitor-001",
            bookId = "livro-003",
            idempotencyKey = "tentativa-0000001",
            confirmationToken = first.Token,
        });

        Assert.Equal(OutcomeStatus.AlreadyCreated, retry.GetProperty("status").GetString());
        Assert.Equal(first.ReservationId, retry.GetProperty("reservation").GetProperty("id").GetString());

        var list = await harness.CallOkAsync("list_reader_reservations", new { readerId = "leitor-001" });
        Assert.Equal(1, list.GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task Same_key_with_other_arguments_is_a_conflict()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();
        await CreateConfirmedAsync(harness, "leitor-001", "livro-003", "tentativa-0000002");

        var error = await harness.CallErrorAsync("create_reservation",
            new { readerId = "leitor-001", bookId = "livro-009", idempotencyKey = "tentativa-0000002" });

        Assert.Equal(ErrorCodes.IdempotencyKeyConflict, error.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("curta")]
    [InlineData("tem espaço no meio")]
    [InlineData("")]
    public async Task Malformed_idempotency_key_is_rejected(string idempotencyKey)
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("create_reservation",
            new { readerId = "leitor-001", bookId = "livro-003", idempotencyKey });

        Assert.Equal(ErrorCodes.InvalidArgument, error.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Slow_call_is_cut_by_the_timeout_and_the_server_keeps_answering()
    {
        await using var harness = await LibraryMcpHarness.StartAsync(o =>
        {
            o.ToolTimeout = TimeSpan.FromMilliseconds(200);
            o.SimulatedSearchLatency = TimeSpan.FromSeconds(30);
        });

        var watch = Stopwatch.StartNew();
        var error = await harness.CallErrorAsync("search_books", new { query = "horta" });
        watch.Stop();

        Assert.Equal(ErrorCodes.Timeout, error.GetProperty("error").GetString());
        Assert.Contains("search_books", error.GetProperty("message").GetString());
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");

        // Tools without the simulated latency still work in the same session.
        await harness.CallOkAsync("get_book", new { bookId = "livro-001" });
    }

    private static async Task<(string Token, string ReservationId)> CreateConfirmedAsync(
        LibraryMcpHarness harness, string readerId, string bookId, string idempotencyKey)
    {
        var preview = await harness.CallOkAsync("create_reservation", new { readerId, bookId, idempotencyKey });
        var token = preview.GetProperty("confirmationToken").GetString()!;
        var created = await harness.CallOkAsync("create_reservation",
            new { readerId, bookId, idempotencyKey, confirmationToken = token });
        Assert.Equal(OutcomeStatus.Created, created.GetProperty("status").GetString());
        return (token, created.GetProperty("reservation").GetProperty("id").GetString()!);
    }
}
