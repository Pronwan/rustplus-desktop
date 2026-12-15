using RustPlusDesk.Models;
using RustPlusDesk.Services;
using System;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    private int _connectionRecoveryVersion;
    private int _connectionAttemptsActive;
    private bool _connectionRecoveryHooksAdded;

    private async Task<bool> RunConnectionAttemptsAsync(bool full, bool silent = true, bool showBusy = true, int tries = 3)
    {
        var profile = _vm.Selected;
        if (profile == null) return false;
        int selection = _mapSelectionVersion, recovery = _connectionRecoveryVersion;
        bool IsCurrent() => selection == _mapSelectionVersion && recovery == _connectionRecoveryVersion
            && ReferenceEquals(_vm.Selected, profile) && !_isDeletingServer;
        profile.WantsFullConnection = full;
        if (!_connectionRecoveryHooksAdded)
        {
            _connectionRecoveryHooksAdded = true;
            NetworkChange.NetworkAvailabilityChanged += OnConnectionNetworkAvailable;
            Closed += (_, _) => NetworkChange.NetworkAvailabilityChanged -= OnConnectionNetworkAvailable;
        }
        _connectionAttemptsActive++;
        bool connected = false;
        try
        {
            connected = await RustPlusConnectionException.RetryAsync(async () =>
            {
                profile.ConnectionFailure = null;
                return full ? await PerformConnectOnceAsync(silent, showBusy) : await ConnectDevicesOnlyCoreAsync(profile);
            }, IsCurrent, () => profile.ConnectionFailure, async milliseconds =>
            {
                profile.IsReconnecting = true;
                AppendLog($"[connection] Retrying in {milliseconds / 1000}s...");
                await Task.Delay(milliseconds);
            }, tries);
            return connected;
        }
        finally
        {
            _connectionAttemptsActive--;
            profile.IsReconnecting = false;
            // Three quick tries are not enough for a server that restarts: it was left on "Rust+ unavailable" until
            // someone clicked Retry. What a later try can fix goes on in the background.
            if (!connected && IsCurrent() && RustPlusConnectionException.CanRetry(profile.ConnectionFailure))
                KeepRetryingInBackground(profile, full);
        }
    }

    private bool _backgroundRetryActive;

    // Retries a server that could not be reached (restarting, down, Facepunch's relay failing) after 15 s, 30 s and then
    // every 60 s, until it connects, the user disconnects or picks another server, or a failure only the user can fix
    // (re-pair, sign-in) comes up. Not while the lost-connection recovery (HardReset) is already retrying.
    private async void KeepRetryingInBackground(ServerProfile profile, bool full)
    {
        if (_backgroundRetryActive || _isReconnecting) return;
        _backgroundRetryActive = true;
        int selection = _mapSelectionVersion, recovery = _connectionRecoveryVersion;
        bool StillWanted() => selection == _mapSelectionVersion && recovery == _connectionRecoveryVersion
            && ReferenceEquals(_vm.Selected, profile) && !_isDeletingServer;
        try
        {
            for (int round = 0; ; round++)
            {
                if (await IsRustPlusLoginRefusedAsync(profile))
                {
                    AppendLog("[connection] Paused: Facepunch refuses this Rust+ login. Use Retry once it is lifted.");
                    return;
                }
                int seconds = AutoReconnectDelaysSeconds[Math.Min(round, AutoReconnectDelaysSeconds.Length - 1)];
                AppendLog($"[connection] Still unreachable; next try in {seconds}s.");
                profile.IsReconnecting = true;
                await Task.Delay(TimeSpan.FromSeconds(seconds));
                if (!StillWanted() || profile.IsConnected) return;
                // Another attempt (the Retry button, the network coming back, the lost-connection recovery) is on it.
                if (_connectionAttemptsActive > 0 || _connectionActionPending || _isReconnecting) continue;
                // One try per round: the quick retries already ran when the connection first failed.
                if (await RunConnectionAttemptsAsync(full, tries: 1))
                {
                    AppendLog("[connection] Reconnected.");
                    return;
                }
                if (!StillWanted()) return;
                if (!RustPlusConnectionException.CanRetry(profile.ConnectionFailure))
                {
                    AppendLog("[connection] Paused; use the connection recovery action.");
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            AppendLog("[connection] Background retry stopped: " + ex.Message);
        }
        finally
        {
            _backgroundRetryActive = false;
            profile.IsReconnecting = false;
        }
    }

    private static readonly TimeSpan LoginCheckInterval = TimeSpan.FromMinutes(10);
    private DateTime _lastLoginCheckUtc = DateTime.MinValue;

    /// <summary>
    /// Whether Facepunch refuses the Rust+ login itself, so that reconnecting cannot help: a locked login (423)
    /// opens a socket that never answers, which looks like an unreachable server and was retried forever. Asks
    /// Facepunch at most every 10 minutes, with the same login check the official app runs. A login Facepunch
    /// rejects (403) turns into "Sign in again"; a locked one pauses automatic reconnects for 30 minutes.
    /// </summary>
    private async Task<bool> IsRustPlusLoginRefusedAsync(ServerProfile profile)
    {
        if (RustPlusLoginLock.IsLocked) return true;
        if (DateTime.UtcNow - _lastLoginCheckUtc < LoginCheckInterval) return false;
        _lastLoginCheckUtc = DateTime.UtcNow;

        RustPlusTokenCheckResult result;
        try { result = await CompanionAuthManager.Provider.CheckTokenStatusAsync(); }
        catch (Exception ex)
        {
            AppendLog("[connection] Could not check the Rust+ login: " + ex.Message);
            return false;
        }

        AppendLog($"[connection] Rust+ login check: {result.Status} - {result.Message}");
        switch (result.Status)
        {
            case RustPlusTokenStatus.Valid:
                RustPlusLoginLock.Clear();
                return false;
            case RustPlusTokenStatus.LoggedOutOrInvalid:
            case RustPlusTokenStatus.Expired:
                profile.ConnectionFailure = ConnectionFailureKind.SignInRequired;
                _vm.NotifyDevicesChanged();
                return true;
            default:
                if (!RustPlusLoginLock.Observe(result.Message)) return false;
                ShowInfoSnackbar(Properties.Resources.GetString("ConnectionLoginLockedTitle"),
                    Properties.Resources.GetString("ConnectionLoginLockedDescription"),
                    Wpf.Ui.Controls.ControlAppearance.Caution);
                return true;
        }
    }

    private void RecordConnectionFailure(ServerProfile profile, Exception error)
    {
        var kind = RustPlusConnectionException.Classify(error);
        profile.IsFullConnected = false;
        if (kind is not (ConnectionFailureKind.Unsupported or ConnectionFailureKind.ServerError)) profile.IsConnected = false;
        profile.ConnectionFailure = kind;
        _vm.NotifyDevicesChanged();
        // The saved map is freed while Rust+ is unreachable, so its 3D button may open now.
        Dispatcher.BeginInvoke(UpdateMapViewSelector);
    }

    // Apart from the click handler because the auth provider's type lives in RustPlus.Auth.dll:
    // naming it in the handler made every recovery click fail when Windows blocked that DLL.
    private async Task SignInAndReconnectAsync(ServerProfile profile)
    {
        await _pairing.StopAsync();
        _listenerStarting = false;
        if (await CompanionAuthManager.Provider.RunRegistrationFlowAsync(AppendLog))
        {
            _vm.NotifyFcmChanged();
            StartPairingSilent(false);
            if (ReferenceEquals(_vm.Selected, profile))
                await RunConnectionAttemptsAsync(profile.WantsFullConnection, silent: false);
        }
    }

    // A sign-in from the re-pair notification or the listener menu wrote a new login but left the server on
    // "Sign in again": only the button in the connection panel reconnected afterwards, so users signed in twice.
    private async Task ReconnectAfterSignInAsync()
    {
        if (_vm.Selected is not { ConnectionFailure: ConnectionFailureKind.SignInRequired } profile
            || _connectionActionPending || _connectionAttemptsActive > 0 || _isReconnecting) return;
        AppendLog("[connection] New Rust+ login, connecting again.");
        _connectionActionPending = true;
        try { await RunConnectionAttemptsAsync(profile.WantsFullConnection, silent: false); }
        catch (Exception error) { AppendLog("[connection] Reconnect after sign-in failed: " + error.Message); }
        finally { _connectionActionPending = false; }
    }

    private async void BtnConnectionRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { } profile || _connectionActionPending || _connectionAttemptsActive > 0) return;
        if (profile.ConnectionFailure == ConnectionFailureKind.AuthBlocked)
        {
            // Retrying cannot help while Windows blocks the DLL; once it allows it, connect again.
            if (!EnsureRustPlusAuthAvailable()) return;
        }
        if (profile.ConnectionFailure == ConnectionFailureKind.SignInRequired)
        {
            if (!EnsureRustPlusAuthAvailable()) return;
            _connectionActionPending = true;
            try { await SignInAndReconnectAsync(profile); }
            catch (Exception error) { AppendLog("[connection] Sign-in failed: " + error.Message); }
            finally { _connectionActionPending = false; }
            return;
        }
        if (profile.ConnectionFailure is ConnectionFailureKind.RePairRequired or ConnectionFailureKind.MissingCompanionId)
        {
            StartPairingSilent(false);
            ShowInfoSnackbar(profile.ConnectionIssueTitle, profile.ConnectionIssueDescription, Wpf.Ui.Controls.ControlAppearance.Info);
            return;
        }
        _connectionActionPending = true;
        try { await RunConnectionAttemptsAsync(profile.WantsFullConnection, silent: false); }
        finally { _connectionActionPending = false; }
    }

    private void OnConnectionNetworkAvailable(object? sender, NetworkAvailabilityEventArgs e)
    {
        if (!e.IsAvailable) return;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_connectionAttemptsActive != 0 || _isReconnecting || _connectionActionPending || _vm.Selected is not { } profile
                || !RustPlusConnectionException.CanRetry(profile.ConnectionFailure)) return;
            await RunConnectionAttemptsAsync(profile.WantsFullConnection);
        });
    }

    private void OnFeatureUnsupported() => Dispatcher.BeginInvoke(() => ShowInfoSnackbar(
        Properties.Resources.GetString("ConnectionUnsupportedTitle"), Properties.Resources.GetString("ConnectionUnsupportedDescription"),
        Wpf.Ui.Controls.ControlAppearance.Info));
}
