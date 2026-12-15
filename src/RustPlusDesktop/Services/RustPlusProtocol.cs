using System;
using System.Globalization;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RustPlusApi;

namespace RustPlusDesk.Services;

/// <summary>Timeouts, retries and the protocol version for Facepunch's companion socket.</summary>
internal static partial class RustPlusProtocol
{
    /// <summary>The protocol version (Unix milliseconds) sent until a current one has been read.</summary>
    public const long FallbackVersion = 1796442656035;

    /// <summary>How long a request waits for its answer.</summary>
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    /// <summary>How long opening the socket may take before the attempt counts as failed.</summary>
    public const int ConnectTimeoutSeconds = 5;
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(ConnectTimeoutSeconds);

    /// <summary>Opening the socket is tried this often, waiting 1 s, then 2 s, in between.</summary>
    public const int ConnectAttempts = 3;

    /// <summary>Socket options for a game connection.</summary>
    public static RustPlusSocketOptions SocketOptions() => new() { RequestTimeout = RequestTimeout };

    private const string VersionSource = "https://app.playrust.com/";
    private static readonly TimeSpan RefreshAfter = TimeSpan.FromHours(6);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly SemaphoreSlim FetchLock = new(1, 1);
    private static long _version = FallbackVersion;
    private static DateTime _fetchedAtUtc = DateTime.MinValue;

    /// <summary>The protocol version to send now.</summary>
    public static long Version => Interlocked.Read(ref _version);

    /// <summary>
    /// Gets the current protocol version, read at most every 6 hours; a failed read keeps the last value.
    /// Waits at most <paramref name="wait"/>, so a slow read never holds up a connect.
    /// </summary>
    public static async Task<long> GetVersionAsync(TimeSpan wait, CancellationToken ct = default)
    {
        if (DateTime.UtcNow - _fetchedAtUtc < RefreshAfter) return Version;
        var fetch = RefreshAsync();
        try
        {
            await fetch.WaitAsync(wait, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // Keep the current value for this connect; the read finishes in the background.
        }
        return Version;
    }

    private static async Task RefreshAsync()
    {
        await FetchLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (DateTime.UtcNow - _fetchedAtUtc < RefreshAfter) return;
            _fetchedAtUtc = DateTime.UtcNow;

            var html = await Http.GetStringAsync(VersionSource).ConfigureAwait(false);
            var script = FindAppScript(html);
            if (script == null) return;

            var js = await Http.GetStringAsync(new Uri(new Uri(VersionSource), script)).ConfigureAwait(false);
            var built = FindBuildTime(js);
            if (built != null) Interlocked.Exchange(ref _version, built.Value.ToUnixTimeMilliseconds());
        }
        catch
        {
            // Keep the last value.
        }
        finally
        {
            FetchLock.Release();
        }
    }

    /// <summary>The main script named in an index page, e.g. <c>/static/app.3815b061712ed99376ea.js</c>.</summary>
    internal static string? FindAppScript(string html)
    {
        var m = AppScript().Match(html);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>The latest ISO time in a script.</summary>
    internal static DateTimeOffset? FindBuildTime(string js)
    {
        DateTimeOffset? latest = null;
        foreach (Match m in BuildDate().Matches(js))
        {
            if (DateTimeOffset.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out var d) && (latest == null || d > latest))
                latest = d;
        }
        return latest;
    }

    [GeneratedRegex("""<script[^>]+src=["']([^"']*app\.[0-9a-f]+\.js)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex AppScript();

    [GeneratedRegex(""""(20\d\d-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z)"""")]
    private static partial Regex BuildDate();
}
