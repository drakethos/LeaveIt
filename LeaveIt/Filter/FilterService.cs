using System;
using System.Collections.Generic;
using System.Linq;
using LeaveIt.Config;

namespace LeaveIt.Filter
{
    /// <summary>
    /// Decides whether auto-pickup may take an item. Pure logic, no game types, so it can be tested outside
    /// Valheim. Rules are read live on every check, so a change applies to items already on the ground.
    /// Order: drop block, then the server's locked list, then your per-item never/always lists, then "left this run" (a type you dropped), then categories.
    /// </summary>
    public class FilterService
    {
        private readonly LeaveItConfig _config;

        // Parsed CSV lists, refreshed when the config string changes
        private string _blockedCsv, _allowedCsv, _lockedCsv;
        private HashSet<string> _blocked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _locked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Item types you dropped this session: "I don't want these right now". Session memory only, so a logout ends them.
        private readonly Dictionary<string, TypeHold> _held = new Dictionary<string, TypeHold>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Where the locked list comes from, given your own file's value (the server's list when connected to one). Null = your file.</summary>
        public Func<string, string> LockedSource { get; set; }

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

            // Your own per-item choice beats "you dropped this type": Always means always (the pile you threw
            // still stays down through its drop block above).
            var prefab = item.PrefabName ?? string.Empty;
            RefreshLists();
            if (_locked.Contains(prefab)) return Why.ServerLocked;
            if (_blocked.Contains(prefab)) return Why.PrefabBlocked;
            if (_allowed.Contains(prefab)) return Why.Auto;

            if (IsTypeHeld(prefab, now)) return Why.LeftThisRun;

            var cat = Categories.Of(item);
            if (cat == Category.None) return _config.AutoPickUncategorized.Value ? Why.Auto : Why.Uncategorized;
            return _config.CategoryAutoPick(cat) ? Why.Auto : Why.CategoryOff;
        }

        /// <summary>A temp block written on the dropped item. Expired or foreign blocks don't count.</summary>
        public bool IsDropBlocked(DropBlock block, long localPlayerId, double now)
        {
            if (block.DroppedBy == 0) return false;
            if (block.DroppedBy != localPlayerId && !_config.DropBlocksApplyToOthers) return false;
            switch (block.Mode)
            {
                case TempBlockMode.Timed:
                    return now < block.Until;
                case TempBlockMode.UntilLogout:
                    return block.DropperOnline;
                case TempBlockMode.Off:
                    return false;
                case TempBlockMode.UntilGrabbed:
                default:
                    // Cleared by the grab itself: picking the item up removes it from the world.
                    return true;
            }
        }

        /// <summary>You dropped this type: leave every one of them until the hold ends (mode decides how).</summary>
        public void HoldType(string prefab, TempBlockMode mode, double until)
        {
            if (string.IsNullOrEmpty(prefab) || mode == TempBlockMode.Off) return;
            _held[prefab] = new TypeHold { Mode = mode, Until = until };
        }

        public void ReleaseType(string prefab)
        {
            if (prefab != null) _held.Remove(prefab);
        }

        /// <summary>You picked one up by hand: "until I grab it" holds on that type end.</summary>
        public void GrabbedByHand(string prefab)
        {
            if (prefab != null && _held.TryGetValue(prefab, out var h) && h.Mode == TempBlockMode.UntilGrabbed)
                _held.Remove(prefab);
        }

        public bool IsTypeHeld(string prefab, double now)
        {
            if (string.IsNullOrEmpty(prefab) || !_held.TryGetValue(prefab, out var h)) return false;
            if (h.Mode == TempBlockMode.Timed && now >= h.Until)
            {
                _held.Remove(prefab);
                return false;
            }
            return true;
        }

        public TypeHold HoldOf(string prefab) => prefab != null && _held.TryGetValue(prefab, out var h) ? h : null;

        public void ClearHolds() => _held.Clear();

        /// <summary>Your own choice for one item type, over its group: Always (AllowedPrefabs) or Never (BlockedPrefabs).</summary>
        public ItemOverride OverrideOf(string prefab)
        {
            RefreshLists();
            prefab = prefab ?? string.Empty;
            if (_blocked.Contains(prefab)) return ItemOverride.Never;
            if (_allowed.Contains(prefab)) return ItemOverride.Always;
            return ItemOverride.Group;
        }

        /// <summary>True when the server locked this item: players can't change it.</summary>
        public bool IsLocked(string prefab)
        {
            RefreshLists();
            return _locked.Contains(prefab ?? string.Empty);
        }

        public IEnumerable<string> AlwaysList { get { RefreshLists(); return _allowed.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList(); } }
        public IEnumerable<string> NeverList { get { RefreshLists(); return _blocked.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList(); } }
        public IEnumerable<string> LockedList { get { RefreshLists(); return _locked.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList(); } }
        public IEnumerable<KeyValuePair<string, TypeHold>> Holds => _held.ToList();

        public void SetOverride(string prefab, ItemOverride value)
        {
            if (string.IsNullOrEmpty(prefab) || IsLocked(prefab)) return;
            RefreshLists();
            var blocked = new HashSet<string>(_blocked, StringComparer.OrdinalIgnoreCase);
            var allowed = new HashSet<string>(_allowed, StringComparer.OrdinalIgnoreCase);
            blocked.Remove(prefab);
            allowed.Remove(prefab);
            if (value == ItemOverride.Never) blocked.Add(prefab);
            if (value == ItemOverride.Always)
            {
                allowed.Add(prefab);
                ReleaseType(prefab); // "always" also ends a "you dropped it" hold on that type
            }
            _config.BlockedPrefabs.Value = string.Join(",", blocked.OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
            _config.AllowedPrefabs.Value = string.Join(",", allowed.OrderBy(s => s, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>What the item's group says with no override: its category (None = "other items") and whether that's on.</summary>
        public (Category cat, bool on) GroupOf(ItemRef item)
        {
            var cat = Categories.Of(item);
            return (cat, cat == Category.None ? _config.AutoPickUncategorized.Value : _config.CategoryAutoPick(cat));
        }

        /// <summary>The next step for the hold key: Group -> the opposite of the group; an override -> back to Group.</summary>
        public ItemOverride NextOverride(ItemRef item)
        {
            if (OverrideOf(item.PrefabName) != ItemOverride.Group) return ItemOverride.Group;
            return GroupOf(item).on ? ItemOverride.Never : ItemOverride.Always;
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

        private void RefreshLists()
        {
            var b = _config.BlockedPrefabs.Value;
            if (!ReferenceEquals(b, _blockedCsv)) { _blockedCsv = b; _blocked = Split(b); }
            var a = _config.AllowedPrefabs.Value;
            if (!ReferenceEquals(a, _allowedCsv)) { _allowedCsv = a; _allowed = Split(a); }
            var l = LockedSource != null ? LockedSource(_config.ServerLocked.Value) : _config.ServerLocked.Value;
            if (!ReferenceEquals(l, _lockedCsv)) { _lockedCsv = l; _locked = Split(l); }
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
        ServerLocked,
        LeftThisRun,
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

    /// <summary>Your choice for one item type: follow its group, always auto-pick, or never.</summary>
    public enum ItemOverride
    {
        Group,
        Always,
        Never,
    }

    /// <summary>A type you dropped this session, left until the hold ends.</summary>
    public class TypeHold
    {
        public TempBlockMode Mode { get; set; }
        /// <summary>Network time (seconds) when a Timed hold ends.</summary>
        public double Until { get; set; }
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
