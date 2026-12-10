using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace CommunityLibrary.McpServer.Domain;

public sealed record IssuedConfirmation(string Token, DateTimeOffset ExpiresAt);

/// <summary>
/// Two-step confirmation for tools that change data. A preview call issues a random token bound
/// to the exact operation; the confirming call must present it. Tokens expire and work only once.
/// </summary>
public sealed class ConfirmationTokenService(TimeProvider time, IOptions<LibraryServerOptions> options)
{
    private readonly ConcurrentDictionary<string, PendingConfirmation> _pending = new(StringComparer.Ordinal);

    /// <param name="operation">A fingerprint of the action and all its arguments.</param>
    public IssuedConfirmation Issue(string operation)
    {
        RemoveExpired();
        var token = "conf_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var expiresAt = time.GetUtcNow() + options.Value.ConfirmationTokenLifetime;
        _pending[token] = new PendingConfirmation(operation, expiresAt);
        return new IssuedConfirmation(token, expiresAt);
    }

    /// <summary>Consumes the token. Throws when it is unknown, already used, expired or issued for another operation.</summary>
    public void Redeem(string token, string operation)
    {
        if (!_pending.TryRemove(token.Trim(), out var pending))
        {
            throw new LibraryException(
                ErrorCodes.ConfirmationTokenInvalid,
                "O confirmationToken é desconhecido ou já foi usado.",
                "Chame a ferramenta de novo sem confirmationToken para gerar uma nova prévia e mostre-a ao usuário.");
        }

        if (time.GetUtcNow() >= pending.ExpiresAt)
        {
            throw new LibraryException(
                ErrorCodes.ConfirmationTokenExpired,
                "O confirmationToken expirou antes da confirmação.",
                "Gere uma nova prévia (chamada sem confirmationToken) e peça a confirmação do usuário outra vez.");
        }

        if (!string.Equals(pending.Operation, operation, StringComparison.OrdinalIgnoreCase))
        {
            throw new LibraryException(
                ErrorCodes.ConfirmationTokenMismatch,
                "O confirmationToken foi emitido para outra ação ou outros argumentos.",
                "Repita exatamente os argumentos da prévia ou gere uma nova prévia para os argumentos atuais.");
        }
    }

    private void RemoveExpired()
    {
        var now = time.GetUtcNow();
        foreach (var (token, pending) in _pending)
        {
            if (now >= pending.ExpiresAt)
            {
                _pending.TryRemove(token, out _);
            }
        }
    }

    private sealed record PendingConfirmation(string Operation, DateTimeOffset ExpiresAt);
}
