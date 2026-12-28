using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Logging;

using MapControl;
using SeaPower;
using SeapowerUI.ViewModels;
using UnityEngine;

namespace DetectionRings;

/// <summary>
/// Harpoon-style sensor and weapon range rings on Sea Power's tactical map.
/// <para>Lifecycle: the plugin waits for the mission's <see cref="MainGameViewModel"/> (found by polling, so nothing is
/// touched while the game boots), shows the <see cref="Panel"/> (switches + legend) while the map is open, and adds one
/// <see cref="RingLayer"/> - a renderable in the game's own map renderer - to the tactical map. Rings are re-collected
/// every few tenths of a second; the game projects and draws them.</para>
/// <para>One Harmony patch (<see cref="InputGuard"/>) keeps clicks on the panel away from the map; the rings go through the game's public map APIs.</para>
/// </summary>
[BepInPlugin(Guid, Name, Version)]
public sealed class Plugin : BaseUnityPlugin
{
    public const string Guid = "paddytaxi.seapower.detectionrings";
    public const string Name = "DetectionRings";
    public const string Version = "1.8.0";

    internal static ManualLogSource Log;
    private static readonly HashSet<string> Errors = new HashSet<string>();

    private MainGameViewModel game;
    private float nextFind, nextCollect;
    private int settingsVersion = -1;
    private readonly List<RingLayer> layers = new List<RingLayer>();
    private readonly List<Ring> rings = new List<Ring>();
    private readonly Panel panel = new Panel();
    private LabelLayer labels;
    private int lastCount = -1;
    private string lastListed;

    private void Awake()
    {
        Log = Logger;
        Settings.Bind(Config);
        try
        {
            InputGuard.Apply(new HarmonyLib.Harmony(Guid));
        }
        catch (Exception ex)
        {
            ReportError("Panel input guard unavailable", ex);
        }
        Log.LogInfo($"{Name} {Version} loaded. Use the RINGS panel on the map.");
    }

    // The panel draws in Unity's immediate-mode GUI, above the game's UI (see Panel.Draw for input blocking).
    private void OnGUI()
    {
        try
        {
            if (game != null && game.MapVisible)
                panel.Draw();
        }
        catch (Exception ex)
        {
            ReportError("Panel failed", ex);
        }
    }

    private void OnDestroy()
    {
        if (Settings.NeedsSave)
            Config.Save();
        DetachAll();
    }

    private float nextSave;

    private void Update()
    {
        try
        {
            // Settings changed from the panel are written at most every 2 s (and on quit).
            if (Settings.NeedsSave && Time.unscaledTime >= nextSave && !Input.GetMouseButton(0))
            {
                Settings.NeedsSave = false;
                nextSave = Time.unscaledTime + 2f;
                Config.Save();
            }
            Tick();
            try
            {
                if (game != null && game.MapVisible)
                    panel.Tick();
                else
                    panel.Hide();
            }
            catch (Exception ex)
            {
                ReportError("Panel input failed", ex);
            }
        }
        catch (Exception ex)
        {
            ReportError("Update failed", ex);
        }
    }

    private void Tick()
    {
        if (!FollowMission())
            return;

        string toggled = Settings.PollHotkeys();
        if (toggled != null)
            Log.LogInfo(toggled);

        EnsureLayer();

        bool changed = settingsVersion != Settings.Version;
        if (!changed && Time.unscaledTime < nextCollect)
            return;
        settingsVersion = Settings.Version;
        nextCollect = Time.unscaledTime + Settings.UpdateSeconds.Value;

        if (Settings.Enabled.Value)
            RingSource.Collect(game, rings);
        else
            rings.Clear();
        if (rings.Count != lastCount)
        {
            string sel = (game.SelectedObject?.Value as SeapowerUI.IUnit)?.BaseObject?.name ?? "(none)";
            Log.LogDebug($"Rings: {rings.Count} (selected: {sel}, maps: {layers.Count}).");
            lastCount = rings.Count;
        }
        // Each newly selected unit's rings, once, so ranges can be checked against the game from the log.
        string selName = (game.SelectedObject?.Value as SeapowerUI.IUnit)?.BaseObject?.name;
        if (selName != null && selName != lastListed)
        {
            var sb = new System.Text.StringBuilder();
            foreach (Ring r in rings)
            {
                if (r.Primary)
                    sb.Append($"\n  {r.Category,-13} {r.Style,-8} {r.RangeNm,6:0.0} nm  {r.Name}");
            }
            if (sb.Length > 0)
            {
                Log.LogDebug($"Rings of {selName}:{sb}");
                lastListed = selName;
            }
        }
        foreach (RingLayer layer in layers)
            layer.SetRings(rings);
        panel.SetRings(rings);
        try
        {
            labels?.SetRings(rings);
        }
        catch (Exception ex)
        {
            ReportError("Ring labels failed", ex);
        }
    }

    /// <summary>True while a mission is running; finds it, hooks the map once, and lets go when it ends.</summary>
    private bool FollowMission()
    {
        if (game != null && game.Map != null && Globals._playerTaskforce != null)
            return true;
        if (game is object && game == null) // the Unity object went away: mission over
        {
            Log.LogInfo("Mission ended.");
            game = null;
            DetachAll();
        }
        if (Time.unscaledTime < nextFind)
            return false;
        nextFind = Time.unscaledTime + 1f;
        MainGameViewModel found = FindAnyObjectByType<MainGameViewModel>();
        if (found == null || found.Map == null || Globals._playerTaskforce == null)
            return false;
        game = found;
        settingsVersion = -1;
        Log.LogInfo("Mission running.");
        return true;
    }

    /// <summary>One ring renderer in the tactical map's source set (re-made if the game rebuilds the map).</summary>
    private void EnsureLayer()
    {
        SeapowerUI.MapViewModel map = game.Map.DisplayMap;
        MapSourceSet sources = map?.Sources;
        if (sources == null)
            return;
        if (layers.Count == 1 && layers[0].Sources == sources)
            return;
        DetachAll();
        layers.Add(new RingLayer(sources));
        try
        {
            labels = new LabelLayer(map);
        }
        catch (Exception ex)
        {
            ReportError("Ring labels unavailable", ex);
        }
        settingsVersion = -1;
        Log.LogInfo("Ring renderer added to the tactical map.");
    }

    private void DetachAll()
    {
        foreach (RingLayer layer in layers)
        {
            try
            {
                layer.Detach();
            }
            catch (Exception ex)
            {
                ReportError("Detaching failed", ex);
            }
        }
        layers.Clear();
        try
        {
            labels?.Detach();
        }
        catch (Exception ex)
        {
            ReportError("Detaching labels failed", ex);
        }
        labels = null;
        rings.Clear();
    }

    internal static void ReportError(string what, Exception ex)
    {
        if (Errors.Add(what + ex.GetType().FullName + ex.Message))
            Log?.LogError($"{what}: {ex}");
    }
}
