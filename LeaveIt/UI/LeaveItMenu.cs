using System;
using System.Collections.Generic;
using System.Linq;
using DrakeModsLibs.UI.Toolkit;
using LeaveIt.Config;
using LeaveIt.Filter;
using LeaveIt.Patches;
using UnityEngine;
using UnityEngine.UIElements;

namespace LeaveIt.UI
{
    /// <summary>
    /// The quick menu (modifier + the game's auto-pickup key), a narrow UkWindow docked on the right (grafted DrakeModsLibs UI).
    /// Quick view: presets, add an item, the last few items you dropped or picked up, group chips, what dropping does.
    /// The ⋯ button switches to everything you've set: your always / never lists, the server's locked items, types
    /// left this run, ground markers and keys. Rows never shrink; the body scrolls when the screen is short.
    /// Every control writes the config (or the session holds), which the filter reads live.
    /// </summary>
    internal sealed class LeaveItMenu
    {
        const int RecentRows = 5;

        static readonly (Preset preset, string name, string hint)[] PresetDefs =
        {
            (Preset.Everything, "Everything", "Vanilla auto-pickup"),
            (Preset.LeaveJunk, "Leave junk", "Skip stone, wood, mob scraps"),
            (Preset.ValuablesOnly, "Valuables only", "Treasure, metals, rare drops"),
            (Preset.ManualOnly, "Manual only", "Nothing auto-picks"),
        };

        // "When I drop something" choices, in the order shown.
        static readonly TempBlockMode[] DropModes = { TempBlockMode.Off, TempBlockMode.UntilGrabbed, TempBlockMode.Timed, TempBlockMode.UntilLogout };

        UkWindow _window;
        bool _full;
        Button _more;
        VisualElement _presets, _recent, _lists, _markerSection, _keys;
        Label _menuKeyLine, _footerKeys;
        readonly List<(Preset preset, Button button)> _presetButtons = new List<(Preset, Button)>();
        readonly Dictionary<Category, UkChip> _chips = new Dictionary<Category, UkChip>();
        UkChip _allValuables, _other;
        UkSegmented _stayDown, _markers;
        UkField _addField;
        bool _refreshing;

        public bool IsOpen => _window != null && _window.IsOpen;
        public bool IsFull => _full;

        public void Toggle()
        {
            if (IsOpen) _window.Close();
            else Open();
        }

        public void Open()
        {
            if (_window == null) Build();
            Refresh();
            _window.Open();
        }

        public void Close() => _window?.Close();

        /// <summary>Switches between the quick view and everything you've set.</summary>
        public void SetFull(bool full)
        {
            _full = full;
            if (_window == null) return;
            _window.SetHeader("Leave It", full ? "Everything you've set" : "What auto-pickup takes");
            _more.text = full ? "Back" : "⋯";
            Refresh();
        }

        LeaveItConfig Cfg => LeaveItPlugin.Instance.Settings;
        FilterService Filter => LeaveItPlugin.Instance.Filter;

        void Build()
        {
            _window = new UkWindow("LeaveIt_QuickMenu", 420f, dim: false);
            _window.SetHeader("Leave It", "What auto-pickup takes");
            _window.DockRight();
            _more = UkControls.MakeButton("⋯", () => SetFull(!_full), UkButtonKind.Ghost);
            _more.style.height = 32;
            _more.style.minWidth = 44;
            _more.style.marginRight = 6;
            _window.Tips.Attach(_more, () => _full ? "Back to the quick view" : "Everything you've set up");
            _window.HeaderActions.Insert(0, _more);

            // The body scrolls; nothing inside it may shrink (that's what made rows draw over each other).
            _window.Body.style.flexShrink = 1;
            _window.Body.style.minHeight = 0;
            var scroll = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Auto };
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 0;
            _window.Body.Add(scroll);
            var col = scroll.contentContainer;

            // Presets: 2 x 2 (quick view)
            _presets = new VisualElement().Column();
            _presets.Add(Heading("Presets"));
            for (var row = 0; row < 2; row++)
            {
                var line = new VisualElement().Row();
                line.style.marginBottom = 6;
                for (var c = 0; c < 2; c++)
                {
                    var def = PresetDefs[row * 2 + c];
                    var b = UkControls.MakeButton(def.name, () => PickPreset(def.preset), UkButtonKind.Ghost);
                    b.style.flexGrow = 1;
                    b.style.flexBasis = 0;
                    b.style.height = 36;
                    if (c == 0) b.style.marginRight = 6;
                    _window.Tips.Attach(b, () => def.hint);
                    _presetButtons.Add((def.preset, b));
                    line.Add(b);
                }
                Add(_presets, line);
            }
            Add(col, _presets);

