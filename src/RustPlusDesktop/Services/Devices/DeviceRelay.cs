using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using RustPlusDesk.Models;
using RustPlusDesk.Services.Cloud;

namespace RustPlusDesk.Services.Devices
{
    /// <summary>
    /// Switching a teammate's device through the teammate.
    ///
    /// Since the December 2026 Rust update a smart device answers only players who paired it
    /// in game (and are authorised on its cupboard); everybody else gets <c>not_found</c>, with
    /// the same entity id and a working pairing to the server. A device imported from a
    /// teammate is therefore marked with its owner, and a click on it asks the platform to have
    /// the owner's running app, or the team's cloud acting as the owner, switch it.
    ///
    /// Everything here is free of WPF so the rules can be tested; MainWindow.DeviceRelay wires
    /// it to the list, the toggles and the executor loop.
    /// </summary>
    public static class DeviceRelay
    {
        /// <summary>How long the platform keeps a relay before dropping it. Mirrors the server.</summary>
        public static readonly TimeSpan CommandLifetime = TimeSpan.FromSeconds(120);

        public static bool IsStorageMonitor(SmartDevice d) =>
            string.Equals(d.Kind, "StorageMonitor", StringComparison.OrdinalIgnoreCase)
            || string.Equals(d.Kind, "Storage Monitor", StringComparison.OrdinalIgnoreCase);

        /// <summary>How long a teammate's upkeep answer is shown before hovering asks again.</summary>
        public static readonly TimeSpan UpkeepFreshFor = TimeSpan.FromSeconds(60);

