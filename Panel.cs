using System.Collections.Generic;
using UnityEngine;

namespace DetectionRings;

/// <summary>
/// The RINGS panel: one colour-chip button per ring kind (it doubles as the legend), weapon types, unit scope
/// (Selected / Own / All), Longest only, Labels, Dim others and an opacity slider. Collapses to a single RINGS button,
/// drags anywhere, remembers its place.
/// <para><b>Input does not use Unity's GUI events.</b> The game's NoesisGUI view also handles those events, and mid-mission
/// the panel's IMGUI buttons stopped getting them (the panel "froze"). Instead <see cref="Tick"/> polls the mouse every
/// frame (<see cref="Input"/>) and hit-tests the panel's own layout; <see cref="Draw"/> only paints. Both run the same
/// <see cref="Build"/>, so what is drawn is exactly what is clickable. <see cref="InputGuard"/> keeps those clicks from
/// also reaching the map.</para>
/// </summary>
internal sealed class Panel
{
    private const float Width = 668f, Height = 108f, CollapsedW = 86f, TitleH = 20f;

    private GUIStyle rangeStyle;
    private GUIStyle title, label, labelOff, small, btn, btnHot, btnOn, btnOnHot, chipOff, chipOffHot, chipOnS, chipOnHot, tip;
    private Texture2D white, bg, border;

    private Rect rect;              // panel, in panel units (screen pixels / scale), top-left origin
    private bool placed;
    private float scale = 1f;

    private bool drawing;           // Build is painting (Draw) rather than hit-testing (Tick)
    private Vector2 mouse;          // mouse, panel-local units
    private bool press;             // the left button went down this frame, over the panel
    private bool used;              // a control took this press
    private string hoverTip = "";
    private string shownTip = "";

    private enum Drag { None, Panel, Slider }
    private Drag drag;
    private Vector2 dragOffset;
    private Rect sliderRect;

    private readonly List<Ring> list = new List<Ring>();
    private const float ListRowH = 16f, ListColW = 328f;

    /// <summary>The selected unit's rings for the LIST table (shown kinds only, longest first per kind).</summary>
    public void SetRings(List<Ring> rings)
    {
        list.Clear();
        foreach (Ring r in rings)
        {
            if (r.Primary && Settings.Shows(r.Category))
                list.Add(r);
        }
        list.Sort((a, b) => a.Category != b.Category ? a.Category.CompareTo(b.Category) : b.RadiusUnity.CompareTo(a.RadiusUnity));
    }

    private float ListHeight => !Settings.RingList.Value ? 0f : 6f + Mathf.Max(1, (list.Count + 1) / 2) * ListRowH;

    private static Rect screenRect;  // last drawn, screen pixels top-left origin (for InputGuard)
    private static bool shown;

    /// <summary>Called from Update while the map is open: reads the mouse and acts on clicks/drags.</summary>
    public void Tick()
    {
        shown = true;
        Layout();
        Vector3 mp = Input.mousePosition;
        Vector2 g = new Vector2(mp.x / scale, (Screen.height - mp.y) / scale);
        mouse = g - rect.position;
        bool over = rect.Contains(g);

        bool down = Input.GetMouseButton(0);
        if (!down && drag != Drag.None)
        {
            if (drag == Drag.Panel)
                SavePosition();
            drag = Drag.None;
        }
        if (drag == Drag.Panel)
        {
            rect.position = g - dragOffset;
            Clamp();
        }
        else if (drag == Drag.Slider)
        {
            SetOpacityFrom(mouse.x);
        }

        press = over && Input.GetMouseButtonDown(0);
        used = false;
        hoverTip = "";
        drawing = false;
        if (over)
            Build();
        if (press && !used)
        {
            drag = Drag.Panel;       // pressed on an empty part: move the panel
            dragOffset = g - rect.position;
        }
        shownTip = over ? hoverTip : "";
        UpdateScreenRect();
    }