            // Recent: one row per item type (quick view)
            _recent = new VisualElement().Column();
            Add(col, _recent);

            // Your lists, the server's, and types left this run (full view)
            _lists = new VisualElement().Column();
            Add(col, _lists);

            // Add an item: type a name, pick Always or Never (saved to the config's lists)
            Add(col, Heading("Add an item"));
            var add = new VisualElement().Row(Align.FlexEnd);
            _addField = new UkField("", false, tips: _window.Tips);
            _addField.Root.style.flexGrow = 1;
            _addField.Root.style.minWidth = 0;
            _addField.SetSuggestions(_window.Card, Suggest);
            add.Add(_addField.Root);
            add.Add(SmallButton("Always", () => AddItem(ItemOverride.Always), "Always auto-pick it, whatever its group"));
            add.Add(SmallButton("Never", () => AddItem(ItemOverride.Never), "Never auto-pick it"));
            Add(col, add);

            // Groups: chips, lit = auto-picked. Hover one for what it holds.
            Add(col, Heading("Auto-pick (lit = picked up)"));
            var chips = new VisualElement().Row(Align.FlexStart);
            chips.style.flexWrap = Wrap.Wrap;
            _allValuables = new UkChip("All valuables");
            _allValuables.Changed = on =>
            {
                if (_refreshing) return;
                foreach (var c in Categories.Valuables) Cfg.SetCategoryAutoPick(c, on);
                Refresh();
            };
            _window.Tips.Attach(_allValuables.Root, () => "Treasure, Metals and Rare drops together");
            chips.Add(_allValuables.Root);
            foreach (var cat in Categories.All)
            {
                var c = cat;
                var chip = new UkChip(Labels.CategoryName(c));
                chip.Changed = on =>
                {
                    if (_refreshing) return;
                    Cfg.SetCategoryAutoPick(c, on);
                    Refresh();
                };
                _window.Tips.Attach(chip.Root, () => GroupTip(c));
                _chips[c] = chip;
                chips.Add(chip.Root);
            }
            _other = new UkChip("Other items");
            _other.Changed = on =>
            {
                if (_refreshing) return;
                Cfg.AutoPickUncategorized.Value = on;
                Refresh();
            };
            _window.Tips.Attach(_other.Root, () => GroupTip(Category.None));
            chips.Add(_other.Root);
            Add(col, chips);

            // What dropping something does
            Add(col, Heading("When I drop something, leave that item"));
            _stayDown = new UkSegmented("Off", "Until grabbed", $"{Cfg.TempBlockMinutes.Value} min", "Until logout");
            _stayDown.Changed = i =>
            {
                if (_refreshing) return;
                Cfg.DefaultTempBlockMode.Value = DropModes[i];
                if (DropModes[i] == TempBlockMode.Off) Filter.ClearHolds(); // Off: nothing stays left from earlier drops either
                Refresh();
            };
            _window.Tips.Attach(_stayDown.Root, () => "Off = vanilla: dropping something doesn't change what auto-pickup takes");
            Add(col, _stayDown.Root);

            // Ground markers (full view)
            _markerSection = new VisualElement().Column();
            _markerSection.Add(Heading("Show left items on the ground"));
            _markers = new UkSegmented("Badge", "Ring", "Dim", $"On {Labels.KeyName(Cfg.Modifier.Value)}", "Off");
            _markers.Changed = i =>
            {
                if (_refreshing) return;
                Cfg.Marker.Value = (GroundMarker)i;
            };
            Add(_markerSection, _markers.Root);
            Add(col, _markerSection);

            // Keys (full view; change them in the config file)
            _keys = new VisualElement().Column();
            _keys.Add(Heading("Keys"));
            var hover = Labels.KeyText(Cfg.Modifier.Value, Cfg.HoverKey.Value);
            _keys.Add(UkControls.Text($"{hover} on an item: tap = leave this pile, hold = always / never / back to its group", 13, UkTheme.TextMuted));
            _menuKeyLine = UkControls.Text("", 13, UkTheme.TextMuted);
            _keys.Add(_menuKeyLine);
            Add(col, _keys);

            _footerKeys = UkControls.Text("", 13, UkTheme.TextMuted);
            _window.Footer.Add(_footerKeys);
            _window.ShowFooter(true);
        }

