using System;
using LeaveIt.Config;
using LeaveIt.Filter;
using LeaveIt.Patches;
using UnityEngine;

namespace LeaveIt.UI
{
    /// <summary>
    /// Modifier + hover key on an item on the ground. Tap (released before HoldSeconds) toggles a block on that one
    /// drop; hold toggles the whole item type in BlockedPrefabs. Driven from the plugin's Update.
    /// </summary>
    internal sealed class HoverKey
    {
        ItemDrop _target;
        float _start;
        bool _active, _fired;

        public void Update()
        {
            var cfg = LeaveItPlugin.Instance?.Settings;
            var player = Player.m_localPlayer;
            if (cfg == null || player == null || InputBlocked())
            {
                Cancel();
                return;
            }

            var modifier = Input.GetKey(cfg.Modifier.Value);
            if (!_active)
            {
                if (!modifier || !Input.GetKeyDown(cfg.HoverKey.Value)) return;
                var hovered = Hovered(player);
                if (hovered == null) return;
                _active = true;
                _fired = false;
                _target = hovered;
                _start = Time.unscaledTime;
                return;
            }

            if (_target == null || Hovered(player) != _target)
            {
                Cancel();
                return;
            }

            if (modifier && Input.GetKey(cfg.HoverKey.Value))
            {
                if (!_fired && Time.unscaledTime - _start >= cfg.HoldSeconds.Value)
                {
                    _fired = true;
                    LeaveActions.Notify(LeaveActions.TogglePrefab(_target));
                }
                return;
            }

            if (!_fired) LeaveActions.Notify(LeaveActions.ToggleDrop(_target));
            Cancel();
        }

        /// <summary>0..1 while the key is held on this drop and the hold hasn't fired yet, else -1.</summary>
        public float HoldProgress(ItemDrop drop)
        {
            var cfg = LeaveItPlugin.Instance?.Settings;
            if (!_active || _fired || drop == null || drop != _target || cfg == null) return -1f;
            return Mathf.Clamp01((Time.unscaledTime - _start) / Mathf.Max(0.05f, cfg.HoldSeconds.Value));
        }

        void Cancel()
        {
            _active = false;
            _fired = false;
            _target = null;
        }

        static ItemDrop Hovered(Player player)
        {
            var go = player.GetHoverObject();
            return go != null ? go.GetComponentInParent<ItemDrop>() : null;
        }

        /// <summary>True while typing or a menu is open, so the keys mean something else.</summary>
        internal static bool InputBlocked() =>
            (Chat.instance != null && Chat.instance.HasFocus())
            || global::Console.IsVisible()
            || TextInput.IsVisible()
            || Menu.IsVisible()
            || InventoryGui.IsVisible()
            || Minimap.IsOpen();
    }

    /// <summary>What the hover key does, also used by the test hooks and (later) the quick menu.</summary>
    internal static class LeaveActions
    {
        static readonly DropBlock Scratch = new DropBlock();

        /// <summary>Tap: leave this drop, or let auto-pickup have it again. Returns the message shown.</summary>
        public static string ToggleDrop(ItemDrop drop)
        {
            var plugin = LeaveItPlugin.Instance;
            var me = Player.m_localPlayer;
            var name = Labels.Name(drop);
            if (DropBlocks.Read(drop, Scratch) && plugin.Filter.IsDropBlocked(Scratch, me.GetPlayerID(), DropBlocks.Now()))
            {
                DropBlocks.Clear(drop);
                drop.m_autoPickup = true; // vanilla's own drop flag would still hold it
                return $"{name} will be auto-picked again";
            }

            var mode = plugin.Settings.DefaultTempBlockMode.Value;
            var until = mode == TempBlockMode.Timed ? DropBlocks.Now() + plugin.Settings.TempBlockMinutes.Value * 60.0 : 0.0;
            if (!DropBlocks.Write(drop, me.GetPlayerID(), mode, until)) return $"Couldn't mark {name}";
            drop.m_autoPickup = true; // our block decides from now on
            return $"{name} left {Labels.ModeText(mode, plugin.Settings.TempBlockMinutes.Value)}";
        }

