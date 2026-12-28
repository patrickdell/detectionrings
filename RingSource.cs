using System;
using System.Collections.Generic;
using SeaPower;
using SeapowerUI;
using SeapowerUI.ViewModels;

namespace DetectionRings;

internal enum Style
{
    Solid,  // sensor max range / weapon max range / active sonar
    Dashed, // weapon min range
    Dotted, // passive sonar, ESM
    LongDash, // surface-search radar (sets it apart from the game's own gold contact ellipses)
}

/// <summary>One ring: a centre unit, a radius in the game's world units (Unity units), a category and a line style.</summary>
internal readonly struct Ring
{
    public readonly ObjectBase Unit;
    /// <summary>For a contact: the player's track of it, whose estimated position centres the ring (never the true one).</summary>
    public readonly Vehicle Track;
    public readonly float RadiusUnity;
    public readonly Category Category;
    public readonly Style Style;
    /// <summary>The selected unit's ring (full strength); the others can be dimmed.</summary>
    public readonly bool Primary;
    /// <summary>What the ring is - the weapon or sensor's display name - for its map label.</summary>
    public readonly string Name;
    /// <summary>Weapons: the ammunition type (gun, missile, torpedo...), so "Longest only" keeps one ring per type. Sensors: -1.</summary>
    public readonly int Group;
    /// <summary>Drawn around a fixed point (an aircraft's CAP station) instead of the unit.</summary>
    public readonly bool HasAt;
    public readonly GeoPosition At;

    public Ring(ObjectBase unit, Vehicle track, float radiusUnity, Category category, Style style, string name, bool primary = false, int group = -1)
        : this(unit, track, radiusUnity, category, style, name, primary, group, false, default)
    {
    }

    private Ring(ObjectBase unit, Vehicle track, float radiusUnity, Category category, Style style, string name, bool primary, int group, bool hasAt, GeoPosition at)
    {
        HasAt = hasAt;
        At = at;
        Unit = unit;
        Track = track;
        RadiusUnity = radiusUnity;
        Category = category;
        Style = style;
        Name = name;
        Primary = primary;
        Group = group;
    }

    public Ring AsPrimary(bool primary) => new Ring(Unit, Track, RadiusUnity, Category, Style, Name, primary, Group, HasAt, At);

    public Ring AtStation(GeoPosition at, string suffix) => new Ring(Unit, Track, RadiusUnity, Category, Style, Name + suffix, Primary, Group, true, at);

    public float RangeNm => RadiusUnity / Constants.MILES_TO_UNITY;

    public GeoPosition Centre => HasAt ? At : Track != null ? Track.Position.Value : Unit.Position.Value;
}

/// <summary>
/// Reads ring radii from the game's own data, never from hard-coded tables:
/// <list type="bullet">
/// <item>Radar: <c>SensorSystemRadar._radar._rp._maxRange</c> (the ini MaxRange, already in Unity units), classed by
/// <c>RadarParameters._role</c>; <c>FireControlRadar</c> instances are fire control.</item>
/// <item>Sonar: <c>SonarParameters._activeRangeInKm</c> / <c>_passiveRangeInKm</c>.</item>
/// <item>ESM: <c>SensorSystemESM.GetRange(target)</c>, the game's own radar-equation range against each emitting contact.</item>
/// <item>Weapons: <c>AmmunitionParameters._launchRangesInUnity</c> (x = min, y = max) - the value the game's own firing-arc
/// overlay uses - plus <c>_maxAARangeInUnity</c> for guns with an AA range; classed by <c>_targetType</c> / <c>_secondaryTargetType</c>.</item>
/// </list>
/// </summary>
internal static class RingSource
{
    private static readonly HashSet<string> Reported = new HashSet<string>();