        static string GroupTip(Category c)
        {
            var d = Categories.Describe(c);
            var name = c == Category.None ? "Other items" : Labels.CategoryName(c);
            return $"{name}: {char.ToUpperInvariant(d[0])}{d.Substring(1)}";
        }

        void PickPreset(Preset preset)
        {
            Cfg.ApplyPreset(preset);
            Refresh();
            _window.Toast.Show($"Preset: {Name(preset)}", null, 3f);
        }

        static string Name(Preset p)
        {
            foreach (var d in PresetDefs)
                if (d.preset == p) return d.name;
            return "Custom";
        }

        /// <summary>Reads the config, holds and recent log back into every control. Doesn't raise Changed.</summary>
        public void Refresh()
        {
            if (_window == null) return;
            _refreshing = true;
            try
            {
                _presets.Show(!_full);
                _recent.Show(!_full);
                _lists.Show(_full);
                _markerSection.Show(_full);
                _keys.Show(_full);

                // The menu key follows the game's auto-pickup bind, which can change while the game runs.
                var menu = Labels.MenuKeyText(Cfg.Modifier.Value);
                _menuKeyLine.text = $"{menu}: this menu (the game's auto-pickup key, set in the game's controls). Other keys: config file (Options).";
                _footerKeys.text = $"{menu} close · ⋯ everything you've set";

                var active = Cfg.CurrentPreset();
                foreach (var (preset, button) in _presetButtons)
                    UkControls.SetKind(button, preset == active ? UkButtonKind.Selected : UkButtonKind.Ghost);

                foreach (var kv in _chips) kv.Value.SetOn(Cfg.CategoryAutoPick(kv.Key));
                var allOn = true;
                foreach (var c in Categories.Valuables) allOn &= Cfg.CategoryAutoPick(c);
                _allValuables.SetOn(allOn);
                _other.SetOn(Cfg.AutoPickUncategorized.Value);

                _stayDown.SetIndex(Math.Max(0, Array.IndexOf(DropModes, Cfg.DefaultTempBlockMode.Value)));
                _markers.SetIndex((int)Cfg.Marker.Value);
                if (_full) RebuildLists();
                else RebuildRecent();
            }
            finally
            {
                _refreshing = false;
            }
        }

        // ---- Quick view: recent items ----

        void RebuildRecent()
        {
            _recent.Clear();
            _recent.Add(Heading("Recent"));
            var filter = Filter;
            var now = DropBlocks.Now();

            // Newest entry per item type, at most RecentRows.
            var seen = new HashSet<string>();
            var rows = new List<RecentLog.Entry>();
            foreach (var e in RecentLog.Entries)
            {
                if (!seen.Add(e.Prefab)) continue;
                rows.Add(e);
                if (rows.Count == RecentRows) break;
            }

            if (rows.Count == 0)
            {
                Add(_recent, UkControls.Text("Nothing dropped or picked up yet.", 13, UkTheme.TextMuted));
                return;
            }

            foreach (var e in rows)
            {
                var prefab = e.Prefab;
                var name = e.Name;
                var ov = filter.OverrideOf(prefab);
                var held = filter.IsTypeHeld(prefab, now);
                var locked = filter.IsLocked(prefab);
                var item = new ItemRef { PrefabName = prefab, IsTrophy = e.IsTrophy, IsFood = e.IsFood };
                var group = filter.GroupOf(item);

                string status;
                var warn = true;
                if (locked) status = "never auto-picked · locked by the server";
                else if (held && ov != ItemOverride.Always) status = $"left · {Labels.HoldText(filter.HoldOf(prefab))}";
                else if (ov == ItemOverride.Never) status = "never auto-picked · your choice";
                else if (ov == ItemOverride.Always) { status = "always auto-picked · your choice"; warn = false; }
                else if (!group.on) status = $"off · {Labels.GroupName(item)} group";
                else { status = $"{(e.Dropped ? "dropped" : "picked up")} {RecentLog.Ago(e)} ago"; warn = false; }

                // One button: what the player most likely wants next for this row.
                Button action = null;
                if (locked) { }
                else if (held && ov != ItemOverride.Always)
                    action = SmallButton("Pick up again", () => Act(() => filter.ReleaseType(prefab), $"{name}: auto-picked again"), "Auto-pick this item again", UkButtonKind.Selected);
                else if (ov != ItemOverride.Group)
                    action = SmallButton("Reset", () => Act(() => filter.SetOverride(prefab, ItemOverride.Group),
                        LeaveActions.OverrideMessage(filter, item, name, ItemOverride.Group)), $"Follow the {Labels.GroupName(item)} group again", UkButtonKind.Selected);
                else if (!group.on)
                    action = SmallButton("Always", () => Act(() => filter.SetOverride(prefab, ItemOverride.Always), $"{name}: always auto-picked"), $"Just {name}, over its group");
                else
                    action = SmallButton("Never auto", () => Act(() => filter.SetOverride(prefab, ItemOverride.Never), $"{name}: never auto-picked"), $"Just {name}, over its group");

                Add(_recent, Row(name, status, warn, action), 4);
            }
        }

