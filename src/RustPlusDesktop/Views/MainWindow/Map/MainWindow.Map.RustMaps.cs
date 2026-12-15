using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using Wpf.Ui.Controls;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using System.Text.Json.Nodes;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using RustPlusDesk.Services;
using RustPlusDesk.Services.Auth;
using RustPlusDesk.Services.ModelPacks;
using RustPlusDesk.Views.Windows;
using System.Windows;
using System.Windows.Media;
using RustPlusDesk.Models;

namespace RustPlusDesk.Views
{
    public partial class MainWindow
    {
        private bool _isRustMapsSearching;
        private bool _isMap3DPreparing;
        private bool _isMap3DActive;
        private int _mapSelectionVersion;
        private WebView2? _map3DWebView;
        private Map3DPointerLockNotice? _map3DPointerLockNotice;
        private static CoreWebView2Environment? _map3DWebViewEnvironment;
        private string? _currentMapFolderPath;
        private EventHandler<CoreWebView2WebResourceRequestedEventArgs>? _map3DResourceRequestHandler;
        private static readonly Lazy<IReadOnlyDictionary<string, string>> Map3DResourceNameMap = new(() =>
            Assembly.GetExecutingAssembly()
                .GetManifestResourceNames()
                .Where(name => name.StartsWith("Map3DViewer/", StringComparison.OrdinalIgnoreCase))
                .ToDictionary(NormalizeMap3DResourceName, name => name, StringComparer.OrdinalIgnoreCase));

        private ServerProfile? _copyMapSourceProfile;

        /// <summary>
        /// For offline/placeholder map profiles, the API is not connected so _worldSizeS is never
        /// set via GetMapAsync. This method restores it from a previously-parsed map_data.json so
        /// that the heatmap overlay rect and 3D texture UV are computed correctly.
        /// </summary>
        private void TryRestoreWorldSizeFromCachedMapData(ServerProfile prof, System.Windows.Media.Imaging.BitmapSource bitmap)
        {
            try
            {
                string folder = Map3DLocalBuildService.GetPreparedFolderPath(prof, prof.RustMapsMapId);
                string mapDataPath = System.IO.Path.Combine(folder, "map_data.json");
                if (!System.IO.File.Exists(mapDataPath)) return;

                // Cached: the overlays loaded next read the same parse.
                if (Services.Map.ParsedMapDataCache.Load(folder) is not { } root) return;
                if (!root.TryGetProperty("size", out var sizeEl)) return;
                int parsedSize = sizeEl.GetInt32();
                if (parsedSize <= 0) return;

                double wDip = bitmap.PixelWidth * (96.0 / bitmap.DpiX);
                double hDip = bitmap.PixelHeight * (96.0 / bitmap.DpiY);

                _worldSizeS = parsedSize;
                _worldRectPx = ComputeWorldRectFromWorldSize(wDip, hDip, _worldSizeS, GetCurrentMapPaddingWorld());
                ReprojectOverlaysToCurrentMap();

                LoadCargoPathForCurrentMap(folder);

                AppendLog($"[Offline Map] Restored worldSize={parsedSize} from cached map_data.json. worldRectPx=[{(int)_worldRectPx.X},{(int)_worldRectPx.Y},{(int)_worldRectPx.Width}x{(int)_worldRectPx.Height}]");
            }
            catch (Exception ex)
            {
                AppendLog($"[Offline Map] Could not restore worldSize from map_data.json: {ex.Message}");
            }
        }

        public void UpdateRustMapsUi()
        {
            UpdateMap3DCameraUi();
            // The death heatmap is drawn on the 2D map only: its toolbar switch does nothing above the 3D view.
            if (ChkDeathHeatmap != null) ChkDeathHeatmap.Visibility = _isMap3DActive ? Visibility.Collapsed : Visibility.Visible;
            var profile = _vm.Selected;
            UpdateMapViewSelector();
            if (profile == null)
            {
                RustMapsOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            bool isPlaceholder = !string.IsNullOrEmpty(profile.LocalMapFilePath);
            if (!isPlaceholder && !profile.IsConnected && !profile.IsFullConnected)
            {
                RustMapsOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            RustMapsOverlay.Visibility = Visibility.Visible;

            // A RustMaps link always wins: a live server keeps the path of its parsed map file too,
            // so a local file alone does not make it an offline map. A refetch keeps the old link usable.
            if (!string.IsNullOrEmpty(profile.RustMapsMapId))
            {
                TxtRustMapsStatus.Text = "RustMaps";
                BtnOpenRustMaps.IsEnabled = true;
            }
            else if (_isRustMapsSearching)
            {
                TxtRustMapsStatus.Text = RustPlusDesk.Properties.Resources.GetString("UiSearching");
                BtnOpenRustMaps.IsEnabled = false;
            }
            else if (isPlaceholder)
            {
                TxtRustMapsStatus.Text = RustPlusDesk.Properties.Resources.GetString("CodeUiOfflineMap");
                BtnOpenRustMaps.IsEnabled = false;
            }
            else
            {
                TxtRustMapsStatus.Text = RustPlusDesk.Properties.Resources.GetString("CodeUiNoMapFound");
                BtnOpenRustMaps.IsEnabled = false;
            }

            bool isAuthenticated = SupabaseAuthManager.IsDiscordAuthenticated || SupabaseAuthManager.IsEmailAuthenticated;
            bool hasLocal3DMapContext = profile.IsFullConnected || isPlaceholder;
            if (!hasLocal3DMapContext)
            {
                HideMap3DAuthPopup();
                HeatmapAvailabilityPopup.IsOpen = false;
            }
            if (isAuthenticated)
                HideMap3DAuthPopup();

            // Missing map data is no longer a reason to block the button: clicking it
            // now offers to parse the map file, which is all a heatmap needs. Only a
            // missing login still gates it.
            BtnToggleHeatmap.Visibility = hasLocal3DMapContext ? Visibility.Visible : Visibility.Collapsed;
            BtnToggleHeatmap.IsEnabled = hasLocal3DMapContext && isAuthenticated;

            string? heatmapUnavailableReason = !isAuthenticated
                ? "Log in to your Rust+ Desk account to use generated heatmaps."
                : null;
            BtnToggleHeatmapGate.Visibility = hasLocal3DMapContext && heatmapUnavailableReason != null
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (heatmapUnavailableReason != null)
            {
                HeatmapPopup.IsOpen = false;
                TxtHeatmapAvailabilityMessage.Text = heatmapUnavailableReason;
                System.Windows.Automation.AutomationProperties.SetName(BtnToggleHeatmapGate, $"Heatmaps unavailable. {heatmapUnavailableReason}");
            }
            else
            {
                HeatmapAvailabilityPopup.IsOpen = false;
            }

            if (RustPlusDesk.Services.Auth.SupabaseAuthManager.IsPremium)
            {
                BtnSendMapToDiscord.Visibility = Visibility.Visible;
            }
            else
            {
                BtnSendMapToDiscord.Visibility = Visibility.Collapsed;
            }
        }

        public async Task SearchRustMapsAsync(bool forceRefetch = false, DateTime? knownWipeTime = null)
        {
            var profile = _vm.Selected;
            if (profile == null)
            {
                RustMapsOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            if (!profile.IsConnected && !profile.IsFullConnected)
            {
                RustMapsOverlay.Visibility = Visibility.Collapsed;
                return;
            }

            var currentWipeTime = knownWipeTime ?? await RefreshProfileWipeTimeAsync(profile);

            // 1. If we already have a Map ID for this wipe and are NOT forcing a refetch, show UI immediately.
            if (!forceRefetch &&
                !string.IsNullOrEmpty(profile.RustMapsMapId) &&
                !IsNewerWipe(currentWipeTime, profile.RustMapsWipeTime))
            {
                _isRustMapsSearching = false;
                UpdateRustMapsUi();

                return;
            }

            // 2. Perform a full fetch/refetch (show searching state)
            _isRustMapsSearching = true;
            UpdateRustMapsUi();

            try
            {
                var match = await FetchRustMapsServerMatchAsync(profile.Host, profile.Port);
                if (match != null)
                {
                    DateTime? lastWipe = null;
                    if (DateTime.TryParse(match.lastWipeUtc, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime lw))
                    {
                        lastWipe = lw;
                    }

                    profile.RustMapsMapId = match.mapId;
                    profile.RustMapsWipeTime = lastWipe;
                    profile.RustMapsFetchTime = DateTime.UtcNow;
                    _vm.Save();

                    AppendLog($"[RustMaps] Resolved map {match.mapId} for {profile.Name}.");
                }
                else
                {
                    profile.RustMapsMapId = null;
                    profile.RustMapsWipeTime = null;
                    profile.RustMapsFetchTime = null;
                    _vm.Save();

                    AppendLog($"[RustMaps] Map not found on RustMaps for {profile.Name}.");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[RustMaps] Error during map resolution: {ex.Message}");
            }
            finally
            {
                _isRustMapsSearching = false;
                UpdateRustMapsUi();
            }
        }

        private async Task<DateTime?> RefreshProfileWipeTimeAsync(ServerProfile profile)
        {
            try
            {
                var info = _rust == null ? null : await _rust.GetServerInfoAsync();
                if (info?.WipeTime is DateTime wipeTime)
                {
                    wipeTime = NormalizeWipeTime(wipeTime);
                    if (profile.WipeTime != wipeTime)
                    {
                        profile.WipeTime = wipeTime;
                        _vm.Save();
                    }
                    return wipeTime;
                }
            }
            catch { }

            return profile.WipeTime;
        }

        private static DateTime NormalizeWipeTime(DateTime value)
            => value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();

        private static bool IsNewerWipe(DateTime? current, DateTime? cached)
        {
            if (!current.HasValue) return false;
            if (!cached.HasValue) return true;
            return NormalizeWipeTime(current.Value) > NormalizeWipeTime(cached.Value).AddMinutes(1);
        }

        private async Task<RustMapsMatch?> FetchRustMapsServerMatchAsync(string host, int companionPort)
        {
            if (string.IsNullOrEmpty(host)) return null;

            using var client = new HttpClient(new Services.TrafficTrackingHttpMessageHandler("RustMaps"));
            client.Timeout = TimeSpan.FromSeconds(8);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) RustPlusDesk");

            int gamePort = companionPort - 67;

            // 1. Try exact query (IP + standard Game Port offset)
            if (gamePort > 0)
            {
                var url = $"https://api.rustmaps.com/internal/v1/servers/search?input={Uri.EscapeDataString($"{host}:{gamePort}")}&onlyServersWithPlayers=true";
                var match = await QueryRustMapsApiAsync(client, url);
                if (match != null) return match;

                url = $"https://api.rustmaps.com/internal/v1/servers/search?input={Uri.EscapeDataString($"{host}:{gamePort}")}";
                match = await QueryRustMapsApiAsync(client, url);
                if (match != null) return match;
            }

            // 2. Fallback: Search with IP only and find the closest match
            var fallbackUrl = $"https://api.rustmaps.com/internal/v1/servers/search?input={Uri.EscapeDataString(host)}&onlyServersWithPlayers=true";
            var matches = await QueryRustMapsApiListAsync(client, fallbackUrl);
            if (matches != null && matches.Count > 0)
            {
                return matches.OrderBy(m => Math.Abs(m.gamePort - gamePort)).First();
            }

            fallbackUrl = $"https://api.rustmaps.com/internal/v1/servers/search?input={Uri.EscapeDataString(host)}";
            matches = await QueryRustMapsApiListAsync(client, fallbackUrl);
            if (matches != null && matches.Count > 0)
            {
                return matches.OrderBy(m => Math.Abs(m.gamePort - gamePort)).First();
            }

            return null;
        }

        private async Task<RustMapsMatch?> QueryRustMapsApiAsync(HttpClient client, string url)
        {
            try
            {
                var json = await client.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataProp) && dataProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in dataProp.EnumerateArray())
                    {
                        return new RustMapsMatch
                        {
                            name = el.TryGetProperty("name", out var n) ? n.GetString() : null,
                            mapId = el.TryGetProperty("mapId", out var m) ? m.GetString() : null,
                            ip = el.TryGetProperty("ip", out var ip) ? ip.GetString() : null,
                            gamePort = el.TryGetProperty("gamePort", out var gp) ? gp.GetInt32() : 0,
                            lastWipeUtc = el.TryGetProperty("lastWipeUtc", out var w) ? w.GetString() : null
                        };
                    }
                }
            }
            catch { }
            return null;
        }

