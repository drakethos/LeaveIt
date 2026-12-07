using BepInEx.Configuration;
using UnityEngine;

namespace LeaveIt.Config
{
    /// <summary>
    /// Typed wrapper around BepInEx config entries.
    /// Defaults are placeholders until the key layout is settled (see PLAN.md, open questions).
    /// </summary>
    public class LeaveItConfig
    {
        // Keys
        public ConfigEntry<KeyCode> BlockHoverKey { get; }
        public ConfigEntry<KeyCode> QuickMenuKey { get; }

        // Temp block defaults
        public ConfigEntry<TempBlockMode> DefaultTempBlockMode { get; }
        public ConfigEntry<int> TempBlockMinutes { get; }

        // Categories and presets (stored as comma-separated lists for now)
        public ConfigEntry<string> ValuablesTags { get; }
        public ConfigEntry<string> BlockedPrefabs { get; }
        public ConfigEntry<string> AllowedPrefabs { get; }
        public ConfigEntry<FilterMode> ActiveFilterMode { get; }

        // Server enforcement
        public ConfigEntry<bool> ServerEnforcementEnabled { get; }

        public LeaveItConfig(ConfigFile file)
        {
            BlockHoverKey = file.Bind("Keys", "BlockHoverKey", KeyCode.E,
                "Key to block or unblock the hovered dropped item. Placeholder: not final, check conflicts.");
            QuickMenuKey = file.Bind("Keys", "QuickMenuKey", KeyCode.V,
                "Key to open the quick menu. Placeholder: should hook into Valheim's auto-pickup key.");

            DefaultTempBlockMode = file.Bind("TempBlock", "DefaultMode", TempBlockMode.UntilGrabbed,
                "How long a temporary block lasts by default.");
            TempBlockMinutes = file.Bind("TempBlock", "Minutes", 10,
                "Minutes for a timed temporary block (used when mode is Timed).");

            ValuablesTags = file.Bind("Categories", "ValuablesPrefabs", "",
                "Comma-separated prefab names counted as valuables for the 'all but valuables' mode.");
            BlockedPrefabs = file.Bind("Filter", "BlockedPrefabs", "",
                "Comma-separated prefab names never auto-picked up.");
            AllowedPrefabs = file.Bind("Filter", "AllowedPrefabs", "",
                "Comma-separated prefab names allowed when the filter is in allow-list mode.");
            ActiveFilterMode = file.Bind("Filter", "Mode", FilterMode.BlockList,
                "BlockList: pick up everything except the blocked list. AllowList: pick up only the allowed list.");

            ServerEnforcementEnabled = file.Bind("Server", "EnforceServerRules", false,
                "When true and the server runs Leave It, the server rejects blocked pickups. Stub.");
        }
    }

    public enum TempBlockMode
    {
        UntilGrabbed,
        Timed,
        UntilLogout
    }

    public enum FilterMode
    {
        BlockList,
        AllowList
    }
}
