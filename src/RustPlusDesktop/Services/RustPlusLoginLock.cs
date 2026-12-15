using System;

namespace RustPlusDesk.Services;

/// <summary>
/// Remembers that Facepunch answered HTTP 423 (Locked) for this Rust+ login: while it does, every new
/// socket opens and then hears nothing, so reconnecting only adds traffic. Names no RustPlus.Auth type.
/// </summary>
internal static class RustPlusLoginLock
{
    /// <summary>How long one 423 holds back automatic reconnects.</summary>
    private static readonly TimeSpan HoldFor = TimeSpan.FromMinutes(30);

    private static DateTime _lockedAtUtc = DateTime.MinValue;

    /// <summary>Whether Facepunch reported the login locked within the last 30 minutes.</summary>
    public static bool IsLocked => DateTime.UtcNow - _lockedAtUtc < HoldFor;

    /// <summary>Records the answer to a Facepunch call; a 423 in <paramref name="message"/> locks.</summary>
    /// <returns>Whether the message reported the login locked.</returns>
    public static bool Observe(string? message)
    {
        if (message == null || !message.Contains("423", StringComparison.Ordinal)
            || !message.Contains("Locked", StringComparison.OrdinalIgnoreCase)) return false;
        _lockedAtUtc = DateTime.UtcNow;
        return true;
    }

    /// <summary>Facepunch accepted the login again (a valid token check, or a manual connect).</summary>
    public static void Clear() => _lockedAtUtc = DateTime.MinValue;
}
