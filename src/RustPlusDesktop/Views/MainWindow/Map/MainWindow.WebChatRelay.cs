using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using RustPlusDesk.Models;
using RustPlusDesk.Services;
using RustPlusDesk.Services.Cloud;
using RustPlusDesk.Services.Data;
using RustPlusDesk.Services.Devices;

namespace RustPlusDesk.Views;

/// <summary>
/// The web team chat while the cloud cannot reach Facepunch: this app reports the team chat it
/// hears, and says what the player sends from the web, with the player's own login from the
/// player's own connection. Nothing here answers chat commands; the app's own handling stays as
/// it is.
/// </summary>
public partial class MainWindow
{
    private readonly object _webChatLock = new();
    private readonly List<(string ServerKey, string Channel, WebChatRelay.Line Line)> _webChatQueue = new();
    private Timer? _webChatFlushTimer;
    private int _webChatFlushing;
    private string? _webChatLastError;

    /// <summary>A team or clan chat line this app heard for the first time: report it to the web chat.</summary>
    private void QueueTeamChatForWeb(TeamChatMessage m, DateTime utc, bool clan = false)
    {
        var profile = _vm?.Selected;
        if (profile is not { IsConnected: true, IsFakeSandbox: false }) return;
        if (!CloudAuth.UsePlatform || !CloudAuth.IsCloudAvailable || !TrackingService.CloudSyncEnabled) return;

        var line = WebChatRelay.ToLine(m, utc);
        if (line == null) return;

        lock (_webChatLock)
        {
            // A burst (the history on connect) is sent together; a backlog nobody can take is
            // dropped from the old end rather than grown without bound.
            _webChatQueue.Add((profile.ServerKey, WebChatRelay.ChannelName(clan), line.Value));
            if (_webChatQueue.Count > WebChatRelay.MaxQueued) _webChatQueue.RemoveRange(0, _webChatQueue.Count - WebChatRelay.MaxQueued);
            _webChatFlushTimer ??= new Timer(_ => _ = FlushTeamChatForWebAsync(), null, Timeout.Infinite, Timeout.Infinite);
            _webChatFlushTimer.Change(WebChatRelay.FlushDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private async Task FlushTeamChatForWebAsync()
    {
        if (Interlocked.Exchange(ref _webChatFlushing, 1) == 1) return;
        try
        {
            while (true)
            {
                List<(string ServerKey, string Channel, WebChatRelay.Line Line)> batch;
                lock (_webChatLock)
                {
                    if (_webChatQueue.Count == 0) return;
                    var (key, channel, _) = _webChatQueue[0];
                    batch = _webChatQueue.Where(q => q.ServerKey == key && q.Channel == channel).Take(WebChatRelay.MaxBatch).ToList();
                }

                var roster = await Dispatcher.InvokeAsync(() => TeamMembers
                    .Select(t => t.SteamId).Where(id => id != 0).Append(_mySteamId).Where(id => id != 0)
                    .Distinct().Select(id => id.ToString()).ToList());

                await CloudApiClient.CallApiAsync("sync/team-chat", HttpMethod.Post, null, new
                {
                    server_key = batch[0].ServerKey,
                    channel = batch[0].Channel,
                    team_steam_ids = roster,
                    messages = batch.Select(b => new
                    {
                        steam_id = b.Line.SteamId,
                        name = b.Line.Name,
                        message = b.Line.Message,
                        time = b.Line.Time,
                    }).ToList(),
                });
                _webChatLastError = null;

                lock (_webChatLock)
                {
                    foreach (var sent in batch) _webChatQueue.Remove(sent);
                }
            }
        }
        catch (Exception ex)
        {
            // Lines stay queued for the next one; said once, not on every line.
            if (_webChatLastError != ex.Message)
            {
                _webChatLastError = ex.Message;
                AppendLog($"[WebChat] Reporting team chat to the web failed: {ex.Message}");
            }
        }
        finally
        {
            Interlocked.Exchange(ref _webChatFlushing, 0);
        }
    }

    /// <summary>
    /// Say a line the player sent from the web chat. Only ever in this player's own name: the
    /// platform queues it for the sender's own app alone, and a line in anybody else's name is
    /// refused here as well.
    /// </summary>
    private async Task SayForWebAsync(ServerProfile profile, DeviceRelayApi.Pending command)
    {
        var refusal = WebChatRelay.RefuseToSay(command, _mySteamId);
        if (refusal == null && (!ReferenceEquals(_vm?.Selected, profile) || !profile.IsConnected || _rust is not RustPlusClientReal))
            refusal = "disconnected";
        if (refusal != null)
        {
            AppendLog($"[WebChat] Did not send a web chat line: {refusal}.");
            await CompleteRelayAsync(command.Id, false, refusal);
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var real = (RustPlusClientReal)_rust;
            if (command.Channel == "clan")
                await real.SendClanMessageAsync(command.Message!, cts.Token);
            else
                await real.SendTeamMessageAsync(command.Message!, cts.Token);
            AppendLog($"[WebChat] Sent from the web ({command.Channel ?? "team"}): {command.Message}");
            await CompleteRelayAsync(command.Id, true, null);
        }
        catch (Exception ex)
        {
            AppendLog($"[WebChat] Sending a web chat line failed: {ex.Message}");
            await CompleteRelayAsync(command.Id, false, DeviceRelay.FailureCode(ex));
        }
    }
}
