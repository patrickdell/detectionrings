using BepInEx.Configuration;
using UnityEngine;

namespace DetectionRings;

/// <summary>Ring kinds. Each has its own colour, Layers-menu entry (gizmo layer 201 + kind) and config switch.</summary>
internal enum Category
{
    AaWeapon,      // red
    SurfaceWeapon, // orange
    AswWeapon,     // green
    AirRadar,      // white
    SurfaceRadar,  // yellow
    FireControl,   // magenta
    Sonar,         // cyan
    Esm,           // violet
}

internal static class Settings
{
    public const int Kinds = 8;

    /// <summary>Config key, menu label (with its colour, so the menu is the legend) and description per kind.</summary>
    public static readonly (string Key, string Label, string Help)[] KindInfo =
    {
        ("AAWeapons", "AA", "Anti-air weapon ranges (red): max solid, min dashed."),
        ("SurfaceWeapons", "ASuW", "Anti-surface weapon ranges (orange): max solid, min dashed."),
        ("ASWWeapons", "ASW", "Anti-submarine weapon ranges (green): max solid, min dashed."),
        ("AirSearchRadar", "AIR", "Air-search radar range (white, thin)."),
        ("SurfaceSearchRadar", "SURF", "Surface-search radar range (yellow, thin long dashes)."),
        ("FireControlRadar", "FC", "Fire-control radar range (magenta, thin)."),
        ("Sonar", "SONAR", "Sonar range (cyan, thin): active solid, passive dotted."),
        ("ESM", "ESM", "ESM range against the strongest emitter among identified contacts emitting now (violet, dotted). ESM has no fixed range."),
    };

    /// <summary>Ring colours per kind, day (light map) and night (dark map). Shared by the rings and the panel swatches.</summary>
    public static readonly (byte R, byte G, byte B)[] DayRgb =
    {
        (220, 30, 30),   // AA weapons: red
        (245, 125, 0),   // anti-surface weapons: orange
        (20, 165, 55),   // ASW weapons: green
        (255, 255, 255), // air-search radar: white
        (240, 215, 0),   // surface-search radar: yellow
        (215, 0, 190),   // fire-control radar: magenta
        (0, 185, 210),   // sonar: cyan
        (135, 75, 220),  // ESM: violet
    };

    public static readonly (byte R, byte G, byte B)[] NightRgb =
    {
        (255, 70, 70), (255, 150, 40), (60, 220, 100), (235, 235, 235),
        (255, 230, 60), (255, 70, 230), (60, 220, 245), (175, 130, 255),
    };

    public static bool IsWeapon(Category c) => c <= Category.AswWeapon;

    public static ConfigEntry<bool> Enabled;
    public static readonly ConfigEntry<bool>[] Show = new ConfigEntry<bool>[Kinds];
    public static ConfigEntry<bool> AllOwnUnits;
    public static ConfigEntry<bool> IdentifiedContacts;
    public static ConfigEntry<bool> DimOthers;
    public static ConfigEntry<float> OthersOpacity;
    public static ConfigEntry<bool> LongestOnly;
    public static ConfigEntry<bool> CapStations;
    public static ConfigEntry<bool> SamSites;

    /// <summary>Weapon families, filtered independently of the colour (target) kinds.</summary>
    public const int WeaponTypes = 5;
    public static readonly (string Key, string Label, string Help)[] WeaponTypeInfo =
    {
        ("Missiles", "Missiles", "Missile ranges (SAMs, anti-ship and cruise missiles)."),
        ("Guns", "Guns", "Gun and cannon ranges (naval guns, not CIWS)."),
        ("CIWS", "CIWS", "Close-in weapon system ranges."),
        ("TorpedoesASW", "Torp/ASW", "Torpedoes, ASROC, ASW rockets and depth charges."),
        ("OtherWeapons", "Other", "Bombs, rockets and anything else."),
    };
    public static readonly ConfigEntry<bool>[] ShowWeaponType = new ConfigEntry<bool>[WeaponTypes];
    public static ConfigEntry<bool> Labels;
    public static ConfigEntry<float> PanelX, PanelY, PanelScale;
    public static ConfigEntry<bool> PanelCollapsed;
    public static ConfigEntry<bool> RingList;
    public static ConfigEntry<bool> MinRanges;
    public static ConfigEntry<bool> OnlyOperatingSensors;

    public static ConfigEntry<float> Thickness;
    public static ConfigEntry<float> Opacity;
    public static ConfigEntry<float> UpdateSeconds;

    public static ConfigEntry<KeyboardShortcut> ToggleAll;
    public static ConfigEntry<KeyboardShortcut> ToggleOwn;
    public static ConfigEntry<KeyboardShortcut> ToggleContacts;

    /// <summary>Bumped whenever a setting changes, so rings are rebuilt at once.</summary>
    public static int Version;

    /// <summary>A setting changed since the config file was last written.</summary>
    public static bool NeedsSave;

