using System;
using System.Collections.Generic;
using MapControl;
using Noesis;
using SeaPower;
using SeapowerUI;
using MapPanel = MapControl.MapPanel;

namespace DetectionRings;

/// <summary>
/// Labels at the top of each full-strength ring ("SM-1 · 25 nm"), in the ring's colour on a dark backing.
/// <para>A <see cref="MapPanel"/> in the tactical map view model's <see cref="MapViewModel.ForegroundElements"/> (the way the
/// game's own campaign map adds overlays). Each label is pinned to a geo position with <see cref="MapPanel.SetPosition"/>,
/// so the map itself keeps it in place on pan and zoom. Only the selected unit's rings are labelled, to keep it readable.</para>
/// </summary>
internal sealed class LabelLayer
{
    public readonly MapViewModel Map;
    private readonly MapPanel panel = new MapPanel { IsHitTestVisible = false };
    private readonly List<(Border box, TextBlock text)> pool = new List<(Border, TextBlock)>();
    private readonly List<GeoPosition> circle = new List<GeoPosition>(64);
    private readonly SolidColorBrush[] brushes = new SolidColorBrush[Settings.Kinds];
    private readonly SolidColorBrush backing = new SolidColorBrush(Color.FromArgb(150, 10, 14, 20));
    private string lastKey = "";

    public LabelLayer(MapViewModel map)
    {
        Map = map;
        for (int k = 0; k < Settings.Kinds; k++)
        {
            var (r, g, b) = Settings.NightRgb[k]; // the brighter set reads better on the dark backing
            brushes[k] = new SolidColorBrush(Color.FromArgb(255, r, g, b));
        }
        map.ForegroundElements.Add(panel);
    }

    public void Detach()
    {
        Map.ForegroundElements.Remove(panel);
        panel.Children.Clear();
        pool.Clear();
    }

    public void SetRings(List<Ring> rings)
    {
        // Which rings get a label: shown kinds, selected unit only, labels switched on.
        var want = new List<Ring>();
        if (Settings.Labels.Value && Settings.Enabled.Value)
        {
            foreach (Ring r in rings)
            {
                if (r.Primary && Settings.Shows(r.Category) && !string.IsNullOrEmpty(r.Name))
                    want.Add(r);
            }
        }

        // Rebuild only when something visible changed (position to ~0.001 deg, text, colour).
        var key = new System.Text.StringBuilder();
        foreach (Ring r in want)
        {
            GeoPosition c = r.Centre;
            key.Append(r.Name).Append('|').Append(r.RadiusUnity.ToString("F0")).Append('|')
               .Append(c._latitude.ToString("F3")).Append(',').Append(c._longitude.ToString("F3")).Append(';');
        }
        string k = key.ToString();
        if (k == lastKey)
            return;
        lastKey = k;

        while (pool.Count < want.Count)
        {
            var text = new TextBlock { FontSize = 11, FontWeight = FontWeight.Bold, IsHitTestVisible = false };
            var box = new Border
            {
                Child = text,
                Background = backing,
                Padding = new Thickness(4, 1, 4, 1),
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
            };
            pool.Add((box, text));
            panel.Children.Add(box);
        }

        for (int i = 0; i < pool.Count; i++)
        {
            var (box, text) = pool[i];
            if (i >= want.Count)
            {
                box.Visibility = Visibility.Collapsed;
                continue;
            }
            Ring r = want[i];
            text.Text = $"{r.Name} · {r.RangeNm:0.#} nm";
            text.Foreground = brushes[(int)r.Category];
            MapPanel.SetPosition(box, TopOf(r));
            box.Visibility = Visibility.Visible;
        }
    }

    // The ring's northernmost point, from the game's own circle (same as the drawn ring).
    private GeoPosition TopOf(Ring r)
    {
        r.Centre.GridCircle(r.RadiusUnity, circle, 64);
        GeoPosition top = r.Centre;
        double best = double.MinValue;
        foreach (GeoPosition p in circle)
        {
            if (p._latitude > best)
            {
                best = p._latitude;
                top = p;
            }
        }
        return top;
    }
}
