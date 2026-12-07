using System;
using System.Collections.Generic;
using System.Linq;
using LeaveIt.Config;

namespace LeaveIt.Filter
{
    /// <summary>
    /// Decides whether auto-pickup may take an item. Pure logic, no game types, so it can be tested outside
    /// Valheim. Rules are read live on every check, so a change applies to items already on the ground.
    /// Order: drop block, then prefab block/allow lists, then categories.
    /// </summary>
    public class FilterService
    {
        private readonly LeaveItConfig _config;

        // Recent drops and pickups, newest first, for the quick menu
        private readonly List<string> _recent = new List<string>();
        private const int RecentLimit = 20;

        // Parsed CSV lists, refreshed when the config string changes
        private string _blockedCsv, _allowedCsv;
        private HashSet<string> _blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public FilterService(LeaveItConfig config)
        {
            _config = config;
        }

        /// <summary>True if the auto-pickup system may take this item.</summary>
        public bool ShouldAutoPickup(ItemRef item, long localPlayerId, double now) =>
            Explain(item, localPlayerId, now) == Why.Auto;

        /// <summary>Why auto-pickup takes or leaves an item: the first rule that decides it.</summary>
        public Why Explain(ItemRef item, long localPlayerId, double now)
        {
            if (item == null) return Why.Uncategorized;

            if (item.Drop != null && IsDropBlocked(item.Drop, localPlayerId, now)) return Why.DropBlock;

            RefreshLists();
            var prefab = item.PrefabName ?? string.Empty;
            if (_blocked.Contains(prefab)) return Why.PrefabBlocked;
            if (_allowed.Contains(prefab)) return Why.Auto;

            var cat = Categories.Of(item);
            if (cat == Category.None) return _config.AutoPickUncategorized.Value ? Why.Auto : Why.Uncategorized;
            return _config.CategoryAutoPick(cat) ? Why.Auto : Why.CategoryOff;
        }

        /// <summary>A temp block written on the dropped item. Expired or foreign blocks don't count.</summary>
        public bool IsDropBlocked(DropBlock block, long localPlayerId, double now)
        {
            if (block.DroppedBy == 0) return false;
            if (block.DroppedBy != localPlayerId && !_config.DropBlocksApplyToOthers.Value) return false;
            switch (block.Mode)
            {
                case TempBlockMode.Timed:
                    return now < block.Until;
                case TempBlockMode.UntilLogout:
                    return block.DropperOnline;
                case TempBlockMode.UntilGrabbed:
                default:
                    // Cleared by the grab itself: picking the item up removes it from the world.
                    return true;
            }
        }

        public void SetPrefabBlocked(string prefabName, bool blocked)
        {
            RefreshLists();
            var list = new HashSet<string>(_blocked, StringComparer.OrdinalIgnoreCase);
            if (blocked) list.Add(prefabName); else list.Remove(prefabName);
            _config.BlockedPrefabs.Value = string.Join(",", list.OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
        }

        public bool IsPrefabBlocked(string prefabName)
        {
            RefreshLists();
            return _blocked.Contains(prefabName ?? string.Empty);
        }

        public void RecordRecent(string prefabName)
        {
            _recent.Remove(prefabName);
            _recent.Insert(0, prefabName);
            if (_recent.Count > RecentLimit) _recent.RemoveAt(_recent.Count - 1);
        }

        public IReadOnlyList<string> Recent => _recent;

        private void RefreshLists()
        {
            var b = _config.BlockedPrefabs.Value;
            if (!ReferenceEquals(b, _blockedCsv)) { _blockedCsv = b; _blocked = Split(b); }
            var a = _config.AllowedPrefabs.Value;
            if (!ReferenceEquals(a, _allowedCsv)) { _allowedCsv = a; _allowed = Split(a); }
        }

        private static HashSet<string> Split(string csv)
        {
            return new HashSet<string>(
                (csv ?? string.Empty)
                    .Split(',')
                    .Select(s => s.Trim())
                    .Where(s => s.Length > 0),
                StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>The rule that decided an auto-pickup check.</summary>
    public enum Why
    {
        Auto,
        DropBlock,
        PrefabBlocked,
        CategoryOff,
        Uncategorized,
    }

    /// <summary>Game-agnostic view of an item. The patch layer fills this in from Valheim types.</summary>
    public class ItemRef
    {
        public string PrefabName { get; set; }
        public bool IsTrophy { get; set; }
        public bool IsFood { get; set; }
        /// <summary>The temp block stored on the item's ZDO, or null when it has none.</summary>
        public DropBlock Drop { get; set; }
    }

    /// <summary>A temp block as stored on the dropped item's ZDO.</summary>
    public class DropBlock
    {
        public long DroppedBy { get; set; }
        public TempBlockMode Mode { get; set; }
        /// <summary>Network time (seconds) when a Timed block ends.</summary>
        public double Until { get; set; }
        /// <summary>For UntilLogout: true while the dropper's session that made the block is still running.</summary>
        public bool DropperOnline { get; set; }
    }
}
