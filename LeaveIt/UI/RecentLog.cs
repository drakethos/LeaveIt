using System.Collections.Generic;
using UnityEngine;

namespace LeaveIt.UI
{
    /// <summary>Your recent drops and pickups this session, newest first, for the quick menu.</summary>
    internal static class RecentLog
    {
        internal sealed class Entry
        {
            public string Prefab;
            public string Name;
            public int Stack;
            public bool Dropped;
            public bool IsTrophy;
            public bool IsFood;
            /// <summary>The dropped item, to find it again while it's loaded (ZDOID.None for pickups).</summary>
            public ZDOID Drop;
            public float At;
        }

        const int Limit = 12;
        static readonly List<Entry> _entries = new List<Entry>();

        public static IReadOnlyList<Entry> Entries => _entries;

        public static void Dropped(ItemDrop drop)
        {
            var view = drop.GetComponent<ZNetView>();
            Add(new Entry
            {
                Prefab = Utils.GetPrefabName(drop.gameObject),
                Name = Labels.TypeName(drop),
                Stack = drop.m_itemData?.m_stack ?? 1,
                Dropped = true,
                IsTrophy = drop.m_itemData?.m_shared?.m_itemType == ItemDrop.ItemData.ItemType.Trophy,
                IsFood = (drop.m_itemData?.m_shared?.m_food ?? 0f) > 0f,
                Drop = view != null && view.IsValid() ? view.GetZDO().m_uid : ZDOID.None,
                At = Time.unscaledTime,
            });
        }

        public static void PickedUp(string prefab, string name, int stack, bool isTrophy = false, bool isFood = false)
        {
            // Auto-pickup takes a pile in one go but a stack the player keeps walking over in bits: merge those.
            var last = _entries.Count > 0 ? _entries[0] : null;
            if (last != null && !last.Dropped && last.Prefab == prefab && Time.unscaledTime - last.At < 10f)
            {
                last.Stack += stack;
                last.At = Time.unscaledTime;
                return;
            }
            Add(new Entry { Prefab = prefab, Name = name, Stack = stack, IsTrophy = isTrophy, IsFood = isFood, Dropped = false, Drop = ZDOID.None, At = Time.unscaledTime });
        }

        /// <summary>The dropped item for an entry, while it is still loaded nearby.</summary>
        public static ItemDrop Find(Entry e)
        {
            if (!e.Dropped || e.Drop == ZDOID.None || ZNetScene.instance == null) return null;
            var go = ZNetScene.instance.FindInstance(e.Drop);
            return go != null ? go.GetComponent<ItemDrop>() : null;
        }

        public static string Ago(Entry e)
        {
            var s = Mathf.Max(0f, Time.unscaledTime - e.At);
            return s < 60f ? $"{(int)s} s" : $"{(int)(s / 60f)} min";
        }

        public static void Clear() => _entries.Clear();

        static void Add(Entry e)
        {
            _entries.Insert(0, e);
            if (_entries.Count > Limit) _entries.RemoveAt(_entries.Count - 1);
        }
    }
}
