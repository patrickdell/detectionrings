using System;
using HarmonyLib;
using UnityEngine;

namespace DetectionRings;

/// <summary>
/// Keeps the game's UI from taking mouse clicks that land on the RINGS panel.
/// <para>The game's NoesisGUI view handles every Unity GUI event in <c>NoesisView.ProcessEvent</c> and marks it used
/// whenever its own UI is under the cursor. In a mission the tactical map covers the whole screen, so it claimed every
/// click before the panel saw it - the panel looked frozen, and a click on it also clicked the map. A Harmony prefix
/// skips ProcessEvent for mouse events over the panel (and for the release of a press that started on the panel), so
/// they reach only the panel. Everything else, including the keyboard, passes through untouched.</para>
/// </summary>
internal static class InputGuard
{
    private static bool patched, pressOnPanel, reported;

    public static void Apply(Harmony harmony)
    {
        if (patched)
            return;
        patched = true;
        var target = AccessTools.Method(typeof(NoesisView), "ProcessEvent");
        if (target == null)
        {
            Plugin.Log.LogWarning("NoesisView.ProcessEvent not found: clicks on the RINGS panel may also reach the map.");
            return;
        }
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(InputGuard), nameof(Prefix)));
        Plugin.Log.LogInfo("Panel input guard in place.");
    }

    // Return false = the game's UI does not see this event.
    private static bool Prefix(Event ev)
    {
        try
        {
            if (ev == null)
                return true;
            EventType t = ev.rawType;
            bool over = Panel.ContainsScreenPoint(Input.mousePosition);
            switch (t)
            {
                case EventType.MouseDown:
                    pressOnPanel = over;
                    return Pass(!over);
                case EventType.MouseUp:
                {
                    bool mine = pressOnPanel || over;
                    pressOnPanel = false;
                    return Pass(!mine);
                }
                case EventType.MouseDrag:
                    return Pass(!pressOnPanel && !over);
                case EventType.ScrollWheel:
                    return Pass(!over);
                default:
                    return true;
            }
        }
        catch (Exception ex)
        {
            Plugin.ReportError("Panel input guard failed", ex);
            return true;
        }
    }

    private static bool Pass(bool pass)
    {
        if (!pass && !reported)
        {
            reported = true;
            Plugin.Log.LogInfo("Panel input guard: first click kept from the map.");
        }
        return pass;
    }
}