    public static void Collect(MainGameViewModel game, List<Ring> into)
    {
        into.Clear();
        var units = new List<(ObjectBase unit, Vehicle track)>();
        var seen = new HashSet<ObjectBase>();

        // Identified non-player contacts on the player's plotting table (what the map shows, formations included).
        // Identified = the player knows the class, so its sensors and weapons are known. Also the emitters for own ESM rings.
        var contacts = new List<ObjectBase>();
        var tracks = new Dictionary<ObjectBase, Vehicle>();
        var known = game.Map?.MapKnownUnits?.AllUnits;
        if (known != null)
        {
            foreach (MapUnitViewModel muvm in known)
            {
                Vehicle v = muvm?.Unit;
                ObjectBase o = v?.BaseObject;
                if (Usable(o) && !o.IsPlayerObject && v.Identified.Value && !tracks.ContainsKey(o))
                {
                    contacts.Add(o);
                    tracks[o] = v;
                }
            }
        }

        // The selected unit: own units always; a contact only once identified, at its track's position.
        ObjectBase selected = null;
        if (game.SelectedObject?.Value is IUnit sel && Usable(sel.BaseObject))
        {
            ObjectBase o = sel.BaseObject;
            selected = o;
            if (o.IsPlayerObject)
                Add(units, seen, o, null);
            else if (tracks.TryGetValue(o, out Vehicle v))
                Add(units, seen, o, v);
        }

        var own = new List<ObjectBase>();
        if (Singleton<ObjectsManager>.InstanceExists())
        {
            foreach (ObjectBase o in Singleton<ObjectsManager>.Instance._listOfAllUnits)
            {
                if (Usable(o) && o.IsPlayerObject)
                    own.Add(o);
            }
        }

        if (Settings.AllOwnUnits.Value)
            foreach (ObjectBase o in own)
                Add(units, seen, o, null);
        if (Settings.IdentifiedContacts.Value)
            foreach (ObjectBase o in contacts)
                Add(units, seen, o, tracks[o]);

        // Identified SAM sites: their AA rings always, whatever the unit scope (the threat picture, as in Harpoon).
        var samOnly = new HashSet<ObjectBase>();
        if (Settings.SamSites.Value)
        {
            foreach (ObjectBase o in contacts)
            {
                if (o is LandUnit && !seen.Contains(o) && HasAaMissile(o))
                {
                    Add(units, seen, o, tracks[o]);
                    samOnly.Add(o);
                }
            }
        }

        int before;
        foreach ((ObjectBase u, Vehicle track) in units)
        {
            before = into.Count;
            try
            {
                AddSensors(u, track, u.IsPlayerObject ? contacts : own, into);
                AddWeapons(u, track, into);
                if (samOnly.Contains(u))
                    into.RemoveAll(r => r.Unit == u && r.Category != Category.AaWeapon);
                if (u == selected)
                {
                    for (int i = before; i < into.Count; i++)
                        into[i] = into[i].AsPrimary(true);
                }
            }
            catch (Exception ex)
            {
                into.RemoveRange(before, into.Count - before);
                ReportOnce(u, ex);
            }
        }
        if (Settings.CapStations.Value)
            AddCapStations(own, selected, into);
        if (Settings.LongestOnly.Value)
            KeepLongest(into);
        Dedupe(into);
    }

    /// <summary>
    /// Own aircraft flying CAP: their AA weapon and air-search radar rings around the CAP station (the point the game
    /// holds them on, relative to the group's leader) - the area that CAP covers. Shown when the aircraft or the unit it
    /// guards is selected, or for all with Own/All units.
    /// </summary>
    private static void AddCapStations(List<ObjectBase> own, ObjectBase selected, List<Ring> into)
    {
        var tmp = new List<Ring>();
        foreach (ObjectBase o in own)
        {
            try
            {
                if (!o.IsAirUnit || !o.FollowingFormation)
                    continue;
                Station st = o.FormationStation;
                if (st == null || st.Role != StationRole.CAP)
                    continue;
                ObjectBase leader = o.Formation?.LeaderStation?.UnitObject;
                if (leader == null || leader == o)
                    continue;
                bool primary = o == selected || leader == selected;
                if (!primary && !Settings.AllOwnUnits.Value)
                    continue;
                GeoPosition at = st.GeoPosition;
                tmp.Clear();
                AddSensors(o, null, new List<ObjectBase>(), tmp);
                AddWeapons(o, null, tmp);
                foreach (Ring r in tmp)
                {
                    if (r.Category == Category.AaWeapon || r.Category == Category.AirRadar)
                        into.Add(r.AsPrimary(primary).AtStation(at, " (CAP)"));
                }
            }
            catch (Exception ex)
            {
                ReportOnce(o, ex);
            }
        }
    }

