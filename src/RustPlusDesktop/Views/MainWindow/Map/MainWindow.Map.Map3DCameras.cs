using System;
using System.Linq;
using System.Text.Json;
using System.Windows;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    // ---------- cameras on the 3D map ----------
    // The server's cameras (the camera overview's list) that a camera session has seen once: the 3D map draws each
    // where it stands, with the way it last looked (CameraPoseStore, kept by the HD camera module). The Cameras pill
    // shows and hides them like the viewer's own Layers switch; a click on one flies into it and opens it.

    private bool _cameraPoseHookAdded;

    private void UpdateMap3DCameraUi()
    {
        if (ChkCameras != null) ChkCameras.Visibility = _isMap3DActive ? Visibility.Visible : Visibility.Collapsed;
        if (!_isMap3DActive) { EndMapCameraView(resumeMap: false); StopCameraFeed(); }   // the 3D map closed
#if HD_CAMERAS
        if (!_cameraPoseHookAdded)
        {
            _cameraPoseHookAdded = true;
            RustPlusDesk.Services.Camera.CameraPoseStore.Changed += _ => Dispatcher.BeginInvoke(new Action(SyncCamerasTo3D));
        }
#endif
    }

    private void ChkCameras_Checked(object sender, RoutedEventArgs e) => SyncMapLayersTo3D();

    /// <summary>The camera list to the 3D map: with the last pose where a session has seen the camera.</summary>
    private void SyncCamerasTo3D()
    {
        if (!_isMap3DActive || _map3DWebView?.CoreWebView2 == null) return;
        object[] list = _cameraIds.Select(id => (object)new { id, name = CamDisplayName(id) }).ToArray();
        object? build = null;
#if HD_CAMERAS
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        var stored = RustPlusDesk.Services.Camera.CameraPoseStore.For(key);
        var poses = stored.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        // The list's cameras, then the ones the map still knows that are no longer in the list (shown red, deletable).
        list = _cameraIds
            .Select(id => poses.TryGetValue(id, out var p)
                ? (object)new
                {
                    id, name = CamDisplayName(id), x = p.X, y = p.Y, z = p.Z, rx = p.Rx, ry = p.Ry, rz = p.Rz,
                    vfov = p.VFov, aspect = p.Aspect, kind = p.Kind, seen = p.SeenUtc, missing = p.Missing,
                }
                : new { id, name = CamDisplayName(id) })
            .Concat(stored.Where(p => !_cameraIds.Contains(p.Id)).Select(p => (object)new
            {
                id = p.Id, name = p.Id, x = p.X, y = p.Y, z = p.Z, rx = p.Rx, ry = p.Ry, rz = p.Rz,
                vfov = p.VFov, aspect = p.Aspect, kind = p.Kind, seen = p.SeenUtc, missing = p.Missing, removed = true,
            }))
            .ToArray();
        // The server's build, for the cameras' own models from its asset store.
        var withBuild = stored.Where(p => !string.IsNullOrEmpty(p.Branch)).OrderByDescending(p => p.SeenUtc).FirstOrDefault();
        if (withBuild != null) build = new { branch = withBuild.Branch, buildDate = withBuild.BuildDate };
#endif
        try
        {
            var json = JsonSerializer.Serialize(list);
            var options = JsonSerializer.Serialize(new
            {
                premium = RustPlusDesk.Services.Auth.SupabaseAuthManager.IsPremium,
                feeds = CameraFeedSelection(),
                treeFeeds = CameraTreeSelection(),
                feedStatus = CameraFeedStatus(),
                build,
            });
            _ = _map3DWebView.CoreWebView2.ExecuteScriptAsync($"if (window.updateCameraMarkers) window.updateCameraMarkers({json}, {options});");
        }
        catch (Exception ex)
        {
            AppendLog($"[map3d] Could not send the cameras: {ex.Message}");
        }
    }

    // ---------- the camera feed into the 3D map (Premium, HD cameras) ----------
