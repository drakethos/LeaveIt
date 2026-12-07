using System;
using System.Collections.Generic;
using System.Linq;
using LeaveIt.Config;

namespace LeaveIt.Filter
{
    /// <summary>
    /// Decides whether an item may be auto-picked up. Pure logic, no game types,
    /// so it can be tested outside Valheim.
    /// </summary>
    public class FilterService
    {
        private readonly LeaveItConfig _config;

        // Session-scoped instance blocks (dropped object id -> block info)
        private readonly Dictionary<long, InstanceBlock> _instanceBlocks = new Dictionary<long, InstanceBlock>();

        // Recent drops and pickups, newest first, for the quick menu
        private readonly List<string> _recent = new List<string>();
        private const int RecentLimit = 20;

        public FilterService(LeaveItConfig config)
        {
            _config = config;
        }

        /// <summary>True if the auto-pickup system may take this item.</summary>
        public bool ShouldAutoPickup(ItemRef item)
        {
            if (item == null) return false;

            if (_instanceBlocks.TryGetValue(item.InstanceId, out var block))
            {
                if (!block.IsExpired(DateTime.UtcNow)) return false;
                _instanceBlocks.Remove(item.InstanceId);
            }

            var blocked = Split(_config.BlockedPrefabs.Value);
            var allowed = Split(_config.AllowedPrefabs.Value);

            switch (_config.ActiveFilterMode.Value)
            {
                case FilterMode.AllowList:
                    return allowed.Contains(item.PrefabName);
                case FilterMode.BlockList:
                default:
                    return !blocked.Contains(item.PrefabName);
            }
        }

        /// <summary>Temp-block a specific dropped object, e.g. a rock you just threw out.</summary>
        public void BlockInstance(long instanceId, TempBlockMode mode)
        {
            _instanceBlocks[instanceId] = new InstanceBlock(mode, _config.TempBlockMinutes.Value);
        }

        /// <summary>Called when the player manually grabs an item. Clears its temp block.</summary>
        public void ClearInstance(long instanceId)
        {
            _instanceBlocks.Remove(instanceId);
        }

        public void RecordRecent(string prefabName)
        {
            _recent.Remove(prefabName);
            _recent.Insert(0, prefabName);
            if (_recent.Count > RecentLimit) _recent.RemoveAt(_recent.Count - 1);
        }

        public IReadOnlyList<string> Recent => _recent;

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

    /// <summary>Game-agnostic view of an item. The patch layer fills this in from Valheim types.</summary>
    public class ItemRef
    {
        public long InstanceId { get; set; }
        public string PrefabName { get; set; }
    }

    internal class InstanceBlock
    {
        private readonly TempBlockMode _mode;
        private readonly DateTime _expiresAt;

        public InstanceBlock(TempBlockMode mode, int minutes)
        {
            _mode = mode;
            _expiresAt = mode == TempBlockMode.Timed
                ? DateTime.UtcNow.AddMinutes(minutes)
                : DateTime.MaxValue;
        }

        // UntilGrabbed and UntilLogout never expire on their own. They are cleared
        // by ClearInstance (grab) or by session reset (logout).
        public bool IsExpired(DateTime now) => _mode == TempBlockMode.Timed && now >= _expiresAt;
    }
}
