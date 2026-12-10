using System.ComponentModel;
using CommunityLibrary.McpServer.Domain;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CommunityLibrary.McpServer.Tools;

[McpServerToolType]
public sealed class CatalogTools(LibraryStore store, IOptions<LibraryServerOptions> options)
{
    private readonly LibraryServerOptions _options = options.Value;

    [McpServerTool(Name = "search_books", Title = "Buscar livros no acervo",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Busca livros no acervo da biblioteca comunitária por texto, tema e faixa etária. " +
        "Devolve uma página de resultados com sinopses curtas e sem HTML. " +
        "Quando hasMore for true, chame de novo com os mesmos filtros e page=nextPage. " +
        "Use get_book para ver os detalhes de um livro.")]
    public async Task<CallToolResult> SearchBooks(
        [Description("Texto procurado no título, no tema e na sinopse. Ignora acentos e maiúsculas. Ex.: 'horta'.")]
        string? query = null,
        [Description("Tema exato, como 'jardinagem', 'culinaria', 'ciencias' ou 'literatura'. Omita para todos os temas.")]
        string? subject = null,
        [Description("Faixa etária do público. Omita para todas.")]
        Audience? audience = null,
        [Description("Se true, mostra só livros com pelo menos um exemplar disponível para reserva.")]
        bool onlyAvailable = false,
        [Description("Página desejada, começando em 1.")]
        int page = 1,
        [Description("Itens por página, de 1 a 10.")]
        int pageSize = 5,
        CancellationToken cancellationToken = default)
    {
        Input.AtLeastOne(page, nameof(page));
        Input.InRange(pageSize, 1, _options.MaxPageSize, nameof(pageSize));

        var matches = await store.SearchBooksAsync(new BookQuery(query, subject, audience, onlyAvailable), cancellationToken);
        var totalPages = (int)Math.Ceiling(matches.Count / (double)pageSize);

        if (matches.Count > 0 && page > totalPages)
        {
            throw new LibraryException(
                ErrorCodes.PageOutOfRange,
                $"A página {page} não existe; esta busca tem {totalPages} página(s).",
                $"Use page entre 1 e {totalPages}.");
        }

        var items = matches
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ToSummary)
            .ToList();

        var hasMore = page < totalPages;
        var notes = new List<string>();
        if (matches.Count == 0)
        {
            notes.Add($"Nenhum livro encontrado. Temas existentes: {string.Join(", ", store.GetSubjects())}.");
        }

        if (hasMore)
        {
            notes.Add($"Mostrando {items.Count} de {matches.Count} livros. Para ver mais, chame search_books com os mesmos filtros e page={page + 1}.");
        }

        if (items.Any(i => i.SynopsisTruncated))
        {
            notes.Add($"Sinopses cortadas em {_options.SearchSynopsisMaxChars} caracteres. Use get_book com o id para ler a sinopse completa.");
        }

        return ToolResults.Success(new SearchBooksResult(
            items, page, pageSize, matches.Count, totalPages, hasMore, hasMore ? page + 1 : null, notes));
    }

    [McpServerTool(Name = "get_book", Title = "Detalhar livro",
        ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Mostra os detalhes de um livro: sinopse sem HTML, ano, número de páginas e a situação de cada exemplar.")]
    public CallToolResult GetBook(
        [Description("Id do livro, como devolvido por search_books. Ex.: 'livro-001'.")]
        string bookId)
    {
        var book = store.GetBook(Input.Required(bookId, nameof(bookId), "livro-001"));
        var synopsis = TextTrimmer.Clean(book.Synopsis, _options.DetailSynopsisMaxChars);

        List<string> notes = synopsis.Truncated
            ? [$"Sinopse cortada em {_options.DetailSynopsisMaxChars} caracteres para economizar contexto."]
            : [];

        return ToolResults.Success(new BookDetails(
            book.Id, book.Title, book.Subject, book.Audience, book.Year, book.Pages,
            synopsis.Text, synopsis.Truncated, book.AvailableCopies, book.Copies, notes));
    }

    private BookSummary ToSummary(Book book)
    {
        var synopsis = TextTrimmer.Clean(book.Synopsis, _options.SearchSynopsisMaxChars);
        return new BookSummary(
            book.Id, book.Title, book.Subject, book.Audience, book.Year, book.AvailableCopies, synopsis.Text, synopsis.Truncated);
    }
}