#if HD_CAMERAS
    private RustPlusDesk.Services.Camera.CameraFeedService? _cameraFeed;
    private readonly System.Collections.Generic.Dictionary<string, string> _cameraFeedStatus = new(StringComparer.OrdinalIgnoreCase);
    private volatile string[] _camBusyCopy = Array.Empty<string>();   // _camBusy for the feed's worker threads
    private System.Windows.Threading.DispatcherTimer? _camBusyTimer;

    private string[] CameraFeedSelection()
        => RustPlusDesk.Services.Camera.CameraFeedStore.Selection((_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey).ToArray();

    private object CameraFeedStatus() => new System.Collections.Generic.Dictionary<string, string>(_cameraFeedStatus);

    private string[] CameraTreeSelection()
        => RustPlusDesk.Services.Camera.CameraFeedStore.TreeSelection((_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey).ToArray();

    /// <summary>
    /// The viewer's camera_trees { id, on }: a camera's trees drawn on the map or not (beside its feed). Switched on, the
    /// camera's stored table goes to the page again at once, so its trees show without waiting for the next look.
    /// </summary>
    private void ToggleCameraTrees(JsonElement message)
    {
        if (!RustPlusDesk.Services.Auth.SupabaseAuthManager.IsPremium) return;
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        bool on = message.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True;
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key == null) return;
        var sel = CameraTreeSelection().Where(s => !string.Equals(s, id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (on) sel.Add(id);
        RustPlusDesk.Services.Camera.CameraFeedStore.SaveTreeSelection(key, sel);
        SyncCamerasTo3D();
        if (on)
            foreach (var json in RustPlusDesk.Services.Camera.CameraFeedStore.Load(key, new[] { id })
                         .Where(j => j.Contains("\"id\":" + JsonSerializer.Serialize(id))).Take(1))
                try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.updateCameraFeed) window.updateCameraFeed(" + json + ");"); }
                catch { /* page gone */ }
    }

    // The camera module's model engine and page code for the map page (camera.js's own cdnModels.js), and the local
    // models it looks for first.
    private void MapCameraFeedHosts(Microsoft.Web.WebView2.Core.CoreWebView2 core)
    {
        var viewer = System.IO.Path.Combine(AppContext.BaseDirectory, "CameraViewer");
        var allow = Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind.Allow;
        try
        {
            if (System.IO.Directory.Exists(viewer)) core.SetVirtualHostNameToFolderMapping("rustpluscam.local", viewer, allow);
            // The engine's CDN models are kept on disk (the same cache the camera window uses), so a server the user
            // has already flown over does not download them again.
            RustPlusDesk.Services.Camera.CameraCdnCache.Attach(core, Dispatcher,
                () => ReferenceEquals(_map3DWebView?.CoreWebView2, core), AppendLog);
            // (Not rustplus3d.local: that is the map page's own host, served by HandleMap3DResourceRequest - the local
            // models and Draco decoder the engine asks it for come from there. Mapped to a folder, it replaced the map page.)
        }
        catch (Exception ex) { AppendLog("[map3d] Camera feed engine unavailable: " + ex.Message); }
    }

    // The map page is up: its engine, the tables the feed stored before, and the feed itself.
    private void InitCameraFeedOnMap()
    {
        var core = _map3DWebView?.CoreWebView2;
        if (core == null) return;
        try
        {
            // The page is told the engine chunk's name: it carries the build's hash, so only this side, which can
            // look in the folder it serves, knows it.
            var engine = RustPlusDesk.Services.Camera.CameraViewerAssets.FeedEngineChunk();
            _ = core.ExecuteScriptAsync("if (window.initCameraFeedEngine) window.initCameraFeedEngine('https://rustpluscam.local/', " +
                (engine == null ? "null" : System.Text.Json.JsonSerializer.Serialize(engine)) + ");");
            var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
            // Tables from before this wipe (the app was closed over it) go to Last wipe first.
            ArchiveCameraScansForWipe(_vm?.Selected?.WipeTime);
            // The scanned world as it was left (On map > Scanned world > Keep it between visits, on by default);
            // switched off, the map opens with only what the cameras send from now on.
            if (ScanSnapshotAuto)
                foreach (var json in RustPlusDesk.Services.Camera.CameraFeedStore.Load(key, _cameraIds))
                    _ = core.ExecuteScriptAsync("if (window.updateCameraFeed) window.updateCameraFeed(" + json + ");");
            SendLastWipeAvailability();
            SendScanSnapshots();
        }
        catch (Exception ex) { AppendLog("[map3d] Camera feed: " + ex.Message); }
        HookWindowScans();
        EnsureCameraFeed();
    }

    // A camera window's "Scan to 3D map": its tables come in like the feed's (stored already), on the map while it is open.
    private bool _windowScansHooked;
    private void HookWindowScans()
    {
        if (_windowScansHooked) return;
        _windowScansHooked = true;
        RustPlusDesk.Services.Camera.CameraScanKeeper.WindowTable += json => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_isMap3DActive) return;
            try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.updateCameraFeed) window.updateCameraFeed(" + json + ");"); }
            catch { /* page gone */ }
        }));
    }

    /// <summary>
    /// A new wipe: what the cameras scanned before <paramref name="wipeTime"/> moves to the server's Last wipe store
    /// (one earlier wipe is kept), and the feed forgets it, so the 3D map shows only this wipe's bases.
    /// </summary>
    private void ArchiveCameraScansForWipe(DateTime? wipeTime)
    {
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key == null || wipeTime == null) return;
        var t = wipeTime.Value;
        var utc = t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);
        int moved = RustPlusDesk.Services.Camera.CameraFeedStore.ArchiveBefore(key, utc);
        if (moved == 0) return;
        RustPlusDesk.Services.Camera.CameraScanKeeper.ForgetAll(key);
        AppendLog($"[map3d] New wipe: {moved} stored camera scan(s) moved to Last wipe.");
        if (_isMap3DActive) SendLastWipeAvailability();
    }

    // The viewer's Last wipe button: shown when this server has an earlier wipe's scans.
    private void SendLastWipeAvailability()
    {
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        var ended = RustPlusDesk.Services.Camera.CameraFeedStore.LastWipeEnded(key);
        var json = System.Text.Json.JsonSerializer.Serialize(new { available = ended != null, ended = ended?.ToString("O") });
        try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.setLastWipeAvailable) window.setLastWipeAvailable(" + json + ");"); }
        catch { /* page gone */ }
    }

    /// <summary>The viewer's last_wipe { on }: the last wipe's stored scans to the page (it shows them instead), or not.</summary>
    private void ShowLastWipeOnMap3D(JsonElement message)
    {
        var core = _map3DWebView?.CoreWebView2;
        if (core == null) return;
        bool on = message.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True;
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        var tables = on ? RustPlusDesk.Services.Camera.CameraFeedStore.LoadLastWipe(key) : Array.Empty<string>();
        try { _ = core.ExecuteScriptAsync("if (window.showLastWipe) window.showLastWipe([" + string.Join(",", tables) + "]);"); }
        catch (Exception ex) { AppendLog("[map3d] Last wipe: " + ex.Message); }
    }

    // ---------- snapshots of the scanned world ----------
    // Two per server: the one the user saves, and the one taken when the 3D map closes (unless switched off in the
    // Scanned tab). Restoring one puts its tables back and the page draws them anew.
    private static string ScanSnapshotAutoFile => System.IO.Path.Combine(RustPlusDesk.Services.Camera.CameraFeedStore.Root, "snapshot-auto.txt");
    private static bool ScanSnapshotAuto
    {
        get { try { return !System.IO.File.Exists(ScanSnapshotAutoFile) || System.IO.File.ReadAllText(ScanSnapshotAutoFile).Trim() != "off"; } catch { return true; } }
        set
        {
            try
            {
                System.IO.Directory.CreateDirectory(RustPlusDesk.Services.Camera.CameraFeedStore.Root);
                System.IO.File.WriteAllText(ScanSnapshotAutoFile, value ? "on" : "off");
            }
            catch { /* best effort */ }
        }
    }

    private void SendScanSnapshots()
    {
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        var saved = RustPlusDesk.Services.Camera.CameraFeedStore.SnapshotTime(key, "saved");
        var auto = RustPlusDesk.Services.Camera.CameraFeedStore.SnapshotTime(key, "auto");
        var json = JsonSerializer.Serialize(new { saved = saved?.ToString("O"), auto = auto?.ToString("O"), autoOn = ScanSnapshotAuto });
        try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.setScanSnapshots) window.setScanSnapshots(" + json + ");"); }
        catch { /* page gone */ }
    }

    /// <summary>The viewer's scan_snapshot { action: save | restore | auto, slot, on }.</summary>
    private void ScanSnapshotFromMap3D(JsonElement message)
    {
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key == null) return;
        var action = message.TryGetProperty("action", out var a) ? a.GetString() : null;
        var slot = message.TryGetProperty("slot", out var s) && s.GetString() == "auto" ? "auto" : "saved";
        switch (action)
        {
            case "save":
                int n = RustPlusDesk.Services.Camera.CameraFeedStore.SaveSnapshot(key, "saved");
                AppendLog($"[map3d] Snapshot saved ({n} table(s)).");
                break;
            case "auto":
                ScanSnapshotAuto = message.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True;
                break;
            case "restore":
                if (!RustPlusDesk.Services.Camera.CameraFeedStore.RestoreSnapshot(key, slot)) { AppendLog("[map3d] Snapshot: nothing to restore."); break; }
                RustPlusDesk.Services.Camera.CameraScanKeeper.ForgetAll(key);
                var core = _map3DWebView?.CoreWebView2;
                if (core != null)
                {
                    _ = core.ExecuteScriptAsync("if (window.clearCameraFeedTable) window.clearCameraFeedTable();");
                    foreach (var json in RustPlusDesk.Services.Camera.CameraFeedStore.Load(key, _cameraIds))
                        _ = core.ExecuteScriptAsync("if (window.updateCameraFeed) window.updateCameraFeed(" + json + ");");
                }
                AppendLog("[map3d] Snapshot restored (" + slot + ").");
                break;
        }
        SendScanSnapshots();
    }

    /// <summary>The 3D map closes: the scanned world as it was left, into the auto snapshot (when on).</summary>
    private void SaveAutoScanSnapshot()
    {
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key == null || !ScanSnapshotAuto) return;
        _ = System.Threading.Tasks.Task.Run(() => RustPlusDesk.Services.Camera.CameraFeedStore.SaveSnapshot(key, "auto"));
    }

    /// <summary>
    /// The viewer's camera_forget { id }: a camera deleted from the map (red: gone from the list or refused). Its pose,
    /// stored table and feed pick go; the page removes what it scanned itself when asked to.
    /// </summary>
    private void ForgetCameraFromMap3D(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        RustPlusDesk.Services.Camera.CameraPoseStore.Remove(key, id);
        bool keepScans = !(message.TryGetProperty("scans", out var sc) && sc.ValueKind == JsonValueKind.True);
        RustPlusDesk.Services.Camera.CameraFeedStore.Remove(key, id, keepScans);
        _cameraFeedStatus.Remove(id);
        EnsureCameraFeed();
        SyncCamerasTo3D();
        AppendLog("[map3d] Camera " + id + " deleted from the map.");
    }

    /// <summary>The viewer's camera_steer { id, x, y, mx, my, up }: the panel's sticks on a feed camera (look x right, y up;
    /// a drone also flies: mx right, my forward, up climbs; each -1..1).</summary>
    private void SteerCameraFromMap3D(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        double N(string name) => message.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Number ? p.GetDouble() : 0;
        // 3D Lite in the panel has the camera: it is steered there.
        if (SteerMapCameraLite(id, N("x"), N("y"), N("mx"), N("my"), N("up"))) return;
        _cameraFeed?.Steer(id, N("x"), N("y"), N("mx"), N("my"), N("up"));
    }

    /// <summary>The viewer's camera_fire { id, pressed }: the panel's action button. A PTZ camera zooms on the press, a
    /// turret shoots while it is held (a drone has no action yet).</summary>
    private void FireCameraFromMap3D(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        bool pressed = message.TryGetProperty("pressed", out var p) && p.ValueKind == JsonValueKind.True;
        if (FireMapCameraLite(id, pressed)) return;
        _cameraFeed?.Fire(id, pressed);
    }

    /// <summary>The viewer's camera_gone { ids }: entities a camera proved gone, no longer kept in the stored tables.</summary>
    private void ForgetGoneFromMap3D(JsonElement message)
    {
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key == null || !message.TryGetProperty("ids", out var ids) || ids.ValueKind != JsonValueKind.Array) return;
        var gone = ids.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : e.ToString()).ToList();
        RustPlusDesk.Services.Camera.CameraScanKeeper.Forget(key, gone);
        // Also out of the stored tables now: a camera not looking again (no feed, no window) would bring them back
        // when the map opens next.
        _ = System.Threading.Tasks.Task.Run(() => RustPlusDesk.Services.Camera.CameraFeedStore.Forget(key, gone));
    }

    /// <summary>The viewer's camera_wipe { id }: what a camera scanned off the map (the page drops it itself) and off disk.</summary>
    private void WipeCameraFromMap3D(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key != null) RustPlusDesk.Services.Camera.CameraScanKeeper.ForgetCamera(key, id);
        RustPlusDesk.Services.Camera.CameraFeedStore.Wipe(key, id);
        AppendLog("[map3d] Scans of camera " + id + " wiped from the map.");
    }

    /// <summary>The viewer's camera_feed { id, on }: a camera picked for or taken off the feed (Premium only).</summary>
    private void ToggleCameraFeed(JsonElement message)
    {
        if (!RustPlusDesk.Services.Auth.SupabaseAuthManager.IsPremium) return;
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        bool on = message.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True;
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        if (key == null) return;
        var sel = CameraFeedSelection().Where(s => !string.Equals(s, id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (on) sel.Add(id);
        RustPlusDesk.Services.Camera.CameraFeedStore.SaveSelection(key, sel);
        if (!on) _cameraFeedStatus.Remove(id);
        EnsureCameraFeed();
        SyncCamerasTo3D();
    }

    private void EnsureCameraFeed()
    {
        var real = _rust as RustPlusDesk.Services.RustPlusClientReal;
        var key = real?.CurrentServerKey;
        var sel = CameraFeedSelection().Where(id => _cameraIds.Contains(id)).ToList();
        if (!_isMap3DActive || real == null || key == null || sel.Count == 0 || !RustPlusDesk.Services.Auth.SupabaseAuthManager.IsPremium)
        {
            StopCameraFeed();
            return;
        }
        _camBusyCopy = _camBusy.ToArray();
        if (_cameraFeed == null)
        {
            var feed = new RustPlusDesk.Services.Camera.CameraFeedService(key,
                (id, ct) => real.StartCameraFeedSessionAsync(id, ct),
                // Any camera open elsewhere (window, lens view, 3D Lite, a probe) has the one stream: the feed waits.
                // The count is read straight away (a plain int read is safe off the UI thread), so a camera opened
                // ends the feed's session within its next half-second check instead of after the copy's refresh.
                _ => _camBusy.Count > 0);
            feed.Snapshot += json => Dispatcher.BeginInvoke(new Action(() =>
            {
                try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.updateCameraFeed) window.updateCameraFeed(" + json + ");"); }
                catch { /* page gone */ }
            }));
            // A live camera's view as it turns (the panel's joystick): the page turns its marker and frustum at once.
            feed.PoseChanged += (id, p) => Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.updateCameraPose) window.updateCameraPose("
                        + JsonSerializer.Serialize(id) + ", " + JsonSerializer.Serialize(p) + ");");
                }
                catch { /* page gone */ }
            }));
            feed.StatusChanged += (id, status) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_cameraFeedStatus.TryGetValue(id, out var old) && old == status) return;
                _cameraFeedStatus[id] = status;
                SyncCamerasTo3D();
            }));
            _cameraFeed = feed;
            _camBusyTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _camBusyTimer.Tick -= CamBusyTick;
            _camBusyTimer.Tick += CamBusyTick;
            _camBusyTimer.Start();
            AppendLog("[map3d] Camera feed on: " + string.Join(", ", sel) + ".");
        }
        _cameraFeed.SetSelection(sel);
    }

    private void CamBusyTick(object? sender, EventArgs e) => _camBusyCopy = _camBusy.ToArray();

    private void StopCameraFeed()
    {
        if (!_isMap3DActive) StopMapCameraLite();
        var feed = _cameraFeed;
        if (feed == null) return;
        _cameraFeed = null;
        _camBusyTimer?.Stop();
        _cameraFeedStatus.Clear();
        _ = feed.DisposeAsync().AsTask();
        AppendLog("[map3d] Camera feed off.");
    }
