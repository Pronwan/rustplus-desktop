using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Models;
using RustPlusDesk.Services.Cloud;
using RustPlusDesk.Services.Data;
using RustPlusDesk.Services.Devices;

namespace RustPlusDesktop.Tests;

[TestClass]
public class DeviceRelayTests
{
    private const ulong Me = 76561190000000001;
    private const ulong Mate = 76561190000000002;
    private const ulong Third = 76561190000000003;

    private static SmartDevice Switch(uint id, ulong? owner = null, string? ownerName = null) => new()
    {
        EntityId = id,
        Kind = "SmartSwitch",
        Name = $"Switch {id}",
        RelayOwnerSteamId = owner,
        RelayOwnerName = ownerName,
    };

    [TestMethod]
    public void A_teammates_unreachable_device_is_switched_through_them()
    {
        Assert.AreEqual(Mate, DeviceRelay.RelayOwnerForImport(Mate, null, Me, "missing"));
        Assert.AreEqual(Mate, DeviceRelay.RelayOwnerForImport(Mate, null, Me, "err"));
        Assert.AreEqual(Mate, DeviceRelay.RelayOwnerForImport(Mate, null, Me, null));
    }

    [TestMethod]
    public void A_device_this_player_can_reach_is_their_own()
    {
        Assert.IsNull(DeviceRelay.RelayOwnerForImport(Mate, null, Me, "ok"));
        Assert.IsNull(DeviceRelay.RelayOwnerForImport(Me, null, Me, "missing"));
        Assert.IsNull(DeviceRelay.RelayOwnerForImport(0, null, Me, "missing"));
    }

    [TestMethod]
    public void A_teammates_relayed_copy_points_at_the_real_owner()
    {
        Assert.AreEqual(Third, DeviceRelay.RelayOwnerForImport(Mate, Third.ToString(), Me, "missing"));
        // The copy the teammate relays is this player's own device.
        Assert.IsNull(DeviceRelay.RelayOwnerForImport(Mate, Me.ToString(), Me, "missing"));
        Assert.AreEqual(Mate, DeviceRelay.RelayOwnerForImport(Mate, "garbage", Me, "missing"));
    }

    [TestMethod]
    public void Relayed_devices_gather_at_the_bottom_with_one_header()
    {
        var a = Switch(1);
        var r1 = Switch(2, Mate, "Mate");
        var b = Switch(3);
        var r2 = Switch(4, Third, "Third");
        var list = new ObservableCollection<SmartDevice> { a, r1, b, r2 };

        Assert.IsTrue(DeviceRelay.ArrangeSection(list));

        CollectionAssert.AreEqual(new[] { a, b, r1, r2 }, list.ToArray());
        Assert.IsTrue(r1.StartsRelaySection);
        Assert.IsFalse(r2.StartsRelaySection || a.StartsRelaySection || b.StartsRelaySection);
        Assert.IsFalse(DeviceRelay.ArrangeSection(list), "Arranging twice changes nothing.");
    }

    [TestMethod]
    public void Promoting_the_header_device_moves_the_header_on()
    {
        var a = Switch(1);
        var r1 = Switch(2, Mate, "Mate");
        var r2 = Switch(3, Mate, "Mate");
        var list = new ObservableCollection<SmartDevice> { a, r1, r2 };
        DeviceRelay.ArrangeSection(list);

        Assert.IsTrue(DeviceRelay.Promote(r1));
        DeviceRelay.ArrangeSection(list);

        Assert.IsFalse(r1.IsRelayed);
        Assert.IsFalse(r1.StartsRelaySection);
        Assert.IsTrue(r2.StartsRelaySection);
        Assert.IsFalse(DeviceRelay.Promote(a), "An own device has nothing to promote.");
    }

    [TestMethod]
    public void No_header_without_relayed_devices()
    {
        var a = Switch(1);
        var list = new ObservableCollection<SmartDevice> { a };
        DeviceRelay.ArrangeSection(list);
        Assert.IsFalse(a.StartsRelaySection);
    }

    [TestMethod]
    public void Promotion_clears_the_owners_opt_out()
    {
        var r = Switch(1, Mate, "Mate");
        r.TeamRelayBlocked = true;
        r.IsRelayPending = true;

        DeviceRelay.Promote(r);

        Assert.IsFalse(r.TeamRelayBlocked);
        Assert.IsFalse(r.IsRelayPending);
        Assert.IsNull(r.RelayOwnerName);
    }

    [TestMethod]
    public void Zero_is_not_an_owner()
    {
        var d = Switch(1, 0);
        Assert.IsFalse(d.IsRelayed);
    }

