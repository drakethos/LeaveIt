using System.Collections.Generic;
using BepInEx.Configuration;
using LeaveIt.Filter;
using UnityEngine;

namespace LeaveIt.Config
{
    /// <summary>Typed wrapper around BepInEx config entries. See PLAN.md, Decisions.</summary>
    public class LeaveItConfig
    {
        // Keys: modifier + key. Shift is Valheim's run key, so the default modifier is Left Alt.
        public ConfigEntry<KeyCode> Modifier { get; }
        public ConfigEntry<KeyCode> HoverKey { get; }
        public ConfigEntry<KeyCode> MenuKey { get; }
        public ConfigEntry<float> HoldSeconds { get; }

        // Things I drop
        public ConfigEntry<bool> BlockOwnDrops { get; }
        public ConfigEntry<TempBlockMode> DefaultTempBlockMode { get; }
        public ConfigEntry<int> TempBlockMinutes { get; }
        public ConfigEntry<bool> DropBlocksApplyToOthers { get; }

        // Filter
        public ConfigEntry<Preset> ActivePreset { get; }
        public ConfigEntry<string> BlockedPrefabs { get; }
        public ConfigEntry<string> AllowedPrefabs { get; }
        public ConfigEntry<bool> AutoPickUncategorized { get; }
        private readonly Dictionary<Category, ConfigEntry<bool>> _categories = new Dictionary<Category, ConfigEntry<bool>>();

        // Visuals
        public ConfigEntry<GroundMarker> Marker { get; }
        public ConfigEntry<float> MarkerRange { get; }

        // Server enforcement
        public ConfigEntry<bool> ServerEnforcementEnabled { get; }

        public LeaveItConfig(ConfigFile file)
        {
            Modifier = file.Bind("Keys", "Modifier", KeyCode.LeftAlt,
                "Held with the hover key and the menu key. Not Shift by default: Shift is Valheim's run key.");
            HoverKey = file.Bind("Keys", "HoverKey", KeyCode.E,
                "With the modifier, on a dropped item: tap leaves this drop, hold never auto-picks that item type.");
            MenuKey = file.Bind("Keys", "MenuKey", KeyCode.V,
                "With the modifier: opens the quick menu. V alone stays Valheim's auto-pickup toggle.");
            HoldSeconds = file.Bind("Keys", "HoldSeconds", 0.6f,
                new ConfigDescription("How long to hold the hover key to block the whole item type.", new AcceptableValueRange<float>(0.2f, 2f)));

            BlockOwnDrops = file.Bind("Drops", "LeaveMyDrops", true,
                "Items you drop or throw out stay on the ground until the block ends.");
            DefaultTempBlockMode = file.Bind("Drops", "StayDown", TempBlockMode.UntilGrabbed,
                "How long a dropped item stays blocked: until you grab it by hand, for a number of minutes, or until you log out.");
            TempBlockMinutes = file.Bind("Drops", "Minutes", 10,
                new ConfigDescription("Minutes for StayDown = Timed.", new AcceptableValueRange<int>(1, 240)));
            DropBlocksApplyToOthers = file.Bind("Drops", "OthersRespectMyDrops", true,
                "Other players' auto-pickup also leaves your dropped items alone (they need Leave It too). They can still grab them by hand.");

            ActivePreset = file.Bind("Filter", "Preset", Preset.Everything,
                "Last preset picked in the quick menu. Custom = the category switches below.");
            BlockedPrefabs = file.Bind("Filter", "BlockedPrefabs", "",
                "Comma-separated prefab names never auto-picked (wins over categories).");
            AllowedPrefabs = file.Bind("Filter", "AllowedPrefabs", "",
                "Comma-separated prefab names always auto-picked (wins over categories).");
            AutoPickUncategorized = file.Bind("Filter", "AutoPickOther", true,
                "Auto-pick items that are in no category.");
            foreach (var cat in Categories.All)
                _categories[cat] = file.Bind("Categories", cat.ToString(), true, $"Auto-pick {cat}.");

            Marker = file.Bind("Visuals", "GroundMarker", GroundMarker.Badge,
                "How items auto-pickup will leave show on the ground: Badge (icon over the item), Ring (circle under it), Dim (item drawn darker), RevealOnModifier (badges while the modifier is held), or Off. Amber = you dropped it, grey = your rules.");
            MarkerRange = file.Bind("Visuals", "MarkerRange", 10f,
                new ConfigDescription("Meters around you that left items are marked. Badges fade out toward the edge.", new AcceptableValueRange<float>(3f, 30f)));

            ServerEnforcementEnabled = file.Bind("Server", "EnforceServerRules", false,
                "When true and the server runs Leave It, the server's blocked list is locked for every player. Not built yet.");
        }

        public bool CategoryAutoPick(Category c) => !_categories.TryGetValue(c, out var e) || e.Value;

        public void SetCategoryAutoPick(Category c, bool value)
        {
            if (_categories.TryGetValue(c, out var e)) e.Value = value;
        }

        public void ApplyPreset(Preset preset)
        {
            ActivePreset.Value = preset;
            if (preset == Preset.Custom) return;
            foreach (var cat in Categories.All)
                SetCategoryAutoPick(cat, Presets.AutoPicks(preset, cat));
            AutoPickUncategorized.Value = Presets.AutoPicksOther(preset);
        }
    }

    public enum TempBlockMode
    {
        UntilGrabbed,
        Timed,
        UntilLogout
    }

    public enum GroundMarker
    {
        Badge,
        Ring,
        Dim,
        RevealOnModifier,
        Off
    }
}
