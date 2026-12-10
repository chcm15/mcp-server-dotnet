using CommunityLibrary.McpServer.Domain;
using ModelContextProtocol;

namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// Practice 1: business and validation failures come back as tool results with isError and a
/// message the model can act on. The session stays usable afterwards.
/// </summary>
public sealed class ErrorHandlingTests
{
    [Fact]
    public async Task Unknown_book_returns_tool_error_with_hint()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("get_book", new { bookId = "livro-999" });

        Assert.Equal(ErrorCodes.BookNotFound, error.GetProperty("error").GetString());
        Assert.Contains("livro-999", error.GetProperty("message").GetString());
        Assert.Contains("search_books", error.GetProperty("howToFix").GetString());
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 0)]
    [InlineData(1, 50)]
    public async Task Out_of_range_paging_returns_validation_error(int page, int pageSize)
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("search_books", new { page, pageSize });

        Assert.Equal(ErrorCodes.InvalidArgument, error.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Page_after_the_last_one_explains_the_valid_range()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("search_books", new { subject = "jardinagem", page = 9 });

        Assert.Equal(ErrorCodes.PageOutOfRange, error.GetProperty("error").GetString());
        Assert.Contains("1 página", error.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Missing_required_argument_returns_tool_error_naming_it()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("get_book", new { });

        Assert.Equal(ErrorCodes.InvalidArgument, error.GetProperty("error").GetString());
        Assert.Contains("bookId", error.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Invalid_enum_value_returns_tool_error()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("search_books", new { audience = "idosos" });

        Assert.Equal(ErrorCodes.InvalidArgument, error.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("leitor-003", "livro-003", ErrorCodes.ReaderSuspended)]
    [InlineData("leitor-004", "livro-003", ErrorCodes.ReservationLimitReached)]
    [InlineData("leitor-002", "livro-012", ErrorCodes.DuplicateReservation)]
    [InlineData("leitor-001", "livro-002", ErrorCodes.NoCopyAvailable)]
    [InlineData("leitor-404", "livro-003", ErrorCodes.ReaderNotFound)]
    public async Task Business_rules_are_reported_as_tool_errors(string readerId, string bookId, string expectedCode)
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var error = await harness.CallErrorAsync("create_reservation",
            new { readerId, bookId, idempotencyKey = "regra-0000001" });

        Assert.Equal(expectedCode, error.GetProperty("error").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("howToFix").GetString()));
    }

    [Fact]
    public async Task Session_keeps_working_after_errors()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        await harness.CallErrorAsync("get_book", new { bookId = "nao-existe" });
        await harness.CallErrorAsync("search_books", new { pageSize = 999 });

        var book = await harness.CallOkAsync("get_book", new { bookId = "livro-001" });
        Assert.Equal("Horta em Pequenos Espaços", book.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Unknown_tool_is_a_protocol_error_and_does_not_break_the_session()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        await Assert.ThrowsAnyAsync<McpException>(() => harness.CallAsync("delete_everything"));

        await harness.CallOkAsync("search_books");
    }
}
