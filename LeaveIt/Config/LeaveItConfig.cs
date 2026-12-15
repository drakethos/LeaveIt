using System.Collections.Generic;
using BepInEx.Configuration;
using LeaveIt.Filter;
using UnityEngine;

namespace LeaveIt.Config
{
    /// <summary>
    /// The config file, kept small: which groups auto-pickup takes (Filters), your own lists (Lists), the server's
    /// locked list (Server), and a few options. Everything else is a fixed default.
    /// </summary>
    public class LeaveItConfig
    {
        // Filters: one switch per group, plus Other (items in no group). The quick menu's chips and presets write these.
        private readonly Dictionary<Category, ConfigEntry<bool>> _categories = new Dictionary<Category, ConfigEntry<bool>>();
        public ConfigEntry<bool> AutoPickUncategorized { get; }

        // Lists: your own per-item choices, over the groups.
        public ConfigEntry<string> AllowedPrefabs { get; }
        public ConfigEntry<string> BlockedPrefabs { get; }

        // Server: never auto-picked for anyone, and players can't change it.
        public ConfigEntry<string> ServerLocked { get; }

        // Options
        public ConfigEntry<KeyCode> Modifier { get; }
        public ConfigEntry<KeyCode> HoverKey { get; }
        public ConfigEntry<KeyCode> MenuKey { get; }
        public ConfigEntry<TempBlockMode> DefaultTempBlockMode { get; }
        public ConfigEntry<int> TempBlockMinutes { get; }
        public ConfigEntry<GroundMarker> Marker { get; }

        // Fixed defaults, not in the file. Tests may change them.
        public float HoldSeconds { get; set; } = 0.6f;
        public float MarkerRange { get; set; } = 10f;
        /// <summary>Other players with Leave It leave your dropped piles alone too (they can still grab them by hand).</summary>
        public bool DropBlocksApplyToOthers { get; set; } = true;

        public LeaveItConfig(ConfigFile file)
        {
            foreach (var cat in Categories.All)
                _categories[cat] = file.Bind("Filters", cat.ToString(), true, $"Auto-pick {Categories.Describe(cat)}");
            AutoPickUncategorized = file.Bind("Filters", "Other", true, "Auto-pick everything in no group above (gear, tools, and the rest).");

            AllowedPrefabs = file.Bind("Lists", "Always", "",
                "Items always auto-picked, even when their group is off. Comma-separated item (prefab) names, e.g. Stone,Coins.");
            BlockedPrefabs = file.Bind("Lists", "Never", "",
                "Items never auto-picked, even when their group is on. Comma-separated item (prefab) names.");

            ServerLocked = file.Bind("Server", "Locked", "",
                "Items never auto-picked by anyone, comma-separated. Set it in the server's file: it's sent to every player who joins, and again when you edit it. Players can't change it. In single player or when you host, this list applies to you.");

            Modifier = file.Bind("Options", "Modifier", KeyCode.LeftAlt, "Held with the hover key and the menu key.");
            HoverKey = file.Bind("Options", "HoverKey", KeyCode.E,
                "With the modifier, on an item on the ground: tap leaves this pile, hold sets always / never / back to its group.");
            MenuKey = file.Bind("Options", "MenuKeyOverride", KeyCode.None,
                "With the modifier: opens the quick menu. None (default) uses Valheim's own auto-pickup key, whatever you have it bound to. Set a key here only to use a different one. The auto-pickup key alone stays vanilla's toggle.");
            DefaultTempBlockMode = file.Bind("Options", "WhenIDrop", TempBlockMode.UntilGrabbed,
                "When you drop an item, leave that item type: until you grab one by hand (UntilGrabbed), for Minutes (Timed), until you log out (UntilLogout), or Off (vanilla).");
            TempBlockMinutes = file.Bind("Options", "Minutes", 10,
                new ConfigDescription("Minutes for WhenIDrop = Timed.", new AcceptableValueRange<int>(1, 240)));
            Marker = file.Bind("Options", "GroundMarker", GroundMarker.Badge,
                "How items auto-pickup will leave show on the ground: Badge, Ring, Dim, RevealOnModifier (badges while the modifier is held), or Off.");

            Migrate(file);
        }

        /// <summary>
        /// Moves values from the first test builds' layout (Categories, Filter, Drops, Keys, Visuals, Server) into this
        /// one, then drops every entry this version doesn't use, so the file stays short.
        /// </summary>
        void Migrate(ConfigFile file)
        {
            var orphans = HarmonyLib.Traverse.Create(file).Property("OrphanedEntries").GetValue<Dictionary<ConfigDefinition, string>>();
            if (orphans == null || orphans.Count == 0) return;

            string Old(string section, string key) =>
                orphans.TryGetValue(new ConfigDefinition(section, key), out var v) ? v : null;
            void Move<T>(ConfigEntry<T> to, string section, string key)
            {
                var v = Old(section, key);
                if (v != null) to.SetSerializedValue(v);
            }

            foreach (var kv in _categories) Move(kv.Value, "Categories", kv.Key.ToString());
            Move(AutoPickUncategorized, "Filter", "AutoPickOther");
            Move(AllowedPrefabs, "Filter", "AllowedPrefabs");
            Move(BlockedPrefabs, "Filter", "BlockedPrefabs");
            Move(Modifier, "Keys", "Modifier");
            Move(HoverKey, "Keys", "HoverKey");
            Move(DefaultTempBlockMode, "Drops", "StayDown");
            if (Old("Drops", "LeaveMyDrops") == "false") DefaultTempBlockMode.Value = TempBlockMode.Off;
            Move(TempBlockMinutes, "Drops", "Minutes");
            Move(Marker, "Visuals", "GroundMarker");

            orphans.Clear();
            file.Save();
        }

        public bool CategoryAutoPick(Category c) => !_categories.TryGetValue(c, out var e) || e.Value;

        public void SetCategoryAutoPick(Category c, bool value)
        {
            if (_categories.TryGetValue(c, out var e)) e.Value = value;
        }

        public void ApplyPreset(Preset preset)
        {
            if (preset == Preset.Custom) return;
            foreach (var cat in Categories.All)
                SetCategoryAutoPick(cat, Presets.AutoPicks(preset, cat));
            AutoPickUncategorized.Value = Presets.AutoPicksOther(preset);
        }

        /// <summary>The preset the switches match right now, or Custom.</summary>
        public Preset CurrentPreset()
        {
            foreach (var p in new[] { Preset.Everything, Preset.LeaveJunk, Preset.ValuablesOnly, Preset.ManualOnly })
            {
                var match = AutoPickUncategorized.Value == Presets.AutoPicksOther(p);
                foreach (var c in Categories.All) match &= CategoryAutoPick(c) == Presets.AutoPicks(p, c);
                if (match) return p;
            }
            return Preset.Custom;
        }
    }

    /// <summary>What dropping an item does. Values are stored on dropped items, so Off is last.</summary>
    public enum TempBlockMode
    {
        UntilGrabbed,
        Timed,
        UntilLogout,
        Off,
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
