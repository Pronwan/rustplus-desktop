using System;
using System.Text.Json;
using System.Windows.Controls.Primitives;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    // The map toolbar's and the Layers panel's switches drive the same layers in the 3D view;
    // toggling one inside the viewer (its own toolbar, or fullscreen where this toolbar is
    // hidden) moves the switch here. The switches here are what is remembered.
    //
    // Cargo, card readers and keycards need the parsed map: until the 2D side has loaded it,
    // they are left out (null) and the viewer keeps its own state.

    private void SyncMapLayersTo3D()
    {
        if (!_isMap3DActive || _map3DWebView?.CoreWebView2 == null) return;
        string json = JsonSerializer.Serialize(new
        {
            grid = ChkGrid?.IsChecked == true,
            players = ChkPlayers?.IsChecked != false,
            icons = Monuments?.IsChecked != false,
            noBuild = ChkNoBuildZones?.IsEnabled == true && ChkNoBuildZones.IsChecked == true,
            cameras = ChkCameras?.IsChecked != false,
            deaths = ChkDeathMarkers?.IsChecked == true,
            cargo = _cargoPathData != null ? ChkCargoPath?.IsChecked == true : (bool?)null,
            cardReaders = _keycardSites != null ? ChkCardReaders?.IsChecked == true : (bool?)null,
            keycards = _keycardSites != null ? ChkKeycards?.IsChecked == true : (bool?)null
        });
        try
        {
            _ = _map3DWebView.CoreWebView2.ExecuteScriptAsync($"if (window.setThreeHostLayers) window.setThreeHostLayers({json});");
        }
        catch (Exception ex)
        {
            AppendLog($"[map3d] Could not sync map layers: {ex.Message}");
        }
    }

    // A layer_toggled message from the viewer: { layer, visible } with layer one of grid, players,
    // icons, noBuild, cameras, deaths, cargo, cardReaders, keycards.
    private void ApplyMap3DLayerToggle(JsonElement message)
    {
        if (!message.TryGetProperty("layer", out var layerProp) || !message.TryGetProperty("visible", out var visibleProp)) return;
        if (visibleProp.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return;
        ToggleButton? toggle = layerProp.GetString() switch
        {
            "grid" => ChkGrid,
            "players" => ChkPlayers,
            "icons" => Monuments,
            "noBuild" => ChkNoBuildZones,
            "cameras" => ChkCameras,
            "deaths" => ChkDeathMarkers,
            // Without their data these switches offer to parse the map when ticked: not from here.
            "cargo" => _cargoPathData != null ? ChkCargoPath : null,
            "cardReaders" => _keycardSites != null ? ChkCardReaders : null,
            "keycards" => _keycardSites != null ? ChkKeycards : null,
            _ => null
        };
        if (toggle == null || !toggle.IsEnabled) return;
        // The Checked handlers forward the state back to the viewer, which ignores a layer
        // that already matches.
        toggle.IsChecked = visibleProp.GetBoolean();
    }
}
