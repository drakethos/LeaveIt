using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using LeaveIt.Filter;

namespace LeaveIt.Patches
{
    /// <summary>
    /// Player.AutoPickup reads <c>itemDrop.m_autoPickup</c> inline for every item in range (checked against
    /// the installed assembly_valheim IL, 2026-12-06). We swap that one field read for <see cref="AutoPickupGate.Allow"/>, which keeps
    /// the vanilla flag and adds LeaveIt's rules. Rules are read live, so a change applies to items already on the ground.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.AutoPickup))]
    internal static class AutoPickupPatch
    {
        static readonly FieldInfo AutoPickupField = AccessTools.Field(typeof(ItemDrop), nameof(ItemDrop.m_autoPickup));
        static readonly MethodInfo Gate = AccessTools.Method(typeof(AutoPickupGate), nameof(AutoPickupGate.Allow));

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var replaced = 0;
            foreach (var ins in instructions)
            {
                if (ins.LoadsField(AutoPickupField))
                {
                    // Stack holds the ItemDrop either way: Allow(ItemDrop) -> bool replaces ldfld m_autoPickup.
                    var call = new CodeInstruction(OpCodes.Call, Gate);
                    call.labels.AddRange(ins.labels);
                    call.blocks.AddRange(ins.blocks);
                    replaced++;
                    yield return call;
                    continue;
                }
                yield return ins;
            }
            if (replaced != 1)
                LeaveItPlugin.Log?.LogWarning($"AutoPickup: expected 1 m_autoPickup read, replaced {replaced}. Filtering may be off.");
        }
    }

    internal static class AutoPickupGate
    {
        // Reused every check: AutoPickup runs each physics tick for every item in range.
        static readonly ItemRef Scratch = new ItemRef();
        static readonly DropBlock ScratchBlock = new DropBlock();

        public static bool Allow(ItemDrop drop)
        {
            if (drop == null || !drop.m_autoPickup) return false;
            try
            {
                var plugin = LeaveItPlugin.Instance;
                var player = Player.m_localPlayer;
                if (plugin == null || player == null) return true;

                Describe(drop, Scratch, ScratchBlock);
                return plugin.Filter.ShouldAutoPickup(Scratch, player.GetPlayerID(), DropBlocks.Now());
            }
            catch (Exception e)
            {
                LeaveItPlugin.LogOnce("gate", $"Auto-pickup check failed, using vanilla: {e}");
                return true;
            }
        }

        /// <summary>Fills an <see cref="ItemRef"/> from a live drop. <paramref name="block"/> is reused for the ZDO block.</summary>
        internal static void Describe(ItemDrop drop, ItemRef into, DropBlock block)
        {
            var shared = drop.m_itemData?.m_shared;
            into.PrefabName = Utils.GetPrefabName(drop.gameObject);
            into.IsTrophy = shared != null && shared.m_itemType == ItemDrop.ItemData.ItemType.Trophy;
            into.IsFood = shared != null && shared.m_food > 0f;
            into.Drop = DropBlocks.Read(drop, block) ? block : null;
        }
    }
}
