using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using RustPlusDesk.Models;
using RustPlusDesk.Services;
using RustPlusDesk.Services.Cloud;
using RustPlusDesk.Services.Data;
using RustPlusDesk.Services.Devices;
using WpfUi = Wpf.Ui.Controls;

namespace RustPlusDesk.Views;

/// <summary>
/// The device relay on the desktop: switching a teammate's device through them, carrying out
/// teammates' switches of this player's devices, and keeping the two kinds apart in the list.
/// The rules live in <see cref="DeviceRelay"/>; this wires them to the window.
/// </summary>
public partial class MainWindow
{
    private readonly System.Windows.Threading.DispatcherTimer _deviceRelayTimer =
        new() { Interval = TimeSpan.FromSeconds(5) };

    private int _deviceRelayPolling;
    private int _deviceRelayPollAgain;
    private int _deviceRelayTick;
    private readonly HashSet<string> _deviceRelayHandled = new();
    private readonly HashSet<uint> _deviceRelayDirectTried = new();
    private readonly Dictionary<string, DateTime> _deviceRelayReconciledAt = new();
    private string? _deviceRelayLastError;

    private void StartDeviceRelayExecutor()
    {
        _deviceRelayTimer.Tick += async (_, __) => await PollDeviceRelayAsync();
        _deviceRelayTimer.Start();
        RealtimeClient.Shared.EventReceived += OnDeviceRelayQueuedEvent;
    }

    /// <summary>
    /// The platform says a command is waiting for this app: ask at once instead of on the next
    /// tick. Switching through a teammate or through Alexa then takes about a second.
    /// </summary>
    private void OnDeviceRelayQueuedEvent(string channel, string eventName, Newtonsoft.Json.Linq.JObject data)
    {
        if (eventName != "device_relay_queued") return;

        _ = Dispatcher.InvokeAsync(async () =>
        {
            var profile = _vm?.Selected;
            var serverKey = data["server_key"]?.ToString();
            if (profile == null || string.IsNullOrEmpty(serverKey) || profile.ServerKey != serverKey) return;

            await PollDeviceRelayAsync(urgent: true);
        });
    }

    // ---------------------------------------------------------------- switching through a teammate