#else
    private void SteerCameraFromMap3D(JsonElement message) { }
    private void FireCameraFromMap3D(JsonElement message) { }
    private string[] CameraTreeSelection() => Array.Empty<string>();
    private void ToggleCameraTrees(JsonElement message) { }
    private void WipeCameraFromMap3D(JsonElement message) { }
    private void ForgetGoneFromMap3D(JsonElement message) { }
    private void ForgetCameraFromMap3D(JsonElement message) { }
    private string[] CameraFeedSelection() => Array.Empty<string>();
    private object CameraFeedStatus() => new { };
    private void MapCameraFeedHosts(Microsoft.Web.WebView2.Core.CoreWebView2 core) { }
    private void InitCameraFeedOnMap() { }
    private void ArchiveCameraScansForWipe(DateTime? wipeTime) { }
    private void ShowLastWipeOnMap3D(JsonElement message) { }
    private void ScanSnapshotFromMap3D(JsonElement message) { }
    private void SaveAutoScanSnapshot() { }
    private void ToggleCameraFeed(JsonElement message) { }
    private void StopCameraFeed() { }
#endif

    /// <summary>
    /// The viewer's camera_open: a camera clicked on the 3D map. With embed (the flight into its lens has begun) the
    /// camera starts in the map's area right away, unseen under the map, so it loads while the map flies; a camera
    /// already open in a window comes to the front instead.
    /// </summary>
    private void OpenCameraFromMap3D(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        bool embed = message.TryGetProperty("embed", out var e) && e.ValueKind == JsonValueKind.True;
        Dispatcher.BeginInvoke(new Action(() =>
        {
#if HD_CAMERAS
            bool openInWindow = OwnedWindows.OfType<CameraWindow>().Any(w => string.Equals(w.Title, id, StringComparison.OrdinalIgnoreCase));
            if (embed && !openInWindow)
            {
                // One camera at a time: a window showing another camera closes for the lens view.
                CloseCameraWindows();
                if (StartMapCameraView(id)) return;
            }
#endif
            if (embed) LeaveMapCameraOnPage(id);
            OpenCameraWindow(id);
        }));
    }

    private void LeaveMapCameraOnPage(string id)
    {
        try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.leaveCameraView) window.leaveCameraView(" + JsonSerializer.Serialize(id) + ");"); }
        catch { /* page gone */ }
    }

    // ---------- a camera looked through in the 3D map's area ----------
    // The map flies into the lens and stands exactly in the camera's view; then a still of it goes over the area, the
    // map is hidden and suspended (its state stays, nothing is loaded again on the way back), and the camera - started
    // when the flight began - shows under the still, which fades once the camera's first picture is in.