        public static bool IsSwitch(SmartDevice d) =>
            string.Equals(d.Kind, "SmartSwitch", StringComparison.OrdinalIgnoreCase)
            || string.Equals(d.Kind, "Smart Switch", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Who a device being imported has to be switched through, or null when this player can
        /// switch it directly.
        /// </summary>
        /// <param name="listedOwner">The teammate the import lists it under.</param>
        /// <param name="dtoRelayOwner">Set when that teammate's copy is itself a relayed one;
        /// the real owner is then the player they import it from.</param>
        /// <param name="existsState">The import window's probe: "ok" means this player's own
        /// connection reached it, so they paired it too.</param>
        public static ulong? RelayOwnerForImport(ulong listedOwner, string? dtoRelayOwner, ulong mySteamId, string? existsState)
        {
            var owner = ulong.TryParse(dtoRelayOwner, out var relayed) && relayed != 0 ? relayed : listedOwner;

            if (owner == 0 || owner == mySteamId) return null;
            if (string.Equals(existsState, "ok", StringComparison.Ordinal)) return null;

            return owner;
        }

        /// <summary>
        /// Keep relayed devices together at the bottom of the top level, in their own order, and
        /// flag the first one so the row can draw the "Cloud devices from team" header.
        /// </summary>
        /// <returns>True when anything moved or a header changed.</returns>
        public static bool ArrangeSection(ObservableCollection<SmartDevice> devices)
        {
            bool changed = false;

            var own = devices.Where(d => !d.IsRelayed).ToList();
            var relayed = devices.Where(d => d.IsRelayed).ToList();
            var wanted = own.Concat(relayed).ToList();

            for (int target = 0; target < wanted.Count; target++)
            {
                int current = devices.IndexOf(wanted[target]);
                if (current != target)
                {
                    devices.Move(current, target);
                    changed = true;
                }
            }

            var first = relayed.FirstOrDefault();
            foreach (var d in Flatten(devices))
            {
                bool starts = ReferenceEquals(d, first);
                if (d.StartsRelaySection != starts)
                {
                    d.StartsRelaySection = starts;
                    changed = true;
                }
            }

            return changed;
        }

        public static IEnumerable<SmartDevice> Flatten(IEnumerable<SmartDevice> devices)
        {
            foreach (var d in devices)
            {
                yield return d;
                if (d.Children is { Count: > 0 })
                    foreach (var c in Flatten(d.Children))
                        yield return c;
            }
        }

        /// <summary>Turn a relayed device into one this player paired.</summary>
        public static bool Promote(SmartDevice d)
        {
            if (!d.IsRelayed) return false;

            d.RelayOwnerSteamId = null;
            d.RelayOwnerName = null;
            // The owner's opt-out said nothing about this player's own device.
            d.TeamRelayBlocked = false;
            d.IsRelayPending = false;

            return true;
        }

        public static void MarkRelayed(SmartDevice d, ulong owner, string? ownerName, bool ownerBlocked)
        {
            d.RelayOwnerSteamId = owner;
            d.RelayOwnerName = string.IsNullOrWhiteSpace(ownerName) ? owner.ToString() : ownerName;
            d.TeamRelayBlocked = ownerBlocked;
            // Unreachable from here by design, which is not the same as gone.
            d.IsMissing = false;
        }

        public readonly record struct TeamOwner(ulong SteamId, string Name, bool Blocked);

        /// <summary>
        /// Devices imported before the relay existed: they sit in the list as missing because
        /// this player cannot see them any more, while a teammate's synced list says they paired
        /// them. Those become relayed devices rather than ones to delete.
        /// </summary>
        public static List<(SmartDevice Device, TeamOwner Owner)> ReconcileCandidates(
            IEnumerable<SmartDevice> devices, IReadOnlyDictionary<uint, TeamOwner> owners, ulong mySteamId)
        {
            var result = new List<(SmartDevice, TeamOwner)>();

            foreach (var d in Flatten(devices))
            {
                if (d.IsGroup || d.IsRelayed || !d.IsMissing || d.IsFakeSandbox) continue;
                if (!owners.TryGetValue(d.EntityId, out var owner)) continue;
                if (owner.SteamId == 0 || owner.SteamId == mySteamId) continue;

                result.Add((d, owner));
            }

            return result;
        }

        /// <summary>
        /// Why this app, as the owner, will not carry out a teammate's relay, or null when it
        /// will. The platform checked the same from the synced list; this is the live one.
        /// </summary>
        public static string? RefuseToExecute(SmartDevice? d, bool ownRequest = false)
        {
            if (d is null || d.IsGroup || d.IsFakeSandbox) return "device_unknown";
            if (d.IsRelayed) return "not_owner";
            if (!IsSwitch(d)) return "not_a_switch";
            // The opt-out keeps teammates off a device; the player's own Alexa or Google Home is not a teammate.
            if (d.TeamRelayBlocked && !ownRequest) return "owner_blocked";

            return null;
        }

        /// <summary>Why this app, as the owner, will not read a cupboard's upkeep for a teammate.</summary>
        public static string? RefuseToRead(SmartDevice? d)
        {
            if (d is null || d.IsGroup || d.IsFakeSandbox) return "device_unknown";
            if (d.IsRelayed) return "not_owner";
            if (!IsStorageMonitor(d)) return "not_a_monitor";

            return null;
        }

        /// <summary>
        /// A cupboard's upkeep as the upkeep chat command words it, without the name. The
        /// formats are the chat command's own ("{0} days", "{0} hours", "{0} minutes").
        /// </summary>
        public static string UpkeepAnswer(int? upkeepSeconds, bool isToolCupboard, int itemsCount,
            string daysFormat, string hoursFormat, string minutesFormat)
        {
            if (!isToolCupboard && itemsCount > 0) return $"Storage ({itemsCount} items, not a TC)";

            var secs = upkeepSeconds ?? 0;
            if (secs <= 0) return "Empty or expired";

            int days = secs / 86400;
            int hours = secs % 86400 / 3600;
            int mins = secs % 3600 / 60;

            var parts = new List<string>();
            if (days > 0) parts.Add(string.Format(daysFormat, days));
            if (hours > 0 || days > 0) parts.Add(string.Format(hoursFormat, hours));
            parts.Add(string.Format(minutesFormat, mins));

            return string.Join(", ", parts);
        }

        /// <summary>A refusal short enough for the upkeep pill.</summary>
        public static string ShortReason(string reason) => reason switch
        {
            "owner_offline" => "Owner offline",
            "owner_offline_no_cloud" => "Owner offline [No cloud]",
            "owner_commands_off" => "Owner's commands off",
            "owner_blocked" => "Not allowed",
            "not_found" => "Owner can't reach it",
            "device_unknown" => "Owner removed it",
            "rate_limited" or "rate_limit" => "Too many requests",
            "expired" or "timeout" => "No answer",
            "not_on_team" => "Not on team",
            "signed_out" => "Sign in for upkeep",
            _ => "Unavailable",
        };

        /// <summary>A short code for a switch that failed, for the teammate who asked.</summary>
        public static string FailureCode(Exception ex)
        {
            var m = (ex.Message ?? "").ToLowerInvariant();
            if (m.Contains("not_found") || m.Contains("not found")) return "not_found";
            if (m.Contains("rate_limit") || m.Contains("rate limit")) return "rate_limit";
            if (ex is OperationCanceledException || ex is TimeoutException || m.Contains("timeout") || m.Contains("timed out")) return "timeout";
            if (m.Contains("not connected") || m.Contains("nicht verbunden") || m.Contains("closed")) return "disconnected";

            return "failed";
        }

        /// <summary>The refusal code the platform sent, from the exception the client threw.</summary>
        public static string ReasonOf(Exception ex)
        {
            if (ex is CloudApiException api)
            {
                if (api.StatusCode == 429) return "rate_limited";
                var reason = (api.Reason ?? "").Trim();
                if (reason.Length > 0 && reason.Length <= 40 && reason.All(c => char.IsLetter(c) || c == '_'))
                    return reason.ToLowerInvariant();
                if (api.StatusCode == 404) return "device_unknown";
            }

            return "failed";
        }

        /// <summary>What to tell the player who clicked.</summary>
        public static string Describe(string reason, string ownerName) => reason switch
        {
            "owner_offline" => $"{ownerName}'s app is closed and their cloud is not running, so nobody can switch it for you. Pair it yourself in game for direct control.",
            "owner_offline_no_cloud" => $"{ownerName}'s app is offline. [Not subscribed to cloud] With a cloud subscription, their cloud would do this for you while their app is closed. Or pair it yourself in game.",
            "owner_blocked" => $"{ownerName} switched off team control for this device. Pair it yourself in game to use it.",
            "owner_commands_off" => $"{ownerName} has chat commands turned off or does not allow you to use them, which also covers switching their devices for you.",
            "owner_plan" => $"{ownerName}'s plan does not include switching devices from the cloud.",
            "not_on_team" => $"You are not on {ownerName}'s team on this server any more.",
            "device_unknown" => $"{ownerName} no longer has this device in their list. Ask them to sync, or pair it yourself.",
            "not_found" => $"The device did not answer {ownerName} either. It may have been destroyed, or they lost access to it.",
            "rate_limited" or "rate_limit" => "Too many switches in a short time. Wait a moment and try again.",
            "expired" => $"Neither {ownerName}'s app nor their cloud picked it up in time. Nothing was switched.",
            "timeout" => $"{ownerName}'s app or cloud could not reach the server in time.",
            "unknown_server" => "This server is not known to the cloud yet. Sync your devices first.",
            "owner_not_in_cloud" => $"{ownerName}'s cloud does not hold their pairing for this server any more.",
            "disconnected" => $"{ownerName}'s app lost its connection to the server.",
            "not_owner" or "not_a_switch" => $"{ownerName}'s app could not switch it.",
            "busy" => $"{ownerName}'s app was busy switching it already. Try again.",
            _ => $"{ownerName}'s app or cloud could not switch it.",
        };
    }

