using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace RustPlusDesk.Models;


public class ServerProfile : INotifyPropertyChanged
{
    private string _name = "";
    public string Name
    {
        get => _name;
        set { _name = value; OnProp(); }
    }

    private string _description = "";
    public string Description
    {
        get => _description;
        set { _description = value; OnProp(); }
    }

    private string _host = "";
    public string Host
    {
        get => _host;
        set
        {
            if (_host != value)
            {
                _host = value ?? "";
                OnProp();
                OnProp(nameof(MatchKey));
            }
        }
    }

    private int _port = 28082;
    public int Port
    {
        get => _port;
        set
        {
            if (_port != value)
            {
                _port = value;
                OnProp();
                OnProp(nameof(MatchKey));
            }
        }
    }
    public string SteamId64 { get; set; } = "";
    private string _playerToken = "";
    public string PlayerToken
    {
        get => _playerToken;
        set
        {
            if (_playerToken != value)
            {
                _playerToken = value ?? "";
                IsAccessDenied = false;
                OnProp();
            }
        }
    }
    public string? BattleMetricsId { get; set; } = null;

    /// <summary>
    /// Facepunch's id for this server, a GUID carried as "id" in every pairing push.
    ///
    /// Direct connections to a server's app.port are no longer supported and the old
    /// companion /game/{ip}/{port} relay answers 418, so the supported route is
    /// companion-rust.facepunch.com/socket/{ServerId}. It cannot be derived from host and
    /// port — not even getInfo reports it — so it has to be kept from the pairing that
    /// delivered it. Empty on servers paired before it was captured.
    /// </summary>
    /// <summary>
    /// Where a server known only by <see cref="ServerId"/> actually is, as Facepunch's own pushes
    /// reported it (filled by the cloud pairing import). Display only: it is never used to
    /// connect, to match a pairing to this profile, or in any key - the server is reached and
    /// identified by ServerId alone, and Host stays the companion-socket stand-in.
    /// </summary>
    public string? ReportedHost { get; set; }

    /// <summary>The port that goes with <see cref="ReportedHost"/>; display only.</summary>
    public int ReportedPort { get; set; }

    private string? _serverId = null;
    public string? ServerId
    {
        get => _serverId;
        set
        {
            if (_serverId != value)
            {
                _serverId = value;
                if (ConnectionFailure == ConnectionFailureKind.MissingCompanionId && Guid.TryParse(value, out var id) && id != Guid.Empty)
                    ClearConnectionIssue();
                OnProp();
                OnProp(nameof(MatchKey));
            }
        }
    }

    public const string FakeSandboxHost = "dev-sandbox.local";

    public static bool IsFakeSandboxServerKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        (key.StartsWith(FakeSandboxHost + "-", StringComparison.OrdinalIgnoreCase) ||
         key.StartsWith(FakeSandboxHost + "_", StringComparison.OrdinalIgnoreCase) ||
         key.StartsWith("dev-sandbox-", StringComparison.OrdinalIgnoreCase));

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsFakeSandbox { get; set; }

    // Stable identity used to remember the last selected server across restarts.
    // PlayerToken is deliberately excluded so a re-pair on the same server still matches.
    public string MatchKey => !string.IsNullOrWhiteSpace(ServerId)
        ? $"{ServerId}|{SteamId64}"
        : $"{Host}:{Port}|{SteamId64}";