    private static bool HasAaMissile(ObjectBase o)
    {
        foreach (KeyValuePair<string, Ammunition> kv in o.AmmunitionNameToAmmunitionDictionary)
        {
            AmmunitionParameters ap = kv.Value?._ap;
            if (ap == null || ap._type != Ammunition.Type.Missile)
                continue;
            if (ap._targetType != Ammunition.Target.AAW && !(ap._hasSecondaryTargetType && ap._secondaryTargetType == Ammunition.Target.AAW))
                continue;
            List<WeaponSystem> launchers = o.GetWeaponSystemsForAmmunition(kv.Key, copyList: false);
            if (launchers != null && launchers.Count > 0)
                return true;
        }
        return false;
    }

    private static bool Usable(ObjectBase o) => o != null && o && o._obp != null && !o.IsDestroyed;

    private static void Add(List<(ObjectBase, Vehicle)> units, HashSet<ObjectBase> seen, ObjectBase o, Vehicle track)
    {
        if (Usable(o) && seen.Add(o))
            units.Add((o, track));
    }

    private static void AddSensors(ObjectBase u, Vehicle t, List<ObjectBase> emitters, List<Ring> into)
    {
        bool onlyOn = Settings.OnlyOperatingSensors.Value;
        float esmRange = 0f;
        foreach (SensorSystem s in u._obp._sensorSystems)
        {
            if (s == null || (onlyOn && !s.IsOn.Value))
                continue;
            switch (s)
            {
                case SensorSystemRadar radar when radar._radar?._rp != null:
                {
                    RadarParameters rp = radar._radar._rp;
                    if (rp._maxRange <= 0f)
                        break;
                    string name = SensorName(s);
                    if (radar._radar is FireControlRadar || u._obp._targetingRadarSystems.Contains(radar))
                    {
                        into.Add(new Ring(u, t, rp._maxRange, Category.FireControl, Style.Solid, name));
                        break;
                    }
                    bool air = u._obp._airSearchRadars.Contains(radar) || (!u._obp._surfaceSearchRadars.Contains(radar) && rp._role != RadarParameters.Role.Surface);
                    bool surf = u._obp._surfaceSearchRadars.Contains(radar) || (!u._obp._airSearchRadars.Contains(radar) && rp._role != RadarParameters.Role.Air);
                    // Air search: the radar's instrumented range (aircraft fly above the horizon).
                    if (air)
                        into.Add(new Ring(u, t, rp._maxRange, Category.AirRadar, Style.Solid, name));
                    // Surface search: ships below the radar horizon are not seen, whatever the radar's range - the game
                    // checks the horizon from this antenna's height. Ring at the horizon against a typical ship.
                    if (surf)
                    {
                        float horizon = HorizonVsShip(radar);
                        bool limited = horizon > 0f && horizon < rp._maxRange;
                        into.Add(new Ring(u, t, limited ? horizon : rp._maxRange, Category.SurfaceRadar, Style.LongDash, limited ? name + " (horizon)" : name));
                    }
                    break;
                }
                case SensorSystemSonar sonar when sonar._sonar?._sp != null:
                {
                    SonarParameters sp = sonar._sonar._sp;
                    string name = SensorName(s);
                    if (sp._activeRangeInKm > 0f)
                        into.Add(new Ring(u, t, KmToUnity(sp._activeRangeInKm), Category.Sonar, Style.Solid, name + " active"));
                    if (sp._passiveRangeInKm > 0f)
                        into.Add(new Ring(u, t, KmToUnity(sp._passiveRangeInKm), Category.Sonar, Style.Dotted, name + " passive"));
                    break;
                }
                case SensorSystemESM esm when Settings.Shows(Category.Esm):
                    foreach (ObjectBase e in emitters)
                    {
                        if (e?._obp == null)
                            continue;
                        float d = esm.GetRange(e).Distance;
                        if (d > 0f && !float.IsInfinity(d) && !float.IsNaN(d))
                            esmRange = Math.Max(esmRange, d);
                    }
                    break;
            }
        }
        if (esmRange > 0f)
            into.Add(new Ring(u, t, esmRange, Category.Esm, Style.Dotted, "ESM"));
    }