    /// <summary>A relay the platform refused or that failed on the owner's side.</summary>
    public sealed class DeviceRelayException : Exception
    {
        public DeviceRelayException(string reason, string message) : base(message) => Reason = reason;

        public string Reason { get; }
    }

    /// <summary>The platform's device relay endpoints.</summary>
    public static class DeviceRelayApi
    {
        public readonly record struct Queued(string CommandId, string Executor);

        public readonly record struct Status(string State, bool? Ok, string? Error, string? Response = null)
        {
            public bool IsFinal => State is "completed" or "failed" or "expired" or "suppressed";
        }

        public readonly record struct Pending(string Id, uint EntityId, bool TurnOn, string RequesterSteamId, string? RequesterName, string Action = "switch", string? Source = null, string? Message = null, string? Channel = null)
        {
            public bool IsUpkeep => Action == "upkeep";

            /// <summary>A line the player sent from the web chat, for this app to say in game.</summary>
            public bool IsSay => Action == "say";

            /// <summary>
            /// The player's own smart-home platform (Alexa, Google Home, Home Assistant) switching
            /// through this app because the cloud cannot reach Facepunch; not a teammate.
            /// </summary>
            public bool IsOwnSmartHome => !string.IsNullOrEmpty(Source);
        }

        public static async Task<Queued> RequestAsync(string serverKey, uint entityId, bool turnOn)
        {
            var body = await CloudApiClient.CallApiAsync("sync/device-relay", HttpMethod.Post, null,
                new { server_key = serverKey, entity_id = entityId, action = "switch", turn_on = turnOn });

            return ParseQueued(body);
        }