#if HD_CAMERAS
    private System.Windows.Controls.Grid? _mapCameraLayer;
    private CameraView? _mapCameraView;
    private System.Windows.Controls.Image? _mapCameraStill;
    private bool _mapCameraPicture, _mapCameraLanded;

    private bool StartMapCameraView(string id)
    {
        if (_rust is not RustPlusDesk.Services.RustPlusClientReal real || Map3DHost == null || _map3DWebView == null) return false;
        if (_mapLiteView?.CameraId == id) StopMapCameraLite();   // (the panel's 3D Lite gives the camera to the full view)
        EndMapCameraView(resumeMap: false);
        _mapCameraPicture = _mapCameraLanded = false;
        var view = new CameraView(real, id) { Opacity = 0, IsHitTestVisible = false };
        view.SetEmbedded();
        view.FirstPicture += () => { _mapCameraPicture = true; FadeMapCameraStill(); };
        view.BackRequested += () => EndMapCameraView(resumeMap: true);
        _mapCameraStill = new System.Windows.Controls.Image { Stretch = System.Windows.Media.Stretch.Fill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        _mapCameraLayer = new System.Windows.Controls.Grid();
        _mapCameraLayer.Children.Add(view);
        _mapCameraLayer.Children.Add(_mapCameraStill);
        Map3DHost.Children.Add(_mapCameraLayer);   // under the map's own window until the landing hides it
        _mapCameraView = view;
        view.Loaded += (_, _) => view.Start(this);
        return true;
    }

    /// <summary>The viewer's camera_land: the map stands in the lens. Still, swap, suspend; the fade follows the picture.</summary>
    private async void LandMapCameraView(JsonElement message)
    {
        var view = _mapCameraView;
        if (view == null || _map3DWebView?.CoreWebView2 == null || _mapCameraStill == null) return;
        try
        {
            using var ms = new System.IO.MemoryStream();
            await _map3DWebView.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
            ms.Position = 0;
            var bi = new System.Windows.Media.Imaging.BitmapImage();
            bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
            if (_mapCameraView != view || _mapCameraStill == null) return;
            _mapCameraStill.Source = bi;
            _mapCameraStill.Opacity = 1;
            _mapCameraStill.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            AppendLog("[map3d] No still of the map for the camera fade: " + ex.Message);
        }
        view.Opacity = 1;
        view.IsHitTestVisible = true;
        _map3DWebView.Visibility = Visibility.Collapsed;
        _mapCameraLanded = true;
        FadeMapCameraStill();
        try
        {
            _map3DWebView.CoreWebView2.MemoryUsageTargetLevel = Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Low;
            await _map3DWebView.CoreWebView2.TrySuspendAsync();
        }
        catch { /* stays running, hidden */ }
    }

    // Once landed and the camera's first picture is in: half a second for the rays to fill in, then a slow fade.
    private void FadeMapCameraStill()
    {
        var still = _mapCameraStill;
        if (still == null || !_mapCameraLanded || !_mapCameraPicture || still.Visibility != Visibility.Visible || still.Tag != null) return;
        still.Tag = "fading";
        var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromSeconds(1.8))
        {
            BeginTime = TimeSpan.FromSeconds(0.5),
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
        };
        fade.Completed += (_, _) => { still.Visibility = Visibility.Collapsed; still.Source = null; };
        still.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>Leaves the camera: the map back (resumed, stepping out of the lens) and the camera disconnected.</summary>
    private void EndMapCameraView(bool resumeMap)
    {
        var view = _mapCameraView;
        if (view == null && _mapCameraLayer == null) return;
        var id = view?.CameraId;
        _mapCameraView = null;
        if (_mapCameraLayer != null) { Map3DHost.Children.Remove(_mapCameraLayer); _mapCameraLayer = null; }
        _mapCameraStill = null;
        _mapCameraLanded = _mapCameraPicture = false;
        view?.Shutdown();
        if (_map3DWebView != null)
        {
            _map3DWebView.Visibility = Visibility.Visible;
            try
            {
                if (_map3DWebView.CoreWebView2 != null)
                {
                    _map3DWebView.CoreWebView2.MemoryUsageTargetLevel = Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Normal;
                    if (_map3DWebView.CoreWebView2.IsSuspended) _map3DWebView.CoreWebView2.Resume();
                }
            }
            catch { /* best effort */ }
        }
        if (resumeMap && id != null) LeaveMapCameraOnPage(id);
    }

    // ---------- 3D Lite in the map's camera panel ----------
    // The panel's "3D Lite" switch: the camera's own view runs unseen under the map (as when jumping into a camera, but
    // small and without the flight), its page sends its 3D Lite picture a few times a second into the panel, and the
    // panel's sticks and keys steer it. Meanwhile it has the camera (the feed leaves it alone: _camBusy).
    private CameraView? _mapLiteView;
    private System.Windows.Controls.Grid? _mapLiteLayer;

    /// <summary>The viewer's camera_lite { id, on }.</summary>
    private void ToggleMapCameraLite(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
        bool on = message.TryGetProperty("on", out var o) && o.ValueKind == JsonValueKind.True;
        if (!on) { if (_mapLiteView?.CameraId == id) StopMapCameraLite(); return; }
        if (_mapLiteView?.CameraId == id) return;
        StopMapCameraLite();
        if (_rust is not RustPlusDesk.Services.RustPlusClientReal real || Map3DHost == null || _map3DWebView == null) return;
        // One camera at a time: not while another is open in a window or in the map's lens view.
        if (_camBusy.Count > 0 || _mapCameraView != null) { MapLiteState(id, "busy"); return; }
        var view = new CameraView(real, id)
        {
            Width = 960, Height = 540, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        };
        view.SetEmbedded();
        view.PreferViewMode("lite");
        view.StreamPicture(true);
        view.PictureStreamed += data =>
        {
            if (_mapLiteView != view) return;
            try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.cameraInsetPicture) window.cameraInsetPicture(" + JsonSerializer.Serialize(id) + ", " + JsonSerializer.Serialize(data) + ");"); }
            catch { /* page gone */ }
        };
        view.PoseChanged += p => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_mapLiteView != view) return;
            try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.updateCameraPose) window.updateCameraPose(" + JsonSerializer.Serialize(id) + ", " + JsonSerializer.Serialize(p) + ");"); }
            catch { /* page gone */ }
        }));
        _mapLiteLayer = new System.Windows.Controls.Grid { IsHitTestVisible = false, ClipToBounds = true };
        _mapLiteLayer.Children.Add(view);
        Map3DHost.Children.Insert(0, _mapLiteLayer);   // under the map's own window: never seen, only streamed
        _mapLiteView = view;
        view.Loaded += (_, _) => view.Start(this);
        MapLiteState(id, "on");
        AppendLog("[map3d] 3D Lite for camera " + id + " in the map's panel.");
    }

    private void StopMapCameraLite()
    {
        var view = _mapLiteView;
        if (view == null) return;
        _mapLiteView = null;
        if (_mapLiteLayer != null) { Map3DHost.Children.Remove(_mapLiteLayer); _mapLiteLayer = null; }
        var id = view.CameraId;
        view.Shutdown();
        MapLiteState(id, "off");
    }

    private void MapLiteState(string id, string state)
    {
        try { _ = _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.cameraInsetLiteState) window.cameraInsetLiteState(" + JsonSerializer.Serialize(id) + ", " + JsonSerializer.Serialize(state) + ");"); }
        catch { /* page gone */ }
    }

    private bool SteerMapCameraLite(string id, double x, double y, double mx, double my, double up)
    {
        if (_mapLiteView is not { } view || !string.Equals(view.CameraId, id, StringComparison.OrdinalIgnoreCase)) return false;
        view.SteerFromOutside(x, y, mx, my, up);
        return true;
    }

    private bool FireMapCameraLite(string id, bool pressed)
    {
        if (_mapLiteView is not { } view || !string.Equals(view.CameraId, id, StringComparison.OrdinalIgnoreCase)) return false;
        view.FireFromOutside(pressed);
        return true;
    }
