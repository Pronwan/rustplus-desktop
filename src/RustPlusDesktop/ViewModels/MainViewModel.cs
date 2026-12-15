using RustPlusDesk.Models;
using RustPlusDesk.Services;
using RustPlusDesk.Views;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace RustPlusDesk.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly System.Windows.Threading.DispatcherTimer _clockTimer;
    private ImageSource? _myAvatar;

    public ImageSource? MyAvatar
    {
        get => _myAvatar;
        set { _myAvatar = value; OnPropertyChanged(); }
    }

    private int _unreadNotificationsCount;
    public int UnreadNotificationsCount
    {
        get => _unreadNotificationsCount;
        set { _unreadNotificationsCount = value; OnPropertyChanged(); }
    }

    public MainViewModel()
    {
        _clockTimer = new System.Windows.Threading.DispatcherTimer();
        _clockTimer.Interval = TimeSpan.FromSeconds(1);
        _clockTimer.Tick += (s, e) => TickClock();
        _clockTimer.Start();

        App.CultureChanged += () =>
        {
            OnPropertyChanged(nameof(BusyText));
            OnPropertyChanged(nameof(FcmExpiryText));
            if (_lastStatusGameTime.HasValue)
            {
                UpdateDisplayProperties(_lastStatusGameTime.Value);
            }
        };

        NotificationCenterService.UnreadCountChanged += (s, count) => {
            UnreadNotificationsCount = count;
        };
        UnreadNotificationsCount = NotificationCenterService.UnreadCount;

        // The top banner steps aside while the sign-in overlay shows the same notice.
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShowLoginOverlay)) OnPropertyChanged(nameof(ShowSiteNoticeBanner));
        };
        Services.Cloud.SiteNotice.Changed += NotifySiteNoticeChanged;
        App.CultureChanged += NotifySiteNoticeChanged;
    }

    // ---- Site notice: the banner the team sets in the dashboard (same as the website's) ----

    private static Services.Cloud.SiteNotice.Notice? Notice => Services.Cloud.SiteNotice.Current;

    public bool HasSiteNotice => Notice != null;
    public string SiteNoticeTitle => Notice?.Text.Title ?? "";
    public string SiteNoticeBody => Notice?.Text.Body ?? "";
    public bool HasSiteNoticeLink => Notice?.LinkUrl != null;
    public string SiteNoticeLinkText
    {
        get
        {
            if (Notice is not { LinkUrl: { } url } n) return "";
            if (!string.IsNullOrWhiteSpace(n.Text.Link)) return n.Text.Link;
            return string.IsNullOrWhiteSpace(n.Copies["en"].Link) ? url : n.Copies["en"].Link;
        }
    }
    public System.Windows.FlowDirection SiteNoticeFlowDirection =>
        Notice != null && ReferenceEquals(Notice.Text, Notice.Copies.GetValueOrDefault("ar"))
            ? System.Windows.FlowDirection.RightToLeft
            : System.Windows.FlowDirection.LeftToRight;

    /// <summary>Above the main window, until closed. The sign-in overlay always shows it.</summary>
    public bool ShowSiteNoticeBanner =>
        Notice != null && Notice.Id != TrackingService.DismissedSiteNoticeId && !ShowLoginOverlay;

    private static SolidColorBrush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    // The website's colours per level: background, border, title/icon.
    private static readonly Dictionary<string, (Brush Bg, Brush Border, Brush Accent)> NoticeColors = new()
    {
        ["info"] = (Frozen("#082F49"), Frozen("#0EA5E9"), Frozen("#7DD3FC")),
        ["warning"] = (Frozen("#451A03"), Frozen("#F59E0B"), Frozen("#FCD34D")),
        ["critical"] = (Frozen("#450A0A"), Frozen("#EF4444"), Frozen("#FCA5A5")),
    };

    private (Brush Bg, Brush Border, Brush Accent) NoticeColor =>
        NoticeColors.TryGetValue(Notice?.Level ?? "warning", out var c) ? c : NoticeColors["warning"];

    public Brush SiteNoticeBackground => NoticeColor.Bg;
    public Brush SiteNoticeBorderBrush => NoticeColor.Border;
    public Brush SiteNoticeAccent => NoticeColor.Accent;

    public void NotifySiteNoticeChanged()
    {
        foreach (var name in new[]
        {
            nameof(HasSiteNotice), nameof(SiteNoticeTitle), nameof(SiteNoticeBody), nameof(HasSiteNoticeLink),
            nameof(SiteNoticeLinkText), nameof(SiteNoticeFlowDirection), nameof(ShowSiteNoticeBanner),
            nameof(SiteNoticeBackground), nameof(SiteNoticeBorderBrush), nameof(SiteNoticeAccent),
        })
            OnPropertyChanged(name);
    }

    public void DismissSiteNotice()
    {
        if (Notice == null) return;
        TrackingService.DismissedSiteNoticeId = Notice.Id;
        OnPropertyChanged(nameof(ShowSiteNoticeBanner));
    }

    /// <summary>
    /// The user chose to use the app without Rust+ (base builder, raid calculator and the other
    /// offline tools). Hides the sign-in overlay until they sign in.
    /// </summary>
    public void SkipRustPlusLogin()
    {
        TrackingService.SkipRustPlusLogin = true;
        _forceShowLoginOverlay = false;
        OnPropertyChanged(nameof(ForceShowLoginOverlay));
        OnPropertyChanged(nameof(ShowLoginOverlay));
    }

    private void TickClock()
    {
        UpdateServerWipe();

        if (_lastStatusRealTime.HasValue && _lastStatusGameTime.HasValue)
        {
            var now = DateTime.UtcNow;
            
            // Timeout: if no server update for > 2 mins, reset display
            if ((now - _lastStatusRealTime.Value).TotalMinutes > 2.0)
            {
                ServerTime = "–"; // This will clear baseline via UpdateInGameTimeProperties
                return;
            }

            double elapsedRealMins = (now - _lastStatusRealTime.Value).TotalMinutes;
            double currentHours = _lastStatusGameTime.Value;
            
            // Use observed speed to extrapolate
            double extrapolatedHours = _serverClock.Advance(currentHours, elapsedRealMins);

            // Update display properties without triggering re-learning
            UpdateDisplayProperties(extrapolatedHours);
        }
    }

    private void UpdateDisplayProperties(double hours)
    {
        int totalMinutes = (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero) % 1440;
        int h = totalMinutes / 60;
        int m = totalMinutes % 60;
        string newTime = $"{h:00}:{m:00}";

        // Update ServerTime string directly if it changed
        if (_serverTime != newTime)
        {
            _serverTime = newTime;
            OnPropertyChanged(nameof(ServerTime));
        }

        // Update countdown
        if (_serverClock.IsPaused)
        {
            IsDay = _serverClock.IsDay(hours);
            TimeUntilNextPhase = "";
            return;
        }
        if (_serverClock.IsDay(hours))
        {
            IsDay = true;
            double remainingGameHours = _serverClock.Sunset - hours;
            double remainingRealMins = remainingGameHours / _serverClock.DaySpeed;
            TimeUntilNextPhase = string.Format(Properties.Resources.UntilNight, FormatDuration(remainingRealMins / 60.0));
        }
        else
        {
            IsDay = false;
            double remainingGameHours;
            if (hours >= _serverClock.Sunset) remainingGameHours = (24 - hours) + _serverClock.Sunrise;
            else remainingGameHours = _serverClock.Sunrise - hours;
            
            double remainingRealMins = remainingGameHours / _serverClock.NightSpeed;
            TimeUntilNextPhase = string.Format(Properties.Resources.UntilDay, FormatDuration(remainingRealMins / 60.0));
        }
    }
    private int _iconsTotal;
    private int _iconsDownloaded;

    public int IconsTotal
    {
        get => _iconsTotal;
        set { _iconsTotal = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDownloadingIcons)); OnPropertyChanged(nameof(IconDownloadProgress)); }
    }

    public int IconsDownloaded
    {
        get => _iconsDownloaded;
        set { _iconsDownloaded = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsDownloadingIcons)); OnPropertyChanged(nameof(IconDownloadProgress)); }
    }

    public bool IsDownloadingIcons => _iconsTotal > 0 && _iconsDownloaded < _iconsTotal;
    public double IconDownloadProgress => _iconsTotal > 0 ? (double)_iconsDownloaded / _iconsTotal * 100 : 0;

    public ObservableCollection<ServerProfile> Servers { get; } = new();

    private bool _isBusy;
    private bool _isPairingBusy;
    private bool _isPairingRunning;

    public bool IsPairingRunning
    {
        get => _isPairingRunning;
        set { _isPairingRunning = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanStartPairing)); OnPropertyChanged(nameof(CanStopPairing)); }
    }

    public bool CanStartPairing => !_isPairingRunning && !IsBusy && !IsPairingBusy;
    public bool CanStopPairing => _isPairingRunning || _isPairingBusy;

    private bool _isTrackingActive;
    public bool IsTrackingActive
    {
        get => _isTrackingActive;
        set { _isTrackingActive = value; OnPropertyChanged(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set { _isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanStartPairing)); OnPropertyChanged(nameof(ShowLoginOverlay)); OnPropertyChanged(nameof(IsGlobalBusyOverlayVisible)); }
    }

    private bool _isConnectionLoading;
    private bool _hasMapImage;
    public bool HasMapImage
    {
        get => _hasMapImage;
        set { if (_hasMapImage == value) return; _hasMapImage = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsMapPreviewVisible)); }
    }

    private bool _isFullConnectRequested;
    public bool IsFullConnectRequested
    {
        get => _isFullConnectRequested;
        set { if (_isFullConnectRequested == value) return; _isFullConnectRequested = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsMapPreviewVisible)); }
    }

    public bool IsMapPreviewVisible => HasMapImage && !IsFullConnectRequested && Selected is { IsFullConnected: false } profile
        && profile.Port != 0 && profile.PlayerToken != "offline"
        // Rust+ cannot be reached: the saved map is freed to use, rather than kept blurred behind the connect card.
        && !profile.ShowsConnectionIssue;
    public bool IsConnectionLoading
    {
        get => _isConnectionLoading;
        set { _isConnectionLoading = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsGlobalBusyOverlayVisible)); }
    }

    private bool _isSoftConnecting;
    public bool IsSoftConnecting
    {
        get => _isSoftConnecting;
        set { if (_isSoftConnecting == value) return; _isSoftConnecting = value; OnPropertyChanged(); }
    }

    private bool _isDeviceStatusChecking;
    public bool IsDeviceStatusChecking
    {
        get => _isDeviceStatusChecking;
        set { if (_isDeviceStatusChecking != value) { _isDeviceStatusChecking = value; OnPropertyChanged(); } }
    }

    private bool _isDeviceSubscribePriming;
    public bool IsDeviceSubscribePriming
    {
        get => _isDeviceSubscribePriming;
        set { if (_isDeviceSubscribePriming != value) { _isDeviceSubscribePriming = value; OnPropertyChanged(); } }
    }

    private int _deviceSubscribeProgress;
    public int DeviceSubscribeProgress
    {
        get => _deviceSubscribeProgress;
        set { if (_deviceSubscribeProgress != value) { _deviceSubscribeProgress = value; OnPropertyChanged(); OnPropertyChanged(nameof(DeviceSubscribeProgressText)); } }
    }

    private int _deviceSubscribeMax = 1;
    public int DeviceSubscribeMax
    {
        get => _deviceSubscribeMax;
        set { if (_deviceSubscribeMax != value) { _deviceSubscribeMax = value; OnPropertyChanged(); OnPropertyChanged(nameof(DeviceSubscribeProgressText)); } }
    }

    private string _deviceSubscribeText = "";
    public string DeviceSubscribeText
    {
        get => _deviceSubscribeText;
        set { if (_deviceSubscribeText != value) { _deviceSubscribeText = value; OnPropertyChanged(); } }
    }

    public string DeviceSubscribeProgressText => $"{DeviceSubscribeProgress} / {DeviceSubscribeMax}";

    private int _deviceStatusProgress;
    public int DeviceStatusProgress
    {
        get => _deviceStatusProgress;
        set { if (_deviceStatusProgress != value) { _deviceStatusProgress = value; OnPropertyChanged(); OnPropertyChanged(nameof(DeviceStatusProgressText)); } }
    }

    private int _deviceStatusMax = 1;
    public int DeviceStatusMax
    {
        get => _deviceStatusMax;
        set { if (_deviceStatusMax != value) { _deviceStatusMax = value; OnPropertyChanged(); OnPropertyChanged(nameof(DeviceStatusProgressText)); } }
    }

    private string _deviceStatusText = "";
    public string DeviceStatusText
    {
        get => _deviceStatusText;
        set { if (_deviceStatusText != value) { _deviceStatusText = value; OnPropertyChanged(); } }
    }

    public string DeviceStatusProgressText => $"{DeviceStatusProgress} / {DeviceStatusMax}";

    public bool IsGlobalBusyOverlayVisible => IsBusy && !IsConnectionLoading;

    private bool _isCloudConnected;
    public bool IsCloudConnected
    {
        get => _isCloudConnected;
        set { _isCloudConnected = value; OnPropertyChanged(); }
    }

    private bool _isPremium;
    public bool IsPremium
    {
        get => _isPremium;
        set { if (_isPremium != value) { _isPremium = value; OnPropertyChanged(); } }
    }

    private string _cloudAccountStatusText = RustPlusDesk.Properties.Resources.GetString("CodeUiNotSignedInSyncAndBackupsUnavailable");
    public string CloudAccountStatusText
    {
        get => _cloudAccountStatusText;
        set { _cloudAccountStatusText = value; OnPropertyChanged(); }
    }

    private string _cloudAccountActionText = "Sign in";
    public string CloudAccountActionText
    {
        get => _cloudAccountActionText;
        set { _cloudAccountActionText = value; OnPropertyChanged(); }
    }

    private bool _isInitializing;
    public bool IsInitializing
    {
        get => _isInitializing;
        set { _isInitializing = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowLoginOverlay)); }
    }

    public bool IsPairingBusy
    {
        get => _isPairingBusy;
        set { _isPairingBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanStartPairing)); OnPropertyChanged(nameof(CanStopPairing)); }
    }

    // Stays true while the listener is down because the last start/listen failed; the status row
    // uses it to mark the state as a fault (red) rather than just "not running" (grey).
    private bool _isPairingFaulted;
    public bool IsPairingFaulted
    {
        get => _isPairingFaulted;
        set { _isPairingFaulted = value; OnPropertyChanged(); }
    }

    private bool _isUpdateAvailable;
    public bool IsUpdateAvailable
    {
        get => _isUpdateAvailable;
        set { _isUpdateAvailable = value; OnPropertyChanged(); }
    }

    private string _updateTag = "";
    public string UpdateTag
    {
        get => _updateTag;
        set { _updateTag = value; OnPropertyChanged(); }
    }

    private bool _isDownloadingUpdate;
    public bool IsDownloadingUpdate
    {
        get => _isDownloadingUpdate;
        set { _isDownloadingUpdate = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanControlUpdateDownload)); }
    }

    private double _updateDownloadProgress;
    public double UpdateDownloadProgress
    {
        get => _updateDownloadProgress;
        set { _updateDownloadProgress = value; OnPropertyChanged(); }
    }

    private string _updateDownloadSpeed = "";
    public string UpdateDownloadSpeed
    {
        get => _updateDownloadSpeed;
        set { _updateDownloadSpeed = value; OnPropertyChanged(); }
    }

    private string _updateDownloadSize = "";
    public string UpdateDownloadSize
    {
        get => _updateDownloadSize;
        set { _updateDownloadSize = value; OnPropertyChanged(); }
    }

    private string _updateDownloadPercentage = "0%";
    public string UpdateDownloadPercentage
    {
        get => _updateDownloadPercentage;
        set { _updateDownloadPercentage = value; OnPropertyChanged(); }
    }

    private string _currentDownloadFile = "";
    public string CurrentDownloadFile
    {
        get => _currentDownloadFile;
        set { _currentDownloadFile = value; OnPropertyChanged(); }
    }

    private bool _isDownloadPaused;
    public bool IsDownloadPaused
    {
        get => _isDownloadPaused;
        set { _isDownloadPaused = value; OnPropertyChanged(); }
    }

    private string _pauseResumeButtonText = "Pause";
    public string PauseResumeButtonText
    {
        get => _pauseResumeButtonText;
        set { _pauseResumeButtonText = value; OnPropertyChanged(); }
    }

    private string _busyText = "";
    public string BusyText
    {
        get => string.IsNullOrEmpty(_busyText) ? Properties.Resources.PleaseWait : _busyText;
        set { _busyText = value; OnPropertyChanged(); }
    }

    private string _steamId64 = "";
    public string SteamId64
    {
        get => _steamId64;
        set { _steamId64 = value; OnPropertyChanged(); }
    }

    public string FcmExpiryText
    {
        get
        {
            if (TrackingService.FcmExpiresAt == null) return Properties.Resources.NoTokenRegistered;
            var remaining = TrackingService.FcmExpiresAt.Value - DateTime.Now;
            if (remaining.TotalDays < 0) return Properties.Resources.TokenExpired;
            return string.Format(Properties.Resources.ExpiresInDays, (int)remaining.TotalDays);
        }
    }

    public int FcmExpiryDays
    {
        get
        {
            if (TrackingService.FcmExpiresAt == null) return -1;
            return (int)(TrackingService.FcmExpiresAt.Value - DateTime.Now).TotalDays;
        }
    }

    public bool IsRustCompanionConnected =>
        TrackingService.IsFcmConfigured() &&
        (!TrackingService.FcmExpiresAt.HasValue || TrackingService.FcmExpiresAt.Value >= DateTime.Now);

    private bool _forceShowLoginOverlay;
    public bool ForceShowLoginOverlay
    {
        get => _forceShowLoginOverlay;
        set { _forceShowLoginOverlay = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowLoginOverlay)); }
    }

    private string _loginOverlayMessage = "";
    public string LoginOverlayMessage
    {
        get => _loginOverlayMessage;
        set 
        { 
            _loginOverlayMessage = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(HasLoginOverlayMessage)); 
        }
    }

    public bool HasLoginOverlayMessage => !string.IsNullOrEmpty(_loginOverlayMessage);

    public void NotifyFcmChanged()
    {
        bool hasValidToken = TrackingService.IsFcmConfigured() &&
                            (!TrackingService.FcmExpiresAt.HasValue || TrackingService.FcmExpiresAt.Value >= DateTime.Now);
        if (hasValidToken)
        {
            // Signed in: a later expiry should ask again rather than stay skipped.
            if (TrackingService.SkipRustPlusLogin) TrackingService.SkipRustPlusLogin = false;
            _forceShowLoginOverlay = false;
            _loginOverlayMessage = "";
            OnPropertyChanged(nameof(ForceShowLoginOverlay));
            OnPropertyChanged(nameof(LoginOverlayMessage));
            OnPropertyChanged(nameof(HasLoginOverlayMessage));
        }

        OnPropertyChanged(nameof(FcmExpiryText));
        OnPropertyChanged(nameof(FcmExpiryDays));
        OnPropertyChanged(nameof(IsRustCompanionConnected));
        OnPropertyChanged(nameof(ShowLoginOverlay));
    }

    public bool ShowLoginOverlay
    {
        get
        {
            // The user chose to use the app without Rust+ until they sign in.
            if (TrackingService.SkipRustPlusLogin) return false;
            if (ForceShowLoginOverlay) return true;

            // Show overlay if no token registered and not currently busy/initializing
            // Show overlay if no valid token exists
            bool hasToken = TrackingService.IsFcmConfigured() &&
                            (!TrackingService.FcmExpiresAt.HasValue || TrackingService.FcmExpiresAt.Value >= DateTime.Now);
            
            // If they have servers loaded, hide the login overlay so they can access their restored profiles!
            if (Servers.Count > 0) return false;

            return !hasToken && !IsBusy && !IsInitializing;
        }
    }
    private ulong? _followingSteamId;
    public ulong? FollowingSteamId
    {
        get => _followingSteamId;
        set 
        { 
            _followingSteamId = value; 
            OnPropertyChanged(); 
            OnPropertyChanged(nameof(IsFollowing));
        }
    }

    public bool IsFollowing => _followingSteamId.HasValue;

    private string _followingPlayerName = "";
    public string FollowingPlayerName
    {
        get => _followingPlayerName;
        set { _followingPlayerName = value; OnPropertyChanged(); }
    }

    private ImageSource? _followingPlayerAvatar;
    public ImageSource? FollowingPlayerAvatar
    {
        get => _followingPlayerAvatar;
        set { _followingPlayerAvatar = value; OnPropertyChanged(); }
    }

    private ServerProfile? _selected;
    public ServerProfile? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            if (_selected != null) _selected.PropertyChanged -= SelectedProfile_PropertyChanged;
            _selected = value;
            IsFullConnectRequested = false;
            if (_selected != null) _selected.PropertyChanged += SelectedProfile_PropertyChanged;
            // Remember this choice so the next startup restores it instead of the first profile.
            if (_selected != null) TrackingService.LastSelectedServerKey = _selected.MatchKey;
            // The "Cloud devices from team" header is not saved; put it back on the list.
            if (_selected?.Devices != null) RustPlusDesk.Services.Devices.DeviceRelay.ArrangeSection(_selected.Devices);
            OnPropertyChanged();                   // "Selected"
            OnPropertyChanged(nameof(IsMapPreviewVisible));
            OnPropertyChanged(nameof(CurrentDevices));
            OnPropertyChanged(nameof(CanDeleteDevice));
            UpdateServerWipe();
        }
    }

    private string _updateStatusText = RustPlusDesk.Properties.Resources.GetString("CheckForUpdates");
    public string UpdateStatusText
    {
        get => _updateStatusText;
        set { _updateStatusText = value; OnPropertyChanged(); }
    }

    private bool _isUpdateStatusExpanded;
    public bool IsUpdateStatusExpanded
    {
        get => _isUpdateStatusExpanded;
        set { _isUpdateStatusExpanded = value; OnPropertyChanged(); }
    }

    private bool _isUpdateProcessing;
    public bool IsUpdateProcessing
    {
        get => _isUpdateProcessing;
        set { _isUpdateProcessing = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanControlUpdateDownload)); }
    }

    public bool CanControlUpdateDownload => IsDownloadingUpdate && !IsUpdateProcessing;

    private void SelectedProfile_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ServerProfile.IsConnected) or nameof(ServerProfile.IsFullConnected)
            or nameof(ServerProfile.Port) or nameof(ServerProfile.PlayerToken)
            or nameof(ServerProfile.ShowsConnectionIssue))
            OnPropertyChanged(nameof(IsMapPreviewVisible));
        if (e.PropertyName == nameof(ServerProfile.WipeTime))
            UpdateServerWipe();
        else if (e.PropertyName == nameof(ServerProfile.HasMissingDevices))
            OnPropertyChanged(nameof(CanDeleteDevice));
    }

    public sealed class StorageSnapshot
    {
        public bool IsToolCupboard { get; init; }
        public int? UpkeepSeconds { get; init; }        // nur TC
        public DateTime SnapshotUtc { get; init; } = DateTime.UtcNow;
        public List<StorageItemVM> Items { get; init; } = new();
    }

    public sealed class StorageItemVM
    {
        public int ItemId { get; init; }
        public string? ShortName { get; init; }
        public int Amount { get; init; }
        public int? MaxStack { get; init; }

        public string Display => MainWindow.ResolveItemName(ItemId, ShortName);
        public ImageSource? Icon => MainWindow.ResolveItemIcon(ItemId, ShortName, 32);
    }

    private string _serverPlayers = "-/-";
    public string ServerPlayers { get => _serverPlayers; set { _serverPlayers = value; OnPropertyChanged(); } }

    private string _serverQueue = "-";
    public string ServerQueue { get => _serverQueue; set { _serverQueue = value; OnPropertyChanged(); } }

    private string _serverTime = "-";
    public string ServerTime 
    { 
        get => _serverTime; 
        set 
        { 
            _serverTime = value; 
            OnPropertyChanged();
            UpdateInGameTimeProperties(value);
        } 
    }

    private bool _isDay = true;
    public bool IsDay 
    { 
        get => _isDay; 
        set 
        { 
            if (_isDay != value)
            {
                _isDay = value; 
                OnPropertyChanged(); 
                OnPropertyChanged(nameof(DayNightIcon));
                OnPropertyChanged(nameof(DayNightColor));
            }
        } 
    }

    public string DayNightIcon => IsDay ? "\uE706" : "\uE708";
    public string DayNightColor => IsDay ? "#FFD166" : "#90CAF9";

    private string _timeUntilNextPhase = "";
    public string TimeUntilNextPhase { get => _timeUntilNextPhase; set { _timeUntilNextPhase = value; OnPropertyChanged(); } }

    private DateTime? _lastStatusRealTime;
    private double? _lastStatusGameTime;
    private string? _lastConnectedServer;

    private ServerClock _serverClock = new();

    public void UpdateServerTime(string timeStr, double? gameHours, double? sunrise = null, double? sunset = null,
        double? dayLengthMinutes = null, double? timeScale = null)
    {
        UpdateInGameTimeProperties(timeStr, gameHours, sunrise, sunset, dayLengthMinutes, timeScale);
        OnPropertyChanged(nameof(ServerTime));
    }

    private void UpdateInGameTimeProperties(string timeStr, double? gameHours = null, double? sunrise = null, double? sunset = null,
        double? dayLengthMinutes = null, double? timeScale = null)
    {
        if (string.IsNullOrWhiteSpace(timeStr) || timeStr == "-" || timeStr == "–")
        {
            TimeUntilNextPhase = "";
            _lastStatusRealTime = null;
            _lastStatusGameTime = null;
            return;
        }

        // Reset learning if server changed
        string currentServer = Selected == null ? "" : $"{Selected.Host}:{Selected.Port}";
        if (currentServer != _lastConnectedServer)
        {
            _lastConnectedServer = currentServer;
            _lastStatusRealTime = null;
            _lastStatusGameTime = null;

            // Relearn from live readings rather than restoring stale rounded estimates.
            _serverClock = new ServerClock();
        }

        try
        {
            if (TimeSpan.TryParse(timeStr, out var ts))
            {
                double currentHours = gameHours ?? ts.TotalHours;
                if (!double.IsFinite(currentHours)) return;
                currentHours = ((currentHours % 24) + 24) % 24;
                DateTime now = DateTime.UtcNow;
                _serverClock.Observe(currentHours, now, sunrise, sunset, dayLengthMinutes, timeScale);

                _lastStatusRealTime = now;
                _lastStatusGameTime = currentHours;

                // Immediately update display
                UpdateDisplayProperties(currentHours);
            }
        }
        catch { }
    }

    private string FormatDuration(double realHours)
    {
        double totalMins = realHours * 60;
        int m = (int)Math.Floor(totalMins);
        int s = (int)Math.Round((totalMins - m) * 60);
        if (s == 60) { m++; s = 0; }
        
        if (m > 0) return string.Format(Properties.Resources.DurationMinutesSeconds, m, s);
        return string.Format(Properties.Resources.DurationSeconds, s);
    }

    private string _serverWipe = "-";
    public string ServerWipe
    {
        get => _serverWipe;
        set
        {
            if (_serverWipe == value) return;
            _serverWipe = value;
            OnPropertyChanged();
        }
    }

    public void UpdateServerWipe()
    {
        if (Selected?.WipeTime is not DateTime wipeTime)
        {
            ServerWipe = "-";
            return;
        }

        var local = (wipeTime.Kind == DateTimeKind.Utc ? wipeTime : wipeTime.ToUniversalTime()).ToLocalTime();
        var days = Math.Max(0, (int)Math.Floor((DateTime.Now - local).TotalDays));
        ServerWipe = $"{local.ToString("g", System.Globalization.CultureInfo.CurrentCulture)} ({days}d ago)";
    }

    // NEU: Abgeleitete Binding-Quelle für die Liste
    public ObservableCollection<SmartDevice>? CurrentDevices
        => Selected?.Devices;

    private IReadOnlyDictionary<string, List<long>>? _currentHotkeys;
    public IReadOnlyDictionary<string, List<long>>? CurrentHotkeys
    {
        get => _currentHotkeys;
        set { _currentHotkeys = value; OnPropertyChanged(); }
    }

    // Auswahl im UI
    private SmartDevice? _selectedDevice;
    public SmartDevice? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (_selectedDevice != value)
            {
                _selectedDevice = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanDeleteDevice));
            }
        }
    }

    public bool CanDeleteDevice => SelectedDevice != null || (Selected?.HasMissingDevices == true);

    public void AddServer(ServerProfile p) => Servers.Add(p);

    public void Load()
    {
        Servers.Clear();
        foreach (var p in StorageService.LoadProfiles())
        {
            p.Devices ??= new ObservableCollection<SmartDevice>(); // niemals null
            p.CameraIds ??= new ObservableCollection<string>();      // NEU: ebenso niemals null
            p.CameraNames ??= new Dictionary<string, string>();
            p.IsConnected = false; // Reset connection state on load
            Servers.Add(p);
        }

        // WICHTIG: Vorauswahl, sonst bleibt CurrentDevices=null
        // Restore the last selected server across restarts; fall back to the first profile.
        if (Servers.Count > 0 && Selected == null)
        {
            var lastKey = TrackingService.LastSelectedServerKey;
            Selected = (!string.IsNullOrEmpty(lastKey)
                ? Servers.FirstOrDefault(s => s.MatchKey == lastKey)
                : null) ?? Servers[0];
        }
    }


    public void NotifyCamerasChanged() => OnPropertyChanged(nameof(Selected));
    public void Save()
    {
        StorageService.SaveProfiles(Servers);
        Saved?.Invoke();
    }

    /// <summary>After every save, so the cloud can follow what was edited (see CloudAutomationSync).</summary>
    public event Action? Saved;

    private bool _isLogicDiscordAvailable;
    /// <summary>
    /// Whether the Logic Engine offers "Send to Discord": only with somewhere for it to arrive,
    /// the Advanced Discord Bot or a Discord webhook.
    /// </summary>
    public bool IsLogicDiscordAvailable
    {
        get => _isLogicDiscordAvailable;
        set { if (_isLogicDiscordAvailable != value) { _isLogicDiscordAvailable = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // HILFSMETHODE: UI anstupsen, wenn Devices in-place aktualisiert wurden
    public void NotifyDevicesChanged()
    {
        Selected?.NotifyMissingDevicesChanged();
        OnPropertyChanged(nameof(CurrentDevices));
        OnPropertyChanged(nameof(CanDeleteDevice));
    }

    public void NotifyHotkeysChanged()
        => OnPropertyChanged(nameof(CurrentHotkeys));
}