    [TestMethod]
    public void Old_imports_that_went_missing_become_relayed()
    {
        var gone = Switch(1); gone.IsMissing = true;
        var fine = Switch(2);
        var mine = Switch(3); mine.IsMissing = true;
        var unknown = Switch(4); unknown.IsMissing = true;
        var already = Switch(5, Mate, "Mate"); already.IsMissing = true;
        var owners = new Dictionary<uint, DeviceRelay.TeamOwner>
        {
            [1] = new(Mate, "Mate", false),
            [2] = new(Mate, "Mate", false),
            [3] = new(Me, "Me", false),
            [5] = new(Mate, "Mate", false),
        };

        var found = DeviceRelay.ReconcileCandidates(new[] { gone, fine, mine, unknown, already }, owners, Me);

        Assert.AreEqual(1, found.Count);
        Assert.AreSame(gone, found[0].Device);
    }

    [TestMethod]
    public void Reconciling_looks_inside_groups()
    {
        var child = Switch(7); child.IsMissing = true;
        var group = new SmartDevice { EntityId = 100, IsGroup = true, Name = "Doors" };
        group.Children.Add(child);
        var owners = new Dictionary<uint, DeviceRelay.TeamOwner> { [7] = new(Mate, "Mate", true) };

        var found = DeviceRelay.ReconcileCandidates(new[] { group }, owners, Me);

        Assert.AreEqual(1, found.Count);
        DeviceRelay.MarkRelayed(found[0].Device, found[0].Owner.SteamId, found[0].Owner.Name, found[0].Owner.Blocked);
        Assert.IsTrue(child.IsRelayed);
        Assert.IsFalse(child.IsMissing);
        Assert.IsTrue(child.TeamRelayBlocked);
    }

    [TestMethod]
    public void The_owner_refuses_what_it_should_not_switch()
    {
        Assert.AreEqual("device_unknown", DeviceRelay.RefuseToExecute(null));
        Assert.AreEqual("not_owner", DeviceRelay.RefuseToExecute(Switch(1, Mate)));
        Assert.AreEqual("not_a_switch", DeviceRelay.RefuseToExecute(new SmartDevice { EntityId = 1, Kind = "SmartAlarm" }));
        var blocked = Switch(1); blocked.TeamRelayBlocked = true;
        Assert.AreEqual("owner_blocked", DeviceRelay.RefuseToExecute(blocked));
        Assert.AreEqual("device_unknown", DeviceRelay.RefuseToExecute(new SmartDevice { EntityId = 1, IsGroup = true }));
        Assert.IsNull(DeviceRelay.RefuseToExecute(Switch(1)));
        Assert.IsNull(DeviceRelay.RefuseToExecute(new SmartDevice { EntityId = 1, Kind = "Smart Switch" }));
    }

    [TestMethod]
    public void The_teammate_opt_out_does_not_stop_the_players_own_smart_home()
    {
        var blocked = Switch(1); blocked.TeamRelayBlocked = true;
        Assert.IsNull(DeviceRelay.RefuseToExecute(blocked, ownRequest: true));
        // Everything else still applies to the player's own request.
        Assert.AreEqual("not_owner", DeviceRelay.RefuseToExecute(Switch(1, Mate), ownRequest: true));
        Assert.AreEqual("not_a_switch", DeviceRelay.RefuseToExecute(new SmartDevice { EntityId = 1, Kind = "SmartAlarm" }, ownRequest: true));
    }

    [TestMethod]
    public void A_smart_home_relay_says_where_it_came_from()
    {
        var body = """
        {"data":[
          {"id":"21","entity_id":4512,"turn_on":true,"requester_steam_id":"765","requester_name":"Alexa","source":"alexa"},
          {"id":"22","entity_id":4513,"turn_on":false,"requester_steam_id":"766","requester_name":"Mate","source":null}
        ]}
        """;

        var pending = DeviceRelayApi.ParsePending(body);

        Assert.AreEqual(2, pending.Count);
        Assert.IsTrue(pending[0].IsOwnSmartHome);
        Assert.AreEqual("alexa", pending[0].Source);
        Assert.AreEqual("Alexa", pending[0].RequesterName);
        Assert.IsFalse(pending[1].IsOwnSmartHome);
    }

    [TestMethod]
    public void Failures_get_short_codes()
    {
        Assert.AreEqual("not_found", DeviceRelay.FailureCode(new Exception("Entity not found")));
        Assert.AreEqual("timeout", DeviceRelay.FailureCode(new TimeoutException("Command sent, but confirmation timed out (server lag).")));
        Assert.AreEqual("timeout", DeviceRelay.FailureCode(new OperationCanceledException()));
        Assert.AreEqual("disconnected", DeviceRelay.FailureCode(new InvalidOperationException("Nicht verbunden.")));
        Assert.AreEqual("failed", DeviceRelay.FailureCode(new Exception("Switching failed – could not send command.")));
    }

