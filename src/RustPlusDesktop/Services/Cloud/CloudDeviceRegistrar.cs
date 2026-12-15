using System;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RustPlusApi.Fcm.Registration.Steps;
using RustPlusDesk.Services.Auth;

namespace RustPlusDesk.Services.Cloud
{
    /// <summary>
    /// Registers the cloud's push device with Facepunch from this PC, when the cloud cannot.
    /// </summary>
    /// <remarks>
    /// Facepunch sends raid and oil rig alarms only to devices registered under the player's
    /// current login, and it refuses that registration from datacenter addresses. The cloud
    /// worker still makes its device and tries first; only when Facepunch turns it away does the
    /// platform hand the device's push token to this app. The app then sends the same single
    /// call it already sends for itself, from the player's own connection, and confirms it, so
    /// alarms reach the cloud again while the app is closed. When the cloud managed it alone,
    /// nothing is pending and this does nothing.
    ///
    /// Checked whenever the FCM config is synced (start, new login, Cloud 24/7 turned on), when
    /// the platform says a device is waiting, and every 15 minutes while the app runs.
    ///
    /// Facepunch also drops a registration quietly after a while: on 2026-12-14 the cloud's
    /// device was registered, received an oil rig alarm, and an hour later received nothing,
    /// under the same login. Registering it again brought the alarms straight back. Renewing on a
    /// timer sent Facepunch a registration every half hour from every running app, needed or not,
    /// so a registered device is renewed only on evidence: an alarm this app got and the cloud
    /// did not.
    /// </remarks>
    public static class CloudDeviceRegistrar
    {
        public sealed record Pending(string DeviceId, string PushToken);

        public enum Outcome { NothingPending, NoLogin, Registered, Refused, Stale, Failed, Busy }

        private static readonly TimeSpan CheckInterval = TimeSpan.FromMinutes(15);
        private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);

        /// <summary>How long the cloud gets to report an alarm before it counts as missed.</summary>
        private static readonly TimeSpan CloudReportDelay = TimeSpan.FromSeconds(60);

        /// <summary>At most one renewal this often: a cloud that is down misses every alarm.</summary>
        public static readonly TimeSpan RenewCooldown = TimeSpan.FromHours(1);

        /// <summary>Older alarms are a backlog delivered at start; the cloud had its own chance then.</summary>
        private static readonly TimeSpan MaxAlarmAge = TimeSpan.FromMinutes(10);

        private static DateTime s_lastRegisteredUtc = DateTime.MinValue;

        private static int s_started;
        private static int s_running;
        private static DateTime s_lastFailureUtc = DateTime.MinValue;
        private static Timer? s_timer;

        /// <summary>Start listening for hand-overs and checking now and then. Safe to call more than once.</summary>
        public static void Start()
        {
            if (Interlocked.Exchange(ref s_started, 1) == 1) return;

            RealtimeClient.Shared.EventReceived += (_, eventName, _) =>
            {
                if (eventName == "cloud_device_registration_needed")
                    _ = EnsureAsync(null, "platform asked", force: true);
            };

            s_timer = new Timer(_ => _ = EnsureAsync(null, "periodic check"), null, TimeSpan.FromMinutes(1), CheckInterval);
        }

        /// <summary>
        /// After a raid or oil rig alarm reached this app, ask the platform whether the cloud got
        /// it too, and register the cloud's device again only when it did not. The check is
        /// between this app and the platform; Facepunch hears nothing unless a renewal is needed.
        /// </summary>
        public static async Task<Outcome> CheckAfterAlarmAsync(DateTime sentAtUtc, string? title, string? message)
        {
            if (!CloudAuth.UsePlatform || !CloudAuth.IsAuthenticated) return Outcome.NothingPending;
            if (DateTime.UtcNow - sentAtUtc > MaxAlarmAge) return Outcome.NothingPending;
            if (DateTime.UtcNow - s_lastRegisteredUtc < RenewCooldown) return Outcome.Busy;

            // The cloud reports what it caught a moment later; give it that moment.
            await Task.Delay(CloudReportDelay).ConfigureAwait(false);
            if (DateTime.UtcNow - s_lastRegisteredUtc < RenewCooldown) return Outcome.Busy;
            if (Interlocked.Exchange(ref s_running, 1) == 1) return Outcome.Busy;

            const string reason = "the cloud missed an alarm";
            try
            {
                var outcome = await RenewCoreAsync(
                    fetchRegistered: async () =>
                    {
                        var (status, body) = await CloudApiClient.TryCallApiAsync("me/fcm/cloud-device/check", HttpMethod.Post,
                            payload: new { sent_at = sentAtUtc.ToString("o"), title, message }).ConfigureAwait(false);
                        if (status is < 200 or >= 300 || string.IsNullOrWhiteSpace(body)) return null;
                        return ParsePending(JObject.Parse(body!)["data"]?["renew"]);
                    },
                    readLoginToken: ReadLoginToken,
                    register: (token, device, ct) => new RustCompanionClient().RegisterAsync(token, device.PushToken, device.DeviceId, ct),
                    log: msg => SupabaseAuthManager.AppendLog($"[CloudDevice] {msg} ({reason})")).ConfigureAwait(false);

                if (outcome == Outcome.Registered) s_lastRegisteredUtc = DateTime.UtcNow;
                return outcome;
            }
            catch (Exception ex)
            {
                SupabaseAuthManager.AppendLog($"[CloudDevice] Renewing failed: {ex.Message} ({reason})");
                return Outcome.Failed;
            }
            finally
            {
                Interlocked.Exchange(ref s_running, 0);
            }
        }

