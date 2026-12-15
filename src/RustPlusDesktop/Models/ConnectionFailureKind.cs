namespace RustPlusDesk.Models;

public enum ConnectionFailureKind
{
    Unavailable,
    MissingCompanionId,
    ServerError,
    Unsupported,
    RePairRequired,
    SignInRequired,
    /// <summary>Windows Application Control blocked RustPlus.Auth.dll, so the login cannot be read.</summary>
    AuthBlocked,
    /// <summary>
    /// Facepunch opened the socket but never answered, or refused it with 423/429. That is how a restricted login
    /// looks (a server that is down gets an explicit connection_error instead), and reconnecting by itself is what
    /// gets accounts banned, so it is never retried automatically: only the Retry button tries again.
    /// </summary>
    Refused
}