    /// <summary>Height of the target used for the surface-radar horizon: a typical ship's radar return, 10 m.</summary>
    private const float ShipTargetHeightUnity = 10f * Constants.METER_TO_UNITY;

    private static float HorizonVsShip(SensorSystemRadar radar)
    {
        try
        {
            return RadarCalculator.getRadarHorizon(radar.SensorPosition.y, ShipTargetHeightUnity);
        }
        catch (Exception ex)
        {
            Plugin.ReportError("Radar horizon failed", ex);
            return -1f;
        }
    }

    private static string SensorName(SensorSystem s)
    {
        string n = s.DisplayName?.Value;
        return string.IsNullOrWhiteSpace(n) ? s._systemName : n;
    }

    private static string WeaponName(AmmunitionParameters ap) =>
        !string.IsNullOrWhiteSpace(ap._nativeDisplayedName) ? ap._nativeDisplayedName
        : !string.IsNullOrWhiteSpace(ap._natoDisplayedName) ? ap._natoDisplayedName
        : ap._ammunitionFileName;

    private static readonly HashSet<string> Dumped = new HashSet<string>();

    private static void AddWeapons(ObjectBase u, Vehicle t, List<Ring> into)
    {
        // Once per unit class: what the game lists and what became a ring (for checking a missing ring in the log).
        System.Text.StringBuilder dump = Dumped.Add(u.name) ? new System.Text.StringBuilder() : null;
        foreach (KeyValuePair<string, Ammunition> kv in u.AmmunitionNameToAmmunitionDictionary)
        {
            AmmunitionParameters ap = kv.Value?._ap;
            List<WeaponSystem> launchers = ap == null ? null : u.GetWeaponSystemsForAmmunition(kv.Key, copyList: false);
            dump?.Append($"\n  {kv.Key}: type={ap?._type} target={ap?._targetType}/{(ap != null && ap._hasSecondaryTargetType ? ap._secondaryTargetType.ToString() : "-")} "
                         + $"range={(ap != null ? ap._launchRangesInUnity.x / Constants.MILES_TO_UNITY : 0f):0.#}-{(ap != null ? ap._launchRangesInUnity.y / Constants.MILES_TO_UNITY : 0f):0.#} nm "
                         + $"aa={(ap != null && ap._maxAARangeInUnity > 0f ? ap._maxAARangeInUnity / Constants.MILES_TO_UNITY : 0f):0.#} nm launchers={launchers?.Count ?? 0}");
            if (ap == null || !IsWeapon(ap._type) || ap._subType is Ammunition.Type.Fueltank or Ammunition.Type.Sonobuoy or Ammunition.Type.MOSS or Ammunition.Type.Paratrooper)
                continue;
            // Only ammunition with something on this unit that can fire it (not stores carried for others).
            if (launchers == null || launchers.Count == 0)
                continue;
            int type = WeaponTypeOf(ap._type, launchers);
            if (!Settings.ShowWeaponType[type].Value)
                continue;
            float max = EffectiveMaxRange(u, kv.Key, ap), min = ap._launchRangesInUnity.x;
            AddWeapon(u, t, ap, ap._targetType, max, min, type, into);
            if (ap._hasSecondaryTargetType && ap._secondaryTargetType != ap._targetType)
                AddWeapon(u, t, ap, ap._secondaryTargetType, max, min, type, into);
        }
        if (dump != null)
            Plugin.Log.LogDebug($"Weapons of {u.name}:{dump}");
    }

