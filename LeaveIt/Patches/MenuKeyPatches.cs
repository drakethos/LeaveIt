using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LeaveIt.UI;
using UnityEngine;

namespace LeaveIt.Patches
{
    /// <summary>
    /// Player.Update toggles vanilla auto-pickup on <c>ZInput.GetButtonDown("AutoPickup")</c> (V by default, or whatever
    /// the player rebinds it to). LeaveIt's menu is modifier + that same button, so that one check is wrapped to ignore it
    /// while the LeaveIt modifier is held. The button alone stays vanilla.
    /// </summary>
    [HarmonyPatch(typeof(Player), "Update")]
    internal static class VanillaAutoPickupKeyPatch
    {
        static readonly MethodInfo GetButtonDown = AccessTools.Method(typeof(ZInput), nameof(ZInput.GetButtonDown), new[] { typeof(string) });
        static readonly MethodInfo Filter = AccessTools.Method(typeof(VanillaAutoPickupKeyPatch), nameof(NotWithModifier));

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var list = new List<CodeInstruction>(instructions);
            var wrapped = 0;
            for (var i = 0; i < list.Count - 1; i++)
            {
                if (list[i].opcode == OpCodes.Ldstr && (list[i].operand as string) == "AutoPickup" && list[i + 1].Calls(GetButtonDown))
                {
                    list.Insert(i + 2, new CodeInstruction(OpCodes.Call, Filter));
                    wrapped++;
                }
            }
            if (wrapped != 1)
                LeaveItPlugin.Log?.LogWarning($"Vanilla auto-pickup key: expected 1 check, wrapped {wrapped}. Modifier+auto-pickup key may also toggle vanilla.");
            return list;
        }

        static bool NotWithModifier(bool pressed)
        {
            if (!pressed) return false;
            var cfg = LeaveItPlugin.Instance?.Settings;
            return cfg == null || !Input.GetKey(cfg.Modifier.Value);
        }
    }

    /// <summary>Logs the local player's pickups (auto or by hand) for the quick menu's recent list.</summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.Pickup), new[] { typeof(GameObject), typeof(bool), typeof(bool) })]
    internal static class PickupLogPatch
    {
        // What is picked up, read before the pickup moves the item into the inventory.
        static void Prefix(Humanoid __instance, GameObject go, out RecentLog.Entry __state)
        {
            __state = null;
            if (__instance != Player.m_localPlayer || go == null) return;
            var drop = go.GetComponent<ItemDrop>();
            if (drop?.m_itemData == null) return;
            var shared = drop.m_itemData.m_shared;
            __state = new RecentLog.Entry
            {
                Prefab = Utils.GetPrefabName(go), Name = Labels.TypeName(drop), Stack = drop.m_itemData.m_stack,
                IsTrophy = shared != null && shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy,
                IsFood = shared != null && shared.m_food > 0f,
            };
        }

        static void Postfix(bool __result, RecentLog.Entry __state)
        {
            try
            {
                if (!__result || __state == null) return;
                RecentLog.PickedUp(__state.Prefab, __state.Name, __state.Stack, __state.IsTrophy, __state.IsFood);
                if (!AutoPickupScope.Active) LeaveItPlugin.Instance?.Filter.GrabbedByHand(__state.Prefab);
            }
            catch (Exception e)
            {
                LeaveItPlugin.LogOnce("pickuplog", $"Could not log a pickup: {e}");
            }
        }
    }

    /// <summary>True while Player.AutoPickup runs, so a Pickup outside it was the player's own (E).</summary>
    [HarmonyPatch(typeof(Player), nameof(Player.AutoPickup))]
    internal static class AutoPickupScope
    {
        internal static bool Active;
        static void Prefix() => Active = true;
        static void Finalizer() => Active = false;
    }
}