    /// <summary>
    /// Stable key for disk caches, map caches, and chat logs.
    /// Prefers host_port when a real IP/host and port are available.
    /// If IP and port are not available (e.g. Facepunch companion-socket proxy),
    /// uses ServerId (Facepunch server GUID) to prevent collisions.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string CacheKey
    {
        get
        {
            bool hasRealIpAndPort = !string.IsNullOrWhiteSpace(Host)
                && !Host.Equals("companion-socket", StringComparison.OrdinalIgnoreCase)
                && !Host.Contains("companion-socket", StringComparison.OrdinalIgnoreCase)
                && Port > 0;

            if (hasRealIpAndPort)
            {
                var h = Host.Trim();
                foreach (var c in System.IO.Path.GetInvalidFileNameChars()) h = h.Replace(c, '_');
                return $"{h}_{Port}";
            }

            if (!string.IsNullOrWhiteSpace(ServerId))
            {
                var s = ServerId.Trim();
                foreach (var c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
                return s;
            }

            var fallbackHost = Host ?? "unknown";
            foreach (var c in System.IO.Path.GetInvalidFileNameChars()) fallbackHost = fallbackHost.Replace(c, '_');
            return $"{fallbackHost}_{Port}";
        }
    }

    /// <summary>
    /// Stable key formatted with hyphen ("{host}-{port}") for overlay, deaths, and team features.
    /// Uses ServerId if IP/port are not available or host is "companion-socket".
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    /// <summary>
    /// Whether Host/Port is a real address. A server paired since Rust's November 2026 update has
    /// none: Facepunch sends only its server id, and Host is the "companion-socket" stand-in with
    /// the default port. Sent to the platform as an address, that stand-in filed every such server
    /// of every user on one shared row.
    /// </summary>
    public bool HasRealAddress => !string.IsNullOrWhiteSpace(Host)
        && !Host.Contains("companion-socket", StringComparison.OrdinalIgnoreCase)
        && Port > 0;

    /// <summary>
    /// The key the platform files this server under: "{host}-{port}" for a real address, otherwise
    /// Facepunch's server id - the same key the device and overlay sync use.
    /// </summary>
    public string PlatformServerKey => HasRealAddress ? $"{Host!.Trim()}-{Port}" : ServerKey;

    public string ServerKey
    {
        get
        {
            bool hasRealIpAndPort = !string.IsNullOrWhiteSpace(Host)
                && !Host.Equals("companion-socket", StringComparison.OrdinalIgnoreCase)
                && !Host.Contains("companion-socket", StringComparison.OrdinalIgnoreCase)
                && Port > 0;

            if (hasRealIpAndPort)
            {
                var h = Host.Trim();
                foreach (var c in System.IO.Path.GetInvalidFileNameChars()) h = h.Replace(c, '_');
                return $"{h}-{Port}";
            }

            if (!string.IsNullOrWhiteSpace(ServerId))
            {
                var s = ServerId.Trim();
                foreach (var c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
                return s;
            }

            var fallbackHost = Host ?? "unknown";
            foreach (var c in System.IO.Path.GetInvalidFileNameChars()) fallbackHost = fallbackHost.Replace(c, '_');
            return $"{fallbackHost}-{Port}";
        }
    }

    private string? _localMapFilePath;
    public string? LocalMapFilePath
    {
        get => _localMapFilePath;
        set { _localMapFilePath = value; OnProp(); }
    }

    private string? _localMapImagePath;
    public string? LocalMapImagePath
    {
        get => _localMapImagePath;
        set { _localMapImagePath = value; OnProp(); }
    }

    private string? _customMapUrl;
    public string? CustomMapUrl
    {
        get => _customMapUrl;
        set { _customMapUrl = value; OnProp(); }
    }

    private bool _isAccessDenied;
    private ConnectionFailureKind? _connectionFailure;
    [JsonIgnore]
    public ConnectionFailureKind? ConnectionFailure
    {
        get => _connectionFailure;
        set
        {
            if (_connectionFailure == value) return;
            _connectionFailure = value;
            _isAccessDenied = value == ConnectionFailureKind.RePairRequired;
            OnProp();
            OnProp(nameof(IsAccessDenied));
            OnProp(nameof(HasConnectionIssue));
            if (value != null) SetShownConnectionIssue(value);
        }
    }

    // What the UI shows. Each new try clears ConnectionFailure, which made the issue panel vanish and the map card
    // flip back to "Full Connect" every few seconds; the shown issue stays until a connect works or it is cleared.
    private ConnectionFailureKind? _shownConnectionIssue;

    private void SetShownConnectionIssue(ConnectionFailureKind? kind)
    {
        if (_shownConnectionIssue == kind) return;
        _shownConnectionIssue = kind;
        OnProp(nameof(ShowsConnectionIssue));
        OnProp(nameof(ConnectionIssueTitle));
        OnProp(nameof(ConnectionIssueDescription));
        OnProp(nameof(ConnectionRecoveryAction));
    }

    /// <summary>Forgets the shown issue as well, for a disconnect or a reset.</summary>
    public void ClearConnectionIssue()
    {
        ConnectionFailure = null;
        SetShownConnectionIssue(null);
    }

    [JsonIgnore] public bool HasConnectionIssue => ConnectionFailure.HasValue;
    /// <summary>The last connection issue, kept through retries until a connect works.</summary>
    [JsonIgnore] public bool ShowsConnectionIssue => _shownConnectionIssue.HasValue;
    [JsonIgnore] public string ConnectionIssueTitle => _shownConnectionIssue is { } kind ? Properties.Resources.GetString($"Connection{kind}Title") : "";
    [JsonIgnore] public string ConnectionIssueDescription => _shownConnectionIssue is { } kind ? Properties.Resources.GetString($"Connection{kind}Description") : "";
    [JsonIgnore] public string ConnectionRecoveryAction => Properties.Resources.GetString(_shownConnectionIssue switch
    {
        ConnectionFailureKind.SignInRequired => "ConnectionSignInAction",
        ConnectionFailureKind.RePairRequired or ConnectionFailureKind.MissingCompanionId => "ConnectionRePairAction",
        _ => "ConnectionRetryAction"
    });
    private bool _isReconnecting;
    [JsonIgnore]
    public bool IsReconnecting
    {
        get => _isReconnecting;
        set { if (_isReconnecting == value) return; _isReconnecting = value; OnProp(); }
    }
    [JsonIgnore] public bool WantsFullConnection { get; set; }

    /// <summary>
    /// Deliberately not persisted. This describes the last connection attempt, not the server,
    /// and only a successful connect or a fresh player token clears it — so a single
    /// misclassification used to outlive restarts and leave "re-pair needed" on a healthy
    /// server for good. Starting each run clean costs nothing: the first connect re-establishes
    /// the truth either way.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsAccessDenied
    {
        get => _isAccessDenied;
        set
        {
            if (_isAccessDenied != value)
            {
                _isAccessDenied = value;
                if (value) ConnectionFailure = ConnectionFailureKind.RePairRequired;
                else if (ConnectionFailure == ConnectionFailureKind.RePairRequired) ClearConnectionIssue();
                OnProp();
            }
        }
    }

    private bool _isConnected;
    public bool IsConnected
    {
        get => _isConnected;
        set 
        { 
            if (_isConnected != value)
            {
                _isConnected = value; 
                if (value) { IsAccessDenied = false; ClearConnectionIssue(); }
                OnProp();
                OnProp(nameof(IsFullConnected));
                if (!value) IsFullConnected = false; 
            }
        }
    }

    private bool _isFullConnected;
    public bool IsFullConnected
    {
        get => _isFullConnected;
        set 
        { 
            if (_isFullConnected != value) 
            { 
                _isFullConnected = value; 
                if (value) IsAccessDenied = false;
                OnProp(); 
                OnProp(nameof(IsConnected));
            } 
        }
    }

    public bool UseFacepunchProxy { get; set; } = false;

    /// <summary>
    /// Which event source this server used last time — "RustApi" or "Cloud".
    ///
    /// Remembered so a reconnect starts in the right mode instead of guessing. Without it the
    /// UI has to pick a default and correct itself once the first shop poll answers, which
    /// means every connect to a working server briefly shows the reduced fallback view. Empty
    /// on a server never connected to before; the fallback is assumed then, because promising
    /// events that never arrive is worse than briefly hiding ones that do.
    /// </summary>
    public string LastEventSource { get; set; } = "";

    public ServerProfile()
    {
        _devices.CollectionChanged += Devices_CollectionChanged;
        // A profile loaded from JSON without a baseCodes entry keeps this first blank row, so the
        // section is usable straight away instead of appearing empty.
        EnsureBaseCodeRows();
    }

    private ObservableCollection<SmartDevice> _devices = new();
    public ObservableCollection<SmartDevice> Devices 
    { 
        get => _devices;
        set
        {
            if (_devices != null) _devices.CollectionChanged -= Devices_CollectionChanged;
            _devices = value ?? new();
            _devices.CollectionChanged += Devices_CollectionChanged;
            NotifySmartSwitchesChanged();
            NotifyMissingDevicesChanged();
            OnProp();
        }
    }

    private void Devices_CollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        NotifySmartSwitchesChanged();
        NotifyFlatDevicesChanged();
        NotifyMissingDevicesChanged();
    }

    private static bool HasAnyMissing(IEnumerable<SmartDevice> devices)
    {
        foreach (var d in devices)
        {
            if (d.IsMissing) return true;
            if (d.Children != null && d.Children.Count > 0 && HasAnyMissing(d.Children)) return true;
        }
        return false;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasMissingDevices => _devices != null && _devices.Count > 0 && HasAnyMissing(_devices);

    public void NotifyMissingDevicesChanged()
    {
        OnProp(nameof(HasMissingDevices));
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasParsed3DMap => Services.Data.ServerLocalDataCleanup.HasParsed3DMapFor(this);

    public void Notify3DMapStateChanged()
    {
        OnProp(nameof(HasParsed3DMap));
    }

    public void GroupDevices(System.Collections.Generic.IEnumerable<SmartDevice> toRemove, SmartDevice newGroup)
    {
        if (_devices != null) _devices.CollectionChanged -= Devices_CollectionChanged;
        
        foreach (var d in toRemove)
        {
            _devices!.Remove(d);
            if (newGroup.Children == null) newGroup.Children = new System.Collections.ObjectModel.ObservableCollection<SmartDevice>();
            newGroup.Children.Add(d);
        }
        _devices!.Insert(0, newGroup);
        
        if (_devices != null) _devices.CollectionChanged += Devices_CollectionChanged;
        NotifySmartSwitchesChanged();
        NotifyMissingDevicesChanged();
        OnProp(nameof(Devices));
    }
    public ObservableCollection<string> CameraIds { get; set; } = new();

    /// <summary>Optional friendly display names, keyed by camera identifier.</summary>
    public Dictionary<string, string> CameraNames { get; set; } = new();

    [JsonPropertyName("deathMarkers")]
    public List<DeathMarkerData> DeathMarkers { get; set; } = new();

    public double LearnedDaySpeed { get; set; } = 12.0 / 50.0;
    public double LearnedNightSpeed { get; set; } = 12.0 / 10.0;

    // --- CHAT COMMANDS SETTINGS ---
    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IEnumerable<SmartDevice> AllDevices
    {
        get
        {
            var list = new System.Collections.Generic.List<SmartDevice>();
            void Flatten(System.Collections.Generic.IEnumerable<SmartDevice> source)
            {
                foreach (var d in source)
                {
                    if (!d.IsGroup) list.Add(d);
                    if (d.Children != null) Flatten(d.Children);
                }
            }
            Flatten(Devices);
            return list;
        }
    }

    private bool _chatCommandsEnabled;
    public bool ChatCommandsEnabled
    {
        get => _chatCommandsEnabled;
        set { _chatCommandsEnabled = value; OnProp(); }
    }

    /// <summary>
    /// Whether commands are also answered when they arrive in clan chat. Team chat is always
    /// served once commands are on; the clan is an addition to it, never a replacement.
    /// </summary>
    private bool _clanChatCommandsEnabled;
    public bool ClanChatCommandsEnabled
    {
        get => _clanChatCommandsEnabled;
        set { _clanChatCommandsEnabled = value; OnProp(); }
    }

    /// <summary>
    /// Door codes in clan chat are off unless someone deliberately turns them on. A team is
    /// people you raid with; a clan is up to a hundred accounts you may never have met, and a
    /// code posted there cannot be taken back.
    /// </summary>
    private bool _clanCommandsAllowBaseCodes;
    public bool ClanCommandsAllowBaseCodes
    {
        get => _clanCommandsAllowBaseCodes;
        set { _clanCommandsAllowBaseCodes = value; OnProp(); }
    }

    /// <summary>
    /// Likewise for switches. Most clan members have no TC authorization on the base the
    /// switches belong to, so the command would mostly be an invitation to flip other
    /// people's lights.
    /// </summary>
    private bool _clanCommandsAllowSwitches;
    public bool ClanCommandsAllowSwitches
    {
        get => _clanCommandsAllowSwitches;
        set { _clanCommandsAllowSwitches = value; OnProp(); }
    }

    /// <summary>
    /// One row per clan role, carrying whether that role may use commands. Persisted so the
    /// choice survives a restart, and reconciled against the live clan on every pull:
    /// roles the clan no longer has drop out, new ones arrive switched off.
    /// </summary>
    private ObservableCollection<ClanRolePermission> _clanRolePermissions = new();
    public ObservableCollection<ClanRolePermission> ClanRolePermissions
    {
        get => _clanRolePermissions;
        set
        {
            DetachClanRolePermissions();
            _clanRolePermissions = value ?? new();
            AttachClanRolePermissions();
            OnProp();
            OnProp(nameof(HasClanRolePermissions));
            OnProp(nameof(HasAllowedClanRole));
        }
    }

    private void DetachClanRolePermissions()
    {
        if (_clanRolePermissions == null) return;
        foreach (var r in _clanRolePermissions) r.PropertyChanged -= ClanRolePermission_PropertyChanged;
    }

    private void AttachClanRolePermissions()
    {
        if (_clanRolePermissions == null) return;
        foreach (var r in _clanRolePermissions) r.PropertyChanged += ClanRolePermission_PropertyChanged;
    }

    private void ClanRolePermission_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClanRolePermission.Allowed)) OnProp(nameof(HasAllowedClanRole));
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasClanRolePermissions => _clanRolePermissions != null && _clanRolePermissions.Count > 0;

    /// <summary>
    /// Whether any role at all may use commands. Drives the warning in the settings: clan
    /// answering can be switched on while every role is still unticked, and without a word about
    /// it that reads as a broken feature rather than a permission nobody granted.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasAllowedClanRole => _clanRolePermissions?.Any(r => r.Allowed) == true;

    /// <summary>
    /// Whether a clan role may issue commands. An unknown role is refused rather than allowed:
    /// if the clan gained a role since the last pull, its members wait for the owner to grant it
    /// instead of inheriting permission nobody granted.
    /// </summary>
    public bool IsClanRoleAllowed(int roleId)
        => _clanRolePermissions?.Any(r => r.RoleId == roleId && r.Allowed) == true;

    /// <summary>
    /// Which in-game channel automated alerts go to. Either, never both: the same raid alarm in
    /// team and clan chat at once is noise, and the clan would see the team's business.
    /// </summary>
    private bool _chatAlertsUseClanChannel;
    public bool ChatAlertsUseClanChannel
    {
        get => _chatAlertsUseClanChannel;
        set { _chatAlertsUseClanChannel = value; OnProp(); }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IEnumerable<SmartDevice> SmartSwitches 
    {
        get
        {
            var list = new System.Collections.Generic.List<SmartDevice>();
            list.Add(new SmartDevice { Name = "(None)", EntityId = 0 });
            list.AddRange(System.Linq.Enumerable.Where(AllDevices, d => d.Kind == "SmartSwitch"));
            return list;
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public System.Collections.Generic.IEnumerable<SmartDevice> TcMonitors 
    {
        get
        {
            var list = new System.Collections.Generic.List<SmartDevice>();
            list.Add(new SmartDevice { Name = "(None)", EntityId = 0 });
            list.AddRange(System.Linq.Enumerable.Where(AllDevices, d => (d.Kind == "StorageMonitor" || d.Kind == "Storage Monitor") && (d.Storage == null || d.Storage.IsToolCupboard || d.Storage.ItemsCount == 0)));
            return list;
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasSmartSwitches => System.Linq.Enumerable.Any(SmartSwitches);

    public void NotifySmartSwitchesChanged()
    {
        OnProp(nameof(SmartSwitches));
        OnProp(nameof(TcMonitors));
        OnProp(nameof(HasSmartSwitches));
    }


    private string _cmdAi = "ai";
    public string CmdAi
    {
        get => _cmdAi;
        set { _cmdAi = ValidateCommand(value, "ai"); OnProp(); }
    }

    /// <summary>
    /// Whether teammates may use the AI command, or only this client's owner.
    ///
    /// Off by default, and deliberately so: every use of it spends the credit on the key
    /// stored on this PC. Switching it on is a decision to let four other people spend your
    /// money, which is a decision and not a default.
    /// </summary>
    private bool _chatAiAllowTeammates;
    public bool ChatAiAllowTeammates
    {
        get => _chatAiAllowTeammates;
        set { _chatAiAllowTeammates = value; OnProp(); }
    }

    /// <summary>
    /// How many questions each teammate may ask per hour, or zero for no limit.
    ///
    /// Per person rather than per team, so one teammate playing with it cannot use up the
    /// allowance of the one who actually needs an answer. Never applies to this client's
    /// owner — it is their key.
    /// </summary>
    private int _chatAiPerHour = 5;
    public int ChatAiPerHour
    {
        get => _chatAiPerHour;
        set { _chatAiPerHour = value < 0 ? 0 : value; OnProp(); }
    }

    /// <summary>
    /// Whether the clan may use the AI command. Off by default for the same reason as the
    /// team switch, doubled: a clan is up to a hundred accounts and the bill is still yours.
    /// </summary>
    private bool _clanCommandsAllowAi;
    public bool ClanCommandsAllowAi
    {
        get => _clanCommandsAllowAi;
        set { _clanCommandsAllowAi = value; OnProp(); }
    }

    private string _cmdPop = "pop";
    public string CmdPop
    {
        get => _cmdPop;
        set { _cmdPop = ValidateCommand(value, "pop"); OnProp(); }
    }

    private string _cmdList = "commands";
    public string CmdList
    {
        get => _cmdList;
        set { _cmdList = ValidateCommand(value, "commands"); OnProp(); }
    }

    private string _cmdTime = "time";
    public string CmdTime
    {
        get => _cmdTime;
        set { _cmdTime = ValidateCommand(value, "time"); OnProp(); }
    }

    private string _cmdPromote = "promote";
    public string CmdPromote
    {
        get => _cmdPromote;
        set { _cmdPromote = ValidateCommand(value, "promote"); OnProp(); }
    }

    private string _cmdDeepSea = "deepsea";
    public string CmdDeepSea
    {
        get => _cmdDeepSea;
        set { _cmdDeepSea = ValidateCommand(value, "deepsea"); OnProp(); }
    }

    private string _cmdCargo = "cargo";
    public string CmdCargo
    {
        get => _cmdCargo;
        set { _cmdCargo = ValidateCommand(value, "cargo"); OnProp(); }
    }

    private string _cmdAfk = "afk";
    public string CmdAfk
    {
        get => _cmdAfk;
        set { _cmdAfk = ValidateCommand(value, "afk"); OnProp(); }
    }

    /// <summary>Who on the team is online and who is not - the whole team, which the team panel often cuts off.</summary>
    private string _cmdOnline = "online";
    public string CmdOnline
    {
        get => _cmdOnline;
        set { _cmdOnline = ValidateCommand(value, "online"); OnProp(); }
    }

    /// <summary>The team's latest deaths, from the death log.</summary>
    private string _cmdDeaths = "deaths";
    public string CmdDeaths
    {
        get => _cmdDeaths;
        set { _cmdDeaths = ValidateCommand(value, "deaths"); OnProp(); }
    }

    private string _chatCommandPrefix = "!";
    public string ChatCommandPrefix
    {
        get => string.IsNullOrEmpty(_chatCommandPrefix) ? "!" : _chatCommandPrefix;
        set { if (value == "!" || value == "." || value == "," || value == "\\") { _chatCommandPrefix = value; OnProp(); } }
    }

    private string _cmdOilRig = "oilrig";
    public string CmdOilRig
    {
        get => _cmdOilRig;
        set { _cmdOilRig = ValidateCommand(value, "oilrig"); OnProp(); }
    }

    private string _cmdHeli = "heli";
    public string CmdHeli
    {
        get => _cmdHeli;
        set { _cmdHeli = ValidateCommand(value, "heli"); OnProp(); }
    }

    private string _cmdVendor = "vendor";
    public string CmdVendor
    {
        get => _cmdVendor;
        set { _cmdVendor = ValidateCommand(value, "vendor"); OnProp(); }
    }

    private string _cmdUpkeepDetail = "upkeepdetail";
    public string CmdUpkeepDetail
    {
        get => _cmdUpkeepDetail;
        set { _cmdUpkeepDetail = ValidateCommand(value, "upkeepdetail"); OnProp(); }
    }

    private string _cmdBaseCodes = "code";
    public string CmdBaseCodes
    {
        get => _cmdBaseCodes;
        set { _cmdBaseCodes = ValidateCommand(value, "code"); OnProp(); }
    }

    /// <summary>
    /// Lets Cloud 24/7 answer the code command while the app is closed. Off unless switched on,
    /// and Premium only: the codes leave this PC for it, stored encrypted on the platform.
    /// Switching it off removes them from the cloud with the next sync.
    /// </summary>
    private bool _baseCodesInCloud;
    public bool BaseCodesInCloud
    {
        get => _baseCodesInCloud;
        set { _baseCodesInCloud = value; OnProp(); }
    }

    public const int MaxBaseCodes = 5;

    private ObservableCollection<BaseCode> _baseCodes = new();
    public ObservableCollection<BaseCode> BaseCodes
    {
        get => _baseCodes;
        set
        {
            DetachBaseCodes();
            _baseCodes = value ?? new();
            AttachBaseCodes();
            EnsureBaseCodeRows();
            OnProp();
        }
    }

    private void DetachBaseCodes()
    {
        if (_baseCodes == null) return;
        foreach (var c in _baseCodes) c.PropertyChanged -= BaseCode_PropertyChanged;
    }

    private void AttachBaseCodes()
    {
        if (_baseCodes == null) return;
        foreach (var c in _baseCodes) c.PropertyChanged += BaseCode_PropertyChanged;
    }

    private void BaseCode_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BaseCode.Code)) EnsureBaseCodeRows();
    }

    /// <summary>
    /// Keeps exactly one empty row at the end, so a filled row always reveals the next one and an
    /// emptied row takes its spare away again. Capped at <see cref="MaxBaseCodes"/>; at the cap no
    /// spare row is offered, otherwise the list would promise a slot it cannot accept.
    /// </summary>
    public void EnsureBaseCodeRows()
    {
        if (_baseCodes == null) return;

        // Trailing blanks collapse to none first; the single spare is added back below.
        for (int i = _baseCodes.Count - 1; i >= 0; i--)
        {
            if (!_baseCodes[i].IsEmpty) break;
            _baseCodes[i].PropertyChanged -= BaseCode_PropertyChanged;
            _baseCodes.RemoveAt(i);
        }

        if (_baseCodes.Count < MaxBaseCodes)
        {
            var spare = new BaseCode();
            // The very first row arrives named, so a player who only ever sets one code gets
            // "Doorcode: 4465" without having to think about naming. Later rows stay blank -
            // they exist to be told apart, so a repeated default would defeat the purpose.
            if (_baseCodes.Count == 0)
                spare.Label = Properties.Resources.GetString("BaseCodesNameDefault") ?? "Doorcode";
            spare.PropertyChanged += BaseCode_PropertyChanged;
            _baseCodes.Add(spare);
        }

        OnProp(nameof(BaseCodes));
        OnProp(nameof(HasBaseCodes));
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasBaseCodes => _baseCodes != null && _baseCodes.Any(c => !c.IsEmpty);

    private int _chatCommandDelaySeconds = 2;
    public int ChatCommandDelaySeconds
    {
        get => _chatCommandDelaySeconds;
        set { if (value >= 1 && value <= 5) { _chatCommandDelaySeconds = value; OnProp(); } }
    }

    private double _chatResponseDelaySeconds = 0.5;
    public double ChatResponseDelaySeconds
    {
        get => _chatResponseDelaySeconds;
        set { if (value >= 0.0 && value <= 5.0) { _chatResponseDelaySeconds = value; OnProp(); } }
    }

    private ObservableCollection<ChatCommandMapping> _switchCommandMappings = new();
    public ObservableCollection<ChatCommandMapping> SwitchCommandMappings
    {
        get => _switchCommandMappings;
        set { _switchCommandMappings = value ?? new(); OnProp(); }
    }

    private ObservableCollection<ChatCommandMapping> _upkeepCommandMappings = new();
    public ObservableCollection<ChatCommandMapping> UpkeepCommandMappings
    {
        get => _upkeepCommandMappings;
        set { _upkeepCommandMappings = value ?? new(); OnProp(); }
    }

    private string ValidateCommand(string? value, string defaultValue)
    {
        if (string.IsNullOrWhiteSpace(value)) return defaultValue;
        var trimmed = value.Trim().TrimStart('!');
        if (trimmed.Length > 0 && char.IsDigit(trimmed[0]))
        {
            // Forbid starting with a number. Return the previous value or default if no previous.
            return defaultValue; 
        }
        return trimmed;
    }

    private string _cmdCustomTimer = "timer";
    public string CmdCustomTimer
    {
        get => _cmdCustomTimer;
        set { _cmdCustomTimer = ValidateCommand(value, "timer"); OnProp(); }
    }

    private bool _alertCustomTimer = true;
    public bool AlertCustomTimer
    {
        get => _alertCustomTimer;
        set { _alertCustomTimer = value; OnProp(); }
    }

    private string _discordWebhookChatAlertsUrl = "";
    public string DiscordWebhookChatAlertsUrl
    {
        get => _discordWebhookChatAlertsUrl;
        set 
        { 
            _discordWebhookChatAlertsUrl = value;
            if (string.IsNullOrWhiteSpace(value))
            {
                DiscordWebhookChatAlertsEnabled = false;
            }
            else if (!DiscordWebhookChatAlertsEnabled)
            {
                DiscordWebhookChatAlertsEnabled = true;
            }
            OnProp(); 
        }
    }

    private string _discordWebhookChatAlertsMention = "";
    public string DiscordWebhookChatAlertsMention
    {
        get => _discordWebhookChatAlertsMention;
        set 
        { 
            _discordWebhookChatAlertsMention = value; 
            OnProp(); 
            OnProp(nameof(DiscordWebhookChatAlertsMentionEveryone));
            OnProp(nameof(DiscordWebhookChatAlertsMentionHere));
        }
    }

    public bool DiscordWebhookChatAlertsMentionEveryone
    {
        get => _discordWebhookChatAlertsMention.Contains("@everyone");
        set
        {
            if (value && !_discordWebhookChatAlertsMention.Contains("@everyone"))
            {
                DiscordWebhookChatAlertsMention = string.Join(" ", new[] { _discordWebhookChatAlertsMention, "@everyone" }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
            }
            else if (!value && _discordWebhookChatAlertsMention.Contains("@everyone"))
            {
                DiscordWebhookChatAlertsMention = _discordWebhookChatAlertsMention.Replace("@everyone", "").Replace("  ", " ").Trim();
            }
        }
    }

    public bool DiscordWebhookChatAlertsMentionHere
    {
        get => _discordWebhookChatAlertsMention.Contains("@here");
        set
        {
            if (value && !_discordWebhookChatAlertsMention.Contains("@here"))
            {
                DiscordWebhookChatAlertsMention = string.Join(" ", new[] { _discordWebhookChatAlertsMention, "@here" }.Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
            }
            else if (!value && _discordWebhookChatAlertsMention.Contains("@here"))
            {
                DiscordWebhookChatAlertsMention = _discordWebhookChatAlertsMention.Replace("@here", "").Replace("  ", " ").Trim();
            }
        }
    }

    private bool _discordWebhookChatAlertsEnabled = false;
    public bool DiscordWebhookChatAlertsEnabled
    {
        get => _discordWebhookChatAlertsEnabled;
        set { _discordWebhookChatAlertsEnabled = value; OnProp(); }
    }

    private bool _discordWebhookChatAlertsTts = false;
    public bool DiscordWebhookChatAlertsTts
    {
        get => _discordWebhookChatAlertsTts;
        set { _discordWebhookChatAlertsTts = value; OnProp(); }
    }

    private bool _discordWebhookChatAlertsExclusive = false;
    public bool DiscordWebhookChatAlertsExclusive
    {
        get => _discordWebhookChatAlertsExclusive;
        set { _discordWebhookChatAlertsExclusive = value; OnProp(); }
    }

    // Under "Discord only": feedback that normally answers in game, sent to the webhook instead.
    // For servers without team chat. Off by default, so the switch alone never swallows a reply.
    private bool _discordOnlyCommandReplies;
    public bool DiscordOnlyCommandReplies
    {
        get => _discordOnlyCommandReplies;
        set { _discordOnlyCommandReplies = value; OnProp(); }
    }

    private bool _discordOnlyHotkeys;
    public bool DiscordOnlyHotkeys
    {
        get => _discordOnlyHotkeys;
        set { _discordOnlyHotkeys = value; OnProp(); }
    }

    private bool _discordOnlyAutomations;
    public bool DiscordOnlyAutomations
    {
        get => _discordOnlyAutomations;
        set { _discordOnlyAutomations = value; OnProp(); }
    }

    // ── Server modifiers ─────────────────────────────────────────────────
    // A modded server's own rates. Rust+ reports a cupboard's protection as vanilla upkeep
    // costs would buy it, and a modded oil rig crate can open sooner than 15 minutes; neither
    // can be read from the game, so the user states them. Synced with the platform per pairing.

    public const int VanillaUpkeepPercent = 100;
    public const int VanillaOilRigCrateMinutes = 15;
    public const int MinUpkeepPercent = 10;
    public const int MaxUpkeepPercent = 1000;
    public const int MinOilRigCrateMinutes = 1;
    public const int MaxOilRigCrateMinutes = 60;

    private int _upkeepPercent = VanillaUpkeepPercent;
    /// <summary>Upkeep cost in % of vanilla: 200 for a server with double upkeep, 50 for half.</summary>
    public int UpkeepPercent
    {
        get => _upkeepPercent;
        set
        {
            var v = Math.Clamp(value <= 0 ? VanillaUpkeepPercent : value, MinUpkeepPercent, MaxUpkeepPercent);
            if (_upkeepPercent == v) return;
            _upkeepPercent = v;
            OnProp();
            OnProp(nameof(HasCustomModifiers));
        }
    }

    private int _oilRigCrateMinutes = VanillaOilRigCrateMinutes;
    /// <summary>Minutes a hacked oil rig crate takes to open on this server.</summary>
    public int OilRigCrateMinutes
    {
        get => _oilRigCrateMinutes;
        set
        {
            var v = Math.Clamp(value <= 0 ? VanillaOilRigCrateMinutes : value, MinOilRigCrateMinutes, MaxOilRigCrateMinutes);
            if (_oilRigCrateMinutes == v) return;
            _oilRigCrateMinutes = v;
            OnProp();
            OnProp(nameof(HasCustomModifiers));
        }
    }

    /// <summary>
    /// Set when the modifiers were changed here and the platform has not taken them yet, so the
    /// next pairing import does not put the platform's older values back over them.
    /// </summary>
    public bool ModifiersPushPending { get; set; }

    [JsonIgnore]
    public bool HasCustomModifiers =>
        UpkeepPercent != VanillaUpkeepPercent || OilRigCrateMinutes != VanillaOilRigCrateMinutes;

    /// <summary>
    /// Upkeep seconds Rust+ reported (at vanilla costs), as the time this server's real cost
    /// leaves: halved at 200 %, doubled at 50 %.
    /// </summary>
    public int? ScaleUpkeep(int? reportedSeconds)
    {
        if (reportedSeconds is not int secs || UpkeepPercent == VanillaUpkeepPercent) return reportedSeconds;
        return (int)Math.Round(secs * (double)VanillaUpkeepPercent / UpkeepPercent);
    }

    private bool _timerAlarmEnabled = true;
    public bool TimerAlarmEnabled
    {
        get => _timerAlarmEnabled;
        set { _timerAlarmEnabled = value; OnProp(); }
    }

    private string? _timerAlarmAudioPath;
    public string? TimerAlarmAudioPath
    {
        get => _timerAlarmAudioPath;
        set { _timerAlarmAudioPath = value; OnProp(); }
    }

    private string? _timerCountdownAudioPath;
    public string? TimerCountdownAudioPath
    {
        get => _timerCountdownAudioPath;
        set { _timerCountdownAudioPath = value; OnProp(); }
    }

    private int _timerAlarmSnoozeMinutes = 5;
    public int TimerAlarmSnoozeMinutes
    {
        get => _timerAlarmSnoozeMinutes;
        set { _timerAlarmSnoozeMinutes = Math.Max(0, value); OnProp(); }
    }

    private int _timerAlarmBeepDurationSeconds = 5;
    public int TimerAlarmBeepDurationSeconds
    {
        get => _timerAlarmBeepDurationSeconds;
        set { _timerAlarmBeepDurationSeconds = Math.Max(1, value); OnProp(); }
    }

    private ObservableCollection<CustomTimer> _customTimers = new();
    public ObservableCollection<CustomTimer> CustomTimers
    {
        get => _customTimers;
        set { _customTimers = value ?? new(); OnProp(); }
    }


    [JsonIgnore]
    public string CmdSwitch1 { get => SwitchCommandMappings.Count > 0 ? SwitchCommandMappings[0].Command : "switch1"; set { if (SwitchCommandMappings.Count > 0) SwitchCommandMappings[0].Command = ValidateCommand(value, "switch1"); } }
    [JsonIgnore]
    public uint? BoundSwitchId1 { get => SwitchCommandMappings.Count > 0 ? SwitchCommandMappings[0].EntityId : null; set { if (SwitchCommandMappings.Count > 0) SwitchCommandMappings[0].EntityId = value ?? 0; } }

    [JsonIgnore]
    public string CmdSwitch2 { get => SwitchCommandMappings.Count > 1 ? SwitchCommandMappings[1].Command : "switch2"; set { if (SwitchCommandMappings.Count > 1) SwitchCommandMappings[1].Command = ValidateCommand(value, "switch2"); } }
    [JsonIgnore]
    public uint? BoundSwitchId2 { get => SwitchCommandMappings.Count > 1 ? SwitchCommandMappings[1].EntityId : null; set { if (SwitchCommandMappings.Count > 1) SwitchCommandMappings[1].EntityId = value ?? 0; } }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnProp([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

    /// <summary>
    /// Lowest index whose command name is still free. Using Count + 1 collided after a deletion:
    /// removing the middle of [upkeep, upkeep2, upkeep3] leaves Count = 2, so the next device
    /// would claim "upkeep3" a second time and both would answer the same chat command.
    /// </summary>
    private static int NextFreeCommandIndex(
        ObservableCollection<ChatCommandMapping> mappings,
        Func<int, string> nameFor)
    {
        var taken = new HashSet<string>(
            mappings.Select(m => m.Command ?? string.Empty),
            StringComparer.OrdinalIgnoreCase);

        for (int i = 1; ; i++)
        {
            if (!taken.Contains(nameFor(i))) return i;
        }
    }

    public void SyncChatCommands()
    {
        // Sync Switches
        var switches = AllDevices.Where(d => d.Kind == "SmartSwitch").ToList();
        var validSwitchIds = new HashSet<uint>(switches.Select(s => s.EntityId));
        
        for (int i = SwitchCommandMappings.Count - 1; i >= 0; i--)
        {
            var m = SwitchCommandMappings[i];
            if (m.EntityId != 0 && !validSwitchIds.Contains(m.EntityId))
                SwitchCommandMappings.RemoveAt(i);
        }

        foreach (var sw in switches)
        {
            if (!SwitchCommandMappings.Any(m => m.EntityId == sw.EntityId))
            {
                int next = NextFreeCommandIndex(SwitchCommandMappings, i => $"switch{i}");
                SwitchCommandMappings.Add(new ChatCommandMapping
                {
                    Label = $"Switch {next}",
                    Command = $"switch{next}",
                    EntityId = sw.EntityId
                });
            }
        }

        // Sync Upkeep (Storage Monitors on TCs)
        var tcs = AllDevices.Where(d => (d.Kind == "StorageMonitor" || d.Kind == "Storage Monitor") && (d.Storage == null || d.Storage.IsToolCupboard || d.Storage.ItemsCount == 0)).ToList();
        var validTcIds = new HashSet<uint>(tcs.Select(s => s.EntityId));
        
        for (int i = UpkeepCommandMappings.Count - 1; i >= 0; i--)
        {
            var m = UpkeepCommandMappings[i];
            if (m.EntityId != 0 && !validTcIds.Contains(m.EntityId))
                UpkeepCommandMappings.RemoveAt(i);
        }

        foreach (var tc in tcs)
        {
            if (!UpkeepCommandMappings.Any(m => m.EntityId == tc.EntityId))
            {
                int next = NextFreeCommandIndex(UpkeepCommandMappings, i => i == 1 ? "upkeep" : $"upkeep{i}");
                UpkeepCommandMappings.Add(new ChatCommandMapping
                {
                    Label = next == 1 ? "Upkeep" : $"Upkeep {next}",
                    Command = next == 1 ? "upkeep" : $"upkeep{next}",
                    EntityId = tc.EntityId
                });
            }
        }
        
        OnProp(nameof(SwitchCommandMappings));
        OnProp(nameof(UpkeepCommandMappings));
        // The dropdowns bind to SmartSwitches/TcMonitors, which are computed on demand. Callers
        // now sync while the page is already visible, so those have to be refreshed as well.
        NotifySmartSwitchesChanged();
    }

    private string? _rustMapsMapId;
    public string? RustMapsMapId
    {
        get => _rustMapsMapId;
        set { _rustMapsMapId = value; OnProp(); }
    }

    private DateTime? _rustMapsFetchTime;
    public DateTime? RustMapsFetchTime
    {
        get => _rustMapsFetchTime;
        set { _rustMapsFetchTime = value; OnProp(); }
    }

    private DateTime? _rustMapsWipeTime;
    public DateTime? RustMapsWipeTime
    {
        get => _rustMapsWipeTime;
        set { _rustMapsWipeTime = value; OnProp(); }
    }

    private DateTime? _wipeTime;
    public DateTime? WipeTime
    {
        get => _wipeTime;
        set { _wipeTime = value; OnProp(); PruneRemovedDevices(); }
    }

    /// <summary>
    /// Devices the user deleted here, by entity id, with when (UTC).
    ///
    /// Facepunch keeps every pairing notification in its history, and the cloud keeps the
    /// devices it was last told about, so a deleted device kept coming back on the next
    /// launch's history sync. A pairing is only taken for a device on this list when it
    /// is newer than the deletion, which is what pairing it again in game produces.
    /// Entity ids restart after a wipe, so a newer pairing reusing the id is let through.
    /// </summary>
    private Dictionary<uint, DateTime> _removedDevices = new();
    public Dictionary<uint, DateTime> RemovedDevices
    {
        get => _removedDevices;
        set { _removedDevices = value ?? new(); OnProp(); }
    }

    /// <summary>Remember that the user deleted this device (and its children).</summary>
    public void MarkDeviceRemoved(SmartDevice device)
    {
        if (device == null) return;
        if (!device.IsGroup && device.EntityId > 0)
            _removedDevices[device.EntityId] = DateTime.UtcNow;
        if (device.Children != null)
            foreach (var child in device.Children)
                MarkDeviceRemoved(child);
    }

    /// <summary>
    /// True when a pairing for <paramref name="entityId"/> made at <paramref name="pairedAtUtc"/>
    /// is no newer than the user's deletion of that device: a replay of a pairing they undid.
    /// </summary>
    public bool IsRemovedDevicePairing(uint entityId, DateTime pairedAtUtc)
        => _removedDevices.TryGetValue(entityId, out var removedAt) && pairedAtUtc <= removedAt;

    /// <summary>
    /// True when a pairing made at <paramref name="pairedAtUtc"/> predates this server's
    /// current wipe. The entity it names no longer exists on the map.
    /// </summary>
    public bool IsFromEarlierWipe(DateTime pairedAtUtc)
        => WipeTime is DateTime wipe && pairedAtUtc < wipe.ToUniversalTime();

    /// <summary>
    /// Drop deletion records a new wipe made pointless: every pairing they could block
    /// predates the wipe and is skipped for that reason already.
    /// </summary>
    public void PruneRemovedDevices()
    {
        if (WipeTime is not DateTime wipe || _removedDevices.Count == 0) return;
        var cutoff = wipe.ToUniversalTime();
        foreach (var id in _removedDevices.Where(kv => kv.Value < cutoff).Select(kv => kv.Key).ToList())
            _removedDevices.Remove(id);
    }

    private List<LogicRule> _logicRules = new();
    public List<LogicRule> LogicRules
    {
        get => _logicRules;
        set { _logicRules = value ?? new(); OnProp(); }
    }

    private bool _isLogicEngineActive = false;
    public bool IsLogicEngineActive
    {
        get => _isLogicEngineActive;
        set { if (_isLogicEngineActive != value) { _isLogicEngineActive = value; OnProp(); } }
    }

    private List<DeviceAutomationRule> _deviceAutomationRules = new();
    public List<DeviceAutomationRule> DeviceAutomationRules
    {
        get => _deviceAutomationRules;
        set { _deviceAutomationRules = value ?? new(); OnProp(); }
    }

    private bool _isDeviceAutomationActive;
    public bool IsDeviceAutomationActive
    {
        get => _isDeviceAutomationActive;
        set { if (_isDeviceAutomationActive != value) { _isDeviceAutomationActive = value; OnProp(); } }
    }

    private List<ulong> _subscribedTeammateSteamIds = new();
    public List<ulong> SubscribedTeammateSteamIds
    {
        get => _subscribedTeammateSteamIds;
        set { _subscribedTeammateSteamIds = value ?? new(); OnProp(); }
    }

    [JsonIgnore]
    public List<SmartDevice> FlatDevices
    {
        get
        {
            var result = new List<SmartDevice>();
            FlattenDevicesRecursive(_devices, result);
            return result;
        }
    }

    private void FlattenDevicesRecursive(IEnumerable<SmartDevice> source, List<SmartDevice> dest)
    {
        if (source == null) return;
        foreach (var d in source)
        {
            if (d == null) continue;
            dest.Add(d);
            if (d.Children != null)
            {
                FlattenDevicesRecursive(d.Children, dest);
            }
        }
    }

    public void NotifyFlatDevicesChanged()
    {
        OnProp(nameof(FlatDevices));
    }
}


public class ChatCommandMapping : INotifyPropertyChanged
{
    private string _label = "";
    public string Label { get => _label; set { _label = value; OnProp(); } }

    private string _command = "";
    public string Command 
    { 
        get => _command; 
        set 
        { 
            if (string.IsNullOrWhiteSpace(value)) { _command = ""; OnProp(); return; }
            var val = value.Trim().TrimStart('!');
            if (val.Length > 0 && char.IsDigit(val[0]))
            {
                // Revert or strip? User said "verbieten". I'll strip leading digits if they are typed.
                // Or just don't update if it's invalid.
                // Actually, let's just keep the old value if it starts with a digit.
                OnProp(); // Trigger refresh to show old value in UI
                return;
            }
            _command = val; 
            OnProp(); 
        } 
    }

    private uint _entityId;
    public uint EntityId { get => _entityId; set { _entityId = value; OnProp(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnProp([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// One door code and the name it is shared under. Stored per server profile, so codes follow the
/// base they belong to rather than the machine.
/// </summary>
public class BaseCode : INotifyPropertyChanged
{
    private string _label = "";
    public string Label { get => _label; set { _label = value ?? ""; OnProp(); } }

    private string _code = "";
    public string Code
    {
        get => _code;
        set
        {
            // Rust door codes are exactly four digits. Anything else is dropped as it is typed,
            // which keeps the field honest without needing a validation message.
            var digits = new string((value ?? "").Where(char.IsDigit).ToArray());
            if (digits.Length > 4) digits = digits.Substring(0, 4);
            if (_code == digits) return;
            _code = digits;
            OnProp();
            OnProp(nameof(IsEmpty));
            OnProp(nameof(IsComplete));
        }
    }

    /// <summary>
    /// A row counts as unused when it has no code, whatever the name says. The name alone carries
    /// no information, and the first row ships with a default one filled in - treating that as
    /// "used" would open a second row before anyone typed anything.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => string.IsNullOrWhiteSpace(_code);

    /// <summary>Only complete rows go into the chat reply; a half-typed code would mislead the team.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsComplete => _code.Length == 4;

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnProp([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

public class CustomTimer : INotifyPropertyChanged
{
    private string _id = Guid.NewGuid().ToString();
    public string Id { get => _id; set { _id = value; OnProp(); } }

    private string _name = "";
    public string Name { get => _name; set { _name = value; OnProp(); } }

    private string _command = "";
    public string Command { get => _command; set { _command = value; OnProp(); } }

    private DateTime _endTimeUtc;
    public DateTime EndTimeUtc { get => _endTimeUtc; set { _endTimeUtc = value; OnProp(); } }

    /// <summary>
    /// Which chat the timer was started from — "Team", "Clan", or null when it was created in the
    /// app rather than by a chat command.
    ///
    /// The countdown warnings go back where the timer came from. Someone who types the command in
    /// team chat is asking the team to be told, and it would be an odd answer to warn a hundred
    /// clan members instead just because that is where alerts happen to be pointed. A timer made
    /// through the UI has no such origin and follows the alert setting like every other alert.
    ///
    /// Stored as a string so the model stays free of the view's ChatChannel enum.
    /// </summary>
    private string? _originChannel;
    public string? OriginChannel { get => _originChannel; set { _originChannel = value; OnProp(); } }

    private bool _enableCountdownAudio = true;
    public bool EnableCountdownAudio { get => _enableCountdownAudio; set { _enableCountdownAudio = value; OnProp(); } }

    private bool _enableAlarmAudio = false;
    public bool EnableAlarmAudio { get => _enableAlarmAudio; set { _enableAlarmAudio = value; OnProp(); } }

    [JsonIgnore]
    public string RemainingTimeText 
    {
        get 
        {
            var remaining = EndTimeUtc - DateTime.UtcNow;
            if (remaining.TotalSeconds <= 0) return "00:00:00";
            if (remaining.TotalHours >= 1.0) return $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";
            return $"{remaining.Minutes:D2}:{remaining.Seconds:D2}";
        }
    }

    public void RefreshRemainingTime()
    {
        OnProp(nameof(RemainingTimeText));
    }

    public bool CreatedNotified { get; set; }
    public bool Notified60 { get; set; }
    public bool Notified30 { get; set; }
    public bool Notified10 { get; set; }
    public bool Notified3 { get; set; }
    [JsonIgnore]
    public bool CountdownAudioPlayed { get; set; }
    [JsonIgnore]
    public bool AlarmPlayed { get; set; }
    [JsonIgnore]
    public DateTime? SnoozedUntilUtc { get; set; }
    [JsonIgnore]
    public DateTime? AutoDeleteAtUtc { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnProp([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}


/// <summary>
/// A clan role as the server reports it, plus whether its members may use chat commands.
///
/// The role is identified by <see cref="RoleId"/> rather than by name: clan owners rename roles,
/// and a permission that quietly moved to a different group of people because someone renamed
/// "Recruit" would be the worst kind of surprise.
/// </summary>
public class ClanRolePermission : INotifyPropertyChanged
{
    public int RoleId { get; set; }

    private string _name = "";
    public string Name { get => _name; set { _name = value ?? ""; OnProp(); } }

    /// <summary>Facepunch's own ordering, lowest first. Kept so the list reads like the clan menu.</summary>
    public int Rank { get; set; }

    private bool _allowed;
    public bool Allowed { get => _allowed; set { if (_allowed == value) return; _allowed = value; OnProp(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    protected void OnProp([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