    private static void AddWeapon(ObjectBase u, Vehicle t, AmmunitionParameters ap, Ammunition.Target target, float max, float min, int group, List<Ring> into)
    {
        Category c = target switch
        {
            Ammunition.Target.AAW => Category.AaWeapon,
            Ammunition.Target.ASuW => Category.SurfaceWeapon,
            Ammunition.Target.ASW => Category.AswWeapon,
            _ => IsAswType(ap._type) ? Category.AswWeapon : Category.SurfaceWeapon,
        };
        // Guns carry a separate AA range, which the game uses against air targets.
        if (c == Category.AaWeapon && ap._maxAARangeInUnity > 0f)
            max = ap._maxAARangeInUnity;
        string name = WeaponName(ap);
        if (max > 0f)
            into.Add(new Ring(u, t, max, c, Style.Solid, name, group: group));
        if (Settings.MinRanges.Value && min > 0f && min < max)
            into.Add(new Ring(u, t, min, c, Style.Dashed, name + " min", group: group));
    }

    // Missile reach is simulated (flight against the weapon's typical target), as the game's AI does before it fires;
    // that is often well short of the book maximum. It is a real simulation, so each result is kept for a while.
    private static readonly Dictionary<(ObjectBase, string), (float Range, float Until)> ReachCache = new Dictionary<(ObjectBase, string), (float, float)>();
    private const float ReachSeconds = 15f;
    // Off: the simulation runs against a 50,000 ft evasive target by default, which badly understates short-range
    // SAMs (Sea Sparrow came out at 2.7 nm). Rings use the game's own listed launch range, as its attack UI does.
    private const bool SimulatedReach = false;

    private static float EffectiveMaxRange(ObjectBase u, string ammo, AmmunitionParameters ap)
    {
        float nominal = ap._launchRangesInUnity.y;
        try
        {
            if (ap._type == Ammunition.Type.Torpedo)
                return ap.EffectiveMaxLaunchRange(u); // depends on the speed setting chosen for this launcher
            if (!SimulatedReach || ap._type != Ammunition.Type.Missile || ap.Kinematics == AmmunitionParameters.KinematicsLevel.None)
                return nominal;
            float now = UnityEngine.Time.unscaledTime;
            if (ReachCache.TryGetValue((u, ammo), out var c) && now < c.Until)
                return c.Range;
            float r = ap.MaxRangeRough(u);
            float range = r > 0f && !float.IsNaN(r) && !float.IsInfinity(r) ? Math.Min(nominal, r) : nominal;
            ReachCache[(u, ammo)] = (range, now + ReachSeconds);
            if (ReachCache.Count > 2000)
                ReachCache.Clear();
            return range;
        }
        catch (Exception ex)
        {
            Plugin.ReportError("Missile reach estimate failed (using book range)", ex);
            return nominal;
        }
    }

    private static bool IsWeapon(Ammunition.Type t) => t switch
    {
        Ammunition.Type.Unknown or Ammunition.Type.None or Ammunition.Type.Noisemaker or Ammunition.Type.Chaff
            or Ammunition.Type.Sonobuoy or Ammunition.Type.Paratrooper or Ammunition.Type.Fueltank or Ammunition.Type.MOSS => false,
        _ => true,
    };

