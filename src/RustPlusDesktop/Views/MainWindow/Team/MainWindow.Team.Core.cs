using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RustPlusDesk.Services;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    private System.Windows.Threading.DispatcherTimer? _teamTimer;
    private System.Windows.Threading.DispatcherTimer? _afkTimer;
    public ObservableCollection<TeamMemberVM> TeamMembers { get; } = new();

    private readonly ConcurrentDictionary<ulong, ImageSource> _avatarCache = new();

    // Death log: detects team-member deaths across successive team-info snapshots.
    private readonly RustPlusDesk.Services.Deaths.DeathTracker _deathTracker = new();
    private string? _deathTrackerServerKey;

    private RustPlusClientReal? _real => _rust as RustPlusClientReal;

    public sealed class TeamMemberVM : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        public int MissingCount { get; set; }
        public ulong SteamId { get; init; }
        private bool _afkAlertSent;
        public bool HasReturnedFromAfk { get; set; }
        public TimeSpan ReturnedAfkDuration { get; set; }

        private string _name = "(player)";
        public string Name
        {
            get => _name;
            set 
            { 
                if (_name == value) return; 
                _name = value; 
                OnChanged(nameof(Name)); 
                OnChanged(nameof(DisplayName)); 
            }
        }

        private bool _abbreviate;
        public bool Abbreviate
        {
            get => _abbreviate;
            set
            {
                if (_abbreviate == value) return;
                _abbreviate = value;
                OnChanged(nameof(Abbreviate));
                OnChanged(nameof(DisplayName));
                OnChanged(nameof(DisplaySteamId));
            }
        }

        public string DisplayName
        {
            get
            {
                if (!Abbreviate || string.IsNullOrWhiteSpace(Name)) return Name;
                return Name.Length > 0 ? Name.Substring(0, 1) + "..." : Name;
            }
        }

        public string DisplaySteamId
        {
            get
            {
                var s = SteamId.ToString();
                if (!Abbreviate) return s;
                if (s.Length <= 3) return s + "...";
                return s.Substring(0, 3) + "...";
            }
        }

        private bool _isLeader;
        public bool IsLeader
        {
            get => _isLeader;
            set { if (_isLeader == value) return; _isLeader = value; OnChanged(nameof(IsLeader)); }
        }

        private bool _isOnline;
        public bool IsOnline
        {
            get => _isOnline;
            set
            {
                if (_isOnline == value) return;
                _isOnline = value;
                OnChanged(nameof(IsOnline));
                OnChanged(nameof(IsOnlineAndAlive));
            }
        }

        private bool _isDead;
        public bool IsDead
        {
            get => _isDead;
            set
            {
                if (_isDead == value) return;
                _isDead = value;
                OnChanged(nameof(IsDead));
                OnChanged(nameof(IsOnlineAndAlive));
            }
        }

        public bool IsOnlineAndAlive => IsOnline && !IsDead;

        public double? X { get; set; }
        public double? Y { get; set; }

        private DateTime _lastMoveTime = DateTime.UtcNow;
        public DateTime LastMoveTime => _lastMoveTime;

        private bool _isAfk;
        public bool IsAfk
        {
            get => _isAfk;
            set { if (_isAfk == value) return; _isAfk = value; OnChanged(nameof(IsAfk)); }
        }

        private string _afkText = string.Empty;
        public string AfkText
        {
            get => _afkText;
            set { if (_afkText == value) return; _afkText = value; OnChanged(nameof(AfkText)); }
        }

        public void SetPosition(double? x, double? y)
        {
            if (x == null || y == null)
            {
                X = x;
                Y = y;
                return;
            }
            if (X != null && Y != null)
            {
                double dx = X.Value - x.Value;
                double dy = Y.Value - y.Value;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist > 0.05)
                {
                    if (_afkAlertSent)
                    {
                        HasReturnedFromAfk = true;
                        ReturnedAfkDuration = DateTime.UtcNow - _lastMoveTime;
                        _afkAlertSent = false;
                    }
                    _lastMoveTime = DateTime.UtcNow;
                }
            }
            else
            {
                _lastMoveTime = DateTime.UtcNow;
            }
            X = x;
            Y = y;
        }

        public bool UpdateAfkState(DateTime now, int alertThresholdMinutes)
        {
            if (!IsOnline || IsDead)
            {
                _lastMoveTime = now;
                IsAfk = false;
                AfkText = string.Empty;
                _afkAlertSent = false;
                HasReturnedFromAfk = false;
                return false;
            }

            var elapsed = now - _lastMoveTime;
            if (elapsed.TotalMinutes >= 5)
            {
                IsAfk = true;
                int totalSecs = (int)elapsed.TotalSeconds;
                int mins = totalSecs / 60;
                int secs = totalSecs % 60;
                AfkText = $"AFK: {mins}:{secs:D2}";
            }
            else
            {
                IsAfk = false;
                AfkText = string.Empty;
            }

            if (elapsed.TotalMinutes >= alertThresholdMinutes)
            {
                if (!_afkAlertSent)
                {
                    _afkAlertSent = true;
                    return true;
                }
            }
            else
            {
                _afkAlertSent = false;
            }

            return false;
        }

        private ImageSource? _avatar;
        public ImageSource? Avatar
        {
            get => _avatar;
            set { if (_avatar == value) return; _avatar = value; OnChanged(nameof(Avatar)); }
        }

        private bool _showMarkers = true;
        public bool ShowMarkers
        {
            get => _showMarkers;
            set { if (_showMarkers == value) return; _showMarkers = value; OnChanged(nameof(ShowMarkers)); }
        }
    }

    private readonly Dictionary<ulong, (double x, double y, string name)> _lastPlayersBySid = new();
    private readonly Dictionary<ulong, (bool online, bool dead)> _lastPresence = new();
    private ulong _mySteamId => (ulong.TryParse(_vm?.SteamId64, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0UL);

    private readonly ConcurrentDictionary<ulong, string> _steamNames = new();
    private DateTime _lastTeamRefresh = DateTime.MinValue;
    private string? _lastCloudPresenceSignature;
    private DateTime _lastPresenceUploadTime = DateTime.MinValue;
    private bool _hasCriticalPresenceChange;

    private void StartTeamPolling()
    {
        _teamConnectionSessionId++;
        StartPlayerWipeTrackerSession();
        _ = RefreshPlayerWipeTrackerCapabilitiesAsync();
        if (_teamTimer != null) return;
        _teamTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TeamPollInterval
        };
        _teamTimer.Tick += TeamTimer_Tick;
        // Stagger start by 3s to avoid timer burst at connect time
        // The team was read during the connect; the clan is read here once, since its poll waits 5 minutes.
        _ = Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => Dispatcher.InvokeAsync(async () =>
        {
            if (_teamTimer == null) return;
            _teamTimer.Start();
            if (_lastClanPoll == DateTime.MinValue)
            {
                _lastClanPoll = DateTime.UtcNow;
                await LoadClanAsync();
            }
        }));

        _afkTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _afkTimer.Tick += AfkTimer_Tick;
        _afkTimer.Start();
    }

    private void StopTeamPolling()
    {
        NotifyTeamFeatureServerDisconnected(_teamConnectionSessionId);
        StopPlayerWipeTrackerSession();

        var t = _teamTimer;
        if (t != null)
        {
            t.Tick -= TeamTimer_Tick;
            t.Stop();
            _teamTimer = null;
        }

        var at = _afkTimer;
        if (at != null)
        {
            at.Tick -= AfkTimer_Tick;
            at.Stop();
            _afkTimer = null;
        }

        _lastCloudPresenceSignature = null;
        ResetTeamFeatureMasterSyncState();
        Dispatcher.Invoke(() => ClearTeamMapNotes());
    }

    private void AfkTimer_Tick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        foreach (var m in TeamMembers)
        {
            if (m.UpdateAfkState(now, TrackingService.AfkAlertMinutes))
            {
                if (_announceSpawns && TrackingService.AnnouncePlayerAfk)
                {
                    string dispName = GetDisplayPlayerName(m.Name);
                    string chatText = AlertTemplateService.GetFormattedAlert("AlertPlayerAfk", dispName, TrackingService.AfkAlertMinutes);
                    string discordText = $"💤 {chatText}";
                    _ = SendTeamChatSafeAsync(chatText, discordText: discordText);
                }
            }

            if (m.HasReturnedFromAfk)
            {
                m.HasReturnedFromAfk = false;
                if (_announceSpawns && TrackingService.AnnouncePlayerAfkReturn)
                {
                    string dispName = GetDisplayPlayerName(m.Name);
                    string durationStr = $"{(int)m.ReturnedAfkDuration.TotalHours:D2}:{m.ReturnedAfkDuration.Minutes:D2}";
                    string chatText = AlertTemplateService.GetFormattedAlert("AlertPlayerAfkReturn", dispName, durationStr);
                    string discordText = $"🏃 {chatText}";
                    _ = SendTeamChatSafeAsync(chatText, discordText: discordText);
                }
            }
        }
    }

    private int _teamPollBusy = 0;

    // Fallback only: the teamChanged push reloads the team at once, and the 3 s marker poll moves the members.
    private static readonly TimeSpan TeamPollInterval = TimeSpan.FromSeconds(30);
    // Fallback only: the clanChanged push reloads the clan at once.
    private static readonly TimeSpan ClanPollInterval = TimeSpan.FromMinutes(5);

    private async void TeamTimer_Tick(object? sender, EventArgs e)
    {
        await RefreshTeamNowAsync();

        if (DateTime.UtcNow - _lastClanPoll > ClanPollInterval)
        {
            _lastClanPoll = DateTime.UtcNow;
            await LoadClanAsync();
        }
    }

    /// <summary>Reads the team once and updates everything that hangs off it. Skipped while a read runs.</summary>
    private async Task RefreshTeamNowAsync()
    {
        if (System.Threading.Interlocked.Exchange(ref _teamPollBusy, 1) == 1) return;
        try
        {
            await LoadTeamAsync();
            await EvaluateDeviceAutomationAsync();
        }
        finally { System.Threading.Interlocked.Exchange(ref _teamPollBusy, 0); }
        CenterMiniMapOnPlayer();
    }

    /// <summary>
    /// Moves the team members to their positions from the marker poll, which runs every 3 s, so the AFK check,
    /// the device automation and the mini-map do not wait for the 30 s team poll. Online and dead states still
    /// come from the team read.
    /// </summary>
    private void ApplyMarkerPositionsToTeam(IReadOnlyList<RustPlusClientReal.DynMarker> markers)
    {
        if (TeamMembers.Count == 0) return;

        bool moved = false;
        foreach (var marker in markers)
        {
            if (marker.Type != 1 || marker.SteamId == 0) continue;
            var member = TeamMembers.FirstOrDefault(m => m.SteamId == marker.SteamId);
            if (member == null) continue;
            if (member.X == marker.X && member.Y == marker.Y) continue;
            member.SetPosition(marker.X, marker.Y);
            moved = true;
        }

        if (!moved) return;
        _ = EvaluateDeviceAutomationAsync();
        CenterMiniMapOnPlayer();
    }

    private async Task EnsureAvatarAsync(TeamMemberVM vm)
    {
        if (!_avatarLoading.Add(vm.SteamId)) return;
        try
        {
            await LoadAvatarAsync(vm).ConfigureAwait(false);

            if (vm.Avatar != null)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    foreach (var kv in _dynEls.ToList())
                    {
                        if (kv.Value is FrameworkElement fe &&
                            fe.Tag is PlayerMarkerTag t &&
                            t.SteamId == vm.SteamId)
                        {
                            var el = fe;
                            UpdatePlayerMarker(ref el, kv.Key, vm.SteamId, vm.Name, vm.IsOnline, vm.IsDead);
                            ApplyCurrentOverlayScale(el);
                        }
                    }

                    if (vm.SteamId == _mySteamId)
                    {
                        _vm.MyAvatar = vm.Avatar;
                    }
                    RedrawDeathPins();
                });

                _avatarNextTry.Remove(vm.SteamId);
            }
            else
            {
                _avatarNextTry[vm.SteamId] = DateTime.UtcNow + AvatarRetryInterval;
            }
        }
        catch
        {
            _avatarNextTry[vm.SteamId] = DateTime.UtcNow + AvatarRetryInterval;
        }
        finally
        {
            _avatarLoading.Remove(vm.SteamId);
        }
    }

    // Feed each team-info snapshot to the death tracker and record what it finds:
    // always to the local log, and to the shared cloud log for premium accounts.
    private async Task ProcessDeathsAsync(RustPlusClientReal.TeamInfo team)
    {
        var serverKey = GetServerKey();
        if (string.IsNullOrEmpty(serverKey))
            return;

        // Switching servers starts a fresh baseline so old state can't leak across.
        if (serverKey != _deathTrackerServerKey)
        {
            _deathTracker.Reset();
            _deathTrackerServerKey = serverKey;
        }

        // Monuments + bases both compare in world space; grid reuses the app's math.
        var classifier = new RustPlusDesk.Services.Deaths.DeathLocationClassifier(
            BuildMonumentZones(), (x, y) => ResolveBaseAt(team, x, y), (x, y) => GetGridLabel(x, y), IsWaterAt);

        var deaths = _deathTracker.Observe(team, classifier);
        foreach (var death in deaths)
        {
            // Our own: the dock offers to write down who did it, and needs the time the game
            // gave for the death to file the name under.
            if (death.SteamId == _mySteamId) _lastOwnDeathAt = death.DeathTime;

            try
            {
                await RustPlusDesk.Services.Deaths.DeathReporter.ReportAsync(death, serverKey);
            }
            catch
            {
                // Reporting must never break the team refresh.
            }
        }

        // Refresh the map heatmap so a new death shows up live.
        if (deaths.Count > 0 && _showDeathHeatmap)
            RedrawDeathHeatmap();
    }

    // Open the in-app death stats window (reads the local death log for this server).
    // Feeds the embedded Death Stats workspace the current server key. Called when the
    // Death Stats tab becomes active (mirrors the Raid Calculator overlay flow).
    private void OpenDeathStatsWorkspace()
    {
        try
        {
            DeathStatsControl.Initialize(GetServerKey());
        }
        catch
        {
            // Opening the stats view must never crash the app.
        }
    }

    // Radius (world units) around a base map note that still counts as "at base".
    private const double BaseRadiusWorld = 90.0;

    // Rust+ map-note icon index for the Home/base marker (see GetMapNoteIcon).
    private const int HomeNoteIcon = 2;

    // Resolve whether a death happened at a team base marker. Those markers are
    // in-game team map notes (placed by the leader/players), which come through
    // in world coordinates — the same space as the death — so we compare directly,
    // no map transform needed. Returns the note label, or null when not at a base.
    private string? ResolveBaseAt(RustPlusClientReal.TeamInfo team, double worldX, double worldY)
    {
        if (team == null)
            return null;

        string? best = null;
        double bestDistance = double.MaxValue;

        foreach (var note in EnumerateBaseNotes(team))
        {
            double dx = worldX - note.X;
            double dy = worldY - note.Y;
            double distance = Math.Sqrt((dx * dx) + (dy * dy));
            if (distance <= BaseRadiusWorld && distance < bestDistance)
            {
                bestDistance = distance;
                best = string.IsNullOrWhiteSpace(note.Label) ? "Base" : note.Label;
            }
        }

        return best;
    }

    /// <summary>Team map notes that mark a base (Home icon), leader + members.</summary>
    private static IEnumerable<RustPlusClientReal.TeamInfo.MapNote> EnumerateBaseNotes(RustPlusClientReal.TeamInfo team)
    {
        if (team.LeaderMapNotes != null)
        {
            foreach (var note in team.LeaderMapNotes)
            {
                if (note.Icon == HomeNoteIcon)
                    yield return note;
            }
        }

        if (team.MapNotes != null)
        {
            foreach (var note in team.MapNotes)
            {
                if (note.Icon == HomeNoteIcon)
                    yield return note;
            }
        }
    }

    // Monuments come from the map (GetMapWithMonumentsAsync) in world coordinates,
    // the same space as death positions, so they compare directly. The radius is
    // generous per monument so "died approaching the monument" still counts.
    private IReadOnlyList<RustPlusDesk.Services.Deaths.DeathZone> BuildMonumentZones()
    {
        var zones = new List<RustPlusDesk.Services.Deaths.DeathZone>(_monData.Count);
        foreach (var (x, y, name) in _monData)
        {
            // Resolve names exactly like the map does: NormalizeMonName for the
            // canonical key, Beautify for the human display name (turns
            // "fishing_village_display_name" into "Fishing Village").
            var key = NormalizeMonName(name, out var variant);
            if (string.IsNullOrWhiteSpace(key))
                continue;

            // Train tunnels are scattered all over the map and are tiny, so their
            // marker would win the nearest-monument check over the real monument
            // they sit next to (e.g. a tunnel entrance at Harbor). Skip them — but
            // keep real "tunnel" monuments like Military Tunnels.
            if (key.Contains("train tunnel") || key.Contains("tunnel entrance"))
                continue;

            var nice = Beautify(name);
            var display = string.IsNullOrEmpty(variant) ? nice : $"{nice} ({variant})";
            zones.Add(new RustPlusDesk.Services.Deaths.DeathZone(x, y, MonumentRadiusFor(key), display));
        }

        return zones;
    }

    // Approximate monument footprints (world units). Big monuments get a wider
    // radius; everything else uses a generous default of ~one grid cell.
    private static double MonumentRadiusFor(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("launch")) return 250.0;
        if (n.Contains("airfield")) return 200.0;
        if (n.Contains("power plant") || n.Contains("water treatment") ||
            n.Contains("train yard") || n.Contains("military base") || n.Contains("arctic"))
            return 180.0;
        if (n.Contains("harbor") || n.Contains("harbour")) return 160.0;
        if (n.Contains("oil rig")) return 120.0;
        return 130.0;
    }

    private async Task LoadTeamAsync()
    {
        if (_real is null) return;

        try
        {
            var team = await _real.GetTeamInfoAsync();
            if (team is null) return;

            _lastTeamInfo = team;

            // Detect + record any team-member deaths in this snapshot (fire-and-forget).
            _ = ProcessDeathsAsync(team);

            var leaderId = team.LeaderSteamId;
            foreach (var m in TeamMembers) m.MissingCount++;

            var avatarTasks = new List<Task>();
            foreach (var m in team.Members)
            {
                var sid = m.SteamId;
                if (sid == 0) continue;

                var vm = TeamMembers.FirstOrDefault(t => t.SteamId == sid);
                if (vm == null)
                {
                    vm = new TeamMemberVM { SteamId = sid, Abbreviate = _abbreviateNames };
                    vm.PropertyChanged += TeamMember_PropertyChanged;
                    TeamMembers.Add(vm);
                    _hasCriticalPresenceChange = true;
                    // More than just yourself in the list.
                    if (TeamMembers.Count > 1) Ach.Unlock(Ach.TeamMate);
                }
                else
                {
                    vm.PropertyChanged -= TeamMember_PropertyChanged;
                    vm.PropertyChanged += TeamMember_PropertyChanged;
                }

                if (vm.Avatar == null)
                {
                    avatarTasks.Add(LoadAvatarAsync(vm));
                    if (CanTryAvatar(sid))
                    {
                        avatarTasks.Add(EnsureAvatarAsync(vm));
                    }
                }

                vm.MissingCount = 0;

                var hadPrev = _lastPresence.TryGetValue(sid, out var prev);

                // Rust+ sometimes sends a member without a name. Fall back to a name already
                // resolved for that SteamID, and otherwise keep whatever the card shows rather
                // than resetting a resolved name to the placeholder on every refresh.
                if (!string.IsNullOrWhiteSpace(m.Name))
                    vm.Name = m.Name!;
                else if (_steamNames.TryGetValue(sid, out var knownName) && !string.IsNullOrWhiteSpace(knownName))
                    vm.Name = knownName;
                if (vm.Name == "(player)")
                    _ = LoadTeamMemberSteamNameAsync(vm);
                vm.IsLeader = leaderId != 0 && sid == leaderId;
                vm.IsOnline = m.Online;
                vm.IsDead = m.Dead;
                vm.SetPosition(m.X, m.Y);

                var now = (m.Online, m.Dead);
                _lastPresence[sid] = now;

                if (sid == _mySteamId)
                {
                    _vm.MyAvatar = vm.Avatar;
                }

                if (hadPrev && prev != now)
                {
                    _hasCriticalPresenceChange = true;
                    _ = AnnouncePresenceChangeAsync(vm, prev, now);
                }
            }

            ObservePlayerWipeTracker(team);

            for (int i = TeamMembers.Count - 1; i >= 0; i--)
                if (TeamMembers[i].MissingCount > 2)
                {
                    TeamMembers[i].PropertyChanged -= TeamMember_PropertyChanged;
                    TeamMembers.RemoveAt(i);
                    _hasCriticalPresenceChange = true;
                }

            if (_vm.FollowingSteamId.HasValue && !TeamMembers.Any(t => t.SteamId == _vm.FollowingSteamId.Value))
            {
                Dispatcher.Invoke(() => StopTracking());
            }
            else if (!_vm.FollowingSteamId.HasValue && !string.IsNullOrEmpty(GetServerKey()) && 
                     Services.TrackingService.Settings.ServerFollowingSteamId.TryGetValue(GetServerKey(), out var savedSteamId))
            {
                var member = TeamMembers.FirstOrDefault(t => t.SteamId == savedSteamId);
                if (member != null)
                {
                    _vm.FollowingSteamId = savedSteamId;
                    _vm.FollowingPlayerName = member.Name;
                    _vm.FollowingPlayerAvatar = member.Avatar;
                }
            }

            // Cleanup subscriptions of players who left the team on the UI thread
            var currentTeamIds = TeamMembers.Select(tm => tm.SteamId).ToHashSet();
            await Dispatcher.InvokeAsync(() =>
            {
                var toRemoveSubs = _visibleOverlayOwners.Where(id => id != _mySteamId && !currentTeamIds.Contains(id)).ToList();
                if (toRemoveSubs.Count > 0)
                {
                    foreach (var id in toRemoveSubs)
                    {
                        _visibleOverlayOwners.Remove(id);
                        _teammatePollStates.Remove(id);
                        if (_playerOverlayElements.TryGetValue(id, out var listToHide))
                        {
                            foreach (var fe in listToHide)
                                RemoveFromMapLayers(fe);
                            _playerOverlayElements.Remove(id);
                        }
                        _overlaySpaceByPlayer.Remove(id);
                    }
                    RebuildOverlayTeamBar();
                    UpdateSubscriptionDock();
                    UpdateSavedSubscriptionsInProfile();
                }
            });

            var cloudTeamMembers = TeamMembers.Select(t => new RustPlusDesk.Services.Auth.SupabaseAuthManager.CloudTeamMemberDto
                {
                    SteamId = t.SteamId.ToString(),
                    Name = t.Name,
                    IsOnline = t.IsOnline,
                    IsDead = t.IsDead,
                    IsLeader = t.IsLeader
                }).ToList();

            var serverKey = GetServerKey();
            var serverName = _vm.Selected?.Name;
            var cloudPresenceSignature = BuildCloudPresenceSignature(serverKey, serverName, cloudTeamMembers);
            var timeSinceLast = DateTime.UtcNow - _lastPresenceUploadTime;
            bool forcePeriodicUpload = timeSinceLast >= CloudTrafficPolicy.PresenceInterval(WindowState == WindowState.Minimized);
            if (cloudPresenceSignature != _lastCloudPresenceSignature || forcePeriodicUpload)
            {
                if (_hasCriticalPresenceChange || forcePeriodicUpload || timeSinceLast.TotalSeconds >= 15)
                {
                    _lastCloudPresenceSignature = cloudPresenceSignature;
                    _lastPresenceUploadTime = DateTime.UtcNow;
                    _hasCriticalPresenceChange = false;
                    _ = RustPlusDesk.Services.Auth.SupabaseAuthManager.UpdatePresenceAsync(
                        serverKey,
                        serverName,
                        cloudTeamMembers);
                }
            }

            if (ShouldSyncTeamFeatureMasterForCurrentState(cloudPresenceSignature))
                _ = SyncTeamFeatureMasterAsync();

            if (avatarTasks.Count > 0)
            {
                try { await Task.WhenAll(avatarTasks); } catch { }
            }

            await Dispatcher.InvokeAsync(() =>
            {
                RedrawTeamMapNotes(team);
            });
        }
        catch (Exception ex)
        {
            AppendLog("[team] " + ex.Message);
        }

        await Dispatcher.InvokeAsync(() =>
        {
            RedrawDeathPins();
        });

        if (_overlayToolsVisible)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                RebuildOverlayTeamBar();
            });
        }
    }

    private static string BuildCloudPresenceSignature(
        string? serverKey,
        string? serverName,
        IReadOnlyCollection<RustPlusDesk.Services.Auth.SupabaseAuthManager.CloudTeamMemberDto> teamMembers)
    {
        var team = string.Join(";",
            teamMembers
                .OrderBy(t => t.SteamId, StringComparer.Ordinal)
                .Select(t => string.Join("|",
                    t.SteamId,
                    t.Name ?? "",
                    t.IsOnline ? "1" : "0",
                    t.IsDead ? "1" : "0",
                    t.IsLeader ? "1" : "0")));

        return $"{serverKey ?? ""}#{serverName ?? ""}#{team}";
    }

    private async Task AnnouncePresenceChangeAsync(TeamMemberVM vm, (bool online, bool dead) prev, (bool online, bool dead) now)
    {
        try
        {
            if (prev.online != now.online && _announceSpawns)
            {
                bool isSelf = vm.SteamId == _mySteamId;
                bool shouldAnnounce = now.online ? TrackingService.AnnouncePlayerOnline : TrackingService.AnnouncePlayerOffline;

                if (shouldAnnounce)
                {
                    var where = (vm.X.HasValue && vm.Y.HasValue) ? GetGridLabel(vm.X.Value, vm.Y.Value) : Properties.Resources.Unknown;
                    var dispName = GetDisplayPlayerName(vm.Name);
                    var txt = now.online ? AlertTemplateService.GetFormattedAlert("AlertPlayerOnlineWithPos", dispName, where) : AlertTemplateService.GetFormattedAlert("AlertPlayerOffline", dispName);
                    await SendTeamChatSafeAsync(txt);
                }
            }

            if (prev.dead != now.dead)
            {
                double? px = vm.X, py = vm.Y;
                if ((!px.HasValue || !py.HasValue) && TryResolvePosFromDynMarkers(vm.SteamId, out var dx, out var dy))
                {
                    px = dx;
                    py = dy;
                }

                if (_announceSpawns)
                {
                    bool isSelf = vm.SteamId == _mySteamId;
                    bool shouldAnnounce = false;

                    if (prev.dead != now.dead)
                    {
                        if (now.dead) shouldAnnounce = isSelf ? TrackingService.AnnouncePlayerDeathSelf : TrackingService.AnnouncePlayerDeathTeam;
                        else shouldAnnounce = isSelf ? TrackingService.AnnouncePlayerRespawnSelf : TrackingService.AnnouncePlayerRespawnTeam;
                    }

                    if (shouldAnnounce)
                    {
                        var where = (px.HasValue && py.HasValue) ? GetGridLabel(px.Value, py.Value) : Properties.Resources.Unknown;
                        var dispName = GetDisplayPlayerName(vm.Name);
                        var txt = now.dead ? AlertTemplateService.GetFormattedAlert("AlertPlayerDied", dispName, where) : AlertTemplateService.GetFormattedAlert("AlertPlayerRespawned", dispName, where);
                        await SendTeamChatSafeAsync(txt);
                    }
                }

                if (now.dead && px.HasValue && py.HasValue)
                {
                    if (_vm?.Selected != null)
                    {
                        var list = _vm.Selected.DeathMarkers;
                        bool isSelf = vm.SteamId == _mySteamId;

                        var newMarker = new Models.DeathMarkerData
                        {
                            Id = Guid.NewGuid(),
                            SteamId = vm.SteamId,
                            OriginalName = vm.Name,
                            TimeOfDeath = DateTime.Now,
                            X = px.Value,
                            Y = py.Value
                        };
                        
                        list.Add(newMarker);
                        
                        // Apply limits
                        int selfMax = TrackingService.MaxSelfDeathMarkers;
                        int teamMax = TrackingService.MaxTeamDeathMarkers;
                        
                        var myMarkers = list.Where(m => m.SteamId == _mySteamId).OrderByDescending(m => m.TimeOfDeath).ToList();
                        while (myMarkers.Count > selfMax)
                        {
                            var oldest = myMarkers.Last();
                            list.Remove(oldest);
                            myMarkers.Remove(oldest);
                        }

                        var teamGroups = list.Where(m => m.SteamId != _mySteamId).GroupBy(m => m.SteamId);
                        foreach (var group in teamGroups)
                        {
                            var teamMarkers = group.OrderByDescending(m => m.TimeOfDeath).ToList();
                            while (teamMarkers.Count > teamMax)
                            {
                                var oldest = teamMarkers.Last();
                                list.Remove(oldest);
                                teamMarkers.Remove(oldest);
                            }
                        }

                        _vm.Save();
                        RedrawDeathPins();
                    }
                }
            }
        }
        catch
        {
        }
    }

    private static ImageSource? BytesToImage(byte[] bytes)
    {
        try
        {
            var bi = new BitmapImage();
            using var ms = new MemoryStream(bytes);
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch
        {
            return null;
        }
    }

    private async Task LoadAvatarAsync(TeamMemberVM vm)
    {
        try
        {
            if (vm.SteamId == 0 || vm.Avatar != null) return;

            if (_avatarCache.TryGetValue(vm.SteamId, out var cached) && cached != null)
            {
                vm.Avatar = cached;
                return;
            }

            var img = await AvatarLoader.GetOrLoadAvatarAsync(vm.SteamId);
            if (img != null)
            {
                _avatarCache[vm.SteamId] = img;
                vm.Avatar = img;
            }
        }
        catch (Exception ex)
        {
            AppendLog($"[avatar] {vm.SteamId}: {ex.Message}");
        }
    }

    private void TeamItem_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TeamMemberVM vm)
            CenterOnMember(vm);
    }

    private void Team_Center_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TeamMemberVM vm)
            CenterOnMember(vm);
    }

    private void Team_Follow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is TeamMemberVM vm)
        {
            StartFollowing(vm.SteamId, vm.DisplayName);
        }
    }

    private void StartFollowing(ulong steamId, string name)
    {
        Ach.Unlock(Ach.FollowMe);
        if (_vm.FollowingSteamId == steamId)
        {
            StopTracking();
            return;
        }

        _vm.FollowingSteamId = steamId;
        _vm.FollowingPlayerName = name;
        
        var member = TeamMembers.FirstOrDefault(t => t.SteamId == steamId);
        _vm.FollowingPlayerAvatar = member?.Avatar;

        AppendLog($"Following {name} on map.");
        
        if (!string.IsNullOrEmpty(GetServerKey()))
        {
            Services.TrackingService.Settings.ServerFollowingSteamId[GetServerKey()] = steamId;
            Services.TrackingService.SaveDB();
        }
        
        // Immediate center
        if (TryResolvePosFromDynMarkers(steamId, out var x, out var y))
        {
            CenterMapOnWorld(x, y, true);
        }
        else if (TeamMembers.FirstOrDefault(t => t.SteamId == steamId) is { X: { } tx, Y: { } ty })
        {
            CenterMapOnWorld(tx, ty, true);
        }
    }

    private void Team_OpenProfile_Click(object sender, RoutedEventArgs e)
    {
        var vm = VMFromSender(sender);
        if (vm == null) return;
        try
        {
            var url = $"https://steamcommunity.com/profiles/{vm.SteamId}";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private bool IAmLeaderNow() => TeamMembers.Any(t => t.SteamId == _mySteamId && t.IsLeader);

    private TeamMemberVM? VMFromSender(object sender)
        => (sender as FrameworkElement)?.DataContext as TeamMemberVM ?? TeamList?.SelectedItem as TeamMemberVM;

    private async void Team_Promote_Click(object sender, RoutedEventArgs e)
    {
        var vm = VMFromSender(sender);
        if (vm == null) return;
        if (!IAmLeaderNow()) { AppendLog("Only Leader can promote."); return; }
        if (vm.SteamId == _mySteamId) return;
        try { if (_real is RustPlusClientReal real) await real.PromoteToLeaderAsync(vm.SteamId); }
        catch (Exception ex) { AppendLog("[team] promote error: " + ex.Message); }
    }

    private void CenterOnMember(TeamMemberVM vm)
    {
        if (vm.X.HasValue && vm.Y.HasValue)
        {
            CenterMapOnWorld(vm.X.Value, vm.Y.Value);
            return;
        }
        if (TryResolvePosFromDynMarkers(vm.SteamId, out var x, out var y))
        {
            CenterMapOnWorld(x, y);
            return;
        }
        MessageBox.Show(Properties.Resources.NoPositionAvailable);    }

    private bool TryResolvePosFromDynMarkers(ulong sid, out double x, out double y)
    {
        if (_lastPlayersBySid.TryGetValue(sid, out var pos))
        {
            x = pos.x;
            y = pos.y;
            return true;
        }

        x = y = 0;
        return false;
    }

    /// <summary>
    /// Removes a member from the team. Same gate as promoting — the game only
    /// accepts it from the leader — but with a confirmation in front of it,
    /// because this one cannot be taken back by whoever pressed it: getting
    /// someone in again needs an invite from inside the game.
    /// </summary>
    private async void Team_Kick_Click(object sender, RoutedEventArgs e)
    {
        var vm = VMFromSender(sender);
        if (vm == null) return;
        if (!IAmLeaderNow()) { AppendLog("Only Leader can kick."); return; }
        if (vm.SteamId == _mySteamId) return;

        var confirm = MessageBox.Show(
            Window.GetWindow(this),
            string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                RustPlusDesk.Helpers.Loc.Text("KickFromTeamConfirm", "Remove {0} from the team?"),
                vm.Name),
            RustPlusDesk.Helpers.Loc.Text("KickFromTeam", "Kick from Team"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            if (_real is RustPlusClientReal real) await real.KickTeamMemberAsync(vm.SteamId);
            AppendLog($"[team] kick requested for {vm.Name}.");
        }
        catch (Exception ex) { AppendLog("[team] kick error: " + ex.Message); }
    }

    private string ResolvePlayerName(RustPlusClientReal.DynMarker m)
    {
        if (!string.IsNullOrWhiteSpace(m.Name)) return m.Name;
        if (!string.IsNullOrWhiteSpace(m.Label)) return m.Label;

        if (m.SteamId != 0 && _steamNames.TryGetValue(m.SteamId, out var n) && !string.IsNullOrWhiteSpace(n))
            return n;

        // A marker without a name asks the team for it, but not more often than the team poll itself.
        if (DateTime.UtcNow - _lastTeamRefresh > TeamPollInterval)
            _ = RefreshTeamNamesAsync();

        return "(player)";
    }

    // SteamIDs whose public profile name was already requested this session.
    private readonly HashSet<ulong> _teamNameLookups = new();

    /// <summary>
    /// Fills in a team member's name from their public Steam profile when Rust+ sent none, so
    /// the card shows a name instead of "(player)" over a raw SteamID. Once per player per
    /// session: team refreshes are frequent and a private profile will not start answering.
    /// </summary>
    private async Task LoadTeamMemberSteamNameAsync(TeamMemberVM vm)
    {
        if (vm.SteamId == 0 || !_teamNameLookups.Add(vm.SteamId)) return;

        try
        {
            using var http = new HttpClient(new TrafficTrackingHttpMessageHandler("Clan & Steam"));
            var xml = await http.GetStringAsync($"https://steamcommunity.com/profiles/{vm.SteamId}?xml=1");
            var match = Regex.Match(xml, @"<steamID><!\[CDATA\[(.*?)\]\]></steamID>", RegexOptions.IgnoreCase);
            if (!match.Success || string.IsNullOrWhiteSpace(match.Groups[1].Value)) return;

            var name = match.Groups[1].Value;
            _steamNames[vm.SteamId] = name;
            await Dispatcher.InvokeAsync(() =>
            {
                if (vm.Name == "(player)") vm.Name = name;
            });
        }
        catch (Exception ex)
        {
            AppendLog($"[team] name lookup {vm.SteamId}: {ex.Message}");
        }
    }

    private async Task RefreshTeamNamesAsync()
    {
        _lastTeamRefresh = DateTime.UtcNow;

        if (_rust is not RustPlusClientReal real) return;

        try
        {
            var team = await real.GetTeamInfoAsync();
            if (team?.Members != null)
            {
                foreach (var m in team.Members)
                {
                    if (m.SteamId != 0 && !string.IsNullOrWhiteSpace(m.Name))
                        _steamNames[m.SteamId] = m.Name!;
                }
            }
        }
        catch
        {
        }
    }

    private void TeamMember_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TeamMemberVM.ShowMarkers) || e.PropertyName == nameof(TeamMemberVM.Avatar))
        {
            if (e.PropertyName == nameof(TeamMemberVM.Avatar) && sender is TeamMemberVM vm)
            {
                if (_vm.FollowingSteamId == vm.SteamId)
                {
                    _vm.FollowingPlayerAvatar = vm.Avatar;
                }
            }

            if (_lastTeamInfo != null)
            {
                Dispatcher.Invoke(() => RedrawTeamMapNotes(_lastTeamInfo));
            }
            if (_lastMarkers != null)
            {
                Dispatcher.Invoke(() => UpdateDynUI(_lastMarkers));
            }
        }
    }

    private void TeamCheckBox_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is System.Windows.Controls.CheckBox chk && chk.DataContext is TeamMemberVM vm)
        {
            vm.ShowMarkers = !vm.ShowMarkers;
            e.Handled = true;
        }
    }
}
