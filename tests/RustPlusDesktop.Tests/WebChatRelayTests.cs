using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using RustPlusDesk.Models;
using RustPlusDesk.Services.Devices;

namespace RustPlusDesktop.Tests;

/// <summary>The web team chat carried by this app while the cloud cannot reach Facepunch.</summary>
[TestClass]
public class WebChatRelayTests
{
    private const ulong Me = 76561190000000001;

    [TestMethod]
    public void Reads_a_line_the_player_sent_from_the_web()
    {
        var pending = DeviceRelayApi.ParsePending("""
            {"data":[
              {"id":"7","entity_id":0,"action":"say","turn_on":false,"requester_steam_id":"76561190000000001","requester_name":"Me","source":null,"message":"hello team","channel":"team"},
              {"id":"8","entity_id":0,"action":"dance","requester_steam_id":"76561190000000001"}
            ]}
            """);

        Assert.AreEqual(1, pending.Count);
        Assert.IsTrue(pending[0].IsSay);
        Assert.AreEqual("hello team", pending[0].Message);
        Assert.AreEqual("team", pending[0].Channel);
        Assert.IsNull(WebChatRelay.RefuseToSay(pending[0], Me));
    }

    [TestMethod]
    public void Says_only_the_players_own_team_lines()
    {
        var mine = new DeviceRelayApi.Pending("1", 0, false, Me.ToString(), "Me", "say", Message: "hi", Channel: "team");

        Assert.AreEqual("not_yours", WebChatRelay.RefuseToSay(mine with { RequesterSteamId = "76561190000000002" }, Me));
        Assert.AreEqual("not_yours", WebChatRelay.RefuseToSay(mine, 0));
        Assert.AreEqual("unsupported_channel", WebChatRelay.RefuseToSay(mine with { Channel = "global" }, Me));
        Assert.IsNull(WebChatRelay.RefuseToSay(mine with { Channel = "clan" }, Me));
        Assert.AreEqual("invalid_request", WebChatRelay.RefuseToSay(mine with { Message = " " }, Me));
        Assert.AreEqual("invalid_request", WebChatRelay.RefuseToSay(mine with { Message = new string('x', 129) }, Me));
        Assert.AreEqual("invalid_request", WebChatRelay.RefuseToSay(mine with { Action = "switch" }, Me));
    }

    [TestMethod]
    public void Reports_a_heard_line_with_the_servers_own_time()
    {
        var utc = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

        var live = WebChatRelay.ToLine(new TeamChatMessage(utc, "Bee", 76561190000000002, "raid at B4", ServerTime: 1_800_000_000), utc);
        Assert.AreEqual(new WebChatRelay.Line("76561190000000002", "Bee", "raid at B4", 1_800_000_000), live);

        // The history carries no separate server time; its timestamp is the server's.
        var history = WebChatRelay.ToLine(new TeamChatMessage(utc, "Bee", 76561190000000002, "raid at B4"), utc);
        Assert.AreEqual(new DateTimeOffset(utc).ToUnixTimeSeconds(), history!.Value.Time);

        Assert.IsNull(WebChatRelay.ToLine(new TeamChatMessage(utc, "?", 0, "no sender"), utc));
        Assert.IsNull(WebChatRelay.ToLine(new TeamChatMessage(utc, "Bee", 76561190000000002, " "), utc));
    }
}