#else
    private void LandMapCameraView(JsonElement message) { }
    private void EndMapCameraView(bool resumeMap) { }
    private void ToggleMapCameraLite(JsonElement message) { }
    private void StopMapCameraLite() { }
    private bool SteerMapCameraLite(string id, double x, double y, double mx, double my, double up) => false;
#endif

    /// <summary>
    /// The viewer's camera_probe: a camera without a position, looked at briefly (subscribed until its first pose is
    /// stored, at most 10 s) so the map can show and jump to it. Not while a window shows it (that one records it).
    /// </summary>
    private async void ProbeCameraFromMap3D(JsonElement message)
    {
        if (!message.TryGetProperty("id", out var idProp) || idProp.GetString() is not { Length: > 0 } id) return;
#if HD_CAMERAS
        // Not while any camera is open: one camera stream at a time.
        if (_camBusy.Count > 0 || _rust is not RustPlusDesk.Services.RustPlusClientReal real) return;
        _camBusy.Add(id);   // (the overview's thumbnails leave it alone meanwhile)
        RustPlusDesk.Services.Camera.CameraSession? session = null;
        try
        {
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
            session = await real.CreateCameraSessionAsync(id, cts.Token);
            var key = real.CurrentServerKey;
            while (!cts.IsCancellationRequested
                   && !RustPlusDesk.Services.Camera.CameraPoseStore.For(key).Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)))
                await System.Threading.Tasks.Task.Delay(250);
        }
        catch (Exception ex)
        {
            AppendLog($"[map3d] Camera {id} could not be located: {ex.Message}");
            RustPlusDesk.Services.Camera.CameraPoseStore.MarkRefused(real.CurrentServerKey, id, ex.Message);
        }
        finally
        {
            if (session != null) { try { await session.DisposeAsync(); } catch { /* best effort */ } }
            _camBusy.Remove(id);
            SyncCamerasTo3D();
        }