        // ---- Full view: everything you've set ----

        void RebuildLists()
        {
            _lists.Clear();
            var filter = Filter;
            var now = DropBlocks.Now();

            Section("Always auto-picked", filter.AlwaysList, "None. Add an item below, or hold the hover key on one.",
                p => Row(ItemNames.Of(p), IdNote(p), false, SmallButton("Remove", () => Act(() => filter.SetOverride(p, ItemOverride.Group), $"{ItemNames.Of(p)}: follows its group"), "Follow its group again")));
            Section("Never auto-picked", filter.NeverList, "None.",
                p => Row(ItemNames.Of(p), IdNote(p), true, SmallButton("Remove", () => Act(() => filter.SetOverride(p, ItemOverride.Group), $"{ItemNames.Of(p)}: follows its group"), "Follow its group again")));

            var locked = filter.LockedList.ToList();
            if (locked.Count > 0)
                Section("Locked by the server", locked, "", p => Row(ItemNames.Of(p), "never auto-picked · you can't change this", true, null));

            var holds = filter.Holds.Where(h => filter.IsTypeHeld(h.Key, now)).Select(h => h.Key).ToList();
            Section("Left this run (you dropped them)", holds, "None.",
                p => Row(ItemNames.Of(p), $"left · {Labels.HoldText(filter.HoldOf(p))}", true,
                    SmallButton("Pick up again", () => Act(() => filter.ReleaseType(p), $"{ItemNames.Of(p)}: auto-picked again"), "Auto-pick this item again")));
        }

        /// <summary>"your choice", plus the item id when it differs from the name (that's what the config file holds).</summary>
        static string IdNote(string prefab)
        {
            var name = ItemNames.Of(prefab);
            return string.Equals(name, prefab, StringComparison.OrdinalIgnoreCase) ? "your choice" : $"your choice · {prefab}";
        }

        void Section(string title, IEnumerable<string> prefabs, string empty, Func<string, VisualElement> row)
        {
            _lists.Add(Heading(title));
            var any = false;
            foreach (var p in prefabs)
            {
                any = true;
                Add(_lists, row(p), 4);
            }
            if (!any && empty.Length > 0) Add(_lists, UkControls.Text(empty, 13, UkTheme.TextMuted));
        }

        static VisualElement Row(string name, string status, bool warn, Button action)
        {
            var row = new VisualElement().Row().Fill(UkTheme.Raised).Round(UkTheme.Radius).Pad(4, 10);
            var text = new VisualElement().Column().Grow();
            text.style.minWidth = 0;
            text.Add(UkControls.Text(name, 15, UkTheme.Text, wrap: false));
            text.Add(UkControls.Text(status, 12, warn ? UkTheme.DangerText : UkTheme.TextMuted, wrap: false));
            row.Add(text);
            if (action != null) row.Add(action);
            return row;
        }

        Button SmallButton(string text, Action onClick, string tip, UkButtonKind kind = UkButtonKind.Ghost)
        {
            var b = UkControls.MakeButton(text, onClick, kind);
            b.style.height = 32;
            b.style.marginLeft = 8;
            b.style.flexShrink = 0;
            _window.Tips.Attach(b, () => tip);
            return b;
        }

        // ---- Add an item ----

        static IEnumerable<(string Text, string Note)> Suggest(string typed)
        {
            typed = (typed ?? "").Trim();
            if (typed.Length < 2) yield break;
            foreach (var (prefab, name) in ItemNames.Search(typed).Take(6))
                yield return (name, prefab);
        }

