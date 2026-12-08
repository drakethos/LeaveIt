using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LeaveIt.Patches;
using UnityEngine;

namespace LeaveIt.Testing
{
    /// <summary>DrakesTestLab finds methods marked with an attribute named <c>TestHookAttribute</c>. No reference to DrakesTestLab.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class TestHookAttribute : Attribute
    {
        public TestHookAttribute(string name) => Name = name;
        public string Name { get; }
    }

    /// <summary>
    /// Debug-only hooks for the LeaveIt suite. They use the game's real drop path (Humanoid.DropItem, so
    /// ItemDrop.OnPlayerDrop runs) and let the real Player.AutoPickup decide; TestLab's own drop step skips both.
    /// </summary>
    internal static class LeaveItTestHooks
    {
        const float Near = 6f;

        static Player P => Player.m_localPlayer ?? throw new InvalidOperationException("no local player");

        static string S(Dictionary<string, object> a, string key) =>
            a != null && a.TryGetValue(key, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) ?? "" : "";

        static IEnumerable<ItemDrop> DropsNear(string prefab) =>
            UnityEngine.Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None)
                .Where(d => d != null && Vector3.Distance(d.transform.position, P.transform.position) < Near
                            && (prefab.Length == 0 || Utils.GetPrefabName(d.gameObject).Equals(prefab, StringComparison.OrdinalIgnoreCase)));

        static int InInventory(string prefab) =>
            P.GetInventory().GetAllItems()
                .Where(i => i?.m_dropPrefab != null && i.m_dropPrefab.name.Equals(prefab, StringComparison.OrdinalIgnoreCase))
                .Sum(i => i.m_stack);