        private async Task<List<RustMapsMatch>> QueryRustMapsApiListAsync(HttpClient client, string url)
        {
            var list = new List<RustMapsMatch>();
            try
            {
                var json = await client.GetStringAsync(url);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataProp) && dataProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in dataProp.EnumerateArray())
                    {
                        list.Add(new RustMapsMatch
                        {
                            name = el.TryGetProperty("name", out var n) ? n.GetString() : null,
                            mapId = el.TryGetProperty("mapId", out var m) ? m.GetString() : null,
                            ip = el.TryGetProperty("ip", out var ip) ? ip.GetString() : null,
                            gamePort = el.TryGetProperty("gamePort", out var gp) ? gp.GetInt32() : 0,
                            lastWipeUtc = el.TryGetProperty("lastWipeUtc", out var w) ? w.GetString() : null
                        });
                    }
                }
            }
            catch { }
            return list;
        }

        private void BtnOpenRustMaps_Click(object sender, RoutedEventArgs e)
        {
            var profile = _vm.Selected;
            if (profile != null && !string.IsNullOrEmpty(profile.RustMapsMapId))
            {
                var url = $"https://rustmaps.com/map/{profile.RustMapsMapId}";
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    AppendLog($"[RustMaps] Failed to open browser: {ex.Message}");
                }
            }
        }

        private async void BtnOpen3DMap_Click(object sender, RoutedEventArgs e)
            => await OpenMap3DAsync();

        private async Task OpenMap3DAsync()
        {
            if (_isMap3DActive)
                return;

            var profile = _vm.Selected;
            int selectionVersion = _mapSelectionVersion;
            bool isPlaceholder = profile != null && !string.IsNullOrEmpty(profile.LocalMapFilePath);
            // Rust+ cannot be reached but the saved map is shown: build the 3D map from that saved map.
            bool savedMapWhileUnreachable = profile is { ShowsConnectionIssue: true } && _vm.HasMapImage;
            if (profile == null || (!profile.IsFullConnected && !isPlaceholder && !savedMapWhileUnreachable))
            {
                AppendLog("[3D Map] Fully connect to a server or select an imported offline map before building a local 3D map.");
                return;
            }

            if (!SupabaseAuthManager.IsDiscordAuthenticated && !SupabaseAuthManager.IsEmailAuthenticated)
            {
                AppendLog("[3D Map] Account or Discord login required before local 3D map import.");
                ShowMap3DAuthPopup();
                return;
            }

            if (!Map3DConsentService.HasRememberedConsent())
            {
                var dialog = new Map3DConsentWindow(this);
                if (dialog.ShowDialog() != true || !dialog.Accepted)
                {
                    AppendLog("[3D Map] Local map import canceled.");
                    return;
                }

                if (dialog.Remember)
                {
                    Map3DConsentService.RememberConsent();
                }
            }

            if (selectionVersion != _mapSelectionVersion) return;
            if (_miniMap?.IsVisible == true)
                _miniMap.Close();

            _isMap3DPreparing = true;
            UpdateRustMapsUi();

            try
            {
                var result = await RunMapParserAsync(profile!, isPlaceholder, "[3D Map]");
                if (selectionVersion != _mapSelectionVersion) return;

                if (result != null && result.ParserReady)
                {
                    AppendLog($"[3D Map] Parser output ready for viewer. Map file: {result.MapFilePath}");
                    await OpenMap3DViewAsync(result, selectionVersion);
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[3D Map] Preparation failed: {ex.Message}");
                AppendLog($"[3D Map] {Services.WebView2Diagnostics.Explain(ex)}");
                if (selectionVersion == _mapSelectionVersion) RestoreMap2DAfterFailedOpen();
            }
            finally
            {
                _isMap3DPreparing = false;
                UpdateRustMapsUi();
            }
        }

        /// <summary>
        /// Finds the server's map file and runs the parser over it, which is what
        /// produces map_data.json: the extra monuments, hot spots and heatmaps.
        /// Deliberately stops short of opening the 3D view, so the heatmap button
        /// can ask for the same work without building the whole map.
        /// Returns null when the user cancelled the manual file picker.
        /// </summary>
        private async Task<Map3DLocalBuildResult?> RunMapParserAsync(
            ServerProfile profile, bool isPlaceholder, string logPrefix)
        {
            int selectionVersion = _mapSelectionVersion;
            if (!ReferenceEquals(_vm.Selected, profile)) return null;
            BitmapSource? texture = null;
            string host = profile.Host ?? "unknown";
            int port = profile.Port;
            var serverCached = TryLoadMapCache(profile.CacheKey, MapCacheKey(host, port));

            // The monuments below decide which map file is right, so they have to be this wipe's.
            // The server may have wiped since they were loaded, without the connection dropping.
            if (profile.IsFullConnected)
            {
                DateTime? currentWipe = await RefreshProfileWipeTimeAsync(profile);
                if (serverCached != null && IsNewerWipe(currentWipe, serverCached.WipeTime))
                {
                    AppendLog($"{logPrefix} The server wiped since its map was loaded; loading the new one first.");
                    await LoadMapAsync();
                    serverCached = TryLoadMapCache(profile.CacheKey, MapCacheKey(host, port));
                }
                if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;
            }

            if (serverCached?.Bitmap != null)
            {
                texture = serverCached.Bitmap;
            }
            if (texture == null)
            {
                texture = ImgMap.Source as BitmapSource;
            }

            int effectiveWorldSize = _worldSizeS > 0 ? _worldSizeS : (serverCached?.WorldSize ?? 0);

            var references = ServerReferenceMonuments(profile);

            string? savedMapPath = !string.IsNullOrEmpty(profile.LocalMapFilePath) && File.Exists(profile.LocalMapFilePath)
                ? profile.LocalMapFilePath
                : null;

            // An offline map is the file it was imported from. A live server's saved path is only
            // the map of some earlier parse: it may be last wipe's, so it has to prove itself.
            bool offlineOnly = IsOfflineOnlyProfile(profile);

            // Local first: an existing parse, the saved map and the Rust install's maps folder. The server's level file
            // (byte for byte the map Rust saves locally, under another
            // name) is only downloaded when none of those matches this wipe. It still has to match the monuments.
            var result = await Map3DLocalBuildService.PrepareAsync(
                profile, texture, profile.RustMapsMapId, references, effectiveWorldSize,
                pickedMapPath: offlineOnly ? savedMapPath : null,
                knownMapPath: offlineOnly ? null : savedMapPath);
            if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;

#if HD_CAMERAS
            if (result.NeedsManualMapSelection && !offlineOnly && profile.IsFullConnected && _rust is RustPlusClientReal levelClient)
            {
                string? levelPath = null;
                try
                {
                    var levelUrl = await levelClient.GetLevelUrlAsync();
                    if (!string.IsNullOrEmpty(levelUrl))
                    {
                        bool cached = File.Exists(RustPlusDesk.Services.Map.LevelMapDownloadService.CachePath(levelUrl));
                        AppendLog(cached
                            ? $"{logPrefix} No local map matched; using the server's level file from the cache."
                            : $"{logPrefix} No local map matched; downloading the server's level file...");
                        levelPath = await RustPlusDesk.Services.Map.LevelMapDownloadService.GetAsync(levelUrl);
                        if (levelPath == null) AppendLog($"{logPrefix} Could not download the server's level file.");
                    }
                }
                catch (Exception ex)
                {
                    AppendLog($"{logPrefix} Level file download failed ({ex.Message}).");
                }
                if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;
                if (levelPath != null)
                {
                    result = await Map3DLocalBuildService.PrepareAsync(
                        profile, texture, profile.RustMapsMapId, references, effectiveWorldSize,
                        pickedMapPath: null, knownMapPath: levelPath);
                    if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;
                }
            }
#endif

            if (result.NeedsManualMapSelection)
            {
                AppendLog($"{logPrefix} {result.StatusMessage} ({result.AttemptCount}/{result.CandidateCount} candidates tried). Asking for the map file manually.");

                // It was tested against this server and failed: don't keep offering it as this server's map.
                if (!offlineOnly && savedMapPath != null && Map3DLocalBuildService.CanVerify(references))
                {
                    profile.LocalMapFilePath = null;
                    _vm.Save();
                }

                var picker = new Microsoft.Win32.OpenFileDialog
                {
                    Title = Properties.Resources.GetString("SelectRustMapFile"),
                    Filter = "Rust map files (*.map)|*.map|All files (*.*)|*.*",
                    InitialDirectory = Map3DLocalBuildService.GetPreferredMapPickerDirectory(),
                    CheckFileExists = true,
                    Multiselect = false
                };

                if (picker.ShowDialog(this) != true)
                {
                    AppendLog($"{logPrefix} Map selection canceled.");
                    return null;
                }
                if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;

                profile.LocalMapFilePath = picker.FileName;
                _vm.Save();

                result = await Map3DLocalBuildService.PrepareAsync(
                    profile, texture, profile.RustMapsMapId, references, effectiveWorldSize, picker.FileName, forceReparse: true);
                if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;
            }

            if (result.ParserReady && !string.IsNullOrEmpty(result.MapFilePath))
            {
                if (profile.LocalMapFilePath != result.MapFilePath)
                {
                    profile.LocalMapFilePath = result.MapFilePath;
                    _vm.Save();
                }
            }

            string parseSource = result.ReusedCachedData ? "reused cached parse" : $"parsed {result.AttemptCount} candidate(s)";
            AppendLog($"{logPrefix} {result.StatusMessage} ({parseSource}, {result.Elapsed.TotalMilliseconds:F0} ms) Folder: {result.FolderPath}");

            if (result.ParserReady) await EnsureOfflineMapImageAsync(profile);
            if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm.Selected, profile)) return null;
            return result;
        }

        /// <summary>
        /// Gives an offline map a 2D image when it was imported without one, by rendering
        /// it from the map file with MapParser. Live servers keep their own map image.
        /// </summary>
        internal async Task EnsureOfflineMapImageAsync(ServerProfile profile)
        {
            string? mapFile = profile.LocalMapFilePath;
            if (!IsOfflineOnlyProfile(profile) ||string.IsNullOrEmpty(mapFile) || !File.Exists(mapFile)) return;
            if (!string.IsNullOrEmpty(profile.LocalMapImagePath) && File.Exists(profile.LocalMapImagePath)) return;

            AppendLog($"[Offline Map] Rendering the map image for {profile.Name}...");
            string? imagePath;
            try
            {
                imagePath = await Task.Run(() => Map3DLocalBuildService.RenderMapImageAsync(profile, mapFile));
            }
            catch (Exception ex)
            {
                AppendLog($"[Offline Map] Could not render the map image: {ex.Message}");
                return;
            }

            if (imagePath == null)
            {
                AppendLog("[Offline Map] MapParser did not produce a map image.");
                return;
            }

            profile.LocalMapImagePath = imagePath;
            _vm.Save();
            AppendLog($"[Offline Map] Map image ready: {imagePath}");

            if (_vm.Selected != profile || _isMap3DActive) return;
            await ShowOfflineMapAsync(profile);
        }

        private static bool IsOfflineOnlyProfile(ServerProfile profile)
            => profile.Port == 0 || profile.PlayerToken == "offline";

        /// <summary>
        /// What a map file is checked against: the monuments this server reported. Empty when it
        /// isn't connected, because <c>_monData</c> then proves nothing about its current wipe,
        /// and without the extras in <c>_monData</c>, which came from a parse in the first place.
        /// </summary>
        private List<Map3DReferenceMonument> ServerReferenceMonuments(ServerProfile profile)
        {
            if (!profile.IsFullConnected || IsOfflineOnlyProfile(profile) || _monData == null) return new();
            return Map3DLocalBuildService.BuildReferenceMonuments(_monData.Where(m => !_extraMonumentNames.Contains(m.Name)));
        }

        /// <summary>
        /// MapParser's render covers exactly the world, edge to edge, unlike a server's map
        /// image which has an ocean margin around it. Only map_render_full.png is trusted:
        /// map_texture.png may hold the server's image instead.
        /// </summary>
        private static bool IsParserRenderedImage(string imagePath)
            => Path.GetFileName(imagePath).Equals(Map3DLocalBuildService.RenderedTextureFileName, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Shows a map that has no server behind it: its image, laid out at the right scale,
        /// and the monuments the Rust+ API would have sent, rebuilt from the parsed map file.
        /// </summary>
        internal async Task ShowOfflineMapAsync(ServerProfile profile)
        {
            int selectionVersion = _mapSelectionVersion;
            ResetMapDisplay();

            string? imagePath = profile.LocalMapImagePath;
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return;

            try
            {
                var bitmap = await Task.Run(() => LoadLocalMapImage(imagePath));
                if (selectionVersion != _mapSelectionVersion) return;
                _serverMapPixelSize = (0, 0);

                ShowMapBasic(bitmap);
                _isGeneratedMapActive = IsParserRenderedImage(imagePath);

                // Restores the world size from map_data.json and lays the world out on the image.
                TryRestoreWorldSizeFromCachedMapData(profile, bitmap);

                string folder = Map3DLocalBuildService.GetPreparedFolderPath(profile, profile.RustMapsMapId);
                string mapDataPath = Path.Combine(folder, "map_data.json");
                if (_isGeneratedMapActive && !File.Exists(mapDataPath))
                {
                    // Rendered before any full parse: the render is one pixel per world unit, in the
                    // file. The bitmap may have been decoded smaller.
                    _worldSizeS = Services.Map.MapImageLoader.ReadSize(imagePath).Width;
                    _worldRectPx = ComputeWorldRectFromWorldSize(
                        bitmap.PixelWidth * (96.0 / bitmap.DpiX), bitmap.PixelHeight * (96.0 / bitmap.DpiY),
                        _worldSizeS, GetCurrentMapPaddingWorld());
                    ReprojectOverlaysToCurrentMap();
                }

                await LoadOfflineMainMonumentsAsync(profile, folder);
                if (selectionVersion != _mapSelectionVersion) return;
                MergeCachedExtraMonumentsForCurrentMap();
                BuildMonumentOverlays();

                RedrawMapReferenceLayers();
                RefreshAllOverlayScales();
                RefreshMonumentOverlayPositions();
                RedrawDeathPins();
                RedrawDeathHeatmap();
            }
            catch (Exception ex)
            {
                AppendLog($"[Offline Map] Failed to load local map image: {ex.Message}");
            }
        }

        /// <summary>
        /// Fills the main monuments for an offline map from its parsed map file, since there
        /// is no server to send them. Leaves them untouched when the map was not parsed yet.
        /// </summary>
        private async Task LoadOfflineMainMonumentsAsync(ServerProfile profile, string folder)
        {
            string mapDataPath = Path.Combine(folder, "map_data.json");
            if (!File.Exists(mapDataPath)) return;

            try
            {
                var monuments = await Task.Run(() => OfflineMonumentBuilder.BuildFromMapDataFile(mapDataPath));
                if (!ReferenceEquals(_vm.Selected, profile)) return;

                _monData = monuments.ToList();
                AppendLog($"[Offline Map] Loaded {monuments.Count} monuments from the parsed map.");
            }
            catch (Exception ex)
            {
                AppendLog($"[Offline Map] Could not read monuments from the parsed map: {ex.Message}");
            }
        }

        /// <summary>
        /// Asks whether to parse the map file now, so a heatmap can be shown without
        /// building the 3D map first. Same gates as the 3D flow, because it is the
        /// same work on the same local files.
        /// </summary>
        private Task<bool> OfferMapParseForHeatmapAsync(ServerProfile profile)
            => OfferMapParseAsync(profile, "[Heatmap]",
                Helpers.Loc.Text(
                    "HeatmapParseMapPrompt",
                    "Heatmaps are read from the server's map file. Search for the matching map now and parse it? "
                    + "This also adds the extra monuments and hot spots. The 3D map is not built."));

        /// <summary>
        /// The same offer for a camera window's 3D view, which is built on the parsed map (terrain, monuments,
        /// roads). True when the map is parsed afterwards.
        /// </summary>
        internal Task<bool> OfferMapParseForCameraAsync()
        {
            var profile = _vm.Selected;
            if (profile == null) return Task.FromResult(false);
            return OfferMapParseAsync(profile, "[Camera]",
                Helpers.Loc.Text(
                    "CameraParseMapPrompt",
                    "The camera's 3D view is built on the server's map file. Search for the matching map now and parse it? "
                    + "This also adds the extra monuments and hot spots. The 3D map is not built."));
        }

        private async Task<bool> OfferMapParseAsync(ServerProfile profile, string tag, string prompt)
        {
            if (_isMap3DPreparing)
            {
                AppendLog($"{tag} A map build is already running.");
                return false;
            }

            bool isPlaceholder = !string.IsNullOrEmpty(profile.LocalMapFilePath);
            if (!profile.IsFullConnected && !isPlaceholder)
            {
                AppendLog($"{tag} Fully connect to a server or select an imported offline map first.");
                return false;
            }

            if (!SupabaseAuthManager.IsDiscordAuthenticated && !SupabaseAuthManager.IsEmailAuthenticated)
            {
                AppendLog($"{tag} Account or Discord login required before parsing the map file.");
                ShowMap3DAuthPopup();
                return false;
            }

            var ask = new Wpf.Ui.Controls.MessageBox
            {
                Title = Helpers.Loc.Text("HeatmapParseMapTitle", "Parse map file?"),
                Content = prompt,
                PrimaryButtonText = Helpers.Loc.Text("HeatmapParseMapConfirm", "Parse now"),
                CloseButtonText = Helpers.Loc.Text("Cancel", "Cancel"),
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };

            if (await ask.ShowDialogAsync() != Wpf.Ui.Controls.MessageBoxResult.Primary)
            {
                return false;
            }

            if (!Map3DConsentService.HasRememberedConsent())
            {
                var consent = new Map3DConsentWindow(this);
                if (consent.ShowDialog() != true || !consent.Accepted)
                {
                    AppendLog($"{tag} Local map import canceled.");
                    return false;
                }

                if (consent.Remember)
                {
                    Map3DConsentService.RememberConsent();
                }
            }

            _isMap3DPreparing = true;
            UpdateRustMapsUi();
            try
            {
                var result = await RunMapParserAsync(profile, isPlaceholder, tag);
                if (result == null || !result.ParserReady)
                {
                    AppendLog($"{tag} Map file could not be parsed.");
                    return false;
                }

                await LoadParsedMapDataAsync(result.FolderPath);

                AppendLog($"{tag} Map data ready, extra monuments and blocked zones loaded. Map file: {result.MapFilePath}");
                return true;
            }
            catch (Exception ex)
            {
                AppendLog($"{tag} Parsing failed: {ex.Message}");
                return false;
            }
            finally
            {
                _isMap3DPreparing = false;
                UpdateRustMapsUi();
            }
        }

        private void BtnView2D_Click(object sender, RoutedEventArgs e)
        {
            if (_miniMap?.IsVisible == true)
                _miniMap.Close();

            if (_isMap3DActive)
                CloseMap3DView();
            else
                UpdateMapViewSelector();
        }

        private void BtnOpen3DMap_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            bool isAuthenticated = SupabaseAuthManager.IsDiscordAuthenticated || SupabaseAuthManager.IsEmailAuthenticated;
            if (!isAuthenticated && BtnOpen3DMap.IsEnabled)
                ShowMap3DAuthPopup();
        }

        private void BtnOpen3DMap_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            HideMap3DAuthPopup();
        }

        private void ShowMap3DAuthPopup()
        {
            Map3DAuthPopup.IsOpen = true;
        }

        private void HideMap3DAuthPopup()
        {
            Map3DAuthPopup.IsOpen = false;
        }

        private void UpdateMapViewSelector()
        {
            if (BtnView2D == null || BtnOpen3DMap == null || BtnMiniMap == null || BtnFitMap == null) return;

            bool miniActive = _miniMap?.IsVisible == true;
            SetMapViewButtonState(BtnView2D, !_isMap3DActive && !miniActive);
            SetMapViewButtonState(BtnOpen3DMap, _isMap3DActive);
            SetMapViewButtonState(BtnMiniMap, miniActive);
            var profile = _vm.Selected;
            BtnOpen3DMap.IsEnabled = profile != null
                && (profile.IsFullConnected || !string.IsNullOrEmpty(profile.LocalMapFilePath)
                    || (profile.ShowsConnectionIssue && _vm.HasMapImage))
                && !_isMap3DPreparing;
            BtnFitMap.IsEnabled = !_isMap3DActive;
            BtnOpen3DMap.Content = _isMap3DPreparing ? "..." : "3D";
        }

        private static void SetMapViewButtonState(System.Windows.Controls.Control button, bool active)
        {
            button.Background = active
                ? (Brush?)Application.Current.TryFindResource("AccentHoverFill") ?? new SolidColorBrush(Color.FromArgb(0x2B, 0x60, 0xCD, 0xFF))
                : Brushes.Transparent;
            button.BorderBrush = active
                ? (Brush?)Application.Current.TryFindResource("Accent") ?? new SolidColorBrush(Color.FromRgb(0x60, 0xCD, 0xFF))
                : Brushes.Transparent;
            button.Foreground = active
                ? (Brush?)Application.Current.TryFindResource("TextPrimary") ?? Brushes.White
                : (Brush?)Application.Current.TryFindResource("TextSecondary") ?? new SolidColorBrush(Color.FromRgb(0xA3, 0xAD, 0xBD));
        }

        private void BtnToggleHeatmapGate_Click(object sender, RoutedEventArgs e)
        {
            HeatmapAvailabilityPopup.IsOpen = true;
        }

        private void BtnToggleHeatmapGate_MouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
        {
            HeatmapAvailabilityPopup.IsOpen = true;
        }

        private void BtnToggleHeatmapGate_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
        {
            HeatmapAvailabilityPopup.IsOpen = false;
        }

        /// <summary>
        /// Puts the 2D map back after the 3D view failed to open.
        ///
        /// The switch to 3D happens before the browser is asked for, so a failure
        /// used to leave the host panel visible and empty, the map image hidden,
        /// and _isMap3DActive still false — which meant the button back to 2D had
        /// nothing to switch back from, and the player was left staring at black
        /// with no way out but a restart.
        /// </summary>
        private void RestoreMap2DAfterFailedOpen()
        {
            if (_isMap3DActive) return;

            try
            {
                CloseMap3DView();
                Map3DHost.Visibility = Visibility.Collapsed;
                ImgMap.Visibility = Visibility.Visible;
                UpdateRustMapsUi();
            }
            catch { }
        }

        /// <summary>
        /// The browser process behind the 3D view died while it was open.
        ///
        /// Something outside the app can end it at any moment — a crash of its own,
        /// security software, memory pressure. Nothing here can prevent that, but
        /// leaving the panel up afterwards shows a black rectangle that looks like
        /// the map failed to render, which sends people looking in the wrong place.
        /// </summary>
        private void Map3DProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
        {
            Dispatcher.Invoke(() =>
            {
                AppendLog($"[3D Map] The browser process ended unexpectedly ({e.ProcessFailedKind}). Returning to the 2D map.");
                AppendLog($"[3D Map] {Services.WebView2Diagnostics.Explain(null)}");

                _isMap3DActive = false;
                RestoreMap2DAfterFailedOpen();
            });
        }

        /// <summary>
        /// Redoes a cached parse from an older MapParser in the background, from the map file it was
        /// made from, then reloads everything it feeds. Until then the overlays show the earlier parse.
        /// </summary>
        private async Task RefreshOutdatedParseAsync(string folderPath, ServerProfile profile)
        {
            int selectionVersion = _mapSelectionVersion;
            try
            {
                var outcome = await Task.Run(() => Map3DLocalBuildService.RefreshOutdatedParseAsync(folderPath));
                if (outcome == Map3DLocalBuildService.ParseRefreshOutcome.NotNeeded) return;
                if (outcome == Map3DLocalBuildService.ParseRefreshOutcome.Failed)
                {
                    AppendLog("[map-cache] The cached map parse is from an older MapParser and could not be redone; keeping it for now.");
                    return;
                }

                AppendLog("[map-cache] The cached map parse was from an older MapParser; parsed its map file again.");
                if (selectionVersion != _mapSelectionVersion || !ReferenceEquals(_vm?.Selected, profile)) return;
                await LoadParsedMapDataAsync(folderPath, applyRenderedImage: false);
            }
            catch (Exception ex)
            {
                AppendLog($"[map-cache] Redoing the cached map parse failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Everything a parsed map file feeds, in one place.
        ///
        /// Both entry points - opening the 3D view and parsing for a heatmap - need
        /// the same set, and having it twice is exactly how it went wrong: the cargo
        /// path was only ever loaded by the 3D path, and the keycard layers by
        /// neither, so both stayed greyed out however the map had been parsed.
        /// </summary>
        /// <param name="applyRenderedImage">
        /// False when the caller already shows the rendered map image (server connect), so the
        /// ~25 MB render is not decoded and laid out a second time.
        /// </param>
        private async Task LoadParsedMapDataAsync(string folderPath, bool applyRenderedImage = true)
        {
            int selectionVersion = _mapSelectionVersion;
            _currentMapFolderPath = folderPath;
            if (_vm?.Selected is { } offlineProfile && IsOfflineOnlyProfile(offlineProfile))
            {
                await LoadOfflineMainMonumentsAsync(offlineProfile, folderPath);
                if (selectionVersion != _mapSelectionVersion) return;
            }

            // map_data.json runs to ~90 MB and every overlay below reads from it: read it
            // (and map_resolved.json) once, off the UI thread, instead of once per overlay on it.
            var mapRoot = await Services.Map.ParsedMapDataCache.LoadAsync(folderPath);
            if (selectionVersion != _mapSelectionVersion) return;

            if (mapRoot is { } root && !(AreGeneratedMapFilesCurrent(folderPath) && TryLoadGeneratedExtraMonuments(folderPath)))
            {
                var resolvedPrefabs = await Services.Map.ParsedMapDataCache.ReadPrefabsAsync(Path.Combine(folderPath, "map_resolved.json"), IsResolvedPrefabUsed);
                if (selectionVersion != _mapSelectionVersion) return;

                GenerateAndLoadExtraMonumentsForCurrentMap(folderPath, root, resolvedPrefabs);
                await GenerateBuildingBlockedZonesForCurrentMap(folderPath, root, resolvedPrefabs);
                if (selectionVersion != _mapSelectionVersion) return;
            }
            LoadBuildingBlockedZonesForCurrentMap(folderPath);
            LoadCargoPathForCurrentMap(mapRoot.HasValue ? folderPath : null, mapRoot);
            LoadKeycardSitesForCurrentMap(mapRoot.HasValue ? folderPath : null, mapRoot);

            // Freshly parsed data is the reason someone waited for the parse, so the
            // keycard layers come up shown rather than needing another two clicks.
            EnableKeycardLayersAfterParse();

            // Apply high-resolution generated Facepunch map image to the main app map view
            string texPath = Path.Combine(folderPath, Map3DLocalBuildService.RenderedTextureFileName);
            // The first parse is where the question comes up: from here on there is a render to show.
            if (applyRenderedImage && File.Exists(texPath) && await DecideUseRenderedImageAsync(texPath))
            {
                if (selectionVersion != _mapSelectionVersion) return;
                try
                {
                    // Decoding the render takes a second or more; keep it off the UI thread.
                    var bi = await Task.Run(() => LoadRenderedImage(texPath));
                    if (selectionVersion != _mapSelectionVersion) return;

                    _isGeneratedMapActive = true;
                    Dispatcher.Invoke(() =>
                    {
                        double wDip = bi.PixelWidth * (96.0 / bi.DpiX);
                        double hDip = bi.PixelHeight * (96.0 / bi.DpiY);
                        if (_worldSizeS > 0)
                        {
                            _worldRectPx = ComputeWorldRectFromWorldSize(wDip, hDip, _worldSizeS, GetCurrentMapPaddingWorld());
                        }
                        ShowMapBasic(bi);
                        ReprojectOverlaysToCurrentMap();
                        Services.Map.MemoryProbe.RecordAndFollowUp($"render applied ({bi.PixelWidth}x{bi.PixelHeight})");
                        Services.Map.MapMemoryTrim.Schedule();
                        RedrawMapReferenceLayers();
                        RefreshAllOverlayScales();
                        RefreshMonumentOverlayPositions();
                        RedrawDeathPins();
                        RedrawDeathHeatmap();
                    });
                    AppendLog($"[map-render] Applied high-resolution generated map image to main app map view ({bi.PixelWidth}x{bi.PixelHeight}).");
                }
                catch (Exception ex)
                {
                    AppendLog($"[map-render] Note: could not apply generated map texture: {ex.Message}");
                }
            }
        }

        private async Task OpenMap3DViewAsync(Map3DLocalBuildResult result, int selectionVersion)
        {
            if (selectionVersion != _mapSelectionVersion) return;
            Ach.Unlock(Ach.Map3D);
            await LoadParsedMapDataAsync(result.FolderPath);
            if (selectionVersion != _mapSelectionVersion) return;
            await EnsureModelPacksAsync(
                "Download models for the 3D map",
                "The map opens without them, but monuments and rocks will be missing. You only download them once.",
                false, MonumentsPack, TerrainPack);
            if (selectionVersion != _mapSelectionVersion) return;
            string runtimeRoot = await PrepareMap3DViewerRuntimeAsync(result).ConfigureAwait(true);
            if (selectionVersion != _mapSelectionVersion) return;
            const string host = "rustplus3d.local";
            bool hasBuildings = System.IO.File.Exists(System.IO.Path.Combine(result.FolderPath, "map_buildings.json"));

            bool hasBlocked = System.IO.File.Exists(System.IO.Path.Combine(result.FolderPath, "building_blocked.json"));
            string url = $"https://{host}/index.html?v={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}&mapDataUrl=/maps/current/map_data_viewer.json&embedded=1&view=3d" +
                         $"{(hasBuildings ? "&hasBuildings=1" : "")}" +
                         $"{(hasBlocked ? "&hasBlocked=1" : "")}";

            CloseMap3DView();
            // Render directly: composition capture adds a second frame pipeline and breaks pointer lock.
            _map3DWebView = new WebView2
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            _map3DWebView.NavigationCompleted += Map3DWebView_NavigationCompleted;
            _map3DWebView.LayoutUpdated += UpdateMap3DViewportClip;
            Map3DHost.Children.Add(_map3DWebView);
            Map3DHost.Visibility = Visibility.Visible;
            ImgMap.Visibility = Visibility.Collapsed;

            string webViewDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "RustPlusDesk",
                "WebView2");
            Directory.CreateDirectory(webViewDataFolder);
            // The CoreWebView2 environment (fixed user-data folder) is identical across opens, so
            // create it once and reuse it to avoid the per-open initialization cost.
            _map3DWebViewEnvironment ??= await CoreWebView2Environment.CreateAsync(userDataFolder: webViewDataFolder);
            if (selectionVersion != _mapSelectionVersion) { CloseMap3DView(); return; }
            await _map3DWebView.EnsureCoreWebView2Async(_map3DWebViewEnvironment);
            await ClearReplacedModelsFromCacheAsync(_map3DWebView.CoreWebView2);
            if (selectionVersion != _mapSelectionVersion) { CloseMap3DView(); return; }
            _map3DPointerLockNotice = new Map3DPointerLockNotice(_map3DWebView.CoreWebView2.BrowserProcessId);
            _map3DWebView.CoreWebView2.WebMessageReceived += Map3DWebMessageReceived;
            _map3DWebView.CoreWebView2.ProcessFailed += Map3DProcessFailed;
            // Ctrl+wheel and Ctrl +/- zoomed the whole viewer page; it stays at 100%.
            _map3DWebView.CoreWebView2.Settings.IsZoomControlEnabled = false;
            _map3DWebView.ZoomFactor = 1.0;
            // Building on a placed base uses the same belt, wheel and item browser as the workshop, and their icons.
            MapBuilderItemIcons(_map3DWebView.CoreWebView2);
            MapCameraFeedHosts(_map3DWebView.CoreWebView2);
            _map3DResourceRequestHandler = (_, args) => HandleMap3DResourceRequest(args, runtimeRoot);
            _map3DWebView.CoreWebView2.AddWebResourceRequestedFilter($"https://{host}/*", CoreWebView2WebResourceContext.All);
            _map3DWebView.CoreWebView2.AddWebResourceRequestedFilter("https://rustplus-api.invalid/archipel/*", CoreWebView2WebResourceContext.All);
            _map3DWebView.CoreWebView2.WebResourceRequested += _map3DResourceRequestHandler;
            _map3DWebView.CoreWebView2.Navigate(url);

            _isMap3DActive = true;
            UpdateRustMapsUi();
        }

        private Window? _fullscreenWindow = null;

        private void ToggleWpfFullscreen()
        {
            bool isFullscreenNow = false;
            if (_fullscreenWindow == null)
            {
                if (_map3DWebView == null) return;

                // Remove WebView2 from current host
                Map3DHost.Children.Remove(_map3DWebView);

                // Create a borderless maximized window
                _fullscreenWindow = new Window
                {
                    WindowStyle = WindowStyle.None,
                    WindowState = WindowState.Maximized,
                    ResizeMode = ResizeMode.NoResize,
                    Background = new SolidColorBrush(Color.FromRgb(14, 17, 23)),
                    Content = _map3DWebView
                };

                _fullscreenWindow.PreviewKeyDown += (s, ev) =>
                {
                    if (ev.Key == System.Windows.Input.Key.F11)
                    {
                        ev.Handled = true;
                        ToggleWpfFullscreen();
                    }
                };

                _fullscreenWindow.Closed += (s, args) =>
                {
                    if (_fullscreenWindow != null)
                    {
                        _fullscreenWindow = null;
                        if (_map3DWebView.Parent == null)
                        {
                            Map3DHost.Children.Add(_map3DWebView);
                        }
                    }
                    try { _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.setFullscreenState) window.setFullscreenState(false);"); } catch { }
                };

                _fullscreenWindow.Show();
                isFullscreenNow = true;
            }
            else
            {
                var win = _fullscreenWindow;
                _fullscreenWindow = null;

                win.Content = null;
                win.Close();

                if (_map3DWebView != null && _map3DWebView.Parent == null)
                {
                    Map3DHost.Children.Add(_map3DWebView);
                }
                isFullscreenNow = false;
            }

            try { _map3DWebView?.CoreWebView2?.ExecuteScriptAsync($"if (window.setFullscreenState) window.setFullscreenState({isFullscreenNow.ToString().ToLower()});"); } catch { }
        }

        private void CloseMap3DView()
        {
            // The scanned world as it was left (the auto snapshot; the Scanned tab can switch it off).
            if (_isMap3DActive) SaveAutoScanSnapshot();
            _map3DPointerLockNotice?.Dispose();
            _map3DPointerLockNotice = null;
            if (_fullscreenWindow != null)
            {
                try
                {
                    var win = _fullscreenWindow;
                    _fullscreenWindow = null;
                    win.Content = null;
                    win.Close();
                }
                catch { }
            }
            try { _map3DWebView?.CoreWebView2?.ExecuteScriptAsync("if (window.setFullscreenState) window.setFullscreenState(false);"); } catch { }
            if (_map3DWebView != null)
            {
                try
                {
                    _map3DWebView.NavigationCompleted -= Map3DWebView_NavigationCompleted;
                    _map3DWebView.LayoutUpdated -= UpdateMap3DViewportClip;
                    if (_map3DWebView.CoreWebView2 != null)
                    {
                        _map3DWebView.CoreWebView2.WebMessageReceived -= Map3DWebMessageReceived;
                        if (_map3DResourceRequestHandler != null)
                        {
                            _map3DWebView.CoreWebView2.WebResourceRequested -= _map3DResourceRequestHandler;
                            _map3DResourceRequestHandler = null;
                        }
                        _map3DWebView.CoreWebView2.Navigate("about:blank");
                    }
                }
                catch { }
                Map3DHost.Children.Remove(_map3DWebView);
                _map3DWebView.Dispose();
                _map3DWebView = null;
                _map3DViewportClip = null;
            }

            Map3DHost.Visibility = Visibility.Collapsed;
            Map3DHost.Margin = new Thickness(0);
            ImgMap.Visibility = Visibility.Visible;
            _isMap3DActive = false;
            UpdateRustMapsUi();

            ReclaimMap3DProcessMemory();
        }

        // Opening the 3D view briefly allocates large map textures and asset buffers on the main
        // process's managed heap (and any served FileStreams awaiting finalization). The Large
        // Object Heap is not returned to the OS on a normal collection, so after tearing the view
        // down we force a compacting collection to drop the main process footprint back down.
        // Deferred to Background priority so it never stalls the close interaction.
        private void ReclaimMap3DProcessMemory()
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                System.Runtime.GCSettings.LargeObjectHeapCompactionMode = System.Runtime.GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private async void Map3DWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string? message = null;
            try { message = e.TryGetWebMessageAsString(); } catch { }

            if (message == null)
            {
                try { message = e.WebMessageAsJson; } catch { }
            }

            if (message != null)
            {
                string cleanMessage = message.Trim('"');
                if (string.Equals(cleanMessage, "toggle_fullscreen", StringComparison.OrdinalIgnoreCase))
                {
                    Dispatcher.Invoke(() =>
                    {
                        ToggleWpfFullscreen();
                    });
                    return;
                }

                if (string.Equals(cleanMessage, "close3d", StringComparison.OrdinalIgnoreCase))
                {
                    Dispatcher.Invoke(CloseMap3DView);
                    return;
                }
            }

            if (!string.IsNullOrEmpty(message))
            {
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(message);
                    if (doc.RootElement.TryGetProperty("type", out var typeProp))
                    {
                        string? typeStr = typeProp.GetString();
                        if (typeStr == "layer_toggled")
                        {
                            ApplyMap3DLayerToggle(doc.RootElement);
                        }
                        else if (typeStr == "camera_open")
                        {
                            OpenCameraFromMap3D(doc.RootElement);
                        }
                        else if (typeStr == "camera_fire")
                        {
                            var fire = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => FireCameraFromMap3D(fire)));
                        }
                        else if (typeStr == "camera_steer")
                        {
                            var steer = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => SteerCameraFromMap3D(steer)));
                        }
                        else if (typeStr == "camera_trees")
                        {
                            var trees = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ToggleCameraTrees(trees)));
                        }
                        else if (typeStr == "camera_lite")
                        {
                            var lite = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ToggleMapCameraLite(lite)));
                        }
                        else if (typeStr == "camera_gone")
                        {
                            var gone = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ForgetGoneFromMap3D(gone)));
                        }
                        else if (typeStr == "camera_wipe")
                        {
                            var wipe = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => WipeCameraFromMap3D(wipe)));
                        }
                        else if (typeStr == "camera_forget")
                        {
                            var forget = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ForgetCameraFromMap3D(forget)));
                        }
                        else if (typeStr == "camera_feed")
                        {
                            var feed = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ToggleCameraFeed(feed)));
                        }
                        else if (typeStr == "scan_snapshot")
                        {
                            var snapshot = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ScanSnapshotFromMap3D(snapshot)));
                        }
                        else if (typeStr == "scanned_footprints")
                        {
                            var footprints = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ReceiveScanFootprints(footprints)));
                        }
                        else if (typeStr == "last_wipe")
                        {
                            var lastWipe = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ShowLastWipeOnMap3D(lastWipe)));
                        }
                        else if (typeStr == "camera_land")
                        {
                            var land = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => LandMapCameraView(land)));
                        }
                        else if (typeStr == "camera_probe")
                        {
                            var probe = doc.RootElement.Clone();
                            _ = Dispatcher.BeginInvoke(new Action(() => ProbeCameraFromMap3D(probe)));
                        }
                        else if (typeStr == "save_buildings")
                        {
                            if (!string.IsNullOrEmpty(_currentMapFolderPath))
                            {
                                var dataNode = doc.RootElement.GetProperty("data");
                                var dataString = dataNode.ValueKind == System.Text.Json.JsonValueKind.String ? dataNode.GetString() : dataNode.GetRawText();
                                string path = Path.Combine(_currentMapFolderPath, "map_buildings.json");
                                await File.WriteAllTextAsync(path, dataString ?? "[]");
                            }
                        }
                    }
                }
                catch { }
            }
        }

        private void Map3DWebView_NavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess)
            {
                SyncMapLayersTo3D();
                SyncLiveMarkersTo3DMap();
                SyncCamerasTo3D();
                InitCameraFeedOnMap();
                RefreshEventDock();
            }
        }

        private static void SafeDeleteDirectory(string path)
        {
            if (!Directory.Exists(path)) return;

            try
            {
                foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        var attributes = File.GetAttributes(file);
                        if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                        {
                            File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                        }
                    }
                    catch { }
                }

                Directory.Delete(path, recursive: true);
            }
            catch
            {
                // Best effort cleanup.
            }
        }

        private static void SafeDeleteFile(string path)
        {
            if (!File.Exists(path)) return;

            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                {
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                }

                File.Delete(path);
            }
            catch
            {
                // Best effort cleanup.
            }
        }

        // The viewer folder both the 3D map and the builders serve from. The models live here, outside
        // the install folder, so they outlast an update that replaces it.
        private static async Task<string> PrepareMap3DViewerStaticRuntimeAsync()
        {
            string runtimeRoot = ModelStoreService.ViewerRoot;
            await ModelStoreService.Instance.WaitForAdoptionAsync().ConfigureAwait(false);

            // The static viewer runtime (index.html, bundled JS, style.css and any bundled
            // Rust_Assets) is plain file IO. Offload it to a background thread so the first-time copy
            // never freezes the UI, and rely on the incremental copy in CopyDirectoryIfExists to make
            // every subsequent open a cheap timestamp scan.
            await Task.Run(() =>
            {
                Directory.CreateDirectory(runtimeRoot);

                // Proactively clean up any legacy/unwanted directories in the viewer folder to avoid issues
                SafeDeleteDirectory(Path.Combine(runtimeRoot, ".git"));
                SafeDeleteDirectory(Path.Combine(runtimeRoot, ".agents"));
                SafeDeleteDirectory(Path.Combine(runtimeRoot, ".claude"));
                SafeDeleteDirectory(Path.Combine(runtimeRoot, "node_modules"));
                SafeDeleteDirectory(Path.Combine(runtimeRoot, "bin"));
                SafeDeleteDirectory(Path.Combine(runtimeRoot, "obj"));
                // modules/glbWorker.js is a runtime worker, not an unbundled viewer source file.
                SafeDeleteFile(Path.Combine(runtimeRoot, "app.js"));
                SafeDeleteFile(Path.Combine(runtimeRoot, "build-client.mjs"));
                SafeDeleteFile(Path.Combine(runtimeRoot, "package.json"));
                SafeDeleteFile(Path.Combine(runtimeRoot, "package-lock.json"));
                SafeDeleteFile(Path.Combine(runtimeRoot, "Program.cs"));
                SafeDeleteFile(Path.Combine(runtimeRoot, "MapParser.csproj"));

                string? viewerRoot = ResolveMap3DViewerSourceRoot();
                if (viewerRoot != null) CopyDirectoryIfExists(viewerRoot, runtimeRoot);

                string? iconsRoot = ResolveIconsSourceRoot();
                if (iconsRoot != null) CopyDirectoryIfExists(iconsRoot, Path.Combine(runtimeRoot, "Icons"));
            }).ConfigureAwait(false);

            return runtimeRoot;
        }

        private async Task<string> PrepareMap3DViewerRuntimeAsync(Map3DLocalBuildResult result)
        {
            string runtimeRoot = await PrepareMap3DViewerStaticRuntimeAsync().ConfigureAwait(true);
            string currentDir = Path.Combine(runtimeRoot, "maps", "current");

            await Task.Run(() =>
            {
                Directory.CreateDirectory(currentDir);

                CopyFileIfExists(Path.Combine(result.FolderPath, "map_resolved.json"), Path.Combine(currentDir, "map_resolved.json"));

                string targetTexturePath = Path.Combine(currentDir, "map_texture.png");
                string sourceTexturePath = Path.Combine(result.FolderPath, "map_texture.png");
                if (File.Exists(sourceTexturePath))
                {
                    File.Copy(sourceTexturePath, targetTexturePath, true);
                }
                else if (File.Exists(targetTexturePath))
                {
                    try { File.Delete(targetTexturePath); } catch { }
                }

                CopyFileIfExists(Path.Combine(result.FolderPath, "map_buildings.json"), Path.Combine(currentDir, "map_buildings.json"));
                CopyFileIfExists(Path.Combine(result.FolderPath, "building_blocked.json"), Path.Combine(currentDir, "building_blocked.json"));
            }).ConfigureAwait(true);

            double imgW = 0, imgH = 0;
            if (ImgMap?.Source is BitmapSource bmp)
            {
                imgW = bmp.PixelWidth;
                imgH = bmp.PixelHeight;
            }
            await WriteViewerMapDataAsync(Path.Combine(result.FolderPath, "map_data.json"), Path.Combine(currentDir, "map_data_viewer.json"), _worldRectPx, imgW, imgH);
            return runtimeRoot;
        }

        private void HandleMap3DResourceRequest(CoreWebView2WebResourceRequestedEventArgs args, string runtimeRoot)
        {
            try
            {
                var uri = new Uri(args.Request.Uri);
                if (TryRelayArchipelRequest(args, uri)) return;
                // Only the map page's own host: other filtered hosts (the camera engine's CDN cache) answer for
                // themselves, and a file lookup under the viewer root would turn their requests into 404s.
                if (uri.Host != "rustplus3d.local") return;
                string relativePath = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')).Replace('/', Path.DirectorySeparatorChar);
                if (string.IsNullOrWhiteSpace(relativePath)) relativePath = "index.html";
                if (relativePath.Contains("..")) return;

                string diskPath = Path.GetFullPath(Path.Combine(runtimeRoot, relativePath));
                string root = Path.GetFullPath(runtimeRoot);
                if (diskPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(diskPath))
                {
                    // Stream the file straight to WebView2 instead of buffering it into a managed
                    // byte[]/MemoryStream. Serving the ~265 MB of Rust_Assets (meshes/textures) as
                    // byte arrays pushed hundreds of MB onto the Large Object Heap of THIS (main)
                    // process, which the runtime never returns to the OS after the WebView closes.
                    var fileStream = new FileStream(diskPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                        81920, FileOptions.SequentialScan | FileOptions.Asynchronous);
                    args.Response = CreateMap3DResponse(fileStream, GetMap3DContentType(diskPath), IsCacheableStaticAsset(diskPath));
                    return;
                }

                bool isMapRuntimeFile = relativePath.StartsWith($"maps{Path.DirectorySeparatorChar}current{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
                bool isIconFile = relativePath.StartsWith($"Icons{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);
                if (isMapRuntimeFile || isIconFile)
                {
                    if (isMapRuntimeFile)
                    {
                        args.Response = CreateMap3D404Response();
                        return;
                    }
                }

                string resourceName = "Map3DViewer/" + relativePath.Replace(Path.DirectorySeparatorChar, '/');
                byte[]? resourceBytes = ReadEmbeddedResourceBytes(resourceName);
                if (resourceBytes != null)
                {
                    args.Response = CreateMap3DResponse(resourceBytes, GetMap3DContentType(resourceName));
                    return;
                }

                args.Response = CreateMap3D404Response();
            }
            catch
            {
                // Let WebView2 surface a normal load failure for unexpected request errors.
            }
        }

        private CoreWebView2WebResourceResponse CreateMap3D404Response()
        {
            var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("Not Found"));
            return _map3DWebView!.CoreWebView2.Environment.CreateWebResourceResponse(
                stream,
                404,
                "Not Found",
                "Content-Type: text/plain; charset=utf-8\r\nCache-Control: no-store, no-cache, must-revalidate, max-age=0\r\nPragma: no-cache\r\nExpires: 0");
        }

        private CoreWebView2WebResourceResponse CreateMap3DResponse(byte[] bytes, string contentType, bool cacheable = false)
        {
            return CreateMap3DResponse(new MemoryStream(bytes), contentType, cacheable);
        }

        private CoreWebView2WebResourceResponse CreateMap3DResponse(Stream content, string contentType, bool cacheable = false)
        {
            // Large static binary assets never change within a session (and are content-stable
            // across builds), so let WebView2 cache them in its own process. That stops the main
            // process from re-serving/re-allocating them on repeated requests. Dynamic per-map
            // JSON and markup stay no-store so they always reflect the current server/map.
            string cacheControl = cacheable
                ? "Cache-Control: private, max-age=86400"
                : "Cache-Control: no-store, no-cache, must-revalidate, max-age=0\r\nPragma: no-cache\r\nExpires: 0";
            return _map3DWebView!.CoreWebView2.Environment.CreateWebResourceResponse(
                content,
                200,
                "OK",
                $"Content-Type: {contentType}\r\n{cacheControl}");
        }

        private static bool IsCacheableStaticAsset(string path)
        {
            // Only the heavy, content-stable binary assets (monument meshes, textures, decoder
            // wasm) are cached. Never cache anything under maps/current — that is per-map data.
            if (path.Replace('\\', '/').Contains("/maps/current/", StringComparison.OrdinalIgnoreCase))
                return false;

            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".png" or ".jpg" or ".jpeg" or ".webp" => true,
                ".obj" or ".mtl" or ".glb" or ".gltf" => true,
                ".wasm" => true,
                _ => false
            };
        }

        private static byte[]? ReadEmbeddedResourceBytes(string logicalName)
        {
            var assembly = Assembly.GetExecutingAssembly();
            string? manifestName = logicalName;
            if (assembly.GetManifestResourceInfo(manifestName) == null)
            {
                Map3DResourceNameMap.Value.TryGetValue(NormalizeMap3DResourceName(logicalName), out manifestName);
            }

            if (manifestName == null) return null;
            using Stream? stream = assembly.GetManifestResourceStream(manifestName);
            if (stream == null) return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            return ms.ToArray();
        }

        private static string NormalizeMap3DResourceName(string name)
        {
            return name.Replace('\\', '/');
        }

        private static string GetMap3DContentType(string path)
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" => "application/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".json" => "application/json; charset=utf-8",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                ".wasm" => "application/wasm",
                ".obj" => "text/plain; charset=utf-8",
                ".mtl" => "text/plain; charset=utf-8",
                ".glb" => "model/gltf-binary",
                ".gltf" => "model/gltf+json",
                _ => "application/octet-stream"
            };
        }

        private static string? ResolveIconsSourceRoot()
        {
            string baseDir = AppContext.BaseDirectory;
            string[] candidates =
            {
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "Assets", "icons")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "RustPlusDesktop", "Assets", "icons")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "RustPlusDesktop", "RustPlusDesktop", "Assets", "icons")),
                Path.Combine(baseDir, "MapParser", "Icons"),
                Path.Combine(baseDir, "Assets", "icons")
            };

            return candidates.FirstOrDefault(path =>
                Directory.Exists(path) &&
                (File.Exists(Path.Combine(path, "airfield.png")) || File.Exists(Path.Combine(path, "trainyard.png"))));
        }
        internal static string? ResolveMap3DViewerSourceRoot()
        {
            string baseDir = AppContext.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "MapParser"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "MapParser", "bin", "Debug", "net8.0", "win-x64", "publish")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "MapParser", "bin", "Debug", "net8.0", "win-x64", "publish"))
            };

            string? found = candidates.FirstOrDefault(p =>
                File.Exists(Path.Combine(p, "index.html")) &&
                File.Exists(Path.Combine(p, "assets", "manifest.json")));
            return found;
        }

        private static async Task WriteViewerMapDataAsync(string sourcePath, string targetPath, Rect worldRectPx, double imageWidth, double imageHeight)
        {
            if (!File.Exists(sourcePath)) throw new FileNotFoundException("map_data.json was not found.", sourcePath);

            string parentDir = Path.GetDirectoryName(targetPath) ?? "";
            string targetTexturePath = Path.Combine(parentDir, "map_texture.png");
            bool hasTexture = File.Exists(targetTexturePath);

            // map_texture.png is MapParser's render only when it matches map_render_full.png;
            // otherwise it is the server's image (no parser render yet), which has the ocean margin.
            string renderedPath = Path.Combine(Path.GetDirectoryName(sourcePath) ?? "", Map3DLocalBuildService.RenderedTextureFileName);
            bool isParserRender = hasTexture && File.Exists(renderedPath) &&
                new FileInfo(renderedPath).Length == new FileInfo(targetTexturePath).Length;

            // The live map image may not be the texture the viewer gets, so measure the texture itself.
            // Header only: decoding a 4750 px render just to read its size cost another 90 MB.
            if (hasTexture)
            {
                try
                {
                    using var fs = new FileStream(targetTexturePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
                    imageWidth = frame.PixelWidth;
                    imageHeight = frame.PixelHeight;
                }
                catch { }
            }

            // Read worldSize from the parsed map_data.json (written by MapParser as "size").
            // This is critical for offline/placeholder maps where _worldSizeS is 0 because
            // there is no API connection – without the correct size the texture UV is wrong.
            int parsedWorldSize = await Task.Run(() =>
                Services.Map.MapDataSlices.ReadWorldSize(Path.GetDirectoryName(sourcePath) ?? "")).ConfigureAwait(false);

            // MapParser's render has 0m padding (covers 0..worldSize exactly).
            // The server's companion image has 2000m padding.
            double padWorld = isParserRender ? 0.0 : 2000.0;

            if (parsedWorldSize > 0 && imageWidth > 0 && imageHeight > 0)
            {
                // Recompute the world rect directly from the map's own size field so the UV
                // is always correct, regardless of whether _worldSizeS was available.
                worldRectPx = ComputeWorldRectFromWorldSize(imageWidth, imageHeight, parsedWorldSize, padWorld);
            }

            // Streamed through rather than loaded as a JsonNode tree, which for this file ran past a gigabyte.
            var overrides = new Dictionary<string, Action<Utf8JsonWriter>>
            {
                ["mapTextureSource"] = w =>
                {
                    if (hasTexture) w.WriteStringValue("/maps/current/map_texture.png");
                    else w.WriteNullValue();
                },
                ["mapTexturePaddingWorld"] = w => w.WriteNumberValue(padWorld),
                ["mapTextureAutoAlign"] = w => w.WriteBooleanValue(padWorld > 0),
            };
            if (imageWidth > 0 && imageHeight > 0 && worldRectPx.Width > 0 && worldRectPx.Height > 0)
            {
                double offsetU = worldRectPx.X / imageWidth, offsetV = worldRectPx.Y / imageHeight;
                double repeatU = worldRectPx.Width / imageWidth, repeatV = worldRectPx.Height / imageHeight;
                overrides["mapTextureUv"] = w =>
                {
                    w.WriteStartObject();
                    w.WriteNumber("offsetU", offsetU);
                    w.WriteNumber("offsetV", offsetV);
                    w.WriteNumber("repeatU", repeatU);
                    w.WriteNumber("repeatV", repeatV);
                    w.WriteEndObject();
                };
                overrides["mapTextureUvZoom"] = w => w.WriteNumberValue(1.0);
            }
            await Task.Run(() => Services.Map.MapDataSlices.RewriteWithOverrides(sourcePath, targetPath, overrides)).ConfigureAwait(false);
        }

        private string ImageSourceToBase64(ImageSource source)
        {
            if (source is BitmapImage bmp)
            {
                try
                {
                    using var ms = new MemoryStream();
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bmp));
                    encoder.Save(ms);
                    var bytes = ms.ToArray();
                    return "data:image/png;base64," + Convert.ToBase64String(bytes);
                }
                catch { }
            }
            return "";
        }

        private async void SyncLiveMarkersTo3DMap()
        {
            if (!_isMap3DActive || _map3DWebView?.CoreWebView2 == null) return;

            try
            {
                var playersList = new List<object>();
                string mySteamIdStr = TrackingService.SteamId64;
                ulong mySteamId = 0;
                ulong.TryParse(mySteamIdStr, out mySteamId);

                string myAvatarB64 = "";

                // Add Team Members
                foreach (var kv in _dynEls.ToList())
                {
                    if (kv.Value is FrameworkElement el && el.Tag is PlayerMarkerTag tag)
                    {
                        if (tag.SteamId == 0 || tag.IsDeathPin) continue;
                        var sid = tag.SteamId;
                        var vm = TeamMembers.FirstOrDefault(t => t.SteamId == sid);
                        var name = vm?.Name ?? "player";
                        var avatarUrl = vm?.Avatar != null ? ImageSourceToBase64(vm.Avatar) : "";

                        if (sid == mySteamId && !string.IsNullOrEmpty(avatarUrl))
                        {
                            myAvatarB64 = avatarUrl;
                        }

                        bool online = false;
                        bool dead = false;
                        if (_lastPresence.TryGetValue(sid, out var p))
                        {
                            online = p.Item1;
                            dead = p.Item2;
                        }

                        // Determine position. C# side receives world coordinates which MapParser uses as x/y
                        double x = 0, y = 0;
                        if (_lastPlayersBySid.TryGetValue(sid, out var pos))
                        {
                            x = pos.x;
                            y = pos.y;
                        }

                        playersList.Add(new
                        {
                            sid,
                            name,
                            avatar = avatarUrl,
                            x,
                            y,
                            online,
                            dead,
                            isSelf = (sid == mySteamId)
                        });
                    }
                }

                var deathsList = new List<object>();

                // Add Death Markers

                if (_vm?.Selected?.DeathMarkers != null)
                {
                    foreach (var m in _vm.Selected.DeathMarkers)
                    {
                        deathsList.Add(new
                        {
                            name = m.CustomName ?? "Death",
                            x = m.X,
                            y = m.Y,
                            avatar = myAvatarB64,
                            isSelf = true
                        });
                    }
                }

                // Cargo ship markers (Type 5) — forward id, world-coords and heading to the 3D viewer
                var cargoList = new List<object>();
                foreach (var m in (_lastDynMarkers ?? []).Where(m => m.Type == 5))
                {
                    cargoList.Add(new
                    {
                        id = m.Id,
                        x = m.X,
                        y = m.Y,
                        rotation = m.Rotation   // degrees, Rust convention (0 = north, CW)
                    });
                }

                // Travelling vendor markers (Type 6) — direction is derived in 3D from movement between x/y updates
                var vendorList = new List<object>();
                foreach (var m in (_lastDynMarkers ?? []).Where(m => m.Type == 6))
                {
                    vendorList.Add(new
                    {
                        id = m.Id,
                        x = m.X,
                        y = m.Y
                    });
                }

                // Patrol helicopter markers (Type 8) — direction is derived in 3D from movement between x/y updates
                var patrolHeliList = new List<object>();
                foreach (var m in (_lastDynMarkers ?? []).Where(m => m.Type == 8))
                {
                    patrolHeliList.Add(new
                    {
                        id = m.Id,
                        x = m.X,
                        y = m.Y
                    });
                }

                // Chinook helicopter markers (Type 4) — direction is derived in 3D from movement between x/y updates
                var chinookList = new List<object>();
                foreach (var m in (_lastDynMarkers ?? []).Where(m => m.Type == 4))
                {
                    chinookList.Add(new
                    {
                        id = m.Id,
                        x = m.X,
                        y = m.Y
                    });
                }

                var liveData = new { players = playersList, deaths = deathsList };
                string liveJson = JsonSerializer.Serialize(liveData);
                string cargoJson = JsonSerializer.Serialize(cargoList);
                string vendorJson = JsonSerializer.Serialize(vendorList);
                string patrolHeliJson = JsonSerializer.Serialize(patrolHeliList);
                string chinookJson = JsonSerializer.Serialize(chinookList);

                string script = $$"""
                    if (window.updateLiveMarkers) window.updateLiveMarkers({{liveJson}}.players, {{liveJson}}.deaths);
                    if (window.updateCargoMarkers) window.updateCargoMarkers({{cargoJson}});
                    if (window.updateVendorMarkers) window.updateVendorMarkers({{vendorJson}});
                    if (window.updatePatrolHeliMarkers) window.updatePatrolHeliMarkers({{patrolHeliJson}});
                    if (window.updateChinookMarkers) window.updateChinookMarkers({{chinookJson}});
                    """;
                await _map3DWebView.CoreWebView2.ExecuteScriptAsync(script);
            }
            catch { }
        }

        private static void CopyFileIfExists(string source, string target)
        {
            if (File.Exists(source))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: true);
            }
            else if (File.Exists(target))
            {
                File.Delete(target);
            }
        }

        internal static bool IsIgnoredRuntimePath(string relativePath)
        {
            if (relativePath.Replace('\\', '/').Equals("modules/glbWorker.js", StringComparison.OrdinalIgnoreCase))
                return false;

            var segments = relativePath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var segment in segments)
            {
                if (segment.StartsWith('.') ||
                    string.Equals(segment, "node_modules", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "modules", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "bin", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "obj", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "maps", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            string fileName = Path.GetFileName(relativePath);
            return string.Equals(fileName, "app.js", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "build-client.mjs", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "package.json", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "package-lock.json", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "Program.cs", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(fileName, "MapParser.csproj", StringComparison.OrdinalIgnoreCase);
        }

        internal static void CopyDirectoryIfExists(string sourceDir, string targetDir)
        {
            if (!Directory.Exists(sourceDir)) return;
            foreach (string sourceFile in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(sourceDir, sourceFile);
                if (IsIgnoredRuntimePath(relative)) continue;

                string target = Path.Combine(targetDir, relative);
                if (!RuntimeFileNeedsCopy(sourceFile, target)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(sourceFile, target, overwrite: true);
            }
        }

        // File.Copy preserves the source last-write time, so once a static viewer asset has been
        // copied its target matches on both length and timestamp and is skipped on later opens.
        // This turns the recurring ~265 MB Rust_Assets copy into a quick metadata scan.
        private static bool RuntimeFileNeedsCopy(string sourceFile, string targetFile)
        {
            var target = new FileInfo(targetFile);
            if (!target.Exists) return true;
            var source = new FileInfo(sourceFile);
            return source.Length != target.Length
                || source.LastWriteTimeUtc != target.LastWriteTimeUtc;
        }
        private async void BtnRefetchRustMaps_Click(object sender, RoutedEventArgs e)
        {
            await SearchRustMapsAsync(forceRefetch: true);
        }

        private string? _currentActiveHeatmap = null;

        private async void BtnToggleHeatmap_Click(object sender, RoutedEventArgs e)
        {
            if (HeatmapPopup == null)
            {
                return;
            }

            // Closing never needs data.
            if (HeatmapPopup.IsOpen)
            {
                HeatmapPopup.IsOpen = false;
                return;
            }

            var profile = _vm.Selected;
            if (profile != null)
            {
                string folderPath = Map3DLocalBuildService.GetPreparedFolderPath(profile, profile.RustMapsMapId);
                if (!System.IO.File.Exists(System.IO.Path.Combine(folderPath, "map_data.json")))
                {
                    // Offer to parse rather than sending them off to build the 3D map.
                    if (!await OfferMapParseForHeatmapAsync(profile))
                    {
                        return;
                    }

                    UpdateRustMapsUi();
                }
            }

            ApplyHalloweenEventGate();
            SyncHeatmapDensitySlider();
            HeatmapPopup.IsOpen = true;
            UpdateBentoActiveStates();
        }

        private static readonly Dictionary<string, string> HeatmapLabels = new()
        {
            { "ores", "Ores" }, { "ore_hqm", "HQM Nodes" }, { "playerspawn", "Player Spawns" }, { "wood", "Wood Piles" }, { "logs", "Log Piles" },
            { "mushroom", "Mushrooms" }, { "berries", "Berries" }, { "corn", "Corn" },
            { "pumpkin", "Pumpkins" }, { "potato", "Potatoes" }, { "wheat", "Wheat" },
            { "bear", "Bears" }, { "boar", "Boars" }, { "chicken", "Chickens" },
            { "wolf", "Wolves" }, { "stag", "Deers" }, { "crocodile", "Crocodiles" },
            { "tiger", "Tigers" }, { "snake", "Snakes" },
            { "junkpiles", "Junkpiles" }, { "rowboat", "Rowboats" },
            { "modularcar", "Modular Cars" }, { "horse", "Horses" },
            { "pedalbike", "Bicycles" }, { "hab", "Hot Air Balloons" },
            { "flowers", "Flowers" },
            { "halloween_portal", "Halloween Portals" }, { "scarecrow", "Scarecrows" },
            { "murderer", "Murderers" }, { "zombie", "Zombies" },
        };

        private void UpdateBentoActiveStates()
        {
            string[] allCategories = { "ores", "ore_hqm", "playerspawn", "wood", "logs", "mushroom", "berries", "corn", "pumpkin", "potato", "wheat", "bear", "boar", "chicken", "wolf", "stag", "crocodile", "tiger", "snake", "junkpiles", "rowboat", "modularcar", "horse", "pedalbike", "hab", "flowers", "halloween_portal", "scarecrow", "murderer", "zombie" };
            foreach (var cat in allCategories)
            {
                var border = FindName("Bento_" + cat) as System.Windows.Controls.Border;
                if (border != null)
                {
                    bool isActive = (cat == _currentActiveHeatmap);
                    border.BorderBrush = isActive
                        ? new SolidColorBrush(Color.FromRgb(74, 193, 255))
                        : Brushes.Transparent;
                    border.BorderThickness = isActive ? new Thickness(1.5) : new Thickness(1);
                }
            }

            // Update active heatmap badge
            var badge = FindName("ActiveHeatmapBadge") as Badge;
            var label = FindName("ActiveHeatmapLabel") as System.Windows.Controls.TextBlock;
            bool hasActive = _currentActiveHeatmap != null && HeatmapLabels.ContainsKey(_currentActiveHeatmap);
            if (badge != null && label != null)
            {
                badge.Visibility = hasActive ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
                label.Text = hasActive
                    ? $"Active: {HeatmapLabels[_currentActiveHeatmap!]}"
                    : "No heatmap active";
            }

            var glow = FindName("HeatmapActiveGlow") as System.Windows.Controls.Border;
            if (glow != null)
                glow.Visibility = hasActive ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

            // The map toolbar button names the layer that is on, so the colour on the
            // map is never a mystery once the popup is closed.
            var activeVisibility = hasActive ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
            HeatmapActiveOutline.Visibility = activeVisibility;
            TxtHeatmapActiveName.Visibility = activeVisibility;
            TxtHeatmapActiveName.Text = hasActive ? $"· {HeatmapLabels[_currentActiveHeatmap!]}" : "";
            BtnToggleHeatmap.ToolTip = hasActive
                ? $"Active: {HeatmapLabels[_currentActiveHeatmap!]} (from {Math.Round(TrackingService.HeatmapMinDensity * 100)}% density)"
                : null;
        }

        private void HeatmapSearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            var searchBox = sender as System.Windows.Controls.TextBox;
            if (searchBox == null) return;

            string filter = searchBox.Text?.Trim().ToLowerInvariant() ?? "";

            string[] allCategories = { "ores", "ore_hqm", "playerspawn", "wood", "logs", "mushroom", "berries", "corn", "pumpkin", "potato", "wheat", "bear", "boar", "chicken", "wolf", "stag", "crocodile", "tiger", "snake", "junkpiles", "rowboat", "modularcar", "horse", "rose", "orchid", "sunflower", "halloween_portal", "scarecrow", "murderer", "zombie" };

            foreach (var cat in allCategories)
            {
                var border = FindName("Bento_" + cat) as System.Windows.Controls.Border;
                if (border == null) continue;

                if (string.IsNullOrEmpty(filter))
                {
                    border.Visibility = System.Windows.Visibility.Visible;
                }
                else
                {
                    var btn = border.Child as System.Windows.Controls.Button;
                    string tagText = btn?.Tag?.ToString()?.ToLowerInvariant() ?? "";
                    string toolTipText = btn?.ToolTip?.ToString()?.ToLowerInvariant() ?? "";
                    border.Visibility = (tagText.Contains(filter) || toolTipText.Contains(filter))
                        ? System.Windows.Visibility.Visible
                        : System.Windows.Visibility.Collapsed;
                }
            }
        }

        private async void BtnHeatmapIcon_Click(object sender, RoutedEventArgs e)
        {
            Ach.Unlock(Ach.Heatmap);
            if (sender is FrameworkElement btn && btn.Tag is string heatmapType)
            {
                // Toggle behavior: if they click the active one, clear it
                if (_currentActiveHeatmap == heatmapType)
                {
                    heatmapType = "clear";
                }

                _currentActiveHeatmap = (heatmapType == "clear") ? null : heatmapType;
                UpdateBentoActiveStates();

                if (heatmapType == "clear")
                {
                    ClearActiveHeatmap();
                    return;
                }

                if (_isMap3DActive && _map3DWebView?.CoreWebView2 != null)
                {
                    try
                    {
                        // The viewer loaded map_data.json before newer layers were added to it,
                        // so hand those over directly (512 grid; the fine layers it already has).
                        string? heatmapB64 = null;
                        if (HalloweenHeatmapCategories.Contains(heatmapType) && _vm.Selected is { } viewerProfile)
                        {
                            string viewerDataPath = Path.Combine(
                                Map3DLocalBuildService.GetPreparedFolderPath(viewerProfile, viewerProfile.RustMapsMapId), "map_data.json");
                            if (File.Exists(viewerDataPath))
                            {
                                var raster = await ReadHeatmapRasterAsync(viewerDataPath, heatmapType);
                                if (raster == null && await AddMissingHeatmapsAsync(viewerDataPath))
                                    raster = await ReadHeatmapRasterAsync(viewerDataPath, heatmapType);
                                if (raster is { Size: ResourceHeatmapRaster.Size } grid)
                                    heatmapB64 = Convert.ToBase64String(grid.Data);
                            }
                        }

                        var data = new
                        {
                            type = "SHOW_HEATMAP",
                            category = heatmapType,
                            minDensity = TrackingService.HeatmapMinDensity,
                            heatmapB64
                        };

                        string json = JsonSerializer.Serialize(data);
                        await _map3DWebView.CoreWebView2.ExecuteScriptAsync($"if (window.handleHeatmapRequest) window.handleHeatmapRequest({json});");
                    }
                    catch (Exception ex)
                    {
                        AppendLog($"[Heatmap] Error sending to viewer: {ex.Message}");
                    }
                }
                else
                {
                    await DrawHeatmapOn2DMapAsync(heatmapType);
                }
            }
        }

        private async Task DrawHeatmapOn2DMapAsync(string category, bool allowReparse = true)
        {
            bool missingCategory = false;
            var profile = _vm.Selected;
            if (profile == null) return;

            string folderPath = Map3DLocalBuildService.GetPreparedFolderPath(profile, profile.RustMapsMapId);
            string dataPath = System.IO.Path.Combine(folderPath, "map_data.json");
            if (!System.IO.File.Exists(dataPath))
            {
                // No need to build the whole 3D map for this - offer to just parse.
                if (!await OfferMapParseForHeatmapAsync(profile))
                {
                    return;
                }

                folderPath = Map3DLocalBuildService.GetPreparedFolderPath(profile, profile.RustMapsMapId);
                dataPath = System.IO.Path.Combine(folderPath, "map_data.json");
                if (!System.IO.File.Exists(dataPath))
                {
                    AppendLog("[Heatmap] Parser finished but produced no map data.");
                    return;
                }
            }

            try
            {
                // The full-resolution heatmap (~2 m cells) when the parser wrote one, else the 512 grid.
                if (await ReadHeatmapRasterAsync(dataPath, category) is { } heatmap)
                {
                    await RenderHeatmapRasterAsync(heatmap.Data, heatmap.Size);
                }
                else
                {
                    AppendLog($"[Heatmap] Category '{category}' not found in map data.");
                    missingCategory = true;
                }
            }
            catch (Exception ex)
            {
                AppendLog($"[Heatmap] Failed to draw 2D heatmap: {ex.Message}");
            }

            // A map parsed before this layer existed lacks it. A re-parse would reuse the
            // cached result, so build just the missing layers from the parsed terrain instead.
            if (missingCategory && allowReparse && await AddMissingHeatmapsAsync(dataPath))
            {
                await DrawHeatmapOn2DMapAsync(category, allowReparse: false);
            }
        }

        private async Task<bool> AddMissingHeatmapsAsync(string dataPath)
        {
            AppendLog("[Heatmap] Adding the layers this map was parsed without...");
            bool ok = await Map3DLocalBuildService.AddMissingHeatmapsAsync(dataPath);
            AppendLog(ok ? "[Heatmap] Missing layers added." : "[Heatmap] Could not add the missing layers.");
            return ok;
        }

        public void CheckAndExecutePendingMapCopy(ServerProfile connectedProfile)
        {
            if (_copyMapSourceProfile == null) return;

            var sourceProfile = _copyMapSourceProfile;
            if (sourceProfile == connectedProfile) return;

            try
            {
                AppendLog($"[Offline Map] Checking layout match between offline map '{sourceProfile.Name}' and connected server '{connectedProfile.Name}'...");

                string sourceFolder = Map3DLocalBuildService.GetPreparedFolderPath(sourceProfile, sourceProfile.RustMapsMapId);
                string resolvedPath = Path.Combine(sourceFolder, "map_resolved.json");

                if (!File.Exists(resolvedPath))
                {
                    AppendLog($"[Offline Map] Source map '{sourceProfile.Name}' has not been parsed into 3D map data yet. Please open its 3D map once to parse it.");
                    System.Windows.MessageBox.Show(string.Format(Properties.Resources.GetString("FormatOfflineMapNotParsed"), sourceProfile.Name), Properties.Resources.GetString("CopyMapErrorTitle"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    _copyMapSourceProfile = null;
                    return;
                }

                var references = ServerReferenceMonuments(connectedProfile);

                var score = Map3DLocalBuildService.ScoreParsedMap(resolvedPath, references, _worldSizeS);
                bool isGoodMatch = Map3DLocalBuildService.IsGoodMatch(score, references);

                if (!isGoodMatch)
                {
                    AppendLog($"[Offline Map] Layout mismatch! Mapped count: {score.MatchedCount}, distance: {score.TotalDistance}. Aborting copy.");
                    System.Windows.MessageBox.Show(string.Format(Properties.Resources.GetString("FormatMapMismatch"), sourceProfile.Name, connectedProfile.Name), Properties.Resources.GetString("MapMismatchTitle"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    _copyMapSourceProfile = null;
                    return;
                }

                string targetFolder = Map3DLocalBuildService.GetPreparedFolderPath(connectedProfile, connectedProfile.RustMapsMapId);
                Directory.CreateDirectory(targetFolder);

                foreach (var file in Directory.GetFiles(sourceFolder))
                {
                    string destFile = Path.Combine(targetFolder, Path.GetFileName(file));
                    File.Copy(file, destFile, overwrite: true);
                }

                connectedProfile.LocalMapFilePath = sourceProfile.LocalMapFilePath;
                connectedProfile.LocalMapImagePath = sourceProfile.LocalMapImagePath;
                _vm.Save();

                AppendLog($"[Offline Map] Map successfully copied from '{sourceProfile.Name}' to '{connectedProfile.Name}'!");
                ShowInfoSnackbar(Properties.Resources.GetString("MapCopiedTitle"), string.Format(Properties.Resources.GetString("FormatMapCopied"), sourceProfile.Name, connectedProfile.Name), Wpf.Ui.Controls.ControlAppearance.Success);
            }
            catch (Exception ex)
            {
                AppendLog($"[Offline Map] Error during map copy: {ex.Message}");
                System.Windows.MessageBox.Show(string.Format(Properties.Resources.GetString("FormatMapCopyError"), ex.Message), Properties.Resources.GetString("ErrorTitle"), System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                _copyMapSourceProfile = null;
                UpdateRustMapsUi();
            }
        }

        private sealed class RustMapsMatch
        {
            public string? name { get; set; }
            public string? mapId { get; set; }
            public string? ip { get; set; }
            public int gamePort { get; set; }
            public string? lastWipeUtc { get; set; }
        }
    }
}
