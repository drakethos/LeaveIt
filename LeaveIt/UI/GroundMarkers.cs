using System;
using System.Collections.Generic;
using LeaveIt.Config;
using LeaveIt.Filter;
using LeaveIt.Patches;
using UnityEngine;
using UnityEngine.UI;

namespace LeaveIt.UI
{
    /// <summary>
    /// Shows which items on the ground auto-pickup will leave (Visuals/GroundMarker):
    /// Badge = a small icon over each one that fades with distance; Ring = a circle on the ground under it;
    /// Dim = the item drawn darker; RevealOnModifier = badges only while the modifier is held; Off.
    /// Amber = you dropped it (that pile, or the type this run); grey = your rules (never, a group that's off).
    /// Nothing is created until a marker is first needed, and Off costs one config check per frame.
    /// </summary>
    internal sealed class GroundMarkers
    {
        public enum Kind { Mine, Rule }

        const float ScanEvery = 0.25f;
        const int MaxMarkers = 48;
        static readonly Color Amber = new Color(1f, 0.64f, 0.22f);
        static readonly Color Grey = new Color(0.72f, 0.74f, 0.78f);
        static readonly Color DimTint = new Color(0.4f, 0.4f, 0.4f, 1f);
        static readonly int ColorId = Shader.PropertyToID("_Color");

        struct Dim
        {
            public Renderer R;
            public bool HadBlock;
            public bool HadColor;
            public Color Old;
        }

        sealed class Mark
        {
            public ItemDrop Drop;
            public Kind Kind;
            public Image Badge;
            public LineRenderer Ring;
            public Dim[] Dimmed;
            public bool Seen;
        }

        readonly Dictionary<ItemDrop, Mark> _marks = new Dictionary<ItemDrop, Mark>();
        readonly List<ItemDrop> _gone = new List<ItemDrop>();
        readonly Collider[] _hits = new Collider[256];
        readonly ItemRef _ref = new ItemRef();
        readonly DropBlock _block = new DropBlock();
        GameObject _root;
        Canvas _canvas;
        Sprite _sprite;
        Material _ringMat;
        float _nextScan;
        int _itemMask = -1;
        GroundMarker _builtFor;

        LeaveItConfig Cfg => LeaveItPlugin.Instance.Settings;

        /// <summary>The markers currently shown, for tests: (prefab, how it's drawn, the color drawn: amber / grey, alpha).</summary>
        public IEnumerable<(string prefab, string style, string tone, float alpha)> Shown()
        {
            string Tone(Color c) => c.b < 0.5f ? "amber" : "grey";
            foreach (var m in _marks.Values)
            {
                if (m.Drop == null) continue;
                var name = Utils.GetPrefabName(m.Drop.gameObject);
                if (m.Badge != null && m.Badge.enabled && m.Badge.color.a > 0.01f)
                    yield return (name, "badge", Tone(m.Badge.color), m.Badge.color.a);
                if (m.Ring != null && m.Ring.enabled)
                    yield return (name, "ring", Tone(m.Ring.startColor), 1f);
                if (m.Dimmed != null)
                    yield return (name, "dim", m.Kind == Kind.Mine ? "amber" : "grey", 1f);
            }
        }

        public void Update()
        {
            var mode = Cfg.Marker.Value;
            var player = Player.m_localPlayer;
            if (mode == GroundMarker.Off || player == null)
            {
                if (_marks.Count > 0) ClearAll();
                return;
            }
            if (mode != _builtFor)
            {
                ClearAll(); // switching style: drop the old visuals
                _builtFor = mode;
            }

            var hidden = mode == GroundMarker.RevealOnModifier && !Input.GetKey(Cfg.Modifier.Value)
                         || InventoryGui.IsVisible() || global::Menu.IsVisible();

            if (Time.unscaledTime >= _nextScan)
            {
                _nextScan = Time.unscaledTime + ScanEvery;
                Scan(player, mode);
            }
            Place(player, mode, hidden);
        }