        /// <summary>Removes every item drop near the player, so each test starts clean.</summary>
        [TestHook("leaveit.clearGround")]
        static string ClearGround(Dictionary<string, object> args)
        {
            var n = 0;
            foreach (var d in DropsNear("").ToList())
            {
                ZNetScene.instance.Destroy(d.gameObject);
                n++;
            }
            return n.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Drops an inventory stack the way a player does (Humanoid.DropItem -> ItemDrop.OnPlayerDrop).</summary>
        [TestHook("leaveit.dropOwn")]
        static string DropOwn(Dictionary<string, object> args)
        {
            var prefab = S(args, "prefab");
            var item = P.GetInventory().GetAllItems()
                .FirstOrDefault(i => i?.m_dropPrefab != null && i.m_dropPrefab.name.Equals(prefab, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException($"no {prefab} in the inventory");
            return P.DropItem(P.GetInventory(), item, item.m_stack) ? "dropped" : "refused";
        }

        /// <summary>Spawns a stack on the ground like loot (not a player drop), next to the player.</summary>
        [TestHook("leaveit.spawnLoose")]
        static string SpawnLoose(Dictionary<string, object> args)
        {
            var prefab = ZNetScene.instance.GetPrefab(S(args, "prefab")) ?? throw new InvalidOperationException("no such prefab");
            var count = int.TryParse(S(args, "count"), out var c) ? Mathf.Max(1, c) : 1;
            var pos = P.transform.position + P.transform.forward * 1.2f + Vector3.up * 0.3f;
            var go = UnityEngine.Object.Instantiate(prefab, pos, Quaternion.identity);
            var drop = go.GetComponent<ItemDrop>() ?? throw new InvalidOperationException("not an item");
            drop.SetStack(count);
            return drop.m_autoPickup ? "loose" : "loose-noauto";
        }

        /// <summary>"inv=N ground=M" for a prefab, counting stacks near the player.</summary>
        [TestHook("leaveit.count")]
        static string Count(Dictionary<string, object> args)
        {
            var prefab = S(args, "prefab");
            var ground = DropsNear(prefab).Sum(d => d.m_itemData?.m_stack ?? 0);
            return $"inv={InInventory(prefab)} ground={ground}";
        }

        /// <summary>The LeaveIt block stored on the nearest drop of a prefab ("none", or its mode).</summary>
        [TestHook("leaveit.blockOf")]
        static string BlockOf(Dictionary<string, object> args)
        {
            var drop = DropsNear(S(args, "prefab")).OrderBy(d => Vector3.Distance(d.transform.position, P.transform.position)).FirstOrDefault()
                       ?? throw new InvalidOperationException("no such drop nearby");
            var block = new Filter.DropBlock();
            return DropBlocks.Read(drop, block) ? block.Mode.ToString() : "none";
        }

        /// <summary>What the auto-pickup gate says about the nearest drop of a prefab right now ("auto" / "leave").</summary>
        [TestHook("leaveit.gate")]
        static string Gate(Dictionary<string, object> args)
        {
            var drop = DropsNear(S(args, "prefab")).OrderBy(d => Vector3.Distance(d.transform.position, P.transform.position)).FirstOrDefault()
                       ?? throw new InvalidOperationException("no such drop nearby");
            return AutoPickupGate.Allow(drop) ? "auto" : "leave";
        }

        /// <summary>
        /// A real drop is thrown forward and can land outside auto-pickup range. Moves drops of a prefab to 1.2 m in
        /// front of the player (in range) and returns how far the nearest one had landed, e.g. "was=2.7".
        /// </summary>
        [TestHook("leaveit.bringNear")]
        static string BringNear(Dictionary<string, object> args)
        {
            var drops = DropsNear(S(args, "prefab")).ToList();
            if (drops.Count == 0) throw new InvalidOperationException("no such drop nearby");
            var was = drops.Min(d => Vector3.Distance(d.transform.position, P.transform.position));
            var pos = P.transform.position + P.transform.forward * 1.2f + Vector3.up * 0.3f;
            foreach (var d in drops)
            {
                d.transform.position = pos;
                if (d.GetComponent<Rigidbody>() is Rigidbody body) body.velocity = Vector3.zero;
            }
            return "was=" + was.ToString("0.0", CultureInfo.InvariantCulture);
        }

        /// <summary>The nearest drop's full hover text (vanilla plus LeaveIt's lines).</summary>
        [TestHook("leaveit.hoverText")]
        static string HoverText(Dictionary<string, object> args)
        {
            var drop = DropsNear(S(args, "prefab")).OrderBy(d => Vector3.Distance(d.transform.position, P.transform.position)).FirstOrDefault()
                       ?? throw new InvalidOperationException("no such drop nearby");
            return drop.GetHoverText();
        }

        /// <summary>"true" when the prefab is in BlockedPrefabs.</summary>
        [TestHook("leaveit.prefabBlocked")]
        static string PrefabBlocked(Dictionary<string, object> args) =>
            LeaveItPlugin.Instance.Filter.IsPrefabBlocked(S(args, "prefab")) ? "true" : "false";

        /// <summary>The name of what the player is hovering, or "none".</summary>
        [TestHook("leaveit.hovering")]
        static string Hovering(Dictionary<string, object> args)
        {
            var go = P.GetHoverObject();
            return go != null ? Utils.GetPrefabName(go.transform.root.gameObject) : "none";
        }

        /// <summary>"true" while the quick menu is open.</summary>
        [TestHook("leaveit.menuOpen")]
        static string MenuOpen(Dictionary<string, object> args) => LeaveItPlugin.Instance.Menu.IsOpen ? "true" : "false";

        /// <summary>Closes the quick menu if it is open.</summary>
        [TestHook("leaveit.menuClose")]
        static string MenuClose(Dictionary<string, object> args)
        {
            LeaveItPlugin.Instance.Menu.Close();
            return "closed";
        }

        /// <summary>All text in the quick menu (refreshed first).</summary>
        [TestHook("leaveit.menuText")]
        static string MenuText(Dictionary<string, object> args)
        {
            LeaveItPlugin.Instance.Menu.Refresh();
            return LeaveItPlugin.Instance.Menu.AllText();
        }

        /// <summary>Vanilla's auto-pickup switch (V). With "set": true/false, sets it first.</summary>
        [TestHook("leaveit.vanillaAuto")]
        static string VanillaAuto(Dictionary<string, object> args)
        {
            // Player.m_enableAutoPickup is private in the live game.
            ref var on = ref HarmonyLib.AccessTools.StaticFieldRefAccess<Player, bool>("m_enableAutoPickup");
            var set = S(args, "set");
            if (set.Length > 0) on = set == "true";
            return on ? "true" : "false";
        }

        /// <summary>A LeaveIt config value by "Section/Key".</summary>
        [TestHook("leaveit.cfg")]
        static string Cfg(Dictionary<string, object> args)
        {
            var parts = S(args, "key").Split('/');
            var entry = LeaveItPlugin.Instance.Config[parts[0], parts[1]];
            return Convert.ToString(entry.BoxedValue, CultureInfo.InvariantCulture);
        }

        /// <summary>Ends every "left this run" hold (types you dropped).</summary>
        [TestHook("leaveit.clearHolds")]
        static string ClearHolds(Dictionary<string, object> args)
        {
            LeaveItPlugin.Instance.Filter.ClearHolds();
            return "cleared";
        }

        /// <summary>"true" while a type you dropped is still left this run.</summary>
        [TestHook("leaveit.typeHeld")]
        static string TypeHeld(Dictionary<string, object> args) =>
            LeaveItPlugin.Instance.Filter.IsTypeHeld(S(args, "prefab"), DropBlocks.Now()) ? "true" : "false";

        /// <summary>Clears the recent drops / pickups list.</summary>
        [TestHook("leaveit.clearRecent")]
        static string ClearRecent(Dictionary<string, object> args)
        {
            UI.RecentLog.Clear();
            return "cleared";
        }

        /// <summary>Category-map prefab names the game doesn't have ("none" when every one exists).</summary>
        [TestHook("leaveit.unknownPrefabs")]
        static string UnknownPrefabs(Dictionary<string, object> args)
        {
            var missing = Filter.Categories.KnownPrefabs.Where(n => ObjectDB.instance.GetItemPrefab(n) == null).OrderBy(n => n).ToList();
            return missing.Count == 0 ? "none" : string.Join(",", missing);
        }

        /// <summary>
        /// Runs the filter's rules over a table of cases with real items (their trophy / food flags come from the
        /// game), then puts the config and holds back. Returns "ok N" or the failed cases, one per line.
        /// </summary>
        [TestHook("leaveit.matrix")]
        static string Matrix(Dictionary<string, object> args)
        {
            var plugin = LeaveItPlugin.Instance;
            var cfg = plugin.Settings;
            var f = plugin.Filter;
            var saved = plugin.Config.Keys.ToDictionary(k => k, k => plugin.Config[k].BoxedValue);
            var savedOthers = cfg.DropBlocksApplyToOthers;
            var fails = new List<string>();
            var n = 0;
            var me = P.GetPlayerID();
            var now = DropBlocks.Now();

            Filter.ItemRef Ref(string prefab, Filter.DropBlock block = null)
            {
                var go = ObjectDB.instance.GetItemPrefab(prefab) ?? throw new InvalidOperationException($"no item {prefab}");
                var shared = go.GetComponent<ItemDrop>().m_itemData.m_shared;
                return new Filter.ItemRef
                {
                    PrefabName = prefab,
                    IsTrophy = shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy,
                    IsFood = shared.m_food > 0f,
                    Drop = block,
                };
            }
            void Is<T>(string label, T want, T got)
            {
                n++;
                if (!EqualityComparer<T>.Default.Equals(want, got)) fails.Add($"{label}: want {want}, got {got}");
            }
            Filter.Why Why(string prefab, Filter.DropBlock block = null) => f.Explain(Ref(prefab, block), me, now);
            void Baseline()
            {
                foreach (var c in Filter.Categories.All) cfg.SetCategoryAutoPick(c, true);
                cfg.AutoPickUncategorized.Value = true;
                cfg.BlockedPrefabs.Value = "";
                cfg.AllowedPrefabs.Value = "";
                cfg.DropBlocksApplyToOthers = true;
                cfg.ServerLocked.Value = "";
                f.ClearHolds();
            }

            var reps = new (Filter.Category cat, string prefab)[]
            {
                (Filter.Category.Treasure, "Coins"), (Filter.Category.Metals, "CopperOre"), (Filter.Category.RareDrops, "HardAntler"),
                (Filter.Category.Stone, "Stone"), (Filter.Category.Wood, "Wood"), (Filter.Category.MobScraps, "Resin"),
                (Filter.Category.Food, "CookedMeat"), (Filter.Category.Trophies, "TrophyBoar"), (Filter.Category.Seeds, "CarrotSeeds"),
            };
            const string Other = "SwordIron";

            try
            {
                Baseline();
                // Groups: real items land in the right one, including the trophy / food fallbacks.
                foreach (var (cat, prefab) in reps) Is($"{prefab} group", cat, Filter.Categories.Of(Ref(prefab)));
                Is("TrophyDeer falls back to Trophies", Filter.Category.Trophies, Filter.Categories.Of(Ref("TrophyDeer")));
                Is("Raspberry falls back to Food", Filter.Category.Food, Filter.Categories.Of(Ref("Raspberry")));
                Is("Honey falls back to Food", Filter.Category.Food, Filter.Categories.Of(Ref("Honey")));
                Is("SwordIron is in no group", Filter.Category.None, Filter.Categories.Of(Ref(Other)));

                // Each switch leaves its own group and nothing else.
                foreach (var (cat, prefab) in reps)
                {
                    Baseline();
                    cfg.SetCategoryAutoPick(cat, false);
                    foreach (var (c2, p2) in reps)
                        Is($"{cat} off -> {p2}", c2 == cat ? Filter.Why.CategoryOff : Filter.Why.Auto, Why(p2));
                    Is($"{cat} off -> {Other}", Filter.Why.Auto, Why(Other));
                }
                Baseline();
                cfg.AutoPickUncategorized.Value = false;
                Is("Other items off", Filter.Why.Uncategorized, Why(Other));
                Is("Other items off leaves groups alone", Filter.Why.Auto, Why("Stone"));

                // Per-item choices over the group.
                Baseline();
                cfg.SetCategoryAutoPick(Filter.Category.Stone, false);
                f.SetOverride("Stone", Filter.ItemOverride.Always);
                Is("Always beats a group that's off", Filter.Why.Auto, Why("Stone"));
                Is("Always is only that item", Filter.Why.CategoryOff, Why("Grausten"));
                Is("Flint is not building stone", Filter.Category.None, Filter.Categories.Of(Ref("Flint")));
                cfg.AutoPickUncategorized.Value = false;
                f.SetOverride(Other, Filter.ItemOverride.Always);
                Is("Always beats Other items off", Filter.Why.Auto, Why(Other));
                Baseline();
                f.SetOverride("Wood", Filter.ItemOverride.Never);
                Is("Never beats a group that's on", Filter.Why.PrefabBlocked, Why("Wood"));
                Is("Never is only that item", Filter.Why.Auto, Why("FineWood"));
                f.SetOverride("Wood", Filter.ItemOverride.Always);
                Is("Always replaces Never", "", cfg.BlockedPrefabs.Value);
                Is("Always replaces Never (gate)", Filter.Why.Auto, Why("Wood"));
                cfg.BlockedPrefabs.Value = "Wood";
                Is("both lists by hand: Never wins", Filter.Why.PrefabBlocked, Why("Wood"));
                Baseline();
                cfg.AllowedPrefabs.Value = " stone , Coins ";
                cfg.SetCategoryAutoPick(Filter.Category.Stone, false);
                Is("lists ignore case and spaces", Filter.Why.Auto, Why("Stone"));

                // The server's locked list beats everything you set.
                Baseline();
                cfg.ServerLocked.Value = "Coins";
                Is("locked by the server", Filter.Why.ServerLocked, Why("Coins"));
                f.SetOverride("Coins", Filter.ItemOverride.Always);
                Is("players can't set a locked item", "", cfg.AllowedPrefabs.Value);
                cfg.AllowedPrefabs.Value = "Coins";
                Is("locked beats Always in the file", Filter.Why.ServerLocked, Why("Coins"));
                Is("locked is only that item", Filter.Why.Auto, Why("Ruby"));

                // Off: dropping does nothing (vanilla).
                Baseline();
                f.HoldType("Wood", Config.TempBlockMode.Off, 0);
                Is("Off: dropping doesn't leave the type", Filter.Why.Auto, Why("Wood"));
                Is("Off: a pile marked Off isn't left", Filter.Why.Auto, Why("Wood", new Filter.DropBlock { DroppedBy = me, Mode = Config.TempBlockMode.Off }));

                // The hold key's cycle.
                Baseline();
                Is("group on: hold -> never", Filter.ItemOverride.Never, f.NextOverride(Ref("Wood")));
                f.SetOverride("Wood", Filter.ItemOverride.Never);
                Is("never: hold -> group", Filter.ItemOverride.Group, f.NextOverride(Ref("Wood")));
                cfg.SetCategoryAutoPick(Filter.Category.Wood, false);
                f.SetOverride("Wood", Filter.ItemOverride.Group);
                Is("group off: hold -> always", Filter.ItemOverride.Always, f.NextOverride(Ref("Wood")));
                f.SetOverride("Wood", Filter.ItemOverride.Always);
                Is("always: hold -> group", Filter.ItemOverride.Group, f.NextOverride(Ref("Wood")));
                f.SetOverride("Wood", Filter.ItemOverride.Group);
                Is("back to the group", Filter.ItemOverride.Group, f.OverrideOf("Wood"));
                Is("lists empty again", "|", cfg.BlockedPrefabs.Value + "|" + cfg.AllowedPrefabs.Value);

                // Types you dropped (holds), in each stay-down mode.
                Baseline();
                f.HoldType("Wood", Config.TempBlockMode.UntilGrabbed, 0);
                Is("dropped type is left", Filter.Why.LeftThisRun, Why("Wood"));
                Is("only that type", Filter.Why.Auto, Why("FineWood"));
                f.GrabbedByHand("Stone");
                Is("grabbing another type keeps it", Filter.Why.LeftThisRun, Why("Wood"));
                f.GrabbedByHand("Wood");
                Is("grabbing one ends 'until grabbed'", Filter.Why.Auto, Why("Wood"));
                f.HoldType("Wood", Config.TempBlockMode.Timed, now + 120);
                f.GrabbedByHand("Wood");
                Is("grabbing doesn't end a timed hold", Filter.Why.LeftThisRun, Why("Wood"));
                f.HoldType("Wood", Config.TempBlockMode.Timed, now - 1);
                Is("an expired timed hold ends", Filter.Why.Auto, Why("Wood"));
                Is("and is forgotten", false, f.IsTypeHeld("Wood", now));
                f.HoldType("Wood", Config.TempBlockMode.UntilLogout, 0);
                f.GrabbedByHand("Wood");
                Is("grabbing doesn't end 'until logout'", Filter.Why.LeftThisRun, Why("Wood"));
                f.ReleaseType("Wood");
                Is("Pick up again ends it", Filter.Why.Auto, Why("Wood"));
                f.HoldType("Wood", Config.TempBlockMode.UntilGrabbed, 0);
                cfg.SetCategoryAutoPick(Filter.Category.Wood, false);
                f.ReleaseType("Wood");
                Is("released into a group that's off", Filter.Why.CategoryOff, Why("Wood"));

                // Holds against per-item choices.
                Baseline();
                f.SetOverride("Wood", Filter.ItemOverride.Always);
                f.HoldType("Wood", Config.TempBlockMode.UntilGrabbed, 0);
                Is("Always beats a dropped type", Filter.Why.Auto, Why("Wood"));
                f.SetOverride("Wood", Filter.ItemOverride.Group);
                Is("back to group: the hold counts again", Filter.Why.LeftThisRun, Why("Wood"));
                f.SetOverride("Wood", Filter.ItemOverride.Always);
                Is("setting Always ends the hold", false, f.IsTypeHeld("Wood", now));
                Baseline();
                f.SetOverride("Wood", Filter.ItemOverride.Never);
                f.HoldType("Wood", Config.TempBlockMode.UntilGrabbed, 0);
                f.GrabbedByHand("Wood");
                Is("Never stays after a grab", Filter.Why.PrefabBlocked, Why("Wood"));

                // Blocks on one dropped pile.
                Baseline();
                Filter.DropBlock Block(long by, Config.TempBlockMode mode, double until = 0, bool online = false) =>
                    new Filter.DropBlock { DroppedBy = by, Mode = mode, Until = until, DropperOnline = online };
                Is("my pile stays", Filter.Why.DropBlock, Why("Coins", Block(me, Config.TempBlockMode.UntilGrabbed)));
                f.SetOverride("Coins", Filter.ItemOverride.Always);
                Is("my pile stays even if Always", Filter.Why.DropBlock, Why("Coins", Block(me, Config.TempBlockMode.UntilGrabbed)));
                Baseline();
                Is("no dropper: no block", Filter.Why.Auto, Why("Coins", Block(0, Config.TempBlockMode.UntilGrabbed)));
                Is("someone else's pile, respected", Filter.Why.DropBlock, Why("Coins", Block(me + 1, Config.TempBlockMode.UntilGrabbed)));
                cfg.DropBlocksApplyToOthers = false;
                Is("someone else's pile, not respected", Filter.Why.Auto, Why("Coins", Block(me + 1, Config.TempBlockMode.UntilGrabbed)));
                Is("my own pile still stays", Filter.Why.DropBlock, Why("Coins", Block(me, Config.TempBlockMode.UntilGrabbed)));
                Baseline();
                Is("timed pile, running", Filter.Why.DropBlock, Why("Coins", Block(me, Config.TempBlockMode.Timed, now + 60)));
                Is("timed pile, ended", Filter.Why.Auto, Why("Coins", Block(me, Config.TempBlockMode.Timed, now - 1)));
                Is("until-logout pile, dropper on", Filter.Why.DropBlock, Why("Coins", Block(me, Config.TempBlockMode.UntilLogout, 0, true)));
                Is("until-logout pile, dropper gone", Filter.Why.Auto, Why("Coins", Block(me, Config.TempBlockMode.UntilLogout, 0, false)));
                cfg.SetCategoryAutoPick(Filter.Category.Treasure, false);
                Is("ended pile falls back to its group", Filter.Why.CategoryOff, Why("Coins", Block(me, Config.TempBlockMode.Timed, now - 1)));

                // Presets set every group, and Other items; per-item choices survive them.
                foreach (var preset in new[] { Filter.Preset.Everything, Filter.Preset.LeaveJunk, Filter.Preset.ValuablesOnly, Filter.Preset.ManualOnly })
                {
                    Baseline();
                    cfg.ApplyPreset(preset);
                    foreach (var (cat, prefab) in reps)
                        Is($"{preset}: {prefab}", Filter.Presets.AutoPicks(preset, cat) ? Filter.Why.Auto : Filter.Why.CategoryOff, Why(prefab));
                    Is($"{preset}: {Other}", Filter.Presets.AutoPicksOther(preset) ? Filter.Why.Auto : Filter.Why.Uncategorized, Why(Other));
                }
                Is("Manual only picks nothing", false, Filter.Presets.AutoPicksOther(Filter.Preset.ManualOnly));
                Is("Leave junk: Stone off", false, Filter.Presets.AutoPicks(Filter.Preset.LeaveJunk, Filter.Category.Stone));
                Is("Leave junk: Coins on", true, Filter.Presets.AutoPicks(Filter.Preset.LeaveJunk, Filter.Category.Treasure));
                Is("Valuables only: Food off", false, Filter.Presets.AutoPicks(Filter.Preset.ValuablesOnly, Filter.Category.Food));
                Baseline();
                f.SetOverride("Stone", Filter.ItemOverride.Always);
                f.SetOverride("Coins", Filter.ItemOverride.Never);
                cfg.ApplyPreset(Filter.Preset.ValuablesOnly);
                Is("Always survives a preset", Filter.Why.Auto, Why("Stone"));
                Is("Never survives a preset", Filter.Why.PrefabBlocked, Why("Coins"));
            }
            finally
            {
                foreach (var kv in saved) plugin.Config[kv.Key].BoxedValue = kv.Value;
                cfg.DropBlocksApplyToOthers = savedOthers;
                f.ClearHolds();
            }
            return fails.Count == 0 ? $"ok {n}" : string.Join("\n", fails);
        }

        /// <summary>
        /// The ground markers shown right now (after a fresh scan): "none", or "Stone:badge:grey:0.9,Wood:ring:amber:1.0".
        /// With "prefab", only that item's.
        /// </summary>
        [TestHook("leaveit.markers")]
        static string Markers(Dictionary<string, object> args)
        {
            var prefab = S(args, "prefab");
            var shown = LeaveItPlugin.Instance.Markers.Shown()
                .Where(m => prefab.Length == 0 || m.prefab.Equals(prefab, StringComparison.OrdinalIgnoreCase))
                .Select(m => $"{m.prefab}:{m.style}:{m.tone}:{m.alpha.ToString("0.0", CultureInfo.InvariantCulture)}")
                .Distinct().OrderBy(x => x).ToList();
            return shown.Count == 0 ? "none" : string.Join(",", shown);
        }

        /// <summary>The nearest drop's tint from a property block: "none" when it has no color override (as spawned).</summary>
        [TestHook("leaveit.tint")]
        static string Tint(Dictionary<string, object> args)
        {
            var drop = DropsNear(S(args, "prefab")).OrderBy(d => Vector3.Distance(d.transform.position, P.transform.position)).FirstOrDefault()
                       ?? throw new InvalidOperationException("no such drop nearby");
            var r = drop.GetComponentsInChildren<Renderer>().FirstOrDefault(x => x is MeshRenderer || x is SkinnedMeshRenderer);
            if (r == null || !r.HasPropertyBlock()) return "none";
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            var id = Shader.PropertyToID("_Color");
            if (!block.HasColor(id)) return "none";
            var c = block.GetColor(id);
            return c.r < 0.6f ? "dim" : "normal";
        }

        /// <summary>Fixed defaults that aren't in the config file: "holdSeconds" / "markerRange" set them; returns both.</summary>
        [TestHook("leaveit.tuning")]
        static string Tuning(Dictionary<string, object> args)
        {
            var cfg = LeaveItPlugin.Instance.Settings;
            if (float.TryParse(S(args, "holdSeconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out var h)) cfg.HoldSeconds = h;
            if (float.TryParse(S(args, "markerRange"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r)) cfg.MarkerRange = r;
            return $"hold={cfg.HoldSeconds.ToString(CultureInfo.InvariantCulture)} range={cfg.MarkerRange.ToString(CultureInfo.InvariantCulture)}";
        }

        /// <summary>The preset the group switches match right now (Everything, LeaveJunk, ValuablesOnly, ManualOnly or Custom).</summary>
        [TestHook("leaveit.preset")]
        static string PresetNow(Dictionary<string, object> args) => LeaveItPlugin.Instance.Settings.CurrentPreset().ToString();

        /// <summary>Switches the menu between the quick view ("false") and everything you've set ("true").</summary>
        [TestHook("leaveit.menuFull")]
        static string MenuFull(Dictionary<string, object> args)
        {
            var set = S(args, "set");
            if (set.Length > 0) LeaveItPlugin.Instance.Menu.SetFull(set == "true");
            return LeaveItPlugin.Instance.Menu.IsFull ? "true" : "false";
        }

        /// <summary>Types "name" into the menu's Add an item field and presses "list" (Always / Never). Returns "added" or the error.</summary>
        [TestHook("leaveit.addItem")]
        static string AddItem(Dictionary<string, object> args) =>
            LeaveItPlugin.Instance.Menu.TestAdd(S(args, "name"), S(args, "list") != "Never");

        /// <summary>Simulates the item unloading and loading again: vanilla's m_autoPickup resets to true.</summary>
        [TestHook("leaveit.forgetVanillaFlag")]
        static string ForgetVanillaFlag(Dictionary<string, object> args)
        {
            var n = 0;
            foreach (var d in DropsNear(S(args, "prefab")))
            {
                d.m_autoPickup = true;
                n++;
            }
            return n.ToString(CultureInfo.InvariantCulture);
        }
    

        /// <summary>
        /// Server sync (M6). "asClient" true/false acts as a client of a remote server; "deliver" hands the client the
        /// rules package the server builds (what the RPC carries); "addPeer" registers uid/playerId/session as online on
        /// the server (it's dropped within half a second, since no such peer is connected, so ask in the same call, with
        /// "askSession" to ask about another session); "live" with playerId/session asks if that session is live ("me" = the local player, current session).
        /// Returns "registered=… remote=… peers=N broadcasts=N" or the live answer.
        /// </summary>
        static int _mark;

        [TestHook("leaveit.sync")]
        static string Sync(Dictionary<string, object> args)
        {
            var set = S(args, "asClient");
            if (set.Length > 0)
            {
                Server.ServerFilterSync.TestAsClient = set == "true";
                Server.ServerFilterSync.TestForgetRemote();
            }
            if (S(args, "mark") == "true") _mark = Server.ServerFilterSync.Broadcasts;
            if (S(args, "deliver") == "true") Server.ServerFilterSync.Receive(Server.ServerFilterSync.Pack());
            long L(string k) => long.Parse(S(args, k), CultureInfo.InvariantCulture);
            if (S(args, "addPeer").Length > 0) Server.ServerFilterSync.TestAddPeer(L("addPeer"), L("playerId"), L("session"));
            if (S(args, "live").Length > 0)
            {
                var me = S(args, "playerId") == "me";
                var id = me ? P.GetPlayerID() : L("playerId");
                var session = S(args, "session") == "me" ? DropBlocks.Session
                    : S(args, "askSession").Length > 0 ? L("askSession") : L("session");
                return DropBlocks.IsSessionLive(id, session) ? "live" : "gone";
            }
            return $"registered={Server.ServerFilterSync.Registered} remote={Server.ServerFilterSync.RemoteLocked ?? "none"} peers={Server.ServerFilterSync.PeerCount} sinceMark={Server.ServerFilterSync.Broadcasts - _mark}";
        }
    }
}
