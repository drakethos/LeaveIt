# Leave It: Plan

A Valheim BepInEx mod that gives players a fast way to block or allow auto-pickup for specific items, with temporary blocks, presets, categories, and optional server enforcement.

## Goals

- Block or unblock an item in the world in one keypress (hover, then rebindable key).
- Quick menu (rebindable, tied to Valheim's auto-pickup key) with presets, categories, and recent drops.
- Temporary blocks that last until something specific happens, not just until you leave a zone.
- Category modes, including "everything except valuables."
- Config-backed settings, with an optional server-enforced layer for roleplay servers.
- Own UI built in code. No ModLib dependency.

## Non-goals (for now)

- Replacing Valheim's auto-pickup system.
- Controller support (later, after keyboard works).
- Cross-mod UI framework.

## Core features

1. **Hover toggle**: hover a dropped item, press the block key (default TBD, avoid Shift combos others use). Toggles that instance or its prefab, depending on the setting.
2. **Quick menu**: opens on the auto-pickup key (or a bound key). Shows:
   - Recent drops and pickups
   - Categories with on/off per category
   - Presets (e.g., "Keep rocks off," "Valuables only")
3. **Temp blocks** (instance-level):
   - Until I grab it myself
   - For N minutes
   - Until logout or server change
   - Permanent (becomes a prefab or category block, not a temp block)
4. **Categories**: data-driven list mapping category names to prefab names. Includes an "allow only valuables" mode, with "valuables" defined by a configurable tag list.
5. **Persistence**: BepInEx config for client defaults. Per-instance blocks are session-scoped unless the server stores them.
6. **Server enforcement** (optional): server-side rejection of pickups for blocked items. Requires the mod on the server.

## Architecture

- `LeaveItPlugin`: BepInEx entry point, config binding, Harmony setup.
- `Config/`: typed config entries and keybind definitions.
- `Filter/`: block model (instance blocks, prefab blocks, categories, presets) and the decision logic: `ShouldAutoPickup(item)`.
- `Patches/`: Harmony patches for pickup, drop, and hover. Stubs only for now.
- `UI/`: quick menu and hover label, built with Unity UI in code.
- `Server/`: server-side authority and RPC stubs for enforcement.

## Milestones

1. **Stubs** (this commit): project file, config, filter model, patch and UI stubs, server stub.
2. **Client filter**: prefab-level block and allow lists working with the existing auto-pickup patch.
3. **Hover toggle**: block key on hover, with a hover label.
4. **Quick menu**: categories, presets, and recent drops.
5. **Temp blocks and ground markers**: instance tracking on drop, timer and "until grab" expiry (done with M2-M4); markers over left items: Badge (default), Ring, Dim, RevealOnModifier, Off, within MarkerRange (10 m). Amber = you dropped it, grey = your rules.
6. **Server rules and sync** (done): the server's Locked list goes to every player on join and on every change; the server tracks who is online in which session, for Until-logout piles.
7. **Polish**: config migration, conflict checks, docs, test pass with non-technical testers.

## Decisions (2026-12-06)

- **UI comes from DrakeModsLibs, grafted in, with no dependency.** LeaveIt sets `DrakeLibsModules=UI` and imports `DrakeModsLibs.Graft.targets`, the same way DrakesServerTeams-graft does. ILRepack merges the UkWindow toolkit into LeaveIt.dll, so players never install DrakeModsLibs. (The graft targets currently exist only on the Libs `feature/libs-modules` branch, in the `DrakeModsLibs-graft` checkout.) This replaces "no ModLib".
- **Temp blocks are stored on the dropped item's ZDO.** Vanilla's re-pickup guard is a non-saved `m_autoPickup` flag that resets when the object unloads; this is why thrown rocks come back. A ZDO field survives unload and relog, and every client and the server can see it.
- **Every drop gets a temp block by default.** Its length is chosen in the menu: until grabbed by hand, timed, or until logout. Picking the item up by hand (E) clears the block.
- **Whether a temp block stops other players' auto-pickup** is a config option (server-synced).
- **Quick menu key:** a modifier (Left Alt by default, configurable) + V. Tapping V alone stays vanilla. Not Shift, because Shift is Valheim's run key.
- **Menu layout:** a compact side panel docked on the right, showing presets, recent drops and pickups, categories, and how long dropped items stay down.
- **Valuables:** an "All valuables" master toggle over three sub-groups: Treasure (coins, amber, pearls, rubies), Metals (ores, scrap, bars), and Rare drops (boss items, teleport-locked loot). Trophies, food, stone, wood, mob scraps and seeds are their own categories.
- **Hover key:** modifier + E. A tap leaves this drop. A hold (~0.6 s, with a progress ring) blocks the whole prefab.
- **Ground marker:** configurable (`Badge | Ring | Dim | RevealOnModifier | Off`), default **Badge**: a small icon over each left item within about 10 m that fades with distance.
- **Server rules merge with player rules:** server blocks show a lock and can't be undone, and players block anything else themselves. Server rules only stop *auto*-pickup; picking up by hand is always allowed.
- **Mockup:** https://claude.ai/artifact/FamY9rii2AqxK6WJ6wD14V

## Decisions (2026-12-08)

- **Config is small:** Filters (one switch per group + Other), Lists (Always, Never), Server (Locked), Options (keys, WhenIDrop, Minutes, GroundMarker). Hold time, marker range and "others respect my drops" are fixed defaults. Old test-build configs are migrated once and their stale entries removed.
- **When I drop: Off** = vanilla (no pile block, no type hold).
- **Stone** = heavy building stone only (Stone, Grausten, Black marble); Flint is in Other. Each group chip's hover text says what it holds.
- **Menu:** ⋯ switches to everything you've set (lists with Remove, server-locked items, types left this run, markers, keys). "Add an item" takes a name or item id and saves to Always / Never.
- **Server Locked** beats every player choice.

## Open questions

- Exact Valheim methods to patch for auto-pickup and drop. To be confirmed against the game assembly before milestone 2. Stubs mark them as TODO.
- Default keys. Must avoid conflicts with Valheim's interact keys and with common Shift combos.
- How to identify a dropped instance reliably across clients (ZDO ID vs. another key).
- Which items count as "valuables" by default.
- Whether server-enforced blocks override a client's own settings or merge.
- Test strategy: a test lab mode, if it fits the Drakes Test Lab approach.

## Build

- Target: .NET Framework 4.6.2 (Valheim's runtime).
- Reference paths come from the `ValheimDir` property in `LeaveIt/LeaveIt.csproj`. Set it to your Valheim install.
- Dependencies: BepInEx, Harmony (bundled with BepInEx), and Valheim's game assemblies. No ModLib.

## Decisions (2026-12-08, M6)

- **Locked list:** set in the server's file. It's sent to each player who joins and again on any change, in game or by editing the file (the server watches it). On a remote server, players use only the server's list; a server without Leave It locks nothing. In single player or when hosting, your own file applies.
- **Live sessions:** each player tells the server its session when it spawns; the server sends who is online in which session. Someone else's Until-logout pile is free once they log out or log in again. Without Leave It on the server, it falls back to "that player is nearby".
- **No hard enforcement:** Valheim doesn't tell the server an auto-pickup from a hand pickup, so server rules work through players' Leave It. Players without the mod aren't stopped.