    public static void Bind(ConfigFile cfg)
    {
        Enabled = cfg.Bind("General", "Enabled", true, "Master switch for all rings.");
        AllOwnUnits = cfg.Bind("Units", "AllOwnUnits", false, "Draw rings for every own unit, not just the selected one.");
        IdentifiedContacts = cfg.Bind("Units", "IdentifiedContacts", false, "Draw rings for identified non-friendly contacts (using the game's data for their class, centred on your track).");

        for (int i = 0; i < Kinds; i++)
            Show[i] = cfg.Bind("Rings", KindInfo[i].Key, true, KindInfo[i].Help);

        MinRanges = cfg.Bind("Content", "WeaponMinRanges", true, "Draw weapon minimum-range rings (dashed).");
        OnlyOperatingSensors = cfg.Bind("Content", "OnlyOperatingSensors", false, "Only draw rings for sensors that are switched on.");

        Thickness = cfg.Bind("Look", "Thickness", 1.5f, new ConfigDescription("Line width in pixels.", new AcceptableValueRange<float>(1f, 6f)));
        Opacity = cfg.Bind("Look", "Opacity", 0.9f, new ConfigDescription("Line opacity.", new AcceptableValueRange<float>(0.1f, 1f)));
        DimOthers = cfg.Bind("Look", "DimNonSelectedUnits", true, "Fade the rings of units other than the selected one.");
        OthersOpacity = cfg.Bind("Look", "NonSelectedOpacity", 0.35f, new ConfigDescription("Opacity of non-selected units' rings, relative to the selected unit's, when dimming is on.", new AcceptableValueRange<float>(0.05f, 1f)));
        LongestOnly = cfg.Bind("Content", "LongestOnly", true, "One ring per kind (the longest range) instead of one per weapon/sensor.");
        for (int i = 0; i < WeaponTypes; i++)
            ShowWeaponType[i] = cfg.Bind("WeaponTypes", WeaponTypeInfo[i].Key, true, WeaponTypeInfo[i].Help);
        CapStations = cfg.Bind("Content", "CapStations", true, "Aircraft on CAP: AA weapon and air radar rings around their CAP station (when the aircraft or the unit it guards is selected, or with Own/All units).");
        SamSites = cfg.Bind("Content", "SamSites", true, "AA rings of every identified enemy SAM site, whatever the unit scope.");
        Labels = cfg.Bind("Content", "Labels", true, "Name and range at the top of each of the selected unit's rings.");
        PanelX = cfg.Bind("Panel", "X", 0.30f, "Panel position, fraction of screen width (drag the panel to move it).");
        PanelY = cfg.Bind("Panel", "Y", 0.06f, "Panel position, fraction of screen height.");
        PanelScale = cfg.Bind("Panel", "Scale", 1f, new ConfigDescription("Panel size multiplier (on top of automatic scaling to screen height).", new AcceptableValueRange<float>(0.6f, 2.5f)));
        PanelCollapsed = cfg.Bind("Panel", "Collapsed", false, "Panel folded down to its RINGS button.");
        RingList = cfg.Bind("Panel", "RingList", false, "Show the selected unit's rings as a list (name and range) under the panel.");
        UpdateSeconds = cfg.Bind("Look", "UpdateSeconds", 0.25f, new ConfigDescription("How often rings follow moving units.", new AcceptableValueRange<float>(0.05f, 5f)));

        ToggleAll = cfg.Bind("Hotkeys", "ToggleAll", new KeyboardShortcut(KeyCode.F5, KeyCode.LeftControl, KeyCode.LeftShift), "Optional: toggle all rings (the map's Layers menu has a switch per ring kind).");
        ToggleOwn = cfg.Bind("Hotkeys", "ToggleAllOwnUnits", new KeyboardShortcut(KeyCode.F6, KeyCode.LeftControl, KeyCode.LeftShift), "Optional: toggle rings for all own units.");
        ToggleContacts = cfg.Bind("Hotkeys", "ToggleIdentifiedContacts", new KeyboardShortcut(KeyCode.F7, KeyCode.LeftControl, KeyCode.LeftShift), "Optional: toggle rings for identified contacts.");

        // Saved in batches (Plugin.Update), not on every change: the panel's slider and drag would write the file every frame.
        cfg.SaveOnConfigSet = false;
        cfg.SettingChanged += (_, e) =>
        {
            NeedsSave = true;
            if (e.ChangedSetting != PanelX && e.ChangedSetting != PanelY)
                Version++;
        };
    }

    public static bool Shows(Category c) => Show[(int)c].Value;

    /// <summary>Handles the hotkeys; returns a short message when something toggled.</summary>
    public static string PollHotkeys()
    {
        if (ToggleAll.Value.IsDown())
            return Flip(Enabled, "Detection rings");
        if (ToggleOwn.Value.IsDown())
            return Flip(AllOwnUnits, "All own units");
        if (ToggleContacts.Value.IsDown())
            return Flip(IdentifiedContacts, "Identified contacts");
        return null;
    }

    private static string Flip(ConfigEntry<bool> e, string what)
    {
        e.Value = !e.Value;
        return $"{what}: {(e.Value ? "on" : "off")}";
    }
}
