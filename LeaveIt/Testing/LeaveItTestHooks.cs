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
    }
}
