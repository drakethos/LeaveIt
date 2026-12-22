# Leave It

**Choose what auto-pickup takes.** Throw stone on the ground and it stays there. Turn off wood, trophies or mob scraps with one click. Point at an item and hold a key to never pick it up again. Everything else is still picked up the way the game normally does it.

> **0.9: all features are in, and it's still being tested.** It's covered by automated in-game tests in single player. Multiplayer and dedicated servers have had less play time. Please report anything odd on [GitHub](https://github.com/drakethos/LeaveIt/issues).

## What it does

- **Things you drop stay down.** Drop or throw an item and auto-pickup leaves that item type alone until you pick one up by hand. You can change this to a set time, until you log out, or Off (the normal game behaviour).
- **Groups you can switch off.** Treasure, Metals, Rare drops, Stone, Wood, Mob scraps, Food, Trophies, Seeds, and Other (everything else). Hover a group in the menu to see exactly what's in it.
- **Presets.** Everything · Leave junk (skips stone, wood and mob scraps) · Valuables only · Manual only.
- **Your own Always / Never lists.** These beat the groups. For example, keep Wood off but always pick up Finewood.
- **Ground markers.** A small badge over items auto-pickup will leave, within 10 m. Amber means you dropped it, grey means your rules are leaving it. You can switch to a ring or a dimmed look, show them only while holding Alt, or turn them off.
- **Server rules.** A server can lock items so nobody's auto-pickup takes them, for roleplay or events. Players can still pick them up by hand.

## Keys

| Keys | What it does |
|---|---|
| **Alt + V** | Opens the quick menu. **V** on its own is still the game's auto-pickup toggle. The menu uses the game's own auto-pickup key: rebind auto-pickup in the game's controls and the menu moves with it (Alt + your key). |
| **Alt + E** (tap) | Point at an item on the ground: leave just that pile, or tap again to let it go. |
| **Alt + E** (hold) | Point at an item: never auto-pick this item type, or always pick it up if its group is off. Hold again to go back to the group. |

Alt (the modifier) and E (the hover key) can be changed in the config. The menu key is whatever auto-pickup is bound to in the game.

## The quick menu (Alt + V)

- **Presets** and **group switches**, which apply right away, even to items already on the ground.
- **Recent** drops and pickups, with one-click **Always**, **Never**, **Reset** and **Pick up again** buttons.
- **When I drop:** Off · Until grabbed · N minutes · Until logout.
- **Add an item:** type a name or item ID (suggestions pop up as you type) and add it to Always or Never.
- **⋯** shows everything you've set: your lists, items the server locked, item types you've left this session, ground-marker style and keys.

## Config

`BepInEx/config/com.drakemods.leaveit.cfg` is kept short:

- **[Filters]** has one on/off switch per group, plus Other.
- **[Lists]** has **Always** and **Never**, as comma-separated item IDs such as `Stone,Coins`.
- **[Server]** has **Locked**: items nobody's auto-pickup takes (see below).
- **[Options]** has the keys (Modifier, HoverKey), WhenIDrop, Minutes and GroundMarker.

The menu writes these for you, so you rarely need to open the file.

## Multiplayer and servers

- **Players** can use Leave It on any server, with or without the mod on the server. Your settings are your own.
- Piles you drop stay down for **other Leave It players** too, so a friend's auto-pickup won't grab what you set down. Anyone can still pick them up by hand.
- **Server owners:** install Leave It on the server and list items under `[Server] Locked`. Every player who joins gets the list, and edits to the file reach players while the server is running. Players see a lock on those items and can't change them.
- **What server rules can't do:** the game doesn't tell the server whether a pickup was automatic or by hand. Locked items therefore only stop auto-pickup for players who have Leave It installed.

## Install

Install with a mod manager, or put `LeaveIt.dll` in `BepInEx/plugins/`. Leave It needs only [BepInExPack Valheim](https://thunderstore.io/c/valheim/p/denikson/BepInExPack_Valheim/); its menu is built into the DLL.

## More DrakeMods

[DrakeMods on Hexium](https://valheim.hexium.gg/?q=DrakeMods): LockSmith, RenameIt, ReskinIt, ItemShop and more.

## Building from source

Set `ValheimDir` in `environment.props` (copy it from `environment.props.example`), then run `dotnet build LeaveIt/LeaveIt.csproj -c Release`. [PLAN.md](PLAN.md) has the design notes.
