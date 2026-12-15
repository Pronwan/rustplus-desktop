using System;
using System.Reflection;
using System.Linq;
using System.Text.RegularExpressions;
using RustPlusDesk.Models;

namespace RustPlusDesk.Services;

public sealed class RustPlusConnectionException(ConnectionFailureKind kind, string message) : Exception(message)
{
    public ConnectionFailureKind Kind { get; } = kind;

    public static ConnectionFailureKind Classify(Exception error)
    {
        if (error is RustPlusConnectionException connection) return connection.Kind;
        if (error is TargetInvocationException { InnerException: { } inner }) return Classify(inner);
        if (error is AggregateException aggregate) return aggregate.Flatten().InnerExceptions.Select(Classify).Max();
        if (RustPlusClientReal.IsAccessDeniedError(error)) return ConnectionFailureKind.RePairRequired;
        return ConnectionFailureKind.Unavailable;
    }

    /// <summary>Facepunch refused the socket outright: 423 Locked or 429 Too Many Requests.</summary>
    internal static bool IsRefusal(Exception error) => HasStatus(error, @"(?<!\d)(423|429)(?!\d)");

    internal static bool IsLoginRejection(Exception error) => HasStatus(error, @"(?<!\d)(401|403)(?!\d)");

    // Only the messages of the error and its inner errors: the full text also holds the stack trace, where a line
    // number such as ":line 423" would read as a status code.
    private static bool HasStatus(Exception error, string pattern) =>
        Messages(error).Any(message => Regex.IsMatch(message, pattern));

    private static System.Collections.Generic.IEnumerable<string> Messages(Exception? error)
    {
        if (error == null) yield break;
        yield return error.Message;
        var inner = error is AggregateException aggregate ? aggregate.InnerExceptions : (System.Collections.Generic.IEnumerable<Exception>)new[] { error.InnerException! };
        foreach (var child in inner.Where(e => e != null))
            foreach (var message in Messages(child))
                yield return message;
    }

    internal static ConnectionFailureKind FromServerError(string code) => code.Trim().ToLowerInvariant() switch
    {
        "not_found" => ConnectionFailureKind.RePairRequired,
        "unhandled" => ConnectionFailureKind.Unsupported,
        "timed_out" or "timeout" or "connection_error" => ConnectionFailureKind.Unavailable,
        _ => ConnectionFailureKind.ServerError
    };

    internal static Guid RequireCompanionCredentials(string? serverId, string? authToken)
    {
        if (!Guid.TryParse(serverId, out var id) || id == Guid.Empty)
            throw new RustPlusConnectionException(ConnectionFailureKind.MissingCompanionId, "Server pairing has no companion ID.");
        if (string.IsNullOrWhiteSpace(authToken))
            throw new RustPlusConnectionException(ConnectionFailureKind.SignInRequired, "Rust+ companion login is missing.");
        return id;
    }

    public static bool CanRetry(ConnectionFailureKind? kind) =>
        kind is ConnectionFailureKind.Unavailable or ConnectionFailureKind.ServerError;

    internal static async System.Threading.Tasks.Task<bool> RetryAsync(
        Func<System.Threading.Tasks.Task<bool>> attempt, Func<bool> isCurrent,
        Func<ConnectionFailureKind?> failure, Func<int, System.Threading.Tasks.Task> wait, int tries = 3)
    {
        for (int index = 0; index < tries && isCurrent(); index++)
        {
            if (index > 0)
            {
                await wait(index * 1000);
                if (!isCurrent()) return false;
            }
            if (await attempt()) return true;
            if (!CanRetry(failure())) return false;
        }
        return false;
    }
}
