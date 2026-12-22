# Changelog

## Unreleased

- The quick menu opens on Alt + the game's auto-pickup key, read live: rebind auto-pickup in the game's controls and the menu follows. The MenuKey config entry is gone (an old one is removed from the file).
- Fix: on a server, editing the config file only re-reads the [Server] Locked line, so a full reload can no longer undo settings changed in game a moment earlier.

## 0.9.0

First public release. All planned features are in, and it's still being tested, multiplayer especially.

- Things you drop stay down: until you grab one by hand, for N minutes, until you log out, or Off (normal game behaviour).
- Groups (Treasure, Metals, Rare drops, Stone, Wood, Mob scraps, Food, Trophies, Seeds, Other) and four presets.
- Your own Always / Never lists, over the groups.
- Alt+E on an item: tap leaves that pile; hold sets never / always / back to its group.
- Alt+V quick menu: presets, groups, recent drops and pickups, When I drop, Add an item, and a ⋯ view of everything you've set.
- Ground markers over items auto-pickup will leave: Badge, Ring, Dim, On Alt, or Off.
- Server Locked list: sent to every player on join and on every change; players can't change it.
- "Until logout" piles from other players end once they log out (when the server has Leave It).
