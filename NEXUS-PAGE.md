# Nexus Mods upload sheet - DetectionRings

**Game:** Sea Power: Naval Combat in the Missile Age
**Name:** DetectionRings - Harpoon-style range rings
**Category:** User Interface (or Gameplay)
**Author:** paddytaxi
**Version:** 1.7.1
**Requirements:** BepInEx 5 (x64) - bundled in the "with BepInEx" file
**Licence / permissions:** MIT - others may modify and re-upload with credit.

## Files to upload
| File | Type | Description |
|---|---|---|
| `dist\DetectionRings-1.7.1-with-BepInEx.zip` | Main | Everything needed. Extract into the Sea Power folder (where Sea Power.exe is). |
| `dist\DetectionRings-1.7.1.zip` | Optional | Plugin only, for players who already have BepInEx 5 x64. |

## Summary (short description, max ~350 chars)
Harpoon-style range rings on the tactical map: radar, sonar, ESM and weapon ranges (missiles, guns, CIWS, torpedoes)
for your selected unit, all your units or identified contacts. Ranges come straight from the game's data. Colour-coded,
labelled, toggled from a small on-map panel.

## Description
DetectionRings draws range rings on Sea Power's tactical map, the way Harpoon did.

**Ring colours**
- Red - AA weapons
- Orange - anti-surface weapons
- Green - ASW weapons
- White - air-search radar
- Yellow (long dashes) - surface-search radar
- Magenta - fire-control radar
- Cyan - sonar (active solid, passive dotted)
- Violet (dotted) - ESM

Weapon max ranges are solid, minimum ranges thin and dashed. Surface-search radar is drawn at the radar horizon
against a ship (the limit the game itself applies), air-search radar at its full range. Weapons are drawn heavier than sensors, and the selected unit's
rings are labelled with name and range.

**The RINGS panel** (drag anywhere, fold to a button)
- Colour buttons show/hide each ring kind - they're also the legend
- Weapon types: Missiles / Guns / CIWS / Torpedoes & ASW / Other
- Units: Selected / Own / All (incl. identified contacts)
- Min ranges, Longest only, Labels, Dim others, Opacity
- CAP: rings around your aircraft's CAP stations; SAM: rings of every identified enemy SAM site
- LIST: a table of the selected unit's rings with name and range

**Fair play:** enemy rings appear only once you've identified the contact's class, centred on your track - never its
true position.

**Accurate by design:** no hard-coded ranges. Radar, sonar, ESM and weapon ranges are read from the game's own unit
data at run time, so mods and game updates to units are picked up automatically.

**Install**
1. Download the main file.
2. Extract it into your Sea Power folder (Steam: right-click Sea Power > Manage > Browse local files).
3. Start the game from Steam. The RINGS panel appears on the map in a mission.

Uninstall: delete `BepInEx\plugins\DetectionRings`. Disable all BepInEx mods: set `enabled = false` in `doorstop_config.ini`.

**Compatibility:** Sea Power 0.9.3 (build 261116). Doesn't change game files or saves. If a game update breaks it,
check `BepInEx\LogOutput.log` and report the DetectionRings lines.

**Credits:** BepInEx team; SeaPowerBorders for the map-extension groundwork.

## Screenshots to take (Nexus wants at least one)
1. A ship selected with rings and labels, panel visible (daytime map).
2. Night map with rings.
3. "All" units with Dim others on.
