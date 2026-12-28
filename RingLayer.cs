using System;
using System.Collections.Generic;
using MapControl;
using Noesis;
using SeaPower;

namespace DetectionRings;

/// <summary>
/// The rings, drawn through the game's own map renderer - the same path as its built-in range circles
/// (SeapowerUI.RangeCircleViewModel): a <see cref="MapRenderable"/> added to the tactical map's <see cref="MapSourceSet"/>
/// emits one stroked polygon per ring each time it is marked dirty. The game projects, clips and draws them into the map
/// image itself, so they pan, zoom and follow day/night with the rest of the map.
/// <para>Each category draws on its own gizmo layer (201-204), the numbers of our entries in the Layers menu, so the menu
/// hides and shows them like any built-in layer.</para>
/// <para>(The first version added Noesis Paths to the map control; they never became visible because the live map is a
/// rendered texture, so this replaced them.)</para>
/// </summary>
internal sealed class RingLayer : MapRenderable
{
    public const byte FirstGizmoLayer = 201;
    private const byte DrawOrder = 128; // same as the game's own range circles

    public readonly MapSourceSet Sources;
    private readonly List<RingShape> shapes = new List<RingShape>();
    // Per kind and style: full strength (selected unit, or dimming off) and dimmed (other units).
    private const int StyleCount = 4;
    private readonly MapStroke[] strokes = new MapStroke[Settings.Kinds * StyleCount * 2];

    private static int Slot(Category c, Style st, bool dimmed) => ((int)c * StyleCount + (int)st) * 2 + (dimmed ? 1 : 0);
    private float opacity = -1f, dimOpacity = -1f, thickness = -1f;
    private int shownMask = -1;
    private bool dimOn;

    private sealed class RingShape
    {
        public Ring Ring;
        public GeoPosition Centre;
        public readonly List<GeoPosition> Points = new List<GeoPosition>(128);
    }

    public RingLayer(MapSourceSet sources)
    {
        Sources = sources;
        MakeStrokes();
        sources.Add(this);
    }

    public void Detach()
    {
        Sources.Remove(this);
        shapes.Clear();
    }

    /// <summary>Takes the current rings; remakes points of rings whose unit moved or whose radius changed.</summary>
    public void SetRings(List<Ring> rings)
    {
        bool dirty = MakeStrokes();
        int mask = 0;
        for (int c = 0; c < Settings.Kinds; c++)
            if (Settings.Shows((Category)c)) mask |= 1 << c;
        if (mask != shownMask)
        {
            shownMask = mask;
            dirty = true;
        }
        if (Settings.DimOthers.Value != dimOn)
        {
            dimOn = Settings.DimOthers.Value;
            dirty = true;
        }
        if (shapes.Count != rings.Count)
            dirty = true;
        while (shapes.Count > rings.Count)
            shapes.RemoveAt(shapes.Count - 1);
        while (shapes.Count < rings.Count)
            shapes.Add(new RingShape());
        for (int i = 0; i < rings.Count; i++)
        {
            Ring r = rings[i];
            RingShape s = shapes[i];
            GeoPosition at = r.Centre;
            if (s.Points.Count == 0 || s.Ring.Unit != r.Unit || s.Ring.RadiusUnity != r.RadiusUnity
                || s.Ring.Category != r.Category || s.Ring.Style != r.Style
                || !SamePosition(at, s.Centre))
            {
                at.GridCircle(r.RadiusUnity, s.Points);
                s.Centre = at;
                dirty = true;
            }
            if (s.Ring.Primary != r.Primary)
                dirty = true;
            s.Ring = r;
        }
        if (dirty)
            MarkDirty();
    }

    protected override void Render(MapRenderContext ctx)
    {
        try
        {
            foreach (RingShape s in shapes)
            {
                if (s.Points.Count < 3 || (shownMask & (1 << (int)s.Ring.Category)) == 0)
                    continue;
                int slot = Slot(s.Ring.Category, s.Ring.Style, dimmed: !s.Ring.Primary && Settings.DimOthers.Value);
                ctx.Polygon(DrawOrder)
                    .GizmoLayer((byte)(FirstGizmoLayer + (int)s.Ring.Category))
                    .Pickable(false)
                    .Stroke(in strokes[slot])
                    .Vertices(s.Points);
            }
        }
        catch (Exception ex)
        {
            Plugin.ReportError("Ring drawing failed", ex);
        }
    }

    // Colours per category, dash pattern per style. Returns true when they changed.
    private bool MakeStrokes()
    {
        float o = Settings.Opacity.Value;
        float od = o * Settings.OthersOpacity.Value;
        float t = Math.Max(MapStroke.MinWidth, Settings.Thickness.Value);
        if (o == opacity && od == dimOpacity && t == thickness)
            return false;
        opacity = o;
        dimOpacity = od;
        thickness = t;
        for (int c = 0; c < Settings.Kinds; c++)
        {
            var (dr, dg, db) = Settings.DayRgb[c];
            var (nr, ng, nb) = Settings.NightRgb[c];
            Color day = Color.FromArgb(255, dr, dg, db), night = Color.FromArgb(255, nr, ng, nb);
            // Weapons heavier, sensors lighter, so the two read apart even where colours are close.
            float width = Math.Max(MapStroke.MinWidth, Settings.IsWeapon((Category)c) ? t * 1.4f : t * 0.85f);
            for (int st = 0; st < StyleCount; st++)
            {
                for (int dim = 0; dim < 2; dim++)
                {
                    // Weapon min-range rings (dashed) are thinner and fainter than the max ring, so the max ring reads as the
                    // main one even when the min ring is the bigger one on screen (e.g. a 10 nm missile minimum beside a 9 nm gun).
                    bool minRing = Settings.IsWeapon((Category)c) && (Style)st == Style.Dashed;
                    float w = minRing ? Math.Max(MapStroke.MinWidth, width * 0.6f) : width;
                    float a = (dim == 0 ? o : od) * (minRing ? 0.6f : 1f);
                    MapStroke s = MapStroke.From(day, night, w, a);
                    switch ((Style)st)
                    {
                        case Style.Dashed:
                            s.DashLength = 10f;
                            s.GapLength = 6f;
                            break;
                        case Style.Dotted:
                            s.DashLength = 2f;
                            s.GapLength = 5f;
                            s.RoundCaps = true;
                            break;
                        case Style.LongDash:
                            s.DashLength = 22f;
                            s.GapLength = 7f;
                            break;
                    }
                    strokes[Slot((Category)c, (Style)st, dim == 1)] = s;
                }
            }
        }
        return true;
    }
}