    [TestMethod]
    public void Refusal_reasons_come_from_the_platform()
    {
        Assert.AreEqual("owner_offline", DeviceRelay.ReasonOf(new CloudApiException(409, "sync/device-relay", "owner_offline")));
        Assert.AreEqual("rate_limited", DeviceRelay.ReasonOf(new CloudApiException(429, "sync/device-relay", "Too Many Attempts.")));
        Assert.AreEqual("device_unknown", DeviceRelay.ReasonOf(new CloudApiException(404, "sync/device-relay", "request rejected")));
        Assert.AreEqual("failed", DeviceRelay.ReasonOf(new CloudApiException(500, "sync/device-relay", "Server Error")));
        Assert.AreEqual("failed", DeviceRelay.ReasonOf(new Exception("network down")));
    }

    [TestMethod]
    public void Every_reason_reads_as_a_sentence_naming_the_owner()
    {
        foreach (var reason in new[] { "owner_offline", "owner_blocked", "owner_commands_off", "device_unknown", "not_found", "expired", "timeout", "something_new" })
            StringAssert.Contains(DeviceRelay.Describe(reason, "Alex"), "Alex", reason);
    }

    [TestMethod]
    public void The_relay_fields_survive_the_sync_round_trip()
    {
        var d = Switch(9, Mate, "Mate");
        d.TeamRelayBlocked = true;

        var dto = DeviceDataModule.MapDeviceToDto(d);
        Assert.AreEqual(Mate.ToString(), dto.RelayOwnerSteamId);

        var json = JsonSerializer.Serialize(dto);
        StringAssert.Contains(json, $"\"RelayOwnerSteamId\":\"{Mate}\"");

        var back = DeviceDataModule.MapDtoToDevice(JsonSerializer.Deserialize<ExportedDeviceDto>(json)!);
        Assert.AreEqual(Mate, back.RelayOwnerSteamId);
        Assert.AreEqual("Mate", back.RelayOwnerName);
        Assert.IsTrue(back.TeamRelayBlocked);
        Assert.IsFalse(back.IsMissing, "A relayed device is not missing for being unreachable.");
    }

    [TestMethod]
    public void An_own_device_uploads_without_an_owner()
    {
        var dto = DeviceDataModule.MapDeviceToDto(Switch(9));
        Assert.IsNull(dto.RelayOwnerSteamId);
        Assert.IsNull(dto.RelayOwnerName);
    }

    [TestMethod]
    public void The_local_save_keeps_the_relay_owner()
    {
        var d = Switch(9, Mate, "Mate");
        var back = JsonSerializer.Deserialize<SmartDevice>(JsonSerializer.Serialize(d))!;
        Assert.AreEqual(Mate, back.RelayOwnerSteamId);
        Assert.IsTrue(back.IsRelayed);
        Assert.IsFalse(back.StartsRelaySection, "The header is worked out, not saved.");
    }

    [TestMethod]
    public void Pending_relays_parse_and_skip_bad_rows()
    {
        var body = """
        {"data":[
          {"id":"12","entity_id":4512,"turn_on":true,"requester_steam_id":"765","requester_name":"Mate"},
          {"id":13,"entity_id":4513,"turn_on":false,"requester_steam_id":"765","requester_name":null},
          {"id":"14","entity_id":0,"turn_on":true},
          {"id":"15","entity_id":4515},
          {"entity_id":4516,"turn_on":true}
        ]}
        """;

        var pending = DeviceRelayApi.ParsePending(body);

        Assert.AreEqual(2, pending.Count);
        Assert.AreEqual("12", pending[0].Id);
        Assert.IsTrue(pending[0].TurnOn);
        Assert.AreEqual("13", pending[1].Id);
        Assert.IsNull(pending[1].RequesterName);
    }

    [TestMethod]
    public void Status_says_when_it_is_over()
    {
        var done = DeviceRelayApi.ParseStatus("""{"data":{"status":"completed","ok":true,"error":null,"turn_on":true}}""");
        Assert.IsTrue(done.IsFinal);
        Assert.AreEqual(true, done.Ok);

        var expired = DeviceRelayApi.ParseStatus("""{"data":{"status":"expired","ok":false,"error":"expired"}}""");
        Assert.IsTrue(expired.IsFinal);
        Assert.AreEqual("expired", expired.Error);

        var waiting = DeviceRelayApi.ParseStatus("""{"data":{"status":"claimed","ok":null,"error":null}}""");
        Assert.IsFalse(waiting.IsFinal);
        Assert.IsNull(waiting.Ok);
    }