    /// <summary>
    /// Weapon type, as indexed in <see cref="Settings.WeaponTypeInfo"/>: 0 missiles, 1 guns, 2 CIWS, 3 torpedoes/ASW, 4 other.
    /// CIWS is told apart from other guns by its launcher: the game fires it from a <see cref="WeaponSystemCIWS"/>.
    /// Also the "Longest only" grouping, so each type keeps its own longest ring.
    /// </summary>
    private static int WeaponTypeOf(Ammunition.Type t, List<WeaponSystem> launchers)
    {
        switch (t)
        {
            case Ammunition.Type.Missile:
                return 0;
            case Ammunition.Type.Projectile:
                foreach (WeaponSystem w in launchers)
                {
                    if (w is WeaponSystemCIWS)
                        return 2;
                }
                return 1;
            case Ammunition.Type.Torpedo or Ammunition.Type.ASROC or Ammunition.Type.RBU or Ammunition.Type.AirDepthCharge:
                return 3;
            default:
                return 4;
        }
    }

    private static bool IsAswType(Ammunition.Type t) =>
        t is Ammunition.Type.Torpedo or Ammunition.Type.RBU or Ammunition.Type.ASROC or Ammunition.Type.AirDepthCharge;

    private static float KmToUnity(float km) => km * 1000f * Constants.METER_TO_UNITY;

    /// <summary>
    /// One ring per unit, kind and weapon type (guns, missiles, torpedoes... each keep one): the longest. Weapons keep the min-range ring of that same weapon (AddWeapon adds a
    /// weapon's max ring followed directly by its min ring, and this runs before anything reorders the list).
    /// Sensors keep the longest per line style (e.g. active and passive sonar both stay).
    /// </summary>
    private static void KeepLongest(List<Ring> rings)
    {
        var best = new Dictionary<(ObjectBase, Category, Style, int, bool), int>();
        for (int i = 0; i < rings.Count; i++)
        {
            Ring r = rings[i];
            if (Settings.IsWeapon(r.Category) && r.Style == Style.Dashed)
                continue; // goes with its max ring
            var key = (r.Unit, r.Category, r.Style, r.Group, r.HasAt);
            if (!best.TryGetValue(key, out int j) || rings[j].RadiusUnity < r.RadiusUnity)
                best[key] = i;
        }
        var keep = new bool[rings.Count];
        foreach (int i in best.Values)
        {
            keep[i] = true;
            Ring r = rings[i];
            if (Settings.IsWeapon(r.Category) && i + 1 < rings.Count)
            {
                Ring next = rings[i + 1];
                if (next.Style == Style.Dashed && next.Unit == r.Unit && next.Category == r.Category && next.HasAt == r.HasAt)
                    keep[i + 1] = true;
            }
        }
        int w = 0;
        for (int i = 0; i < rings.Count; i++)
        {
            if (keep[i])
                rings[w++] = rings[i];
        }
        rings.RemoveRange(w, rings.Count - w);
    }

    // Same unit, category, style and radius within 5% -> one ring.
    private static void Dedupe(List<Ring> rings)
    {
        rings.Sort((a, b) =>
        {
            int k = a.Unit.GetInstanceID().CompareTo(b.Unit.GetInstanceID());
            if (k == 0) k = a.HasAt.CompareTo(b.HasAt);
            if (k == 0) k = a.Category.CompareTo(b.Category);
            if (k == 0) k = a.Style.CompareTo(b.Style);
            if (k == 0) k = a.RadiusUnity.CompareTo(b.RadiusUnity);
            return k;
        });
        int w = 0;
        for (int i = 0; i < rings.Count; i++)
        {
            if (w > 0)
            {
                Ring p = rings[w - 1], r = rings[i];
                if (p.Unit == r.Unit && p.HasAt == r.HasAt && p.Category == r.Category && p.Style == r.Style && r.RadiusUnity - p.RadiusUnity <= p.RadiusUnity * 0.05f)
                    continue;
            }
            rings[w++] = rings[i];
        }
        rings.RemoveRange(w, rings.Count - w);
    }

    private static void ReportOnce(ObjectBase u, Exception ex)
    {
        string key = (u?._obp != null ? u.name : "?") + ex.GetType().Name;
        if (Reported.Add(key))
            Plugin.Log.LogWarning($"Skipped rings for {u?.name}: {ex}");
    }
}
