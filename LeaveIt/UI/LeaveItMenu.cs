using System.Collections.Generic;
using DrakeModsLibs.UI.Toolkit;
using LeaveIt.Config;
using LeaveIt.Filter;
using LeaveIt.Patches;
using UnityEngine;
using UnityEngine.UIElements;

namespace LeaveIt.UI
{
    /// <summary>
    /// The quick menu (modifier + MenuKey). Kept short: presets, the last few item types you dropped or picked up
    /// (one row each, one button), category chips, and how long a dropped type stays left. A narrow UkWindow docked on
    /// the right (grafted DrakeModsLibs UI). Rows never shrink; the body scrolls when the screen is short.
    /// Every control writes the BepInEx config (or the session holds), which the filter reads live.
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

        UkWindow _window;
        readonly List<(Preset preset, Button button)> _presetButtons = new List<(Preset, Button)>();
        readonly Dictionary<Category, UkChip> _chips = new Dictionary<Category, UkChip>();
        UkChip _allValuables;
        UkChip _other;
        VisualElement _recent;
        UkSegmented _stayDown;
        bool _refreshing;

        public bool IsOpen => _window != null && _window.IsOpen;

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

        LeaveItConfig Cfg => LeaveItPlugin.Instance.Settings;

        void Build()
        {
            _window = new UkWindow("LeaveIt_QuickMenu", 420f, dim: false);
            _window.SetHeader("Leave It", "What auto-pickup takes");
            _window.DockRight();

            // The body scrolls; nothing inside it may shrink (that's what made rows draw over each other).
            _window.Body.style.flexShrink = 1;
            _window.Body.style.minHeight = 0;
            var scroll = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Auto };
            scroll.style.flexShrink = 1;
            scroll.style.minHeight = 0;
            _window.Body.Add(scroll);
            var col = scroll.contentContainer;

