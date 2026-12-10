using System.Text.Json;
using CommunityLibrary.McpServer.Domain;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CommunityLibrary.McpServer.Tools;

/// <summary>
/// Call-tool filter applied to every tool. It enforces the per-call timeout and turns failures
/// into tool results with <c>isError: true</c>, so the model gets a useful message and the
/// session keeps going.
/// </summary>
public static class ToolCallGuard
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            var services = context.Services ?? throw new InvalidOperationException("Request services are not available.");
            var options = services.GetRequiredService<IOptions<LibraryServerOptions>>().Value;
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ToolCallGuard));
            var toolName = context.Params?.Name ?? "?";

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.ToolTimeout);

            try
            {
                return await next(context, timeout.Token);
            }
            catch (LibraryException ex)
            {
                logger.LogInformation("Tool {Tool} returned business error {Code}", toolName, ex.Code);
                return ToolResults.Error(ex.Code, ex.Message, ex.HowToFix);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("Tool {Tool} exceeded the {Timeout} timeout", toolName, options.ToolTimeout);
                return ToolResults.Error(
                    ErrorCodes.Timeout,
                    $"A ferramenta {toolName} passou do limite de {options.ToolTimeout.TotalSeconds:0.#} s e foi interrompida.",
                    "Tente de novo com filtros mais específicos ou uma página menor. Para criar reservas, repita com a mesma idempotencyKey: isso nunca duplica a reserva.");
            }
            catch (Exception ex) when (ex is ArgumentException { ParamName: "arguments" } or JsonException)
            {
                // Raised by the SDK while binding arguments (missing required value, wrong type or enum value).
                logger.LogInformation("Tool {Tool} received invalid arguments: {Message}", toolName, ex.Message);
                return ToolResults.Error(
                    ErrorCodes.InvalidArgument,
                    $"Argumentos inválidos para {toolName}: {ex.Message}",
                    "Confira o inputSchema da ferramenta e envie os campos obrigatórios com os tipos corretos.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not McpProtocolException)
            {
                logger.LogError(ex, "Unexpected failure in tool {Tool}", toolName);
                return ToolResults.Error(
                    ErrorCodes.Internal,
                    $"Erro interno inesperado em {toolName}. Os detalhes ficaram no log do servidor.",
                    "Não repita a chamada em seguida. Avise o usuário que a operação falhou.");
            }
        };
}