        /// <summary>Ask the owner's app or cloud for a cupboard's upkeep, like the upkeep chat command.</summary>
        public static async Task<Queued> RequestUpkeepAsync(string serverKey, uint entityId)
        {
            var body = await CloudApiClient.CallApiAsync("sync/device-relay", HttpMethod.Post, null,
                new { server_key = serverKey, entity_id = entityId, action = "upkeep" });

            return ParseQueued(body);
        }

        public static async Task<Status> StatusAsync(string commandId)
            => ParseStatus(await CloudApiClient.CallApiAsync($"sync/device-relay/{Uri.EscapeDataString(commandId)}", HttpMethod.Get));

        public static async Task<IReadOnlyList<Pending>> PendingAsync(string serverKey, bool inClan = false)
            => ParsePending(await CloudApiClient.CallApiAsync("sync/device-relay/pending", HttpMethod.Get, null, null,
                // can_say: this app says what the player sends from the web chat; in_clan: the web
                // has no other way to know there is a clan chat to offer.
                new Dictionary<string, string> { ["server_key"] = serverKey, ["can_say"] = "1", ["in_clan"] = inClan ? "1" : "0" }));

        public static async Task<bool> ClaimAsync(string commandId)
        {
            var body = await CloudApiClient.CallApiAsync($"sync/device-relay/{Uri.EscapeDataString(commandId)}/claim", HttpMethod.Post);
            using var doc = JsonDocument.Parse(body);

            return doc.RootElement.TryGetProperty("data", out var data)
                && data.TryGetProperty("claimed", out var claimed)
                && claimed.ValueKind == JsonValueKind.True;
        }

        public static Task CompleteAsync(string commandId, bool ok, string? error, string? response = null)
            => CloudApiClient.CallApiAsync($"sync/device-relay/{Uri.EscapeDataString(commandId)}/complete", HttpMethod.Post, null,
                new { ok, error, response });

        public static Queued ParseQueued(string body)
        {
            using var doc = JsonDocument.Parse(body);
            var data = doc.RootElement.GetProperty("data");

            return new Queued(
                ReadId(data, "command_id") ?? throw new FormatException("The relay answer had no command id."),
                Str(data, "executor") ?? "");
        }

        public static Status ParseStatus(string body)
        {
            using var doc = JsonDocument.Parse(body);
            var data = doc.RootElement.GetProperty("data");
            bool? ok = data.TryGetProperty("ok", out var okEl) && okEl.ValueKind is JsonValueKind.True or JsonValueKind.False
                ? okEl.GetBoolean()
                : null;

            return new Status(Str(data, "status") ?? "", ok, Str(data, "error"), Str(data, "response"));
        }

        public static IReadOnlyList<Pending> ParsePending(string body)
        {
            var result = new List<Pending>();
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return result;

            foreach (var item in data.EnumerateArray())
            {
                var id = ReadId(item, "id");
                if (id is null) continue;
                var action = Str(item, "action") ?? "switch";
                if (action is not ("switch" or "upkeep" or "say")) continue; // something a newer platform added
                if (action == "say")
                {
                    result.Add(new Pending(id, 0, false, Str(item, "requester_steam_id") ?? "", Str(item, "requester_name"), action,
                        Str(item, "source"), Str(item, "message"), Str(item, "channel")));
                    continue;
                }

                if (!item.TryGetProperty("entity_id", out var eid) || !eid.TryGetUInt32(out var entityId) || entityId == 0) continue;
                bool turnOn = false;
                if (action == "switch")
                {
                    if (!item.TryGetProperty("turn_on", out var on) || on.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) continue;
                    turnOn = on.GetBoolean();
                }

                result.Add(new Pending(id, entityId, turnOn, Str(item, "requester_steam_id") ?? "", Str(item, "requester_name"), action, Str(item, "source")));
            }

            return result;
        }

        private static string? ReadId(JsonElement el, string prop)
        {
            if (!el.TryGetProperty(prop, out var v)) return null;

            return v.ValueKind switch
            {
                JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()) ? null : v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            };
        }

        private static string? Str(JsonElement el, string prop) =>
            el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }
}