        /// <summary>Hold: never auto-pick this item type, or allow it again. Returns the message shown.</summary>
        public static string TogglePrefab(ItemDrop drop)
        {
            var filter = LeaveItPlugin.Instance.Filter;
            var prefab = Utils.GetPrefabName(drop.gameObject);
            var name = Labels.TypeName(drop);
            var block = !filter.IsPrefabBlocked(prefab);
            filter.SetPrefabBlocked(prefab, block);
            return block ? $"{name}: never auto-picked" : $"{name}: auto-picked again";
        }

        public static void Notify(string message)
        {
            if (!string.IsNullOrEmpty(message))
                Player.m_localPlayer?.Message(MessageHud.MessageType.TopLeft, message);
        }
    }

    /// <summary>The words shown in hover text and messages.</summary>
    internal static class Labels
    {
        public static string TypeName(ItemDrop drop)
        {
            var raw = drop.m_itemData?.m_shared?.m_name ?? Utils.GetPrefabName(drop.gameObject);
            return Localization.instance != null ? Localization.instance.Localize(raw) : raw;
        }

        public static string Name(ItemDrop drop)
        {
            var stack = drop.m_itemData?.m_stack ?? 1;
            return stack > 1 ? $"{TypeName(drop)} ×{stack}" : TypeName(drop);
        }

        public static string ModeText(TempBlockMode mode, int minutes)
        {
            switch (mode)
            {
                case TempBlockMode.Timed: return $"for {minutes} min";
                case TempBlockMode.UntilLogout: return "until you log out";
                default: return "until you grab it";
            }
        }

        public static string KeyText(KeyCode modifier, KeyCode key) => $"{KeyName(modifier)}+{KeyName(key)}";

        static string KeyName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.LeftAlt:
                case KeyCode.RightAlt: return "Alt";
                case KeyCode.LeftControl:
                case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftShift:
                case KeyCode.RightShift: return "Shift";
                default: return k.ToString();
            }
        }

        public static string CategoryName(Category c)
        {
            switch (c)
            {
                case Category.RareDrops: return "Rare drops";
                case Category.Stone: return "Stones & rocks";
                case Category.MobScraps: return "Mob scraps";
                case Category.Food: return "Food & meat";
                case Category.Seeds: return "Seeds & plants";
                default: return c.ToString();
            }
        }

        /// <summary>The lines LeaveIt adds under an item's hover text.</summary>
        public static string HoverLines(ItemDrop drop, ItemRef item, Why why, float holdProgress)
        {
            var cfg = LeaveItPlugin.Instance.Settings;
            var name = TypeName(drop);
            var sb = new System.Text.StringBuilder();

            switch (why)
            {
                case Why.DropBlock:
                    var left = item.Drop.Mode == TempBlockMode.Timed
                        ? $"{Math.Max(1, (int)Math.Ceiling((item.Drop.Until - DropBlocks.Now()) / 60.0))} min left"
                        : item.Drop.Mode == TempBlockMode.UntilLogout ? "until logout" : "until grabbed";
                    sb.Append($"\n<color=#f0a184>Left · {left}</color>");
                    break;
                case Why.PrefabBlocked:
                    sb.Append($"\n<color=#f0a184>Never auto-picked · all {name}</color>");
                    break;
                case Why.CategoryOff:
                    sb.Append($"\n<color=#f0a184>Not auto-picked · {CategoryName(Categories.Of(item))} off</color>");
                    break;
                case Why.Uncategorized:
                    sb.Append("\n<color=#f0a184>Not auto-picked · other items off</color>");
                    break;
            }

            if (holdProgress >= 0f)
            {
                var filled = Mathf.RoundToInt(holdProgress * 8f);
                var verb = why == Why.PrefabBlocked ? $"auto-pick {name} again" : $"never auto-pick any {name}";
                sb.Append($"\n<color=#f3c873>Keep holding: {verb}</color> {new string('■', filled)}{new string('□', 8 - filled)}");
                return sb.ToString();
            }

            var keys = KeyText(cfg.Modifier.Value, cfg.HoverKey.Value);
            var tap = why == Why.DropBlock ? "let it be picked" : "leave this";
            var hold = why == Why.PrefabBlocked ? $"allow all {name}" : $"all {name}";
            sb.Append($"\n[<color=yellow><b>{keys}</b></color>] Leave it  <size=80%>tap: {tap} · hold: {hold}</size>");
            return sb.ToString();
        }
    }
}