    /// <summary>Called when the map is closed (or no mission): the panel is gone, so InputGuard lets everything through.</summary>
    public void Hide()
    {
        shown = false;
        drag = Drag.None;
    }

    /// <summary>Called from OnGUI: paints the panel. Never reads GUI events.</summary>
    public void Draw()
    {
        if (Event.current.type != EventType.Repaint)
            return;
        EnsureStyles();
        Layout();
        Matrix4x4 old = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

        GUI.DrawTexture(new Rect(rect.x - 1f, rect.y - 1f, rect.width + 2f, rect.height + 2f), border);
        GUI.DrawTexture(rect, bg);
        GUI.BeginGroup(rect);
        drawing = true;
        Build();
        drawing = false;
        GUI.EndGroup();

        if (!string.IsNullOrEmpty(shownTip) && !Settings.PanelCollapsed.Value)
        {
            Vector2 size = tip.CalcSize(new GUIContent(shownTip));
            float sw = Screen.width / scale;
            GUI.Label(new Rect(rect.x, rect.yMax + 3f, Mathf.Min(size.x, sw - rect.x), size.y), shownTip, tip);
        }
        GUI.matrix = old;
    }

    /// <summary>Is this mouse position (Input.mousePosition: pixels, bottom-left origin) over the panel?</summary>
    public static bool ContainsScreenPoint(Vector3 m) =>
        shown && screenRect.Contains(new Vector2(m.x, Screen.height - m.y));

    // ---- layout -------------------------------------------------------------------------------------------------

    private void Layout()
    {
        scale = Mathf.Max(0.5f, Screen.height / 1080f * Settings.PanelScale.Value);
        float sw = Screen.width / scale, sh = Screen.height / scale;
        bool collapsed = Settings.PanelCollapsed.Value;
        if (!placed)
        {
            rect = new Rect(Settings.PanelX.Value * sw, Settings.PanelY.Value * sh, 0f, 0f);
            placed = true;
        }
        rect.width = collapsed ? CollapsedW : Width;
        rect.height = collapsed ? TitleH + 6f : Height + ListHeight;
        Clamp();
    }

