namespace CommunityLibrary.McpServer.Tests;

/// <summary>
/// Practice 2: results are trimmed before they reach the model. Item limit per page, character
/// limit per field, no HTML, and an explicit note on what was cut and how to get more.
/// </summary>
public sealed class ResultTrimmingTests
{
    [Fact]
    public async Task Search_returns_one_page_and_says_how_to_get_the_next()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var result = await harness.CallOkAsync("search_books", new { pageSize = 5 });

        Assert.Equal(5, result.GetProperty("items").GetArrayLength());
        Assert.Equal(18, result.GetProperty("totalItems").GetInt32());
        Assert.Equal(4, result.GetProperty("totalPages").GetInt32());
        Assert.True(result.GetProperty("hasMore").GetBoolean());
        Assert.Equal(2, result.GetProperty("nextPage").GetInt32());
        Assert.Contains(result.GetProperty("notes").EnumerateArray(), n => n.GetString()!.Contains("page=2"));
    }

    [Fact]
    public async Task Last_page_has_no_next_page()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var result = await harness.CallOkAsync("search_books", new { pageSize = 5, page = 4 });

        Assert.Equal(3, result.GetProperty("items").GetArrayLength());
        Assert.False(result.GetProperty("hasMore").GetBoolean());
        Assert.False(result.TryGetProperty("nextPage", out _));
    }

    [Fact]
    public async Task Search_synopses_are_cut_and_flagged()
    {
        await using var harness = await LibraryMcpHarness.StartAsync(o => o.SearchSynopsisMaxChars = 160);

        var result = await harness.CallOkAsync("search_books", new { query = "bairro imaginario" });
        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        var synopsis = item.GetProperty("synopsis").GetString()!;

        Assert.True(item.GetProperty("synopsisTruncated").GetBoolean());
        Assert.True(synopsis.Length <= 160, $"length {synopsis.Length}");
        Assert.EndsWith(TextTrimmer.Ellipsis, synopsis);
        Assert.Contains(result.GetProperty("notes").EnumerateArray(), n => n.GetString()!.Contains("get_book"));
    }

    [Fact]
    public async Task Html_and_scripts_never_reach_the_model()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var book = await harness.CallOkAsync("get_book", new { bookId = "livro-009" });
        var synopsis = book.GetProperty("synopsis").GetString()!;

        Assert.DoesNotContain("<", synopsis);
        Assert.DoesNotContain("alert", synopsis);
        Assert.StartsWith("Doze experiências seguras", synopsis);
    }

    [Fact]
    public async Task Html_entities_are_decoded()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var book = await harness.CallOkAsync("get_book", new { bookId = "livro-006" });

        Assert.StartsWith("Doces & salgados", book.GetProperty("synopsis").GetString());
    }

    [Fact]
    public async Task Details_also_respect_a_field_limit()
    {
        await using var harness = await LibraryMcpHarness.StartAsync(o => o.DetailSynopsisMaxChars = 300);

        var book = await harness.CallOkAsync("get_book", new { bookId = "livro-007" });

        Assert.True(book.GetProperty("synopsisTruncated").GetBoolean());
        Assert.True(book.GetProperty("synopsis").GetString()!.Length <= 300);
        Assert.Single(book.GetProperty("notes").EnumerateArray());
    }

    [Fact]
    public async Task Empty_search_lists_existing_subjects()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var result = await harness.CallOkAsync("search_books", new { subject = "astrologia" });

        Assert.Equal(0, result.GetProperty("totalItems").GetInt32());
        Assert.Contains(result.GetProperty("notes").EnumerateArray(), n => n.GetString()!.Contains("jardinagem"));
    }

    [Fact]
    public async Task Search_ignores_accents_and_case()
    {
        await using var harness = await LibraryMcpHarness.StartAsync();

        var result = await harness.CallOkAsync("search_books", new { query = "AGUA" });

        Assert.Contains(result.GetProperty("items").EnumerateArray(), i => i.GetProperty("id").GetString() == "livro-009");
    }

    [Theory]
    [InlineData("<p>Um <b>texto</b></p><p>dois</p>", "Um texto dois")]
    [InlineData("<style>p { color: red }</style>limpo", "limpo")]
    [InlineData("A &lt;tag&gt; escrita", "A <tag> escrita")]
    [InlineData("  muitos\n\n espaços\t", "muitos espaços")]
    [InlineData(null, "")]
    public void StripHtml_keeps_only_readable_text(string? html, string expected) =>
        Assert.Equal(expected, TextTrimmer.StripHtml(html));

    [Fact]
    public void Truncate_prefers_word_boundaries_and_marks_the_cut()
    {
        var trimmed = TextTrimmer.Truncate("uma frase com várias palavras para cortar", 20);

        Assert.True(trimmed.Truncated);
        Assert.Equal("uma frase com…", trimmed.Text);
    }

    [Fact]
    public void Truncate_leaves_short_text_alone()
    {
        Assert.Equal(new TrimmedText("curto", false), TextTrimmer.Truncate("curto", 20));
    }
}
