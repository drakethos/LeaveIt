using HarmonyLib;

namespace LeaveIt.Patches
{
    /// <summary>
    /// Hooks Valheim's auto-pickup check so the filter can veto pickups.
    /// STUB: the target method and its signature must be confirmed against
    /// assembly_valheim.dll before this does anything. Nothing is patched yet.
    /// </summary>
    internal static class AutoPickupPatch
    {
        // TODO: confirm the real type and method, e.g. Player.AutoPickup or the
        // ItemDrop pickup check, then fill in these attributes:
        //
        // [HarmonyPatch(typeof(Player), nameof(Player.AutoPickup))]
        // [HarmonyPrefix]
        // static bool Prefix(...) { ... return LeaveItPlugin.Instance.Filter.ShouldAutoPickup(...); }
        //
        // A prefix returning false skips the vanilla pickup for that item.
    }
}