    private void Clamp()
    {
        float sw = Screen.width / scale, sh = Screen.height / scale;
        rect.x = Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, sw - rect.width));
        rect.y = Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, sh - rect.height));
    }

    private void UpdateScreenRect() =>
        screenRect = new Rect(rect.x * scale - 4f, rect.y * scale - 4f, rect.width * scale + 8f, rect.height * scale + 8f);

    private void SavePosition()
    {
        float sw = Screen.width / scale, sh = Screen.height / scale;
        float fx = rect.x / sw, fy = rect.y / sh;
        if (Mathf.Abs(fx - Settings.PanelX.Value) > 0.0005f) Settings.PanelX.Value = fx;
        if (Mathf.Abs(fy - Settings.PanelY.Value) > 0.0005f) Settings.PanelY.Value = fy;
    }

    // The whole panel, in panel-local coordinates. Run once to paint (drawing) and once per frame to hit-test.
    private void Build()
    {
        bool collapsed = Settings.PanelCollapsed.Value;
        float w = collapsed ? CollapsedW : Width;

        Text(new Rect(8f, 1f, 60f, TitleH), "RINGS", title);
        if (Button(new Rect(w - 22f, 2f, 18f, TitleH - 2f), collapsed ? "+" : "–", collapsed ? "Open the panel" : "Fold the panel", false))
            Settings.PanelCollapsed.Value = !collapsed;
        if (collapsed)
        {
            if (!Settings.Enabled.Value)
                Text(new Rect(52f, 1f, 30f, TitleH), "off", small);
            return;
        }
        bool enabled = Settings.Enabled.Value;
        if (Button(new Rect(w - 64f, 2f, 38f, TitleH - 2f), enabled ? "ON" : "OFF", "All rings on/off", enabled))
            Settings.Enabled.Value = !enabled;
        bool listOn = Settings.RingList.Value;
        if (Button(new Rect(w - 112f, 2f, 44f, TitleH - 2f), "LIST", "Table of the selected unit's rings: name and range.", listOn))
            Settings.RingList.Value = !listOn;

        // Row 1: one chip per ring kind - colour swatch + name. Click to show/hide that kind.
        float x = 6f, y = TitleH + 4f, cw = 80f, chh = 24f;
        for (int k = 0; k < Settings.Kinds; k++)
        {
            bool on = Settings.Show[k].Value;
            var r = new Rect(x + k * (cw + 2f), y, cw, chh);
            if (Chip(r, k, on, Settings.KindInfo[k].Label, Settings.KindInfo[k].Help))
                Settings.Show[k].Value = !on;
        }

        // Row 2: weapon types - which weapons get rings, whatever their target (colour).
        y += chh + 4f;
        Text(new Rect(x, y, 56f, 22f), "Weapons", small, "Which weapon types get rings. Works with the colour buttons, e.g. AA + Guns = AA gun ranges only.");
        for (int i = 0; i < Settings.WeaponTypes; i++)
            Toggle(new Rect(x + 56f + i * 76f, y, 74f, 22f), Settings.ShowWeaponType[i], Settings.WeaponTypeInfo[i].Label, Settings.WeaponTypeInfo[i].Help);
        float xw = x + 56f + Settings.WeaponTypes * 76f + 6f;
        Toggle(new Rect(xw + 100f, y, 56f, 22f), Settings.CapStations, "CAP", "Aircraft on CAP: AA weapon and air radar rings around their CAP station (select the aircraft or the ship it guards).");
        Toggle(new Rect(xw + 160f, y, 56f, 22f), Settings.SamSites, "SAM", "AA rings of every identified enemy SAM site, whatever the unit scope.");
        Toggle(new Rect(xw, y, 96f, 22f), Settings.MinRanges, "Min ranges", "Weapon minimum ranges (thin dashed ring): targets closer than this cannot be engaged by that weapon.");

        // Row 3: unit scope, longest only, labels, dim others, opacity.
        y += 22f + 4f;
        Text(new Rect(x, y, 40f, 22f), "Units", small);
        int scope = !Settings.AllOwnUnits.Value ? 0 : (Settings.IdentifiedContacts.Value ? 2 : 1);
        string[] names = { "Selected", "Own", "All" };
        string[] tips =
        {
            "Rings for the selected unit only.",
            "Rings for every own unit.",
            "Rings for every own unit and every identified contact.",
        };
        for (int i = 0; i < 3; i++)
        {
            if (Button(new Rect(x + 40f + i * 66f, y, 64f, 22f), names[i], tips[i], scope == i) && scope != i)
            {
                Settings.AllOwnUnits.Value = i >= 1;
                Settings.IdentifiedContacts.Value = i == 2;
            }
        }
        float x2 = x + 40f + 3 * 66f + 10f;
        Toggle(new Rect(x2, y, 100f, 22f), Settings.LongestOnly, "Longest only", "Longest ring per kind and weapon type (guns, missiles, torpedoes each keep one). Off: a ring for every weapon and sensor.");
        Toggle(new Rect(x2 + 102f, y, 66f, 22f), Settings.Labels, "Labels", "Name and range at the top of each of the selected unit's rings.");
        Toggle(new Rect(x2 + 170f, y, 90f, 22f), Settings.DimOthers, "Dim others", "Fade the rings of units other than the selected one.");
        float x3 = x2 + 170f + 92f + 6f;
        Text(new Rect(x3, y, 56f, 22f), "Opacity", small, "How strong all rings are.");
        Slider(new Rect(x3 + 54f, y + 3f, Width - (x3 + 54f) - 10f, 16f));

        if (Settings.RingList.Value && drawing)
            DrawList(Height - 2f);
    }

    private void DrawList(float top)
    {
        Color prev = GUI.color;
        GUI.color = new Color(0.35f, 0.4f, 0.47f, 0.6f);
        GUI.DrawTexture(new Rect(6f, top, Width - 12f, 1f), white);
        GUI.color = prev;
        if (list.Count == 0)
        {
            GUI.Label(new Rect(10f, top + 3f, Width - 20f, ListRowH), "Select a unit to list its rings.", small);
            return;
        }
        int rows = (list.Count + 1) / 2;
        for (int i = 0; i < list.Count; i++)
        {
            Ring r = list[i];
            float x = 8f + (i / rows) * (ListColW + 4f), y = top + 4f + (i % rows) * ListRowH;
            var (cr, cg, cb) = Settings.DayRgb[(int)r.Category];
            GUI.color = new Color32(cr, cg, cb, 255);
            float bar = Settings.IsWeapon(r.Category) ? 4f : 2f;
            if (r.Style == Style.Solid)
            {
                GUI.DrawTexture(new Rect(x, y + ListRowH / 2f - bar / 2f, 16f, bar), white);
            }
            else
            {
                float dash = r.Style == Style.Dotted ? 2f : r.Style == Style.LongDash ? 7f : 4f;
                for (float dx = 0f; dx < 16f; dx += dash + 2f)
                    GUI.DrawTexture(new Rect(x + dx, y + ListRowH / 2f - bar / 2f, Mathf.Min(dash, 16f - dx), bar), white);
            }
            GUI.color = prev;
            GUI.Label(new Rect(x + 22f, y, ListColW - 90f, ListRowH), r.Name, small);
            GUI.Label(new Rect(x + ListColW - 66f, y, 62f, ListRowH), $"{r.RangeNm:0.#} nm", rangeStyle);
        }
    }

    // ---- controls: paint when drawing, otherwise report hover/press -------------------------------------------

    private bool Hit(Rect r, string help)
    {
        if (!r.Contains(mouse))
            return false;
        if (!string.IsNullOrEmpty(help))
            hoverTip = help;
        if (drawing || !press || used)
            return false;
        used = true;
        return true;
    }

    private bool Hover(Rect r) => drag == Drag.None && r.Contains(mouse);

    private void Text(Rect r, string text, GUIStyle style, string help = null)
    {
        if (drawing)
            GUI.Label(r, text, style);
        else if (help != null && r.Contains(mouse))
            hoverTip = help;
    }

    private bool Button(Rect r, string text, string help, bool on)
    {
        if (drawing)
        {
            bool hot = Hover(r);
            GUI.Label(r, text, on ? (hot ? btnOnHot : btnOn) : (hot ? btnHot : btn));
            return false;
        }
        return Hit(r, help);
    }

    private void Toggle(Rect r, BepInEx.Configuration.ConfigEntry<bool> entry, string text, string help)
    {
        bool on = entry.Value;
        if (Button(r, (on ? "■ " : "□ ") + text, help, on))
            entry.Value = !on;
    }

    private bool Chip(Rect r, int k, bool on, string text, string help)
    {
        if (!drawing)
            return Hit(r, help);
        bool hot = Hover(r);
        GUI.Label(r, GUIContent.none, on ? (hot ? chipOnHot : chipOnS) : (hot ? chipOffHot : chipOff));
        var (cr, cg, cb) = Settings.DayRgb[k];
        Color c = new Color32(cr, cg, cb, 255);
        if (!on) c.a = 0.25f;
        Color prev = GUI.color;
        GUI.color = c;
        // Weapons show a thick bar, sensors a thin one - as on the map.
        float bar = Settings.IsWeapon((Category)k) ? 4f : 2f;
        GUI.DrawTexture(new Rect(r.x + 6f, r.y + r.height / 2f - bar / 2f, 16f, bar), white);
        GUI.color = prev;
        GUI.Label(new Rect(r.x + 26f, r.y, r.width - 28f, r.height), text, on ? label : labelOff);
        return false;
    }

    private void Slider(Rect r)
    {
        sliderRect = r;
        float t = Mathf.InverseLerp(0.1f, 1f, Settings.Opacity.Value);
        if (drawing)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.3f, 0.33f, 0.38f, 1f);
            GUI.DrawTexture(new Rect(r.x, r.y + r.height / 2f - 2f, r.width, 4f), white);
            GUI.color = new Color(0.2f, 0.42f, 0.62f, 1f);
            GUI.DrawTexture(new Rect(r.x, r.y + r.height / 2f - 2f, r.width * t, 4f), white);
            GUI.color = Hover(r) || drag == Drag.Slider ? Color.white : new Color(0.85f, 0.88f, 0.92f, 1f);
            GUI.DrawTexture(new Rect(r.x + r.width * t - 4f, r.y, 8f, r.height), white);
            GUI.color = prev;
            return;
        }
        if (Hit(r, "How strong all rings are."))
        {
            drag = Drag.Slider;
            SetOpacityFrom(mouse.x);
        }
    }

    private void SetOpacityFrom(float localX)
    {
        float t = Mathf.Clamp01((localX - sliderRect.x) / Mathf.Max(1f, sliderRect.width));
        float v = Mathf.Round(Mathf.Lerp(0.1f, 1f, t) * 100f) / 100f;
        if (Mathf.Abs(v - Settings.Opacity.Value) > 0.005f)
            Settings.Opacity.Value = v;
    }

    // ---- styles -------------------------------------------------------------------------------------------------

    private void EnsureStyles()
    {
        if (title != null && white != null)
            return;
        white = Tex(Color.white);
        bg = Tex(new Color(0.07f, 0.09f, 0.12f, 0.9f));
        border = Tex(new Color(0.35f, 0.4f, 0.47f, 0.9f));
        Color dim = new Color(0.16f, 0.18f, 0.22f, 0.95f), dimHot = new Color(0.24f, 0.27f, 0.32f, 0.95f);
        Color blue = new Color(0.20f, 0.42f, 0.62f, 0.95f), blueHot = new Color(0.27f, 0.52f, 0.74f, 0.95f);
        Color chipOnC = new Color(0.25f, 0.28f, 0.34f, 0.95f), chipOnHotC = new Color(0.31f, 0.35f, 0.42f, 0.95f);

        title = new GUIStyle { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.85f, 0.9f, 0.95f) } };
        small = new GUIStyle { fontSize = 11, alignment = TextAnchor.MiddleLeft, normal = { textColor = new Color(0.7f, 0.75f, 0.8f) } };
        label = new GUIStyle { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, normal = { textColor = Color.white } };
        labelOff = new GUIStyle(label) { fontStyle = FontStyle.Normal, normal = { textColor = new Color(0.5f, 0.52f, 0.56f) } };
        btn = Box(dim, new Color(0.75f, 0.78f, 0.82f));
        btnHot = Box(dimHot, Color.white);
        btnOn = Box(blue, Color.white);
        btnOnHot = Box(blueHot, Color.white);
        chipOff = Box(dim, Color.white);
        chipOffHot = Box(dimHot, Color.white);
        chipOnS = Box(chipOnC, Color.white);
        chipOnHot = Box(chipOnHotC, Color.white);
        rangeStyle = new GUIStyle(small) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.9f, 0.92f, 0.95f) } };
        tip = new GUIStyle { fontSize = 11, wordWrap = false, padding = new RectOffset(6, 6, 3, 3), normal = { background = Tex(new Color(0.05f, 0.06f, 0.08f, 0.94f)), textColor = new Color(0.88f, 0.9f, 0.94f) } };
    }

    private static GUIStyle Box(Color background, Color text) => new GUIStyle
    {
        fontSize = 11,
        alignment = TextAnchor.MiddleCenter,
        normal = { background = Tex(background), textColor = text },
    };

    private static Texture2D Tex(Color c)
    {
        var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