    [TestMethod]
    public void A_queued_relay_needs_a_command_id()
    {
        Assert.AreEqual("42", DeviceRelayApi.ParseQueued("""{"data":{"command_id":42,"executor":"cloud"}}""").CommandId);
        Assert.ThrowsException<FormatException>(() => DeviceRelayApi.ParseQueued("""{"data":{"executor":"cloud"}}"""));
    }

    [TestMethod]
    public void Upkeep_reads_like_the_chat_command()
    {
        const string d = "{0} days", h = "{0} hours", m = "{0} minutes";
        Assert.AreEqual("2 days, 4 hours, 10 minutes", DeviceRelay.UpkeepAnswer(2 * 86400 + 4 * 3600 + 10 * 60 + 5, true, 3, d, h, m));
        Assert.AreEqual("1 days, 0 hours, 0 minutes", DeviceRelay.UpkeepAnswer(86400, true, 1, d, h, m));
        Assert.AreEqual("45 minutes", DeviceRelay.UpkeepAnswer(45 * 60, true, 1, d, h, m));
        Assert.AreEqual("Empty or expired", DeviceRelay.UpkeepAnswer(0, true, 0, d, h, m));
        Assert.AreEqual("Empty or expired", DeviceRelay.UpkeepAnswer(null, true, 0, d, h, m));
        Assert.AreEqual("Storage (5 items, not a TC)", DeviceRelay.UpkeepAnswer(null, false, 5, d, h, m));
        // An empty box reads like an empty cupboard, as the chat command treats it.
        Assert.AreEqual("Empty or expired", DeviceRelay.UpkeepAnswer(null, false, 0, d, h, m));
    }

    [TestMethod]
    public void The_owner_only_reads_its_own_storage_monitors()
    {
        Assert.IsNull(DeviceRelay.RefuseToRead(new SmartDevice { EntityId = 1, Kind = "StorageMonitor" }));
        Assert.IsNull(DeviceRelay.RefuseToRead(new SmartDevice { EntityId = 1, Kind = "Storage Monitor" }));
        Assert.AreEqual("not_a_monitor", DeviceRelay.RefuseToRead(Switch(1)));
        Assert.AreEqual("not_owner", DeviceRelay.RefuseToRead(new SmartDevice { EntityId = 1, Kind = "StorageMonitor", RelayOwnerSteamId = Mate }));
        Assert.AreEqual("device_unknown", DeviceRelay.RefuseToRead(null));
        // The switch opt-out is about switching; upkeep follows the chat commands setting.
        Assert.IsNull(DeviceRelay.RefuseToRead(new SmartDevice { EntityId = 1, Kind = "StorageMonitor", TeamRelayBlocked = true }));
    }

    [TestMethod]
    public void Pending_upkeep_needs_no_switch_state_and_unknown_actions_are_skipped()
    {
        var pending = DeviceRelayApi.ParsePending("""
        {"data":[
          {"id":"1","entity_id":7,"action":"upkeep","requester_steam_id":"765"},
          {"id":"2","entity_id":8,"action":"reboot","turn_on":true},
          {"id":"3","entity_id":9,"turn_on":true}
        ]}
        """);

        Assert.AreEqual(2, pending.Count);
        Assert.IsTrue(pending[0].IsUpkeep);
        Assert.IsFalse(pending[1].IsUpkeep, "Older platforms send no action: a switch.");
    }

    [TestMethod]
    public void Upkeep_answers_come_back_with_the_status()
    {
        var s = DeviceRelayApi.ParseStatus("""{"data":{"status":"completed","ok":true,"error":null,"response":"3 hours, 2 minutes"}}""");
        Assert.AreEqual("3 hours, 2 minutes", s.Response);
    }

    [TestMethod]
    public void A_teammates_cupboard_shows_what_its_owner_answered()
    {
        var tc = new SmartDevice { EntityId = 1, Kind = "StorageMonitor", RelayOwnerSteamId = Mate, RelayOwnerName = "Mate" };
        Assert.AreEqual("Hover for upkeep", tc.StorageSummary);
        tc.RelayUpkeepText = "1 days, 2 hours, 3 minutes";
        Assert.AreEqual("1 days, 2 hours, 3 minutes", tc.StorageSummary);
        StringAssert.Contains(tc.RelayTooltip, "Hover the upkeep");
        Assert.AreEqual("Owner offline", DeviceRelay.ShortReason("owner_offline"));
        Assert.AreEqual("Owner offline [No cloud]", DeviceRelay.ShortReason("owner_offline_no_cloud"));
        StringAssert.Contains(DeviceRelay.Describe("owner_offline_no_cloud", "Mate"), "Mate's app is offline. [Not subscribed to cloud]");
        Assert.AreEqual("Unavailable", DeviceRelay.ShortReason("anything_else"));
    }
}
