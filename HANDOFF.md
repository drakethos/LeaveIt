# Handoff: Leave It

Context for whoever picks this up on the PC. Read PLAN.md first for the feature plan and milestones. This file holds what we discussed, what we found, and what is still unverified.

## What the mod is

A Valheim BepInEx mod, named Leave It, that lets a player block or allow auto-pickup for specific items. The goal is quick, low-friction control: block something you just threw out, see recent drops, and switch between categories and presets. It is part of the Drakes Mods line, and the naming follows the verb-style pattern of Drakes Rename It.

## Decisions so far

- **Hover key**: hover a dropped item and press a block key. Default was discussed as Shift+E, but Shift combos are commonly grabbed by other mods, so the key must be rebindable. Current placeholder is E. Confirm before setting a default.
- **Quick menu key**: should hook into Valheim's own auto-pickup toggle, not add a competing key. Smartpickup does this and it avoided keyboard and controller conflicts.
- **Temp blocks**: the user's main pain point is throwing rocks out of the inventory and having them come back later. Vanilla already blocks re-pickup of a dropped item only while the player stays in the same cell (one forum answer says this; not verified in code). So the mod's temp block needs to last beyond a cell change. Modes: until grabbed by hand, timed, until logout. Track the specific dropped object, not the prefab, so unrelated rocks are not blocked.
- **Categories and presets**: includes "everything except valuables" (a whitelist style) as well as a plain block list. Valuables should be a configurable tag list.
- **Server enforcement**: for roleplay servers. The server must reject the pickup itself. A client-only check is not enforcement. Requires the mod on the server.
- **UI**: built in code with Unity UI. No ModLib dependency.
- **Name**: "Leave It", chosen by the user. Repo is drakethos/LeaveIt.

## Research on existing mods

Searched Thunderstore and Nexus. No mod matches the full idea (quick recent-drops menu plus temp blocks plus server enforcement). Closest existing mods:

- **Loot Filter** (Thunderstore, UkieModding): in-game panel grouped by category, click to exclude, saved to config. Lists every discovered item, not recent drops.
- **Choosy Viking - Auto-Pickup** (Nexus 3074): click items in the inventory and press I or Shift+I. Reported to work with modded items.
- **PickupBlacklist** (Thunderstore, actuallytim): click to blacklist, commands, config file. Keybind default LeftAlt.
- **AutoPickupSelector** (Nexus 868): replaces the Trophy tab with a clickable list to toggle auto-pickup per material.
- **AutoPickupIgnorer** (Thunderstore, PipMods): config-file based, with hotkey modes.
- **Smartpickup** (Thunderstore, b0n3): Normal, Smart, and Off modes using Valheim's autopickup toggle.
- **Loyal Spears Auto Pickup** (Thunderstore, Goldenrevolver): spear-specific, thrown spears not auto-picked by others.

Known issues worth avoiding (from user reports on these mods):
- Settings changed in-game only applied to items dropped afterward, not to items already on the ground.
- Some items appeared to flip between allowed and blocked without user action.

Hexium: searched, found nothing. Not verified whether it is a relevant source.

## Still unverified

- Valheim's actual auto-pickup and drop methods. Stubs in `LeaveIt/Patches/` are TODOs. Confirm against `assembly_valheim.dll` before writing patches.
- Whether the cell-based vanilla behavior holds the way the forum answer describes.
- How to identify a dropped object reliably across clients (ZDO ID or another key).
- Default keys and conflicts.
- Default valuables list.

## Build status

- Not compiled. The environment has no Valheim install.
- `LeaveIt/LeaveIt.csproj` expects `ValheimDir` to point at the Valheim install, with BepInEx installed.
- Target: .NET Framework 4.6.2.

## Suggested first steps on the PC

1. Install BepInEx for Valheim and run the game once to confirm the install.
2. Open `assembly_valheim.dll` in a decompiler (e.g., ILSpy or dnSpy) and find the auto-pickup and drop methods. Update the TODOs in `Patches/AutoPickupPatch.cs` and `Patches/DropPatch.cs`.
3. Build the stubs with `dotnet build` and fix any reference errors.
4. Milestone 2 in PLAN.md: prefab-level block and allow lists working with the auto-pickup patch.
