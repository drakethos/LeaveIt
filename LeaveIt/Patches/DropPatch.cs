using System;
using HarmonyLib;
using LeaveIt.Config;
using LeaveIt.Filter;

namespace LeaveIt.Patches
{
    /// <summary>
    /// Humanoid.DropItem calls ItemDrop.OnPlayerDrop, which only sets the non-saved <c>m_autoPickup = false</c>.
    /// That flag resets when the item unloads, which is why thrown-out rocks come back. We store the block on the
    /// item's ZDO instead (it saves with the world and every client sees it) and hand the decision to the gate.
    /// </summary>
    [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.OnPlayerDrop))]
    internal static class DropPatch
    {
        static void Postfix(ItemDrop __instance)
        {
            try
            {
                var plugin = LeaveItPlugin.Instance;
                var player = Player.m_localPlayer;
                if (plugin == null || player == null || __instance == null) return;

                UI.RecentLog.Dropped(__instance);
                var mode = plugin.Settings.DefaultTempBlockMode.Value;
                if (mode == TempBlockMode.Off) return; // vanilla: its own drop flag, nothing more
                var until = mode == TempBlockMode.Timed ? DropBlocks.Now() + plugin.Settings.TempBlockMinutes.Value * 60.0 : 0.0;
                // Dropping a type means "not this run": every one of that type is left, not just this pile.
                // An item you set to "always" keeps being picked up; only this pile stays down.
                var prefab = Utils.GetPrefabName(__instance.gameObject);
                if (plugin.Filter.OverrideOf(prefab) != ItemOverride.Always)
                    plugin.Filter.HoldType(prefab, mode, until);
                if (DropBlocks.Write(__instance, player.GetPlayerID(), mode, until))
                    __instance.m_autoPickup = true; // our ZDO block decides from now on, so timed blocks can expire
            }
            catch (Exception e)
            {
                LeaveItPlugin.LogOnce("drop", $"Could not mark a dropped item: {e}");
            }
        }
    }

    /// <summary>Reads and writes the temp block stored on a dropped item's ZDO.</summary>
    internal static class DropBlocks
    {
        const string KeyBy = "LeaveIt_by";
        const string KeyMode = "LeaveIt_mode";
        const string KeyUntilMs = "LeaveIt_untilMs";
        const string KeySession = "LeaveIt_session";

        /// <summary>Changes every game launch, so UntilLogout blocks end when the dropper's session ends.</summary>
        internal static readonly long Session = DateTime.UtcNow.Ticks ^ UnityEngine.Random.Range(1, int.MaxValue);

        // ItemDrop.m_nview is private in the live game (the publicized ref hides that).
        static readonly AccessTools.FieldRef<ItemDrop, ZNetView> NView = AccessTools.FieldRefAccess<ItemDrop, ZNetView>("m_nview");

        static ZNetView ViewOf(ItemDrop drop)
        {
            var v = NView(drop);
            return v != null && v.IsValid() ? v : null;
        }

        internal static double Now() => ZNet.instance != null ? ZNet.instance.GetTimeSeconds() : 0.0;

        internal static bool Write(ItemDrop drop, long playerId, TempBlockMode mode, double until)
        {
            var view = ViewOf(drop);
            var zdo = view?.GetZDO();
            if (zdo == null) return false;
            if (!view.IsOwner()) view.ClaimOwnership(); // hover-key tap on an item someone else owns
            zdo.Set(KeyBy, playerId);
            zdo.Set(KeyMode, (int)mode);
            zdo.Set(KeyUntilMs, (long)(until * 1000.0));
            zdo.Set(KeySession, Session);
            return true;
        }

        internal static void Clear(ItemDrop drop)
        {
            var view = ViewOf(drop);
            var zdo = view?.GetZDO();
            if (zdo == null) return;
            if (!view.IsOwner()) view.ClaimOwnership();
            zdo.Set(KeyBy, 0L);
        }

        internal static bool Read(ItemDrop drop, DropBlock into)
        {
            var zdo = ViewOf(drop)?.GetZDO();
            if (zdo == null) return false;
            var by = zdo.GetLong(KeyBy, 0L);
            if (by == 0L) return false;
            into.DroppedBy = by;
            into.Mode = (TempBlockMode)zdo.GetInt(KeyMode, 0);
            into.Until = zdo.GetLong(KeyUntilMs, 0L) / 1000.0;
            into.DropperOnline = into.Mode == TempBlockMode.UntilLogout && IsSessionLive(by, zdo.GetLong(KeySession, 0L));
            return true;
        }

        internal static bool IsSessionLive(long droppedBy, long session)
        {
            var me = Player.m_localPlayer;
            if (me != null && me.GetPlayerID() == droppedBy) return session == Session;
            // Someone else's drop: the server knows who is online in which session. Without Leave It on the server,
            // treat it as live while that player is loaded near us.
            var known = Server.ServerFilterSync.IsSessionLive(droppedBy, session);
            if (known.HasValue) return known.Value;
            foreach (var p in Player.GetAllPlayers())
                if (p != null && p.GetPlayerID() == droppedBy) return true;
            return false;
        }
    }
}
