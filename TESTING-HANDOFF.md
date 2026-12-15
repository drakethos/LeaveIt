# Leave It: in-game test handoff

For an agent on the Windows PC with Valheim installed. Goal: build the `menu-key-follows-autopickup` branch, run it in game, and report what works.

## Setup
1. `git fetch && git checkout menu-key-follows-autopickup` in drakethos/LeaveIt.
2. Copy `environment.props.example` to `environment.props`, set `ValheimDir`.
3. `dotnet build LeaveIt/LeaveIt.csproj -c Release`. The branch was NOT compiled by the author (no Valheim files in the cloud workspace), so fix any compile errors first and note them.
4. Put `LeaveIt.dll` in `BepInEx/plugins/`. Run the game once so the config is created.
5. Existing automated suites are in `Tests/suites` (DrakesTestLab, single player). Run them if available.

## The change under test
The quick menu used to open on a hard-coded modifier+V. It now opens on **modifier + Valheim's own "AutoPickup" button** (follows rebinding). Config: `[Options] MenuKeyOverride`, default `None` (follow vanilla); set a key to override. Old `MenuKey` values are dropped on load.
Files: `LeaveItPlugin.cs` (`MenuPressed`), `Config/LeaveItConfig.cs`, `UI/HoverKey.cs` (`MenuKeyText`, `AutoPickupKeyName` via reflection), `UI/LeaveItMenu.cs`, `Patches/MenuKeyPatches.cs`.

## Test cases
Report pass/fail with notes for each.

1. **Default binding (V):** Alt+V opens/closes the menu. V alone still toggles vanilla auto-pickup and does NOT open the menu. Alt+V must not also toggle vanilla.
2. **Rebound to P** (Valheim settings, auto-pickup = P): Alt+P opens the menu. Alt+V does nothing. P alone toggles vanilla.
3. **Menu text:** footer and key list show the real bound key (e.g. "Alt+P"). If the reflection lookup fails it shows "auto-pickup key": log which.
4. **Override:** set `MenuKeyOverride = F6`; Alt+F6 opens the menu, and the auto-pickup key with Alt no longer does.
5. **Modifier:** the user reported Alt+P and Alt+V did nothing on Windows while Shift+E (hover) worked. Set `Modifier = LeftShift` and retest 1 and 2. If Shift works and Alt doesn't, Alt is likely being swallowed on Windows; try also LeftControl. Report which modifiers work.
6. **Input blocked:** menu does not open while chat or another text field has focus; closes when the player is gone (main menu).
7. **Config migration:** start with a cfg containing the old `MenuKey = V`; confirm it loads, the entry is removed, and `MenuKeyOverride` appears as `None`.
8. **Regression:** Alt+E hover on a ground item (tap = leave pile, hold = always/never/group), drop an item and confirm it is not re-picked, ground markers show.

## Report back
- Compile errors and fixes.
- Pass/fail per case, Windows version, and which modifier keys worked.
- `BepInEx/LogOutput.log` lines containing "LeaveIt" or "Vanilla auto-pickup key" (a warning there means the transpiler did not find the vanilla check).
- Do not change behavior beyond fixing compile or key bugs without asking.
