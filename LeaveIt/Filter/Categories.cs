using System;
using System.Collections.Generic;

namespace LeaveIt.Filter
{
    /// <summary>Category keys. Each one is an "auto-pick" switch in the quick menu and the config.</summary>
    public enum Category
    {
        None,
        Treasure,
        Metals,
        RareDrops,
        Stone,
        Wood,
        MobScraps,
        Food,
        Trophies,
        Seeds,
    }

    /// <summary>
    /// Maps an item to its category. Prefab names are checked first, then the item's type, so modded items
    /// still fall into Trophies or Food. Pure data: no game types.
    /// </summary>
    public static class Categories
    {
        /// <summary>The three groups under "All valuables".</summary>
        public static readonly Category[] Valuables = { Category.Treasure, Category.Metals, Category.RareDrops };

        public static readonly Category[] All =
        {
            Category.Treasure, Category.Metals, Category.RareDrops, Category.Stone, Category.Wood,
            Category.MobScraps, Category.Food, Category.Trophies, Category.Seeds,
        };

        // Vanilla prefab names. Players can add more through the config (BlockedPrefabs / AllowedPrefabs).
        static readonly Dictionary<string, Category> ByPrefab = Build(
            (Category.Treasure, new[] { "Coins", "Amber", "AmberPearl", "Ruby", "SilverNecklace" }),
            (Category.Metals, new[]
            {
                "CopperOre", "TinOre", "IronScrap", "IronOre", "SilverOre", "BlackMetalScrap", "FlametalOre", "FlametalOreNew",
                "CopperScrap", "BronzeScrap", "Copper", "Tin", "Bronze", "Iron", "Silver", "BlackMetal", "Flametal", "FlametalNew",
            }),
            (Category.RareDrops, new[]
            {
                "HardAntler", "CryptKey", "Wishbone", "DragonTear", "YagluthDrop", "QueenDrop", "DragonEgg",
            }),
            (Category.Stone, new[] { "Stone", "Grausten", "BlackMarble" }),
            (Category.Wood, new[] { "Wood", "FineWood", "RoundLog", "ElderBark", "YggdrasilWood", "Blackwood" }),
            (Category.MobScraps, new[]
            {
                "Resin", "Feathers", "LeatherScraps", "BoneFragments", "DeerHide", "TrollHide", "WolfPelt", "Guck", "Ooze",
                "Entrails", "Chitin", "Bloodbag", "Carapace",
            }),
            (Category.Seeds, new[]
            {
                "CarrotSeeds", "TurnipSeeds", "OnionSeeds", "BeechSeeds", "FirCone", "PineCone", "BirchSeeds", "AncientSeed",
                "Thistle", "Dandelion", "Acorn",
            }));

        public static Category Of(ItemRef item)
        {
            if (item == null) return Category.None;
            if (item.PrefabName != null && ByPrefab.TryGetValue(item.PrefabName, out var cat)) return cat;
            if (item.IsTrophy) return Category.Trophies;
            if (item.IsFood) return Category.Food;
            return Category.None;
        }

        /// <summary>What a group holds, in a few words (config comments and the menu's hover text).</summary>
        public static string Describe(Category c)
        {
            switch (c)
            {
                case Category.Treasure: return "treasure you sell: coins, amber, pearls, rubies, necklaces.";
                case Category.Metals: return "every ore, scrap and metal bar.";
                case Category.RareDrops: return "boss drops and rare finds: hard antlers, crypt keys, the wishbone, dragon tears.";
                case Category.Stone: return "any heavy building stone: stone, grausten, black marble.";
                case Category.Wood: return "any wood: wood, finewood, core wood, ancient bark, yggdrasil wood, ashwood.";
                case Category.MobScraps: return "what creatures drop: resin, feathers, leather, hides, bone, guck, ooze, chitin.";
                case Category.Food: return "anything you can eat: cooked and raw food, berries, mushrooms, honey.";
                case Category.Trophies: return "every trophy.";
                case Category.Seeds: return "seeds, cones and plants for farming and planting.";
                default: return "everything in no group above.";
            }
        }

        /// <summary>The vanilla item names listed for a group (Food and Trophies also take any food or trophy).</summary>
        public static IEnumerable<string> PrefabsOf(Category c)
        {
            foreach (var kv in ByPrefab)
                if (kv.Value == c) yield return kv.Key;
        }

        /// <summary>Every vanilla prefab name the category map knows (tests check them against the game).</summary>
        public static IEnumerable<string> KnownPrefabs => ByPrefab.Keys;

        public static bool IsValuable(Category c) => c == Category.Treasure || c == Category.Metals || c == Category.RareDrops;

        static Dictionary<string, Category> Build(params (Category cat, string[] names)[] groups)
        {
            var map = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
            foreach (var (cat, names) in groups)
                foreach (var n in names)
                    map[n] = cat;
            return map;
        }
    }

    /// <summary>Presets set every category switch at once.</summary>
    public enum Preset
    {
        Custom,
        Everything,
        LeaveJunk,
        ValuablesOnly,
        ManualOnly,
    }

    public static class Presets
    {
        /// <summary>Whether a preset turns this category's auto-pick on.</summary>
        public static bool AutoPicks(Preset preset, Category c)
        {
            switch (preset)
            {
                case Preset.Everything: return true;
                case Preset.LeaveJunk: return c != Category.Stone && c != Category.Wood && c != Category.MobScraps;
                case Preset.ValuablesOnly: return Categories.IsValuable(c);
                case Preset.ManualOnly: return false;
                default: return true;
            }
        }

        /// <summary>Whether a preset auto-picks items that are in no category ("Other items").</summary>
        public static bool AutoPicksOther(Preset preset) =>
            preset != Preset.ValuablesOnly && preset != Preset.ManualOnly;
    }
}