#else
        await System.Threading.Tasks.Task.CompletedTask;
#endif
    }

    /// <summary>
    /// Shows a camera: brings its open window to the front, or moves the open camera window to it, or opens one. One
    /// camera streams at a time, as in the official apps (they cannot show two cameras under one login either): the
    /// camera shown before stops at once, wherever it was open.
    /// </summary>
    internal void OpenCameraWindow(string id)
    {
        var windows = OwnedWindows.OfType<CameraWindow>().ToList();
        if (windows.FirstOrDefault(w => string.Equals(w.Title, id, StringComparison.OrdinalIgnoreCase)) is { } same)
        {
            foreach (var other in windows) if (other != same) other.Close();
            if (same.WindowState == WindowState.Minimized) same.WindowState = WindowState.Normal;
            same.Activate();
            return;
        }
        if (_rust is not RustPlusDesk.Services.RustPlusClientReal real) return;
        StopOtherCameraViews();
#if HD_CAMERAS
        // The open window moves to the new camera (its 3D page stays); its old session ends before the new one starts.
        if (windows.FirstOrDefault(w => w.CanSwitchCamera) is { } reuse)
        {
            foreach (var other in windows) if (other != reuse) other.Close();
            if (reuse.WindowState == WindowState.Minimized) reuse.WindowState = WindowState.Normal;
            reuse.Activate();
            _ = reuse.SwitchCameraAsync(id);
            return;
        }
#endif
        foreach (var w in windows) w.Close();
        var window = new CameraWindow(real, id) { Owner = this };
        _camBusy.Add(id);
        window.Closed += (_, _) => _camBusy.Remove(id);
        window.Show();
    }

    /// <summary>The cameras shown in the 3D map's area (the lens view and the panel's 3D Lite) stop: another one is opened.</summary>
    private void StopOtherCameraViews()
    {
        StopMapCameraLite();
#if HD_CAMERAS
        if (_mapCameraView != null) EndMapCameraView(resumeMap: true);
#endif
    }

    /// <summary>Every camera window closes: the 3D map's lens view takes the one camera stream.</summary>
    private void CloseCameraWindows()
    {
        foreach (var w in OwnedWindows.OfType<CameraWindow>().ToList()) w.Close();
    }
}
