# DetectionRings for Sea Power

By paddytaxi. MIT licence.

Harpoon-style range rings on Sea Power's tactical map: sensor detection ranges and weapon ranges for the selected
unit, and optionally all your units and identified contacts. All ranges come from the game's own unit data, so they
stay correct across game updates and mods.

## What it shows

| Ring | Colour | Line |
|---|---|---|
| AA weapons | red | max solid, min thin dashed |
| Anti-surface weapons | orange | max solid, min dashed |
| ASW weapons | green | max solid, min dashed |
| Air-search radar | white | thin |
| Surface-search radar | yellow | thin, long dashes; drawn at the radar horizon against a ship |
| Fire-control radar | magenta | thin |
| Sonar | cyan | thin: active solid, passive dotted |
| ESM | violet | dotted (range against the strongest emitter among identified contacts) |

Weapons are drawn heavier than sensors. Each of the selected unit's rings is labelled with its name and range.

## The RINGS panel

A small panel on the map (drag it anywhere; **–** folds it to a button):

- **Colour buttons**: show/hide each ring kind. They double as the legend.
- **Weapons**: Missiles / Guns / CIWS / Torp/ASW / Other. Combines with the colours (e.g. AA + Guns = AA gun ranges only).
- **Units**: Selected / Own (all your units) / All (your units + identified contacts).
- **Longest only**: one ring per kind and weapon type instead of one per weapon.
- **Min ranges**: show/hide weapon minimum-range rings.
- **CAP**: aircraft on combat air patrol get their AA weapon and air radar rings around their CAP station - select
  the aircraft or the ship it guards.
- **SAM**: AA rings of every identified enemy SAM site, whatever the unit scope.
- **LIST** (header): table of the selected unit's rings with name and range.
- **Labels**, **Dim others** (fade non-selected units' rings), **Opacity**.
- **ON/OFF**: all rings.

Optional hotkeys: Ctrl+Shift+F5 all rings, Ctrl+Shift+F6 own units, Ctrl+Shift+F7 contacts.

Contacts' rings only appear once you have identified their class, and are centred on your track of them, not their
true position.

## Install

**Easiest:** download `DetectionRings-<version>-with-BepInEx.zip` and extract it into the Sea Power install folder
(the one with `Sea Power.exe`, e.g. `C:\Program Files (x86)\Steam\steamapps\common\Sea Power`). Start the game from
Steam as usual.

**Already have BepInEx 5 (x64)?** Download `DetectionRings-<version>.zip` and extract it into the same folder; it only
adds `BepInEx\plugins\DetectionRings\DetectionRings.dll`.

Sea Power runs on Mono, so it needs **BepInEx 5** (win x64), not BepInEx 6/IL2CPP.

To uninstall, delete `BepInEx\plugins\DetectionRings`. To disable all BepInEx mods, set `enabled = false` in
`doorstop_config.ini`.

## Settings

Everything on the panel is saved in `BepInEx\config\paddytaxi.seapower.detectionrings.cfg`, which also has line
thickness, the dimmed opacity, panel scale and the hotkeys.

## Compatibility

Built and tested against Sea Power 0.9.3 (Unity 6, build 261116). It reads the game's data and uses the game's own map
renderer; it does not change game files or saves. A future game update that renames these internals could stop it
working until it is rebuilt - check `BepInEx\LogOutput.log` for `DetectionRings` errors.

## Building from source

Needs the .NET 8 SDK and the game installed.

```
dotnet build -c Release                       # builds and copies into the game's BepInEx\plugins
dotnet build -c Release -p:GameDir="D:\...\Sea Power"   # another install
powershell -File package.ps1                  # release zips in .\dist
```
