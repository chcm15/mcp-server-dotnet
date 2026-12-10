using System.Text.RegularExpressions;
using CommunityLibrary.McpServer.Domain;

namespace CommunityLibrary.McpServer.Tools;

/// <summary>Argument checks shared by the tools. Failures become isError results with a fix hint.</summary>
internal static partial class Input
{
    public static string Required(string? value, string parameterName, string example)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new LibraryException(
                ErrorCodes.InvalidArgument,
                $"O parâmetro {parameterName} é obrigatório.",
                $"Informe {parameterName}, por exemplo '{example}'.");
        }

        return value.Trim();
    }

    public static string IdempotencyKey(string? value)
    {
        var key = value?.Trim() ?? string.Empty;
        if (!IdempotencyKeyFormat().IsMatch(key))
        {
            throw new LibraryException(
                ErrorCodes.InvalidArgument,
                "A idempotencyKey deve ter de 8 a 64 caracteres, só com letras, números, '-' ou '_'.",
                "Gere uma chave nova, por exemplo 'reserva-7f3a9c21', e reutilize a mesma chave se precisar repetir a chamada.");
        }

        return key;
    }

    public static void AtLeastOne(int value, string parameterName)
    {
        if (value < 1)
        {
            throw new LibraryException(
                ErrorCodes.InvalidArgument,
                $"O parâmetro {parameterName} começa em 1; recebi {value}.",
                $"Repita a chamada com {parameterName}=1 ou maior.");
        }
    }

    public static void InRange(int value, int min, int max, string parameterName)
    {
        if (value < min || value > max)
        {
            throw new LibraryException(
                ErrorCodes.InvalidArgument,
                $"O parâmetro {parameterName} deve ficar entre {min} e {max}; recebi {value}.",
                $"Repita a chamada com {parameterName} entre {min} e {max}.");
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{8,64}$")]
    private static partial Regex IdempotencyKeyFormat();
}
