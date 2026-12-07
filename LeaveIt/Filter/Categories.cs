using System.Collections.Generic;

namespace LeaveIt.Filter
{
    /// <summary>
    /// Category definitions for the quick menu. Stubs only: real prefab lists come
    /// from a data file once the item list is checked against the game.
    /// </summary>
    public static class Categories
    {
        public static readonly IReadOnlyDictionary<string, string[]> Defaults =
            new Dictionary<string, string[]>
            {
                // Placeholder prefab names. Confirm against the game before shipping.
                { "Stones and rocks", new[] { "Stone", "Rock" } },
                { "Wood", new[] { "Wood", "FineWood", "RoundLog" } },
                { "Ores", new[] { "Copper", "Tin", "Iron", "Silver" } },
                { "Trophies", new string[0] },
                { "Food", new string[0] },
            };

        public static readonly string[] Presets =
        {
            "Everything",
            "Everything except valuables",
            "Valuables only",
            "Nothing (manual pickup only)",
        };
    }
}
