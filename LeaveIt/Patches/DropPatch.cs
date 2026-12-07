using HarmonyLib;

namespace LeaveIt.Patches
{
    /// <summary>
    /// Watches for player drops so the mod can temp-block the thrown object
    /// and record it in the recent list.
    /// STUB: patch target not yet confirmed. See PLAN.md, milestone 5.
    /// </summary>
    internal static class DropPatch
    {
        // TODO: confirm the drop method (e.g. Inventory/Player drop path) and how
        // to get the dropped object's stable ID across clients.
        //
        // Postfix idea:
        //   LeaveItPlugin.Instance.Filter.RecordRecent(prefabName);
        //   LeaveItPlugin.Instance.Filter.BlockInstance(instanceId, DefaultMode);
    }
}