            // Presets: 2 x 2
            Add(col, Heading("Presets"));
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
                Add(col, line);
            }

            // Recent: one row per item type
            Add(col, Heading("Recent"));
            _recent = new VisualElement().Column();
            Add(col, _recent);

            // Categories: chips, lit = auto-picked
            Add(col, Heading("Auto-pick (lit = picked up)"));
            var chips = new VisualElement().Row(Align.FlexStart);
            chips.style.flexWrap = Wrap.Wrap;
            _allValuables = new UkChip("All valuables");
            _allValuables.Changed = on =>
            {
                if (_refreshing) return;
                foreach (var c in Categories.Valuables) Cfg.SetCategoryAutoPick(c, on);
                AfterSwitch();
            };
            chips.Add(_allValuables.Root);
            foreach (var cat in Categories.All)
            {
                var c = cat;
                var chip = new UkChip(Labels.CategoryName(c));
                chip.Changed = on =>
                {
                    if (_refreshing) return;
                    Cfg.SetCategoryAutoPick(c, on);
                    AfterSwitch();
                };
                _chips[c] = chip;
                chips.Add(chip.Root);
            }
            _other = new UkChip("Other items");
            _other.Changed = on =>
            {
                if (_refreshing) return;
                Cfg.AutoPickUncategorized.Value = on;
                AfterSwitch();
            };
            _window.Tips.Attach(_other.Root, () => "Gear, tools and anything in no group above");
            chips.Add(_other.Root);
            Add(col, chips);

            // How long a type you drop stays left
            Add(col, Heading("When I drop something, leave that item"));
            _stayDown = new UkSegmented("Until I grab one", $"{Cfg.TempBlockMinutes.Value} min", "Until logout");
            _stayDown.Changed = i =>
            {
                if (_refreshing) return;
                Cfg.DefaultTempBlockMode.Value = (TempBlockMode)i;
            };
            Add(col, _stayDown.Root);

            var keys = Labels.KeyText(Cfg.Modifier.Value, Cfg.MenuKey.Value);
            var hover = Labels.KeyText(Cfg.Modifier.Value, Cfg.HoverKey.Value);
            _window.Footer.Add(UkControls.Text($"{keys} close · {hover} on an item: tap = this one, hold = always / never / group", 13, UkTheme.TextMuted));
            _window.ShowFooter(true);
        }

        void PickPreset(Preset preset)
        {
            Cfg.ApplyPreset(preset);
            Refresh();
            _window.Toast.Show($"Preset: {Name(preset)}", null, 3f);
        }

        void AfterSwitch()
        {
            Cfg.ActivePreset.Value = MatchingPreset();
            Refresh();
        }

        /// <summary>The preset the category switches match right now (Custom if none), so the highlight never lies.</summary>
        Preset MatchingPreset()
        {
            foreach (var d in PresetDefs)
            {
                var match = true;
                foreach (var c in Categories.All)
                    match &= Cfg.CategoryAutoPick(c) == Presets.AutoPicks(d.preset, c);
                match &= Cfg.AutoPickUncategorized.Value == Presets.AutoPicksOther(d.preset);
                if (match) return d.preset;
            }
            return Preset.Custom;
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
                var active = MatchingPreset();
                foreach (var (preset, button) in _presetButtons)
                    UkControls.SetKind(button, preset == active ? UkButtonKind.Selected : UkButtonKind.Ghost);

                foreach (var kv in _chips) kv.Value.SetOn(Cfg.CategoryAutoPick(kv.Key));
                var allOn = true;
                foreach (var c in Categories.Valuables) allOn &= Cfg.CategoryAutoPick(c);
                _allValuables.SetOn(allOn);
                _other.SetOn(Cfg.AutoPickUncategorized.Value);

                _stayDown.SetIndex((int)Cfg.DefaultTempBlockMode.Value);
                RebuildRecent();
            }
            finally
            {
                _refreshing = false;
            }
        }

        void RebuildRecent()
        {
            _recent.Clear();
            var filter = LeaveItPlugin.Instance.Filter;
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
                var item = new ItemRef { PrefabName = prefab, IsTrophy = e.IsTrophy, IsFood = e.IsFood };
                var group = filter.GroupOf(item);

                var row = new VisualElement().Row().Fill(UkTheme.Raised).Round(UkTheme.Radius).Pad(4, 10);
                var text = new VisualElement().Column().Grow();
                text.style.minWidth = 0;
                text.Add(UkControls.Text(name, 15, UkTheme.Text, wrap: false));
                string status;
                var warn = true;
                if (held && ov != ItemOverride.Always) status = $"left · {Labels.HoldText(filter.HoldOf(prefab))}";
                else if (ov == ItemOverride.Never) status = "never auto-picked · your choice";
                else if (ov == ItemOverride.Always) { status = "always auto-picked · your choice"; warn = false; }
                else if (!group.on) status = $"off · {Labels.GroupName(item)} group";
                else { status = $"{(e.Dropped ? "dropped" : "picked up")} {RecentLog.Ago(e)} ago"; warn = false; }
                text.Add(UkControls.Text(status, 12, warn ? UkTheme.DangerText : UkTheme.TextMuted, wrap: false));
                row.Add(text);

                // One button: what the player most likely wants next for this row.
                Button action;
                if (held && ov != ItemOverride.Always)
                    action = UkControls.MakeButton("Pick up again", () => Act(() => filter.ReleaseType(prefab), $"{name}: auto-picked again"), UkButtonKind.Selected);
                else if (ov != ItemOverride.Group)
                    action = UkControls.MakeButton("Reset", () => Act(() => filter.SetOverride(prefab, ItemOverride.Group),
                        LeaveActions.OverrideMessage(filter, item, name, ItemOverride.Group)), UkButtonKind.Selected);
                else if (!group.on)
                    action = UkControls.MakeButton("Always", () => Act(() => filter.SetOverride(prefab, ItemOverride.Always), $"{name}: always auto-picked"), UkButtonKind.Ghost);
                else
                    action = UkControls.MakeButton("Never auto", () => Act(() => filter.SetOverride(prefab, ItemOverride.Never), $"{name}: never auto-picked"), UkButtonKind.Ghost);
                _window.Tips.Attach(action, () => ov != ItemOverride.Group ? $"Follow the {Labels.GroupName(item)} group again" : $"Just {name}, over its group");
                action.style.height = 32;
                action.style.marginLeft = 8;
                action.style.flexShrink = 0;
                row.Add(action);

                Add(_recent, row, 4);
            }
        }

        void Act(System.Action change, string message)
        {
            change();
            _window.Toast.Show(message, null, 3f);
            Refresh();
        }

        /// <summary>Every piece of text in the window, one per line (tests read it).</summary>
        internal string AllText()
        {
            if (_window == null) return "";
            var sb = new System.Text.StringBuilder();
            _window.Card.Query<TextElement>().ForEach(t => sb.AppendLine(t.text));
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
}
