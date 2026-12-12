using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RustPlusDesk.Views;

public partial class MainWindow
{
    // ---------- scanned bases on the 2D map ----------
    // The bases the cameras scanned onto the 3D map, as outlines: the 3D map sends them (scanned_footprints) when they
    // change, the camera module keeps the last ones per server, and the 2D map draws them on their own layer, coloured
    // by the base's main grade.

    private sealed record ScanFootprint(Point[] Hull, int Pieces, int Grade, long? Seen);

    private List<ScanFootprint> _scanFootprints = new();
    private readonly List<Shape> _scanFootprintEls = new();

    private static readonly string[] ScanGradeNames = { "Twig", "Wood", "Stone", "Metal", "HQM" };
    private static readonly Color[] ScanGradeColors =
    {
        Color.FromRgb(0xC8, 0xB0, 0x7A), Color.FromRgb(0xB0, 0x7A, 0x3E), Color.FromRgb(0x9C, 0xA3, 0xAF),
        Color.FromRgb(0x60, 0xA5, 0xFA), Color.FromRgb(0xF4, 0x72, 0xB6),
    };

    private void TglScannedBases_Changed(object sender, RoutedEventArgs e) => RedrawScanFootprints();

    /// <summary>The 3D map's scanned_footprints { bases }: kept for this server and drawn.</summary>
    private void ReceiveScanFootprints(JsonElement msg)
    {
        if (!msg.TryGetProperty("bases", out var bases) || bases.ValueKind != JsonValueKind.Array) return;
        var json = bases.GetRawText();
#if HD_CAMERAS
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        _ = System.Threading.Tasks.Task.Run(() => RustPlusDesk.Services.Camera.CameraFeedStore.SaveFootprints(key, json));
#endif
        _scanFootprints = ParseScanFootprints(json);
        RedrawScanFootprints();
    }

    private void LoadScanFootprintsForCurrentServer()
    {
        _scanFootprints = new();
#if HD_CAMERAS
        var key = (_rust as RustPlusDesk.Services.RustPlusClientReal)?.CurrentServerKey;
        var json = RustPlusDesk.Services.Camera.CameraFeedStore.LoadFootprints(key);
        if (json != null) _scanFootprints = ParseScanFootprints(json);
#endif
        RedrawScanFootprints();
    }

    private void ResetScanFootprintsForServerChange()
    {
        _scanFootprints = new();
        RedrawScanFootprints();
    }

    private static List<ScanFootprint> ParseScanFootprints(string json)
    {
        var list = new List<ScanFootprint>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var b in doc.RootElement.EnumerateArray())
            {
                if (!b.TryGetProperty("hull", out var hull) || hull.ValueKind != JsonValueKind.Array) continue;
                var pts = new List<Point>();
                foreach (var p in hull.EnumerateArray())
                    if (p.ValueKind == JsonValueKind.Array && p.GetArrayLength() >= 2)
                        pts.Add(new Point(p[0].GetDouble(), p[1].GetDouble()));
                if (pts.Count < 3) continue;
                int pieces = b.TryGetProperty("pieces", out var n) && n.TryGetInt32(out var pn) ? pn : 0;
                int grade = b.TryGetProperty("grade", out var g) && g.TryGetInt32(out var gn) ? Math.Clamp(gn, 0, 4) : 0;
                long? seen = b.TryGetProperty("seen", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out var sv) ? sv : null;
                list.Add(new ScanFootprint(pts.ToArray(), pieces, grade, seen));
            }
        }
        catch { /* a broken file draws nothing */ }
        return list;
    }

    private void RedrawScanFootprints()
    {
        if (ScanFootprintLayer == null) return;
        foreach (var el in _scanFootprintEls) ScanFootprintLayer.Children.Remove(el);
        _scanFootprintEls.Clear();
        if (ScannedBasesLayerItem != null)
            ScannedBasesLayerItem.Visibility = _scanFootprints.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_isShowingDeepSeaMap || TglScannedBases?.IsChecked != true || _scanFootprints.Count == 0
            || _worldSizeS <= 0 || _worldRectPx.Width <= 0) return;

        foreach (var f in _scanFootprints)
        {
            var c = ScanGradeColors[f.Grade];
            var poly = new Polygon
            {
                Fill = new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B)),
                Stroke = new SolidColorBrush(Color.FromArgb(220, c.R, c.G, c.B)),
                StrokeThickness = 1.2,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = true,
            };
            foreach (var p in f.Hull) poly.Points.Add(CenteredRustToImagePx(p.X, p.Y));
            var seen = f.Seen is { } ms ? "\nSeen " + ScanAgo(ms) : "";
            ToolTipService.SetToolTip(poly, $"Scanned base\n{f.Pieces} pieces, mostly {ScanGradeNames[f.Grade]}{seen}");
            ScanFootprintLayer.Children.Add(poly);
            _scanFootprintEls.Add(poly);
        }
    }

    private static string ScanAgo(long unixMs)
    {
        var min = (DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(unixMs)).TotalMinutes;
        if (min < 1) return "just now";
        if (min < 60) return $"{min:0} min ago";
        var h = min / 60;
        return h < 48 ? $"{h:0} h ago" : $"{h / 24:0} days ago";
    }
}