        void Scan(Player player, GroundMarker mode)
        {
            if (_itemMask < 0) _itemMask = LayerMask.GetMask("item");
            foreach (var m in _marks.Values) m.Seen = false;

            var range = Cfg.MarkerRange.Value;
            var n = Physics.OverlapSphereNonAlloc(player.transform.position, range, _hits, _itemMask);
            var id = player.GetPlayerID();
            var now = DropBlocks.Now();
            var filter = LeaveItPlugin.Instance.Filter;
            for (var i = 0; i < n; i++)
            {
                var drop = _hits[i] != null ? _hits[i].GetComponentInParent<ItemDrop>() : null;
                if (drop == null || !drop.m_autoPickup) continue; // vanilla's own "never auto" items aren't ours to mark
                AutoPickupGate.Describe(drop, _ref, _block);
                var why = filter.Explain(_ref, id, now);
                if (why == Why.Auto) continue;
                var kind = why == Why.DropBlock || why == Why.LeftThisRun ? Kind.Mine : Kind.Rule;
                if (!_marks.TryGetValue(drop, out var mark))
                {
                    if (_marks.Count >= MaxMarkers) continue;
                    mark = Create(drop, mode);
                    mark.Kind = kind;
                    Style(mark);
                    _marks[drop] = mark;
                }
                else if (mark.Kind != kind)
                {
                    mark.Kind = kind;
                    Style(mark);
                }
                mark.Seen = true;
            }

            _gone.Clear();
            foreach (var kv in _marks)
                if (kv.Key == null || !kv.Value.Seen) _gone.Add(kv.Key);
            foreach (var d in _gone)
            {
                Remove(_marks[d]);
                _marks.Remove(d);
            }
        }

        Mark Create(ItemDrop drop, GroundMarker mode)
        {
            var mark = new Mark { Drop = drop };
            switch (mode)
            {
                case GroundMarker.Ring:
                    mark.Ring = MakeRing();
                    break;
                case GroundMarker.Dim:
                    var list = new List<Dim>();
                    var block = new MaterialPropertyBlock();
                    foreach (var r in drop.GetComponentsInChildren<Renderer>())
                    {
                        if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue; // the item itself, not its effects
                        var d = new Dim { R = r, HadBlock = r.HasPropertyBlock() };
                        r.GetPropertyBlock(block);
                        d.HadColor = block.HasColor(ColorId);
                        d.Old = d.HadColor ? block.GetColor(ColorId)
                            : r.sharedMaterial != null && r.sharedMaterial.HasProperty(ColorId) ? r.sharedMaterial.GetColor(ColorId) : Color.white;
                        block.SetColor(ColorId, d.Old * DimTint);
                        r.SetPropertyBlock(block);
                        list.Add(d);
                    }
                    mark.Dimmed = list.ToArray();
                    break;
                default:
                    mark.Badge = MakeBadge();
                    break;
            }
            return mark;
        }

        void Style(Mark m)
        {
            var c = m.Kind == Kind.Mine ? Amber : Grey;
            if (m.Badge != null) m.Badge.color = new Color(c.r, c.g, c.b, m.Badge.color.a);
            if (m.Ring != null) m.Ring.startColor = m.Ring.endColor = c;
        }

        /// <summary>Moves badges and rings to their items each frame; badges fade out toward the edge of the range.</summary>
        void Place(Player player, GroundMarker mode, bool hidden)
        {
            var cam = Utils.GetMainCamera();
            var range = Cfg.MarkerRange.Value;
            foreach (var m in _marks.Values)
            {
                if (m.Drop == null) continue;
                var pos = m.Drop.transform.position;
                if (m.Ring != null)
                {
                    m.Ring.enabled = !hidden;
                    m.Ring.transform.position = pos + Vector3.up * 0.05f;
                }
                if (m.Badge == null) continue;
                if (hidden || cam == null)
                {
                    m.Badge.enabled = false;
                    continue;
                }
                var screen = cam.WorldToScreenPoint(pos + Vector3.up * 0.6f);
                if (screen.z <= 0f)
                {
                    m.Badge.enabled = false;
                    continue;
                }
                var dist = Vector3.Distance(player.transform.position, pos);
                var alpha = Mathf.Clamp01(1f - (dist - range * 0.4f) / (range * 0.6f));
                var size = Mathf.Lerp(18f, 30f, Mathf.Clamp01(1f - dist / range));
                m.Badge.enabled = alpha > 0.01f;
                var rt = m.Badge.rectTransform;
                rt.position = new Vector3(screen.x, screen.y, 0f);
                rt.sizeDelta = new Vector2(size, size);
                var col = m.Badge.color;
                m.Badge.color = new Color(col.r, col.g, col.b, alpha * 0.9f);
            }
        }