        /// <summary>Saves the typed item to Always or Never. Returns the problem shown under the field, or null.</summary>
        string AddItem(ItemOverride value)
        {
            var typed = (_addField.Value ?? "").Trim();
            var prefab = ItemNames.Resolve(typed);
            string error = null;
            if (prefab == null) error = typed.Length == 0 ? "Type an item's name first." : $"No item called \"{typed}\".";
            else if (Filter.IsLocked(prefab)) error = $"{ItemNames.Of(prefab)} is locked by the server.";
            _addField.SetError(error);
            if (error != null) return error;

            _addField.SetValue("");
            Act(() => Filter.SetOverride(prefab, value), $"{ItemNames.Of(prefab)}: {(value == ItemOverride.Always ? "always" : "never")} auto-picked");
            return null;
        }

        /// <summary>For tests: types into the add field and presses Always / Never. Returns "added" or the error shown.</summary>
        internal string TestAdd(string typed, bool always)
        {
            if (_window == null) Build();
            _addField.SetValue(typed);
            return AddItem(always ? ItemOverride.Always : ItemOverride.Never) ?? "added";
        }

        void Act(Action change, string message)
        {
            change();
            _window.Toast.Show(message, null, 3f);
            Refresh();
        }

        /// <summary>The text in the window that's showing (hidden views left out), one per line. Tests read it.</summary>
        internal string AllText()
        {
            if (_window == null) return "";
            var sb = new System.Text.StringBuilder();
            _window.Card.Query<TextElement>().ForEach(t =>
            {
                for (VisualElement p = t; p != null; p = p.parent)
                    if (p.style.display == DisplayStyle.None) return;
                sb.AppendLine(t.text);
            });
            return sb.ToString();
        }

        static Label Heading(string text)
        {
            var l = UkControls.Text(text.ToUpperInvariant(), 11, UkTheme.TextMuted);
            l.style.marginTop = 10;
            l.style.marginBottom = 6;
            l.style.letterSpacing = 1.5f;
            return l;
        }

        /// <summary>Adds a child that keeps its own height: the scroll view scrolls instead of squeezing rows.</summary>
        static void Add(VisualElement parent, VisualElement child, float bottom = 0f)
        {
            child.style.flexShrink = 0;
            if (bottom > 0f) child.style.marginBottom = bottom;
            parent.Add(child);
        }
    }

    /// <summary>Item names as the player sees them, from the game's item list (built on first use).</summary>
    internal static class ItemNames
    {
        static List<(string prefab, string name)> _all;
        static Dictionary<string, string> _byPrefab;
        static int _builtFrom = -1;

        static void Ensure()
        {
            var db = ObjectDB.instance;
            var count = db != null ? db.m_items.Count : 0;
            if (_all != null && count == _builtFrom) return;
            _builtFrom = count;
            _all = new List<(string, string)>();
            _byPrefab = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (db == null) return;
            foreach (var go in db.m_items)
            {
                var shared = go != null ? go.GetComponent<ItemDrop>()?.m_itemData?.m_shared : null;
                if (shared == null) continue;
                var name = Localization.instance != null ? Localization.instance.Localize(shared.m_name) : shared.m_name;
                if (string.IsNullOrEmpty(name) || name.StartsWith("$") || name.StartsWith("[")) name = go.name;
                _all.Add((go.name, name));
                _byPrefab[go.name] = name;
            }
        }

        /// <summary>The player-facing name for a prefab (the prefab itself if the game doesn't know it).</summary>
        public static string Of(string prefab)
        {
            Ensure();
            return prefab != null && _byPrefab.TryGetValue(prefab, out var n) ? n : prefab;
        }

        /// <summary>Items whose name or prefab contains the text; names starting with it first.</summary>
        public static IEnumerable<(string prefab, string name)> Search(string typed)
        {
            Ensure();
            return _all
                .Where(x => x.name.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0 || x.prefab.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(x => x.name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(x => x.name.Length);
        }

        /// <summary>A typed name or prefab to the prefab, or null when it matches no item.</summary>
        public static string Resolve(string typed)
        {
            if (string.IsNullOrWhiteSpace(typed)) return null;
            Ensure();
            foreach (var x in _all) if (x.prefab.Equals(typed, StringComparison.OrdinalIgnoreCase)) return x.prefab;
            foreach (var x in _all) if (x.name.Equals(typed, StringComparison.OrdinalIgnoreCase)) return x.prefab;
            // "fine wood", "Fine-Wood" and "finewood" all mean FineWood: compare letters and digits only.
            var key = Key(typed);
            if (key.Length == 0) return null;
            foreach (var x in _all) if (Key(x.prefab) == key) return x.prefab;
            foreach (var x in _all) if (Key(x.name) == key) return x.prefab;
            return null;
        }

        static string Key(string s)
        {
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var ch in s)
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            return sb.ToString();
        }
    }
}
