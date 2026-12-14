using RustPlusDesk.Services;
using RustPlusDesk.Services.Camera;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
internal readonly HashSet<string> _camBusy = new(StringComparer.OrdinalIgnoreCase);
    private void BtnOpenCamera_Click(object sender, RoutedEventArgs e)
    {
        if (_rust is not RustPlusClientReal real) return;

        var id = AddCameraDialog.Prompt(this);
        if (string.IsNullOrWhiteSpace(id)) return;

        var w = new RustPlusDesk.Views.CameraWindow(real, id) { Owner = this };
        w.Show();
    }

   


    private ObservableCollection<string> _cameraIds = new();
    private Dictionary<string, string> _cameraNames = new();
    private string? _editingCamId;
    private string? _deletingCamId;
    private DispatcherTimer? _camThumbTimer;

    /// <summary>Friendly display name for a camera id, falling back to the id itself.</summary>
    private string CamDisplayName(string id)
        => _cameraNames != null && _cameraNames.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n) ? n : id;

    /// <summary>
    /// The selected server's cameras for the camera window's switcher: id, display name and the tile's last thumbnail
    /// (null until the tile has one).
    /// </summary>
    internal IReadOnlyList<(string Id, string Name, ImageSource? Thumb)> CameraOverview()
    {
        var thumbs = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in CamItems.Items)
            if (item is FrameworkElement tile && FindTileImage(tile) is { Tag: string id } img) thumbs[id] = img.Source;
        return _cameraIds.Select(id => (id, CamDisplayName(id), thumbs.TryGetValue(id, out var t) ? t : null)).ToList();

        static Image? FindTileImage(DependencyObject root)
        {
            if (root is Image i && i.Tag is string) return i;
            for (int k = 0; k < VisualTreeHelper.GetChildrenCount(root); k++)
                if (FindTileImage(VisualTreeHelper.GetChild(root, k)) is Image hit) return hit;
            return null;
        }
    }

    /// <summary>The selected server profile's name; camera sightings are filed under it.</summary>
    internal string? CurrentServerProfileName => _vm.Selected?.Name;

    /// <summary>The selected server's parsed 3D map folder (it may not hold a parse yet).</summary>
    internal string? CurrentParsedMapFolder
    {
        get
        {
            var p = _vm.Selected;
            if (p == null) return null;
            try { return Map3DLocalBuildService.GetPreparedFolderPath(p, p.RustMapsMapId); } catch { return null; }
        }
    }

    private void InitCameraUi()
    {
        BtnSeenPlayers.Click += (_, __) =>
        {
            var w = new RustPlusDesk.Views.SeenPlayersWindow(CurrentServerProfileName, CamDisplayName) { Owner = this };
            w.Show();
        };
        BtnAddCam.Click += (_, __) =>
        {
            AddCamErr.IsOpen = false;
            AddCamText.Text = string.Empty;
            AddCamName.Text = string.Empty;
            AddCamPopup.IsOpen = true;
            AddCamText.Focus();
        };
    }

    // ----- Add camera -----

    private void AddCamConfirm_Click(object sender, RoutedEventArgs e) => CommitAddCamera();

    private void AddCamCancel_Click(object sender, RoutedEventArgs e) => AddCamPopup.IsOpen = false;

    private void AddCamText_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { CommitAddCamera(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape) { AddCamPopup.IsOpen = false; e.Handled = true; }
    }

    private void CommitAddCamera()
    {
        var input = (AddCamText.Text ?? string.Empty).Trim();
        var name = (AddCamName.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            AddCamErr.Message = "Please enter a camera identifier.";
            AddCamErr.IsOpen = true;
            AddCamText.Focus();
            return;
        }
        if (_cameraIds.Any(s => string.Equals(s, input, StringComparison.OrdinalIgnoreCase)))
        {
            AddCamErr.Message = "That camera is already added.";
            AddCamErr.IsOpen = true;
            return;
        }

        _cameraIds.Add(input);   // _cameraIds == Selected.CameraIds
        if (!string.IsNullOrWhiteSpace(name)) _cameraNames[input] = name;
        _vm.Save();              // persist immediately
        RebuildCameraTiles();
        EnsureCamThumbPolling();
        AddCamPopup.IsOpen = false;
    }

    // ----- Edit camera (id + name) -----

    private void OpenEditCam(string id, FrameworkElement anchor)
    {
        _editingCamId = id;
        EditCamErr.IsOpen = false;
        EditCamText.Text = id;
        EditCamName.Text = _cameraNames.TryGetValue(id, out var n) ? n : string.Empty;
        EditCamPopup.PlacementTarget = anchor;
        EditCamPopup.IsOpen = true;
        EditCamText.Focus();
    }

    private void EditCamConfirm_Click(object sender, RoutedEventArgs e) => CommitEditCamera();

    private void EditCamCancel_Click(object sender, RoutedEventArgs e) { EditCamPopup.IsOpen = false; _editingCamId = null; }

    private void EditCamText_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) { CommitEditCamera(); e.Handled = true; }
        else if (e.Key == System.Windows.Input.Key.Escape) { EditCamPopup.IsOpen = false; _editingCamId = null; e.Handled = true; }
    }

    private void CommitEditCamera()
    {
        var oldId = _editingCamId;
        if (string.IsNullOrEmpty(oldId)) { EditCamPopup.IsOpen = false; return; }

        var newId = (EditCamText.Text ?? string.Empty).Trim();
        var newName = (EditCamName.Text ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(newId))
        {
            EditCamErr.Message = "Please enter a camera identifier.";
            EditCamErr.IsOpen = true;
            EditCamText.Focus();
            return;
        }

        bool idChanged = !string.Equals(newId, oldId, StringComparison.Ordinal);
        if (idChanged)
        {
            if (_cameraIds.Any(s => string.Equals(s, newId, StringComparison.OrdinalIgnoreCase)))
            {
                EditCamErr.Message = "That camera is already added.";
                EditCamErr.IsOpen = true;
                return;
            }
            var idx = _cameraIds.IndexOf(oldId);
            if (idx >= 0) _cameraIds[idx] = newId; else _cameraIds.Add(newId);
            _cameraNames.Remove(oldId);
        }

        if (string.IsNullOrWhiteSpace(newName)) _cameraNames.Remove(newId);
        else _cameraNames[newId] = newName;

        _vm.Save();
        // Close before rebuild — the popover is anchored to a tile button that RebuildCameraTiles destroys.
        EditCamPopup.IsOpen = false;
        _editingCamId = null;
        RebuildCameraTiles();
    }

    // ----- Delete camera (with confirmation) -----

    private void OpenDeleteCam(string id, FrameworkElement anchor)
    {
        _deletingCamId = id;
        DeleteCamText.Text = $"Delete “{CamDisplayName(id)}”? This removes it from this server.";
        DeleteCamPopup.PlacementTarget = anchor;
        DeleteCamPopup.IsOpen = true;
    }

    private void DeleteCamCancel_Click(object sender, RoutedEventArgs e) { DeleteCamPopup.IsOpen = false; _deletingCamId = null; }

    private void DeleteCamConfirm_Click(object sender, RoutedEventArgs e)
    {
        var id = _deletingCamId;
        DeleteCamPopup.IsOpen = false;
        _deletingCamId = null;
        if (string.IsNullOrEmpty(id)) return;

        _cameraIds.Remove(id);
        _cameraNames.Remove(id);
        _vm.Save();
        RebuildCameraTiles();
    }




    private void RebuildCameraTiles()
    {
        CamItems.Items.Clear();
        foreach (var id in _cameraIds)
            CamItems.Items.Add(BuildCamTile(id));
        SyncCamerasTo3D();   // the 3D map draws the cameras of this list
    }
    // Wie „nah“ die Mini-Map um den Spieler herum zuschneidet (Anteil der Hauptkarte)
    private const double MINI_VIEW_FRACTION = 0.3; // 40% des sichtbaren Bereichs

    private bool TryGetFollowingWorldPos(out double worldX, out double worldY)
    {
        worldX = 0; worldY = 0;
        ulong sid = _vm.FollowingSteamId ?? _mySteamId;

        // 1. Check dynamic markers (high priority for movement)
        if (TryResolvePosFromDynMarkers(sid, out worldX, out worldY)) return true;

        // 2. Check team member state (static/last known)
        var member = TeamMembers.FirstOrDefault(t => t.SteamId == sid);
        if (member != null && member.X.HasValue && member.Y.HasValue)
        {
            worldX = member.X.Value;
            worldY = member.Y.Value;
            return true;
        }

        return false;
    }

    public void CenterMiniMapOnPlayer()
    {
        if (_miniMap == null || WebViewHost == null || Overlay == null) return;

        double mapX = 0, mapY = 0;
        
        // If the Main Map is currently smooth-following, the Mini Map should just look at the Main Map's camera center!
        // This prevents double-panning and stutter.
        if ((_vm.IsFollowing || _trackingEntityId.HasValue) && _currentCamX.HasValue && _currentCamY.HasValue)
        {
            mapX = _currentCamX.Value;
            mapY = _currentCamY.Value;
        }
        else if (!TryGetFollowingWorldPos(out mapX, out mapY)) 
        {
            return;
        }

        // The mini-map mirrors the scene's layers one by one now, and a VisualBrush viewbox is
        // in its own visual's coordinate space — which for those layers is map-pixel space, not
        // the host's. WorldToImagePx already lands there, so no transform to the host is needed
        // for the centre; only the cut-out size still has to come across.
        Point pScene = WorldToImagePx(mapX, mapY);

        double hostW = Math.Max(1, WebViewHost.ActualWidth);
        double hostH = Math.Max(1, WebViewHost.ActualHeight);

        // Quadratischen Ausschnitt wählen
        double sideHost = Math.Min(hostW, hostH) * (MINI_VIEW_FRACTION * Math.Pow(GetEffectiveZoom(), 0.0025));

        // Host pixels per map pixel, so the mini-map keeps showing the same amount of ground as
        // it did when it mirrored the host directly.
        double sceneToHost = 1.0;
        try
        {
            if (_scene != null)
            {
                // TransformToVisual hands back a GeneralTransform, which has no matrix to read.
                // Mapping the unit square gives the same scale without assuming a matrix shape.
                var t = _scene.TransformToVisual(WebViewHost);
                var origin = t.Transform(new Point(0, 0));
                var unitX = t.Transform(new Point(1, 0));
                var unitY = t.Transform(new Point(0, 1));

                double det = Math.Abs(
                    (unitX.X - origin.X) * (unitY.Y - origin.Y) -
                    (unitX.Y - origin.Y) * (unitY.X - origin.X));

                if (det > 1e-9) sceneToHost = Math.Sqrt(det);
            }
        }
        catch { }

        double side = sideHost / Math.Max(1e-6, sceneToHost);

        // Um den Punkt zentrieren - OHNE CLAMPING, damit der Spieler IMMER 100% in der Mitte bleibt!
        double vx = pScene.X - side / 2.0;
        double vy = pScene.Y - side / 2.0;

        _miniMap.SetViewbox(new Rect(vx, vy, side, side), _isSmoothingFollow);
    }

    /// <summary>The scene layers the mini-map mirrors, or nulls before a map is loaded.</summary>
    private MiniMapLayers CurrentMiniMapLayers()
        => new(ImgMap, _heatmapWrapper, GridLayer, Overlay, IconLayer, PlayerLayer, DeathLayer, NoBuildLayer);

    /// <summary>Repoints the mini-map's brushes after the scene was rebuilt for a new map.</summary>
    private void RefreshMiniMapLayers() => _miniMap?.SetLayers(CurrentMiniMapLayers());

    /// <summary>
    /// Brings the mini-map window back after its × was pressed.
    ///
    /// Called from the widget overlay's Add Widget list, which is the one place somebody
    /// looks for a thing they have removed. Clearing the flag is part of it: the next press
    /// of Mini should open it again too.
    /// </summary>
    public void ShowMiniMapAgain()
    {
        TrackingService.MiniMapHidden = false;

        if (_miniMap == null)
        {
            BtnToggleMiniMap_Click(this, null!);
            return;
        }

        _miniMap.Show();
        _miniMap.ApplyPeekVisibility();
        CenterMiniMapOnPlayer();
    }

    public bool IsMiniMapPresent => _miniMap != null && _miniMap.IsLoaded;

    public void ShowMiniMap() => ShowMiniMapAgain();

    private MiniMapWindow? _miniMap;

    /// <summary>
    /// Closes the windows that float over the game, on the way out.
    ///
    /// These are deliberately not owned by the main window: an owned window hides when its
    /// owner is minimised, and the whole point of the dock is to be up while the app is not.
    /// The cost of that is that nothing takes them down automatically, which left the dock
    /// sitting over the game after the app it belongs to had gone.
    ///
    /// Called before the shutdown rather than relying on it: every exit path ends in
    /// Application.Shutdown, and by the time that runs there is no saying how much of the app
    /// is still there to do it.
    /// </summary>
    public void CloseOverlayWindows()
    {
        try { _deviceOverlay?.Close(); } catch { }
        try { _miniMap?.Close(); } catch { }

        _deviceOverlay = null;
        _miniMap = null;
    }
    private DeviceOverlayWindow? _deviceOverlay;
    // z.B. Click-Handler deines „Mini-Map“-Buttons:
    public void EnsureMiniMapOpen()
    {
        if (_miniMap == null || !_miniMap.IsVisible)
        {
            BtnToggleMiniMap_Click(null, null);
        }
        else EnsureDeviceOverlayOpen();
    }

    private async void BtnToggleMiniMap_Click(object? sender, RoutedEventArgs? e)
    {
        Ach.Unlock(Ach.MiniMap);
        if (_vm.Selected?.IsFullConnected != true)
        {
            var prompt = new Wpf.Ui.Controls.MessageBox
            {
                Title = Properties.Resources.GetString("Tutorials.Step.minimap.intro.Title") ?? "Serververbindung erforderlich",
                Content = Properties.Resources.GetString("Tutorials.Step.minimap.intro.Description") ?? "Bitte verbinde dich zuerst mit einem Server, um die Mini-Map zu nutzen.",
                CloseButtonText = "OK",
                ShowTitle = true,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            await prompt.ShowDialogAsync();
            return;
        }

        if (_isMap3DActive)
            CloseMap3DView();

        if (_miniMap == null || !_miniMap.IsVisible)

        {
            
            _miniMap = new MiniMapWindow(CurrentMiniMapLayers())
            {
                DataContext = _vm,
                DockHost = this
            };

            _miniMap.OnClicked = () =>
            {
                // Wenn wir jemandem folgen -> auf diesen zentrieren
                if (_vm.IsFollowing && _vm.FollowingSteamId.HasValue)
                {
                    if (TryResolvePosFromDynMarkers(_vm.FollowingSteamId.Value, out var fx, out var fy))
                        CenterMapOnWorldInstant(fx, fy);
                }
                else
                {
                    // Ansonsten auf mich selbst
                    if (TryGetMyWorldPos(out var mx, out var my))
                        CenterMapOnWorldInstant(mx, my);
                }
            };

            _miniMap.Closed += (s, ev) =>
            {
                _miniMap = null;
                UpdateMapViewSelector();

                // Nobody is asking for the grid or the death pins on this map's behalf any
                // more, so it can stop building what it does not show.
                RefreshIndependentLayers();
            };

            TrackingService.MiniMapHidden = false;

            _miniMap.Show();

            // Not in front of anything until the peek key says so. Applied after Show so the
            // window exists and has a handle to reorder.
            _miniMap.ApplyPeekVisibility();

            EnsureDeviceOverlayOpen();

            // It may want the grid or the death markers that this map has switched off.
            RefreshIndependentLayers();
            CenterMiniMapOnPlayer();
            UpdateMapViewSelector();

            // Auto-start tutorial if not seen and connected
            if (e != null)
            {
                _ = AutoStartMiniMapTutorialAsync();
            }
        }
        else
        {
            _miniMap.Close();
            _deviceOverlay?.Close();
            ApplyMiniMapPeekHotkey();
        }
    }

    private void EnsureDeviceOverlayOpen()
    {
        if (_deviceOverlay != null) return;
        _deviceOverlay = new DeviceOverlayWindow
        {
            Left = SystemParameters.WorkArea.Left + 20,
            Top = SystemParameters.WorkArea.Top + 20,
            DataContext = _vm,
            DockHost = this
        };
        _deviceOverlay.Loaded += (_, __) => ApplyMiniMapPeekHotkey();
        _deviceOverlay.Closed += (_, __) =>
        {
            _deviceOverlay = null;
            ApplyMiniMapPeekHotkey();
        };
        Closed += (_, __) => _deviceOverlay?.Close();
        _deviceOverlay.Show();
    }

    private async System.Threading.Tasks.Task AutoStartMiniMapTutorialAsync()
    {
        var mapTutDef = _tutorialRegistry?.Find("mini-map");
        if (mapTutDef != null && _tutorialProgressStore != null && _tutorialService != null)
        {
            var progress = await _tutorialProgressStore.GetAsync(mapTutDef);
            if (progress.Status != RustPlusDesk.Features.Tutorials.TutorialStatus.Completed && 
                progress.Status != RustPlusDesk.Features.Tutorials.TutorialStatus.Skipped)
            {
                await _tutorialService.StartAsync("mini-map");
            }
        }
    }

    private bool TryGetMyWorldPos(out double x, out double y)
    {
        x = y = 0;
        var me = TeamMembers.FirstOrDefault(t => t.SteamId == _mySteamId);
        if (me != null && me.X.HasValue && me.Y.HasValue)
        { x = me.X.Value; y = me.Y.Value; return true; }

        if (_lastPlayersBySid.TryGetValue(_mySteamId, out var p))
        { x = p.Item1; y = p.Item2; return true; }

        return false;
    }

    private FrameworkElement BuildCamTile(string id)
    {
        void OpenCam()
        {
            OpenCameraWindow(id);
        }

        var subtle = TryFindResource("TextSubtle") as Brush ?? Brushes.Gray;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header (name + id / type)
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // thumbnail + controls

        // ---- Header: name, then id and camera type, above the thumbnail ----
        var header = new StackPanel { Margin = new Thickness(2, 0, 2, 8) };

        var display = CamDisplayName(id);
        var nameLine = new DockPanel { LastChildFill = true };
        var camIcon = new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = Wpf.Ui.Controls.SymbolRegular.CameraDome24,
            FontSize = 16, Margin = new Thickness(0, 0, 8, 0), Foreground = subtle, VerticalAlignment = VerticalAlignment.Center
        };
        DockPanel.SetDock(camIcon, Dock.Left);
        nameLine.Children.Add(camIcon);
        var seenTag = BuildSeenPlayersTag(id);
        DockPanel.SetDock(seenTag, Dock.Right);
        nameLine.Children.Add(seenTag);
        nameLine.Children.Add(new TextBlock
        {
            Text = display, FontWeight = FontWeights.SemiBold, FontSize = 14,
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
        });

        var idLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 2, 0, 0) };
        idLine.Children.Add(new TextBlock { Text = id, FontSize = 11.5, Foreground = subtle, Opacity = 0.9, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 160 });
        var sep = new TextBlock { Text = "  \u2022  ", FontSize = 11.5, Foreground = subtle, Opacity = 0.55 };
        var typeText = new TextBlock { FontSize = 11.5, Foreground = subtle, Opacity = 0.9 };
        typeText.Tag = id + "|type";
        idLine.Children.Add(sep);
        idLine.Children.Add(typeText);

        header.Children.Add(nameLine);
        header.Children.Add(idLine);
        Grid.SetRow(header, 0);

        // ---- Content: thumbnail (fills) + vertical control stack with resolution under ----
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var img = new Image
        {
            Stretch = Stretch.UniformToFill,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        img.Tag = id; // the thumb refresher locates the target via this tag
        var imgBorder = new Border
        {
            Height = 150,
            MinWidth = 56,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Background = new SolidColorBrush(Color.FromRgb(10, 10, 12)),
            Cursor = System.Windows.Input.Cursors.Hand,
            Child = img
        };
        imgBorder.MouseDown += (s, ev) => { if (ev.ChangedButton == System.Windows.Input.MouseButton.Left) OpenCam(); };
        Grid.SetColumn(imgBorder, 0);

        var controls = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };

        Wpf.Ui.Controls.Button MakeBtn(Wpf.Ui.Controls.SymbolRegular sym, string tip, double topMargin)
            => new Wpf.Ui.Controls.Button
            {
                Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = sym },
                Appearance = Wpf.Ui.Controls.ControlAppearance.Transparent,
                Width = 40, Height = 36, Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, topMargin, 0, 0), ToolTip = tip
            };

        var btnEdit = MakeBtn(Wpf.Ui.Controls.SymbolRegular.Rename24, "Edit id / name", 0);
        btnEdit.Click += (_, __) => OpenEditCam(id, btnEdit);
        var btnOpen = MakeBtn(Wpf.Ui.Controls.SymbolRegular.WindowNew24, "Open", 4);
        btnOpen.Click += (_, __) => OpenCam();
        var btnDel = MakeBtn(Wpf.Ui.Controls.SymbolRegular.DeleteDismiss24, "Delete", 4);
        btnDel.Click += (_, __) => OpenDeleteCam(id, btnDel);

        var resText = new TextBlock
        {
            FontSize = 11, Foreground = subtle, Opacity = 0.8,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0),
            TextAlignment = TextAlignment.Center
        };
        resText.Tag = id + "|status";

        controls.Children.Add(btnEdit);
        controls.Children.Add(btnOpen);
        controls.Children.Add(btnDel);
        controls.Children.Add(resText);
        Grid.SetColumn(controls, 1);

        content.Children.Add(imgBorder);
        content.Children.Add(controls);
        Grid.SetRow(content, 1);

        root.Children.Add(header);
        root.Children.Add(content);

        return new Wpf.Ui.Controls.Card { Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(10), Content = root };
    }

    // ----- Seen players: a name tag on each camera card -----

    private readonly List<(string Id, TextBlock Count)> _seenTags = new();
    private bool _seenTagsHooked;

    // A small pill at the top right of a camera card: how many names this camera has seen. Opens the list for it.
    private FrameworkElement BuildSeenPlayersTag(string id)
    {
        if (!_seenTagsHooked)
        {
            _seenTagsHooked = true;
            CameraSeenPlayers.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshSeenTags));
        }
        var subtle = TryFindResource("TextSubtle") as Brush ?? Brushes.Gray;
        var count = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new Wpf.Ui.Controls.SymbolIcon
        {
            Symbol = Wpf.Ui.Controls.SymbolRegular.PeopleSearch24, FontSize = 13, Foreground = subtle,
            Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center
        });
        row.Children.Add(count);
        var tag = new Border
        {
            Child = row, Padding = new Thickness(8, 2, 8, 2), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = Properties.Resources.GetString("SeenPlayersTip"),
        };
        tag.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            new RustPlusDesk.Views.SeenPlayersWindow(CurrentServerProfileName, CamDisplayName, id) { Owner = this }.Show();
        };
        _seenTags.RemoveAll(t => t.Id == id);
        _seenTags.Add((id, count));
        count.Text = CameraSeenPlayers.DistinctNames(CurrentServerProfileName, id).ToString();
        return tag;
    }

    private void RefreshSeenTags()
    {
        var server = CurrentServerProfileName;
        foreach (var (id, count) in _seenTags) count.Text = CameraSeenPlayers.DistinctNames(server, id).ToString();
    }

    private void EnsureCamThumbPolling()
    {
        _camThumbTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _camThumbTimer.Tick -= CamThumbTimer_Tick;
        _camThumbTimer.Tick += CamThumbTimer_Tick;
        _camThumbTimer.Start();
    }

    // Grabs a single thumbnail by briefly opening a native camera session, letting a few frames
    // accumulate (the image sharpens over successive frames), then disposing it.
    // <paramref name="stop"/>: a camera was opened meanwhile; the glance ends at once so only one camera streams.
    private static async Task<(byte[]? png, int w, int h, string kind)> GrabCameraSnapshotAsync(RustPlusClientReal real, string id, string? server = null, Func<bool>? stop = null)
    {
        CameraSession? session = null;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            session = await real.CreateCameraSessionAsync(id, cts.Token);
            session.TargetFps = 15;
#if HD_CAMERAS
            // The thumbnail glance counts as looking: names it catches go to the seen-players log too.
            if (server != null)
                session.PlayersSeen += names =>
                {
                    try { CameraSeenPlayers.Record(server, id, names.Select(n => (n, false)), DateTime.UtcNow); } catch { }
                };
#endif

            var kind = session.IsDrone ? "Drone"
                     : session.IsAutoTurret ? "Auto-turret"
                     : session.IsPtzCamera ? "PTZ"
                     : session.IsStaticCamera ? "Static" : "Camera";

            byte[]? latest = null;
            int frames = 0;
            // The renderer accumulates samples across frames, so a thumbnail needs a couple of
            // seconds of frames to fill in (a handful of frames looks like sparse noise).
            var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnFrame(byte[] p) { latest = p; if (++frames >= 40) ready.TrySetResult(true); }

            session.FrameRendered += OnFrame;
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(8);
            while (!ready.Task.IsCompleted && DateTime.UtcNow < deadline && stop?.Invoke() != true)
                await Task.WhenAny(ready.Task, Task.Delay(200));   // use whatever accumulated
            session.FrameRendered -= OnFrame;

            // Frames actually arrived and the stream rendered, so the camera works.
            if (latest != null) Ach.Unlock(Ach.CameraImage);
            return (latest, session.Width, session.Height, kind);
        }
        catch { return (null, 0, 0, string.Empty); }
        finally
        {
            if (session != null) { try { await session.DisposeAsync(); } catch { } }
        }
    }

    private int _camThumbIndex = 0;
    private int _camThumbBusy = 0;

    private async void CamThumbTimer_Tick(object? sender, EventArgs e)
    {
        if (!CamItems.IsVisible || _cameraIds.Count == 0) return;
#if HD_CAMERAS
        if (RustPlusDesk.Services.Camera.CameraFeedService.Active) return;   // the 3D map's feed has the cameras
#endif
        if (_rust is not RustPlusClientReal real) return;
        if (System.Threading.Interlocked.Exchange(ref _camThumbBusy, 1) == 1) return;

        try
        {
            if (_camThumbIndex >= CamItems.Items.Count) _camThumbIndex = 0;
            if (_camThumbIndex < 0 || _camThumbIndex >= CamItems.Items.Count) return;

            if (CamItems.Items[_camThumbIndex] is not FrameworkElement cont) return;
            _camThumbIndex++;

            var img = FindDescImage(cont);
            if (img == null) return;
            var id = img.Tag as string;
            if (string.IsNullOrWhiteSpace(id)) return;
            // One camera stream at a time: no thumbnail while any camera is open.
            if (_camBusy.Count > 0) return;
            var status = FindTagged(cont, id + "|status");
            var typeTb = FindTagged(cont, id + "|type");

            var (png, fw, fh, kind) = await GrabCameraSnapshotAsync(real, id, CurrentServerProfileName,
                () => _camBusy.Count > 0
#if HD_CAMERAS
                      || RustPlusDesk.Services.Camera.CameraFeedService.Active
#endif
                );
            if (png != null)
            {
                var bi = new BitmapImage();
                using var ms = new MemoryStream(png);
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                img.Source = bi;
            }
            // Resolution shows whenever the camera reported dimensions (even for a black frame).
            if (status != null) status.Text = (fw > 0 && fh > 0) ? $"{fw}×{fh}" : RustPlusDesk.Properties.Resources.GetString("CodeUiNoFrame");
            if (typeTb != null && !string.IsNullOrEmpty(kind)) typeTb.Text = kind;
        }
        catch (Exception ex)
        {
            // damit wir was sehen
            AppendLog("[cam] " + ex.Message);
        }
        finally
        {
            System.Threading.Interlocked.Exchange(ref _camThumbBusy, 0);
        }

        static Image? FindDescImage(FrameworkElement root)
        {
            if (root is Image i) return i;
            int n = VisualTreeHelper.GetChildrenCount(root);
            for (int k = 0; k < n; k++)
                if (VisualTreeHelper.GetChild(root, k) is FrameworkElement fe && FindDescImage(fe) is Image hit) return hit;
            return null;
        }
        static TextBlock? FindTagged(FrameworkElement root, string tag)
        {
            var q = new Queue<DependencyObject>();
            q.Enqueue(root);
            while (q.Count > 0)
            {
                var x = q.Dequeue();
                if (x is TextBlock tb && (tb.Tag as string) == tag) return tb;
                int n = VisualTreeHelper.GetChildrenCount(x);
                for (int i = 0; i < n; i++) q.Enqueue(VisualTreeHelper.GetChild(x, i));
            }
            return null;
        }
    }

    // generischer BFS-Finder im VisualTree
    private static T? FindDesc<T>(DependencyObject root, Func<T, bool>? predicate = null) where T : DependencyObject
    {
        var q = new Queue<DependencyObject>();
        q.Enqueue(root);
        while (q.Count > 0)
        {
            var x = q.Dequeue();
            if (x is T t && (predicate == null || predicate(t))) return t;
            int n = VisualTreeHelper.GetChildrenCount(x);
            for (int i = 0; i < n; i++) q.Enqueue(VisualTreeHelper.GetChild(x, i));
        }
        return null;
    }
}