        Image MakeBadge()
        {
            EnsureCanvas();
            var go = new GameObject("LeaveIt_Badge", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_canvas.transform, false);
            var img = go.GetComponent<Image>();
            img.sprite = _sprite;
            img.raycastTarget = false;
            img.color = new Color(1f, 1f, 1f, 0f);
            return img;
        }

        LineRenderer MakeRing()
        {
            EnsureRoot();
            if (_ringMat == null) _ringMat = new Material(Shader.Find("Sprites/Default"));
            var go = new GameObject("LeaveIt_Ring");
            go.transform.SetParent(_root.transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = _ringMat;
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.widthMultiplier = 0.04f;
            const int segments = 28;
            lr.positionCount = segments;
            for (var i = 0; i < segments; i++)
            {
                var a = i * Mathf.PI * 2f / segments;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * 0.45f, 0f, Mathf.Sin(a) * 0.45f));
            }
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        void EnsureRoot()
        {
            if (_root != null) return;
            _root = new GameObject("LeaveIt_GroundMarkers");
            UnityEngine.Object.DontDestroyOnLoad(_root);
        }

        void EnsureCanvas()
        {
            if (_canvas != null) return;
            EnsureRoot();
            var go = new GameObject("LeaveIt_MarkerCanvas", typeof(Canvas));
            go.transform.SetParent(_root.transform, false);
            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = -10; // under Valheim's HUD and menus
            _sprite = MakeSprite();
        }

        /// <summary>A "leave it" badge drawn in code: a ring with a slash, white so the Image color tints it.</summary>
        static Sprite MakeSprite()
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[s * s];
            var c = (s - 1) / 2f;
            for (var y = 0; y < s; y++)
            for (var x = 0; x < s; x++)
            {
                float dx = x - c, dy = y - c;
                var r = Mathf.Sqrt(dx * dx + dy * dy);
                var ring = Mathf.Clamp01(1f - Mathf.Abs(r - 26f) / 4f);
                var slash = r < 26f ? Mathf.Clamp01(1f - Mathf.Abs(dx + dy) / (4f * 1.414f)) : 0f;
                var fill = r < 24f ? 0.28f : 0f; // a faint disc so it reads on bright ground
                var a = Mathf.Max(ring, slash, fill);
                var v = (byte)(fill > 0f && ring < 0.5f && slash < 0.5f ? 40 : 255);
                px[y * s + x] = new Color32(v, v, v, (byte)(a * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
        }

        static void Remove(Mark m)
        {
            if (m.Badge != null) UnityEngine.Object.Destroy(m.Badge.gameObject);
            if (m.Ring != null) UnityEngine.Object.Destroy(m.Ring.gameObject);
            if (m.Dimmed != null)
            {
                var block = new MaterialPropertyBlock();
                foreach (var d in m.Dimmed)
                {
                    if (d.R == null) continue;
                    if (!d.HadBlock)
                    {
                        d.R.SetPropertyBlock(null); // it had none: put it back exactly
                        continue;
                    }
                    d.R.GetPropertyBlock(block);
                    // Its other values stay; the color goes back to what it was (the material's own, if the block had none).
                    block.SetColor(ColorId, d.Old);
                    d.R.SetPropertyBlock(block);
                }
            }
        }

        public void ClearAll()
        {
            foreach (var m in _marks.Values) Remove(m);
            _marks.Clear();
        }
    }
}