        /// <summary>The renewal itself, without the platform or Facepunch, for tests.</summary>
        public static async Task<Outcome> RenewCoreAsync(
            Func<Task<Pending?>> fetchRegistered,
            Func<string?> readLoginToken,
            Func<string, Pending, CancellationToken, Task> register,
            Action<string> log,
            CancellationToken ct = default)
        {
            var device = await fetchRegistered().ConfigureAwait(false);
            if (device == null) return Outcome.NothingPending;

            var token = readLoginToken();
            if (string.IsNullOrWhiteSpace(token)) return Outcome.NoLogin;

            try
            {
                await register(token!, device, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                log($"Facepunch did not accept renewing the cloud's alarm device: {ex.Message}");
                return Outcome.Refused;
            }

            log("Renewed the cloud's alarm device with Facepunch.");
            return Outcome.Registered;
        }

        /// <summary>
        /// Register the cloud's device if the platform has one waiting. Pass the
        /// <c>cloud_device</c> the FCM sync already received to skip asking again.
        /// </summary>
        public static async Task<Outcome> EnsureAsync(JToken? cloudDevice, string reason, bool force = false)
        {
            if (!CloudAuth.UsePlatform || !CloudAuth.IsAuthenticated) return Outcome.NothingPending;
            if (!force && DateTime.UtcNow - s_lastFailureUtc < RetryAfterFailure) return Outcome.Busy;
            if (Interlocked.Exchange(ref s_running, 1) == 1) return Outcome.Busy;

            try
            {
                var outcome = await RunAsync(
                    fetchPending: async () =>
                    {
                        if (cloudDevice != null) return ParsePending(cloudDevice);
                        var body = await CloudApiClient.CallApiAsync("me/fcm", HttpMethod.Get).ConfigureAwait(false);
                        return ParsePending(JObject.Parse(body)["data"]?["cloud_device"]);
                    },
                    readLoginToken: ReadLoginToken,
                    register: (token, pending, ct) => new RustCompanionClient().RegisterAsync(token, pending.PushToken, pending.DeviceId, ct),
                    confirm: async (tokenHash, pending) =>
                    {
                        var (status, _) = await CloudApiClient.TryCallApiAsync("me/fcm/cloud-device", HttpMethod.Post,
                            payload: new { token_sha256 = tokenHash, push_token = pending.PushToken }).ConfigureAwait(false);
                        return status;
                    },
                    log: msg => SupabaseAuthManager.AppendLog($"[CloudDevice] {msg} ({reason})")).ConfigureAwait(false);

                s_lastFailureUtc = outcome is Outcome.Refused or Outcome.Failed ? DateTime.UtcNow : DateTime.MinValue;
                if (outcome == Outcome.Registered) s_lastRegisteredUtc = DateTime.UtcNow;
                return outcome;
            }
            catch (Exception ex)
            {
                s_lastFailureUtc = DateTime.UtcNow;
                SupabaseAuthManager.AppendLog($"[CloudDevice] Check failed: {ex.Message} ({reason})");
                return Outcome.Failed;
            }
            finally
            {
                Interlocked.Exchange(ref s_running, 0);
            }
        }

        /// <summary>The steps, with every outside call passed in so they can be tested.</summary>
        public static async Task<Outcome> RunAsync(
            Func<Task<Pending?>> fetchPending,
            Func<string?> readLoginToken,
            Func<string, Pending, CancellationToken, Task> register,
            Func<string, Pending, Task<int>> confirm,
            Action<string> log,
            CancellationToken ct = default)
        {
            var pending = await fetchPending().ConfigureAwait(false);
            if (pending == null) return Outcome.NothingPending;

            var token = readLoginToken();
            if (string.IsNullOrWhiteSpace(token))
            {
                log("The cloud's alarm device is waiting to be registered, but this app has no Rust+ login yet.");
                return Outcome.NoLogin;
            }

            try
            {
                await register(token!, pending, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                log($"Facepunch did not accept the cloud's alarm device from this PC either: {ex.Message}");
                RustPlusLoginLock.Observe(ex.Message);
                return Outcome.Refused;
            }

            var status = await confirm(TokenHash(token!), pending).ConfigureAwait(false);
            if (status is >= 200 and < 300)
            {
                log("Registered the cloud's alarm device with Facepunch from this PC. Alarms reach the cloud again while the app is closed.");
                return Outcome.Registered;
            }

            if (status == 409)
            {
                // The login or the device changed meanwhile; the next check registers that one.
                log("Registered the cloud's alarm device, but the login or device changed meanwhile. Will check again.");
                return Outcome.Stale;
            }

            log($"Registered the cloud's alarm device, but the platform did not record it (HTTP {status}).");
            return Outcome.Failed;
        }

        /// <summary>The platform's <c>cloud_device</c>, or null when nothing is waiting.</summary>
        public static Pending? ParsePending(JToken? cloudDevice)
        {
            if (cloudDevice is not JObject obj) return null;
            var deviceId = obj["device_id"]?.ToString();
            var pushToken = obj["push_token"]?.ToString();
            if (string.IsNullOrWhiteSpace(deviceId) || string.IsNullOrWhiteSpace(pushToken)) return null;
            return new Pending(deviceId!, pushToken!);
        }

        /// <summary>Names the login to the platform without sending it: lowercase hex SHA-256.</summary>
        public static string TokenHash(string token)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static string? ReadLoginToken()
        {
            try
            {
                var path = FcmSyncService.ConfigPath;
                if (!File.Exists(path)) return null;
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                return doc.RootElement.TryGetProperty("rustplus_auth_token", out var t) ? t.GetString() : null;
            }
            catch
            {
                return null;
            }
        }
    }
}