    /// <summary>
    /// Switch a relayed device through its owner and wait for the answer. Throws
    /// <see cref="DeviceRelayException"/> with a sentence for the player when it did not happen.
    /// </summary>
    private async Task SwitchRelayedDeviceAsync(SmartDevice dev, bool on, CancellationToken ct = default)
    {
        var owner = string.IsNullOrWhiteSpace(dev.RelayOwnerName) ? "Your teammate" : dev.RelayOwnerName!;
        var profile = _vm?.Selected ?? throw new DeviceRelayException("unknown_server", "No server selected.");

        if (!CloudAuth.UsePlatform || !CloudAuth.IsCloudAvailable)
            throw new DeviceRelayException("signed_out", $"{owner} paired this device. Sign in to the cloud to switch it through them, or pair it yourself in game.");

        dev.IsRelayPending = true;
        try
        {
            DeviceRelayApi.Queued queued;
            try
            {
                queued = await DeviceRelayApi.RequestAsync(profile.ServerKey, dev.EntityId, on);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var reason = DeviceRelay.ReasonOf(ex);

                // The import may have marked a device this player paired too. Nobody can relay
                // it, but this player's own pairing may work: try that once before giving up.
                if (reason is "owner_offline" or "owner_offline_no_cloud" or "owner_blocked" or "device_unknown" or "owner_commands_off" or "owner_plan"
                    && await TrySwitchDirectlyAsync(dev, on, profile))
                    return;

                if (reason == "owner_blocked") dev.TeamRelayBlocked = true;
                if (reason == "failed") AppendLog($"[relay] Asking for #{dev.EntityId} failed: {ex.Message}");

                throw new DeviceRelayException(reason, DeviceRelay.Describe(reason, owner));
            }

            // The platform took it, so the owner allows it now whatever the import said.
            dev.TeamRelayBlocked = false;
            AppendLog($"[relay] Asked {owner} to switch #{dev.EntityId} {(on ? "ON" : "OFF")} ({queued.Executor}).");

            // Waited for as long as the platform keeps the command: giving up earlier would let
            // it flip later while the list shows the old state.
            var deadline = DateTime.UtcNow + DeviceRelay.CommandLifetime + TimeSpan.FromSeconds(10);
            var delay = TimeSpan.FromMilliseconds(700);
            int transientFailures = 0;

            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(delay, ct);
                delay = TimeSpan.FromMilliseconds(Math.Min(3000, delay.TotalMilliseconds * 1.4));

                DeviceRelayApi.Status status;
                try
                {
                    status = await DeviceRelayApi.StatusAsync(queued.CommandId);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // A dropped request says nothing about the command; keep asking a while.
                    if (++transientFailures >= 10) throw new DeviceRelayException("failed", DeviceRelay.Describe("failed", owner));
                    continue;
                }

                if (!status.IsFinal) continue;

                if (status.Ok == true)
                {
                    dev.IsOn = on;
                    dev.IsMissing = false;
                    AppendLog($"[relay] {owner} switched #{dev.EntityId} {(on ? "ON" : "OFF")} for you.");
                    return;
                }

                var failure = string.IsNullOrWhiteSpace(status.Error) ? status.State : status.Error!;
                // The owner cannot see it either: destroyed, or they lost the cupboard.
                if (failure == "not_found") dev.IsMissing = true;

                throw new DeviceRelayException(failure, DeviceRelay.Describe(failure, owner));
            }

            throw new DeviceRelayException("expired", DeviceRelay.Describe("expired", owner));
        }
        finally
        {
            dev.IsRelayPending = false;
        }
    }

    private async Task<bool> TrySwitchDirectlyAsync(SmartDevice dev, bool on, ServerProfile profile)
    {
        if (!_deviceRelayDirectTried.Add(dev.EntityId)) return false;
        if (!profile.IsConnected || !ReferenceEquals(_vm?.Selected, profile)) return false;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await _rust.ToggleSmartSwitchAsync(dev.EntityId, on, cts.Token);
        }
        catch
        {
            return false;
        }

        dev.IsOn = on;
        PromoteRelayedDevice(dev, "it answers your own pairing");

        return true;
    }

    /// <summary>A relayed device this player turned out to have paired: an ordinary one now.</summary>
    private void PromoteRelayedDevice(SmartDevice dev, string why)
    {
        if (!DeviceRelay.Promote(dev)) return;

        dev.IsMissing = false;
        if (_vm?.Selected is { } profile) DeviceRelay.ArrangeSection(profile.Devices);
        _vm?.NotifyDevicesChanged();
        _vm?.Save();
        AppendLog($"[relay] #{dev.EntityId} ({dev.PureName}) moved to your devices: {why}.");
        _ = UploadDevicesSnapshotForCurrentServerAsync();
    }

    /// <summary>Switch any device: directly when this player paired it, else through the owner.</summary>
    private Task SwitchDeviceAsync(SmartDevice dev, bool on, CancellationToken ct = default)
        => dev.IsRelayed
            ? SwitchRelayedDeviceAsync(dev, on, ct)
            : _rust.ToggleSmartSwitchAsync(dev.EntityId, on, ct);

    // ---------------------------------------------------------------- carrying out teammates' switches

    private bool CanCarryOutRelays(ServerProfile? profile) =>
        profile is { IsConnected: true, IsFakeSandbox: false }
        && CloudAuth.UsePlatform && CloudAuth.IsCloudAvailable
        && TrackingService.CloudSyncEnabled
        && _mySteamId != 0;

    /// <summary>
    /// Whether teammates could ask this app for anything. Without them the app still polls, for
    /// the player's own Alexa, Google Home or Home Assistant when the cloud cannot reach
    /// Facepunch, but only every third tick: often enough to count as running (the platform's
    /// window is 20 seconds), and the realtime nudge makes the switch itself immediate.
    /// </summary>
    private bool HasRelayTeammates(ServerProfile profile) =>
        TeamMembers.Any(t => t.SteamId != 0 && t.SteamId != _mySteamId)
        && profile.AllDevices.Any(d => !d.IsRelayed && ((!d.TeamRelayBlocked && DeviceRelay.IsSwitch(d)) || DeviceRelay.IsStorageMonitor(d)));

    /// <summary>
    /// Ask the platform for switches teammates want done with this player's pairing, and for
    /// lines the player sent from the web chat. Asking is also what tells the platform this app
    /// is running, so the web chat can send through it even for a player with no devices.
    /// </summary>
    private async Task PollDeviceRelayAsync(bool urgent = false)
    {
        if (Interlocked.Exchange(ref _deviceRelayPolling, 1) == 1)
        {
            // A nudge during a running poll: ask once more when it is done, so the command is not
            // left for the next tick.
            if (urgent) Interlocked.Exchange(ref _deviceRelayPollAgain, 1);
            return;
        }
        try
        {
            var profile = _vm?.Selected;
            if (!CanCarryOutRelays(profile)) return;
            if (!urgent && !HasRelayTeammates(profile!) && (++_deviceRelayTick % 3) != 0) return;

            var pending = await DeviceRelayApi.PendingAsync(profile!.ServerKey, HasClanInfo);
            _deviceRelayLastError = null;

            foreach (var command in pending)
            {
                if (!_deviceRelayHandled.Add(command.Id)) continue;
                await CarryOutRelayAsync(profile, command);
            }

            if (_deviceRelayHandled.Count > 500) _deviceRelayHandled.Clear();
        }
        catch (Exception ex)
        {
            // Every five seconds: say it once, not every time.
            if (_deviceRelayLastError != ex.Message)
            {
                _deviceRelayLastError = ex.Message;
                AppendLog($"[relay] Checking for teammates' switches failed: {ex.Message}");
            }
        }
        finally
        {
            Interlocked.Exchange(ref _deviceRelayPolling, 0);
        }

        if (Interlocked.Exchange(ref _deviceRelayPollAgain, 0) == 1)
            await PollDeviceRelayAsync(urgent: true);
    }

    private async Task CarryOutRelayAsync(ServerProfile profile, DeviceRelayApi.Pending command)
    {
        // Claimed first, so a second app of this player or the cloud does not do it as well.
        if (command.IsSay)
        {
            if (await DeviceRelayApi.ClaimAsync(command.Id)) await SayForWebAsync(profile, command);
            return;
        }

        var dev = FindDeviceById(profile.Devices, command.EntityId);
        var who = string.IsNullOrWhiteSpace(command.RequesterName) ? command.RequesterSteamId : command.RequesterName!;

        if (!await DeviceRelayApi.ClaimAsync(command.Id)) return;

        if (command.IsUpkeep)
        {
            await AnswerUpkeepRelayAsync(profile, command, dev, who);
            return;
        }

        // The player's own smart home switching through this app, not a teammate: only ever
        // trusted for a command made in this player's own name.
        var ownRequest = command.IsOwnSmartHome && command.RequesterSteamId == _mySteamId.ToString();
        var refusal = DeviceRelay.RefuseToExecute(dev, ownRequest);
        if (refusal == null && (_logicEngineRunningAction || _deviceAutomationRunningAction)) refusal = "busy";
        if (refusal == null && (!ReferenceEquals(_vm?.Selected, profile) || !profile.IsConnected)) refusal = "disconnected";

        if (refusal != null)
        {
            AppendLog($"[relay] Did not switch #{command.EntityId} for {who}: {refusal}.");
            await CompleteRelayAsync(command.Id, false, refusal);
            return;
        }

        if (!TryMarkToggleBusy(dev!.EntityId))
        {
            await Task.Delay(1500);
            if (!TryMarkToggleBusy(dev.EntityId))
            {
                await CompleteRelayAsync(command.Id, false, "busy");
                return;
            }
        }

        dev.IsToggleBusy = true;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            await _rust.ToggleSmartSwitchAsync(dev.EntityId, command.TurnOn, cts.Token);
            dev.IsOn = command.TurnOn;
            dev.IsMissing = false;
            AppendLog(ownRequest
                ? $"[relay] {who} switched {dev.PureName} {(command.TurnOn ? "ON" : "OFF")} through your app (the cloud cannot reach Facepunch right now)."
                : $"[relay] {who} switched {dev.PureName} {(command.TurnOn ? "ON" : "OFF")} through your app.");
            await CompleteRelayAsync(command.Id, true, null);
        }
        catch (Exception ex)
        {
            var code = DeviceRelay.FailureCode(ex);
            AppendLog($"[relay] Switching {dev.PureName} for {who} failed: {ex.Message}");
            await CompleteRelayAsync(command.Id, false, code);
        }
        finally
        {
            UnmarkToggleBusy(dev.EntityId);
            dev.IsToggleBusy = false;
            VerifyToggleSoon(dev);
        }
    }

    /// <summary>
    /// A teammate hovered one of this player's cupboards: answer with its upkeep, worded as the
    /// upkeep chat command would, without writing anything in chat.
    /// </summary>
    private async Task AnswerUpkeepRelayAsync(ServerProfile profile, DeviceRelayApi.Pending command, SmartDevice? dev, string who)
    {
        var refusal = DeviceRelay.RefuseToRead(dev);
        if (refusal == null && (!ReferenceEquals(_vm?.Selected, profile) || !profile.IsConnected)) refusal = "disconnected";
        if (refusal != null)
        {
            await CompleteRelayAsync(command.Id, false, refusal);
            return;
        }

        try
        {
            // Normally kept current by the subscription; ask once when nothing came in yet.
            if (dev!.Storage == null) await RefreshDeviceStateAsync(dev, log: false, forcePull: true, maxRetries: 1);
            if (dev.Storage == null)
            {
                await CompleteRelayAsync(command.Id, false, dev.IsMissing ? "not_found" : "timeout");
                return;
            }

            var answer = DeviceRelay.UpkeepAnswer(dev.UpkeepSeconds, dev.Storage.IsToolCupboard, dev.Storage.ItemsCount,
                Properties.Resources.ChatCmdUpkeepDays, Properties.Resources.ChatCmdUpkeepHours, Properties.Resources.ChatCmdUpkeepMinutes);
            AppendLog($"[relay] {who} checked the upkeep of {dev.PureName} through your app.");
            await CompleteRelayAsync(command.Id, true, null, answer);
        }
        catch (Exception ex)
        {
            await CompleteRelayAsync(command.Id, false, DeviceRelay.FailureCode(ex));
        }
    }

    /// <summary>
    /// Ask a teammate's app or cloud for the upkeep of a cupboard they paired. Reuses the last
    /// answer for a minute, so moving the mouse across the list does not spend the rate limit.
    /// </summary>
    private async Task FetchRelayedUpkeepAsync(SmartDevice dev)
    {
        if (!dev.IsRelayed || !DeviceRelay.IsStorageMonitor(dev) || dev.IsRelayPending) return;
        if (DateTime.UtcNow - dev.RelayUpkeepAt < DeviceRelay.UpkeepFreshFor) return;

        var profile = _vm?.Selected;
        var owner = string.IsNullOrWhiteSpace(dev.RelayOwnerName) ? "Your teammate" : dev.RelayOwnerName!;
        dev.RelayUpkeepAt = DateTime.UtcNow;

        if (profile == null) return;
        if (!CloudAuth.UsePlatform || !CloudAuth.IsCloudAvailable)
        {
            dev.RelayUpkeepText = DeviceRelay.ShortReason("signed_out");
            return;
        }

        dev.IsRelayPending = true;
        dev.RelayUpkeepText = "Asking " + owner + "…";
        try
        {
            DeviceRelayApi.Queued queued;
            try
            {
                queued = await DeviceRelayApi.RequestUpkeepAsync(profile.ServerKey, dev.EntityId);
            }
            catch (Exception ex)
            {
                var reason = DeviceRelay.ReasonOf(ex);
                dev.RelayUpkeepText = DeviceRelay.ShortReason(reason);
                AppendLog($"[relay] Upkeep of #{dev.EntityId}: {DeviceRelay.Describe(reason, owner)}");
                return;
            }

            // Shorter than a switch: nothing happens late if this is given up on.
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
            var delay = TimeSpan.FromMilliseconds(700);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(delay);
                delay = TimeSpan.FromMilliseconds(Math.Min(2500, delay.TotalMilliseconds * 1.4));

                DeviceRelayApi.Status status;
                try { status = await DeviceRelayApi.StatusAsync(queued.CommandId); }
                catch { continue; }

                if (!status.IsFinal) continue;

                if (status.Ok == true)
                {
                    dev.RelayUpkeepText = string.IsNullOrWhiteSpace(status.Response) ? "–" : status.Response;
                    dev.RelayUpkeepAt = DateTime.UtcNow;
                    return;
                }

                var failure = string.IsNullOrWhiteSpace(status.Error) ? status.State : status.Error!;
                dev.RelayUpkeepText = DeviceRelay.ShortReason(failure);
                AppendLog($"[relay] Upkeep of #{dev.EntityId}: {DeviceRelay.Describe(failure, owner)}");
                return;
            }

            dev.RelayUpkeepText = DeviceRelay.ShortReason("expired");
        }
        finally
        {
            dev.IsRelayPending = false;
        }
    }

    private async Task CompleteRelayAsync(string id, bool ok, string? error, string? response = null)
    {
        try
        {
            await DeviceRelayApi.CompleteAsync(id, ok, error, response);
        }
        catch (Exception ex)
        {
            // Expired meanwhile: the teammate was already told nothing happened.
            AppendLog($"[relay] Could not report relay {id}: {ex.Message}");
        }
    }

    // ---------------------------------------------------------------- the list

    /// <summary>
    /// Devices imported before the relay existed now show as missing. Those a teammate's
    /// synced list says they paired become relayed devices instead of ones to delete.
    /// </summary>
    private async Task ReconcileRelayedDevicesAsync(ServerProfile profile)
    {
        try
        {
            if (profile.IsFakeSandbox || _mySteamId == 0) return;
            if (!CloudAuth.IsCloudAvailable || !TrackingService.CloudSyncEnabled) return;
            if (!DeviceRelay.Flatten(profile.Devices).Any(d => d.IsMissing && !d.IsRelayed && !d.IsGroup)) return;

            var key = profile.ServerKey;
            if (_deviceRelayReconciledAt.TryGetValue(key, out var last) && DateTime.UtcNow - last < TimeSpan.FromMinutes(2)) return;
            _deviceRelayReconciledAt[key] = DateTime.UtcNow;

            var owners = new Dictionary<uint, DeviceRelay.TeamOwner>();
            foreach (var (dto, ownerSteamId, ownerName) in await DeviceDataModule.FetchTeamDevicesAsync(key))
            {
                if (ownerSteamId == 0 || ownerSteamId == _mySteamId) continue;
                owners.TryAdd(dto.EntityId, new DeviceRelay.TeamOwner(ownerSteamId, ownerName, dto.TeamRelayBlocked));
            }

            await Dispatcher.InvokeAsync(() =>
            {
                if (!ReferenceEquals(_vm?.Selected, profile)) return;

                var found = DeviceRelay.ReconcileCandidates(profile.Devices, owners, _mySteamId);
                if (found.Count == 0) return;

                foreach (var (dev, owner) in found)
                    DeviceRelay.MarkRelayed(dev, owner.SteamId, owner.Name, owner.Blocked);

                DeviceRelay.ArrangeSection(profile.Devices);
                _vm!.NotifyDevicesChanged();
                _vm.Save();
                _ = UploadDevicesSnapshotForCurrentServerAsync();

                AppendLog($"[relay] {found.Count} device(s) a teammate paired now switch through them.");
                ShowInfoSnackbar("Cloud devices from team",
                    $"{found.Count} device(s) your teammates paired can no longer be reached with your pairing since the Rust update. They now switch through their owner's app or cloud.",
                    WpfUi.ControlAppearance.Info);
            });
        }
        catch (Exception ex)
        {
            AppendLog($"[relay] Checking for teammates' devices failed: {ex.Message}");
        }
    }

    /// <summary>Right-click: teammates must pair this device themselves.</summary>
    private void Device_ToggleTeamRelayBlocked_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not SmartDevice dev || dev.IsRelayed) return;

        // The menu item is checkable and bound two-way, so the flag is already flipped.
        _vm?.Save();
        AppendLog(dev.TeamRelayBlocked
            ? $"[relay] Teammates now have to pair {dev.PureName} themselves."
            : $"[relay] Teammates can switch {dev.PureName} through your app again.");
        _ = UploadDevicesSnapshotForCurrentServerAsync();
    }
}
