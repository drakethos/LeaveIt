using System;
using HarmonyLib;
using LeaveIt.Filter;
using LeaveIt.UI;
using UnityEngine;

namespace LeaveIt.Patches
{
    /// <summary>Adds LeaveIt's status and key hint under an item's hover text (the HUD asks for it every frame).</summary>
    [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.GetHoverText))]
    internal static class ItemDropHoverTextPatch
    {
        static readonly ItemRef Scratch = new ItemRef();
        static readonly DropBlock ScratchBlock = new DropBlock();

        static void Postfix(ItemDrop __instance, ref string __result)
        {
            try
            {
                var plugin = LeaveItPlugin.Instance;
                var player = Player.m_localPlayer;
                if (plugin == null || player == null || __instance == null) return;

                AutoPickupGate.Describe(__instance, Scratch, ScratchBlock);
                var why = plugin.Filter.Explain(Scratch, player.GetPlayerID(), DropBlocks.Now());
                __result += Labels.HoverLines(__instance, Scratch, why, plugin.Hover.HoldProgress(__instance));
            }
            catch (Exception e)
            {
                LeaveItPlugin.LogOnce("hover", $"Hover text failed: {e}");
            }
        }
    }

    /// <summary>
    /// Modifier + E must not also pick the item up: Valheim's own Use (E) reaches ItemDrop.Interact in the same frame.
    /// While the LeaveIt modifier is held, picking up a ground item by Use is skipped.
    /// </summary>
    [HarmonyPatch(typeof(ItemDrop), nameof(ItemDrop.Interact))]
    internal static class ItemDropInteractPatch
    {
        static bool Prefix(ref bool __result)
        {
            var cfg = LeaveItPlugin.Instance?.Settings;
            if (cfg == null || !Input.GetKey(cfg.Modifier.Value)) return true;
            __result = false;
            return false;
        }
    }
}
