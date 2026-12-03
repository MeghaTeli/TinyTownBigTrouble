using System;
using System.Collections.Generic;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>The foreman's van (Docs/Design/SURVEY_PLAN_BUILD.md §5.1, W2 part two). It drives the town's streets and any road
    /// built in the active district (TownDrive), cell by cell along a Pathfinder route; Shift doubles the speed.
    /// It parks at the district's park cell; ModeController decides what arriving somewhere means.
    /// Art: a box van drawn in code for the four street directions until the art pass (W6).</summary>
    public sealed class Van : MonoBehaviour
    {
        public BoardView Board;
        [Tooltip("Cells per second.")] public float Speed = 2.6f;

        public static Van I { get; private set; }
        public event Action<Cell> Arrived;
        public TownDrive Drive { get; private set; }
        public Cell At { get; private set; }
        public bool Moving => _path != null;
        public Transform Figure => _root;
        /// <summary>Set before loading a district the van has just driven to, so the load doesn't move it.</summary>
        [NonSerialized] public bool KeepPositionOnLoad;

        GameSession S => GameSession.I;
        TownData _for; TownSite _site; bool _placed, _live;
        List<Cell> _path; int _seg; float _segT; int _facing = 2;   // 0 N, 1 E, 2 S, 3 W (grid)
        Transform _root; SpriteRenderer _body;
        static readonly Sprite[] _sprites = new Sprite[8];

        void OnEnable() { I = this; if (S) S.LevelLoaded += OnLoaded; }
        void OnDisable() { if (S) S.LevelLoaded -= OnLoaded; if (I == this) I = null; }

        internal void OnLoaded()
        {
            var town = TownView.Data; _site = S.Level != null ? TownView.SiteFor(S.Level.Id) : null;
            _live = town != null && _site != null && Application.isPlaying;
            if (!_live) { if (_root) _root.gameObject.SetActive(false); KeepPositionOnLoad = false; return; }
            if (!_root)
            {
                _root = new GameObject("Van").transform; _root.SetParent(transform, false);
                _body = new GameObject("Body").AddComponent<SpriteRenderer>(); _body.transform.SetParent(_root, false);
            }
            _root.gameObject.SetActive(true);
            if (_for != town) { Drive = new TownDrive(town, S.Levels); _for = town; _placed = false; }
            Drive.ActiveSite = _site; Drive.ActiveGrid = S.Grid;
            if (!KeepPositionOnLoad || !_placed) { At = new Cell(_site.ParkRow, _site.ParkCol); _path = null; _placed = true; _facing = 2; }
            KeepPositionOnLoad = false;
            Place(At, At, 0);
        }

        /// <summary>Starts a drive to a town cell. False when there's no route. A van already moving turns from where it is.</summary>
        public bool DriveTo(Cell target)
        {
            if (!_live) return false;
            Drive.ActiveGrid = S.Grid;
            var from = Moving ? _path[_seg + 1] : At;
            var p = Drive.Route(from, target);
            if (p == null) return false;
            if (Moving) { p.Insert(0, _path[_seg]); _path = p; _seg = 0; return true; }   // keep the part-done step, no jump
            if (p.Count <= 1) { Arrived?.Invoke(At); return true; }
            _path = p; _seg = 0; _segT = 0; return true;
        }

        public void Stop() { if (Moving) { At = _path[Mathf.Min(_seg + 1, _path.Count - 1)]; _path = null; } }

        void Update()
        {
            if (!_live || !_root) return;
            if (!Moving) { Place(At, At, 0); return; }
            var kb = UnityEngine.InputSystem.Keyboard.current; bool fast = kb != null && kb.shiftKey.isPressed;
            _segT += Time.deltaTime * Speed * (fast ? 2f : 1f);
            while (_segT >= 1f)
            {
                _segT -= 1f; _seg++; At = _path[_seg];
                if (_seg >= _path.Count - 1) { _path = null; _segT = 0; Place(At, At, 0); Arrived?.Invoke(At); return; }
            }
            Face(_path[_seg], _path[_seg + 1]);
            Place(_path[_seg], _path[_seg + 1], _segT);
        }

        void Face(Cell a, Cell b)
        {
            int dr = b.Row - a.Row, dc = b.Col - a.Col;
            _facing = dr < 0 ? 0 : dc > 0 ? 1 : dr > 0 ? 2 : dc < 0 ? 3 : _facing;
        }

        int GroundAt(Cell t) => Drive.Height(t) ?? (_site.ContainsInner(t.Row, t.Col) && Board ? Board.VisualHeight(new Cell(t.Row - _site.OriginRow, t.Col - _site.OriginCol)) : _for.GroundHeight(t.Row, t.Col));

        void Place(Cell a, Cell b, float k)
        {
            var wa = Iso.CellToWorld(a.Row, a.Col, GroundAt(a)); var wb = Iso.CellToWorld(b.Row, b.Col, GroundAt(b));
            var p = Board ? Board.transform.TransformPoint(Vector3.Lerp(wa, wb, k)) : Vector3.Lerp(wa, wb, k);
            int order = Mathf.Max(Iso.Order(a.Row, a.Col, Layer.Actor), Iso.Order(b.Row, b.Col, Layer.Actor));
            _root.position = new Vector3(p.x, p.y, Iso.Depth(order));
            _body.sprite = BoxSprite(_facing);
        }

        // ---- stand-in art: an isometric box van, drawn once per direction ----

        /// <summary>The van (white, orange stripe) or the crew truck (orange, white stripe, a little bigger), facing a grid direction.</summary>
        internal static Sprite BoxSprite(int dir, bool truck = false)
        {
            int slot = dir + (truck ? 4 : 0);
            if (_sprites[slot]) return _sprites[slot];
            const int W = 80, H = 64; const float PPU = 100f;      // at 100 px per unit one cell step is (50, 25) px
            var o = new Vector2(40, 18);
            Vector2 north = new Vector2(50, 25), east = new Vector2(50, -25);
            Vector2 fwd = dir switch { 0 => north, 1 => east, 2 => -north, _ => -east };
            Vector2 side = dir % 2 == 0 ? east : north;
            Vector2 hl = fwd * (truck ? 0.42f : 0.36f), hw = side * (truck ? 0.22f : 0.2f); var up = new Vector2(0, truck ? 25 : 22);
            Vector2 c0 = o + hl + hw, c1 = o + hl - hw, c2 = o - hl - hw, c3 = o - hl + hw;
            var px = new Color32[W * H];

            // soft shadow under the van
            var sh = new[] { c0 + hl * 0.1f + hw * 0.25f, c1 + hl * 0.1f - hw * 0.25f, c2 - hl * 0.1f - hw * 0.25f, c3 - hl * 0.1f + hw * 0.25f };
            Fill(px, W, H, sh, (x, y) => new Color32(0, 0, 0, 90));

            Color32 body = truck ? new Color32(226, 128, 44, 255) : new Color32(232, 232, 224, 255), stripe = truck ? new Color32(240, 236, 226, 255) : new Color32(236, 120, 36, 255), skirt = new Color32(46, 46, 50, 255), glass = new Color32(64, 86, 106, 255);
            // side faces, back to front (higher on screen = further away)
            var faces = new List<(Vector2 a, Vector2 b, bool front)> { (c0, c1, true), (c1, c2, false), (c2, c3, false), (c3, c0, false) };
            faces.Sort((f, g) => ((g.a.y + g.b.y) * 0.5f).CompareTo((f.a.y + f.b.y) * 0.5f));
            foreach (var (a, b, front) in faces)
            {
                float shade = (a.x + b.x) * 0.5f > o.x ? 0.78f : 0.92f;
                Fill(px, W, H, new[] { a, b, b + up, a + up }, (x, y) =>
                {
                    float t = Mathf.Abs(b.x - a.x) < 0.01f ? 0 : Mathf.Clamp01((x - a.x) / (b.x - a.x));
                    float v = (y - Mathf.Lerp(a.y, b.y, t)) / up.y;
                    Color32 c = v < 0.16f ? skirt : front && v > 0.5f ? glass : !front && v > 0.36f && v < 0.48f ? stripe : body;
                    if (!front && v > 0.6f && v < 0.85f && t > 0.12f && t < 0.3f) c = glass;   // side window behind the cab
                    return Shade(c, shade);
                });
            }
            var top = new[] { c0 + up, c1 + up, c2 + up, c3 + up };
            Fill(px, W, H, top, (x, y) => truck ? new Color32(240, 150, 66, 255) : new Color32(246, 246, 240, 255));
            // amber light bar on the roof, near the front
            var lb = o + up + hl * 0.55f;
            Fill(px, W, H, new[] { lb + hw * 0.6f + hl * 0.12f, lb - hw * 0.6f + hl * 0.12f, lb - hw * 0.6f - hl * 0.12f, lb + hw * 0.6f - hl * 0.12f }, (x, y) => new Color32(250, 170, 30, 255));
            Outline(px, W, H);
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Van stand-in" };
            tex.SetPixels32(px); tex.Apply(false, true);
            return _sprites[slot] = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(o.x / W, o.y / H), PPU);
        }

        static Color32 Shade(Color32 c, float k) => new Color32((byte)(c.r * k), (byte)(c.g * k), (byte)(c.b * k), c.a);

        /// <summary>Fills a convex polygon (pixel centres inside it).</summary>
        static void Fill(Color32[] px, int w, int h, Vector2[] poly, Func<float, float, Color32> color)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f); int sign = 0; bool inside = true;
                    for (int i = 0; i < poly.Length && inside; i++)
                    {
                        var a = poly[i]; var b = poly[(i + 1) % poly.Length];
                        float cr = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                        int s = cr > 0 ? 1 : cr < 0 ? -1 : 0;
                        if (s != 0) { if (sign == 0) sign = s; else if (s != sign) inside = false; }
                    }
                    if (!inside) continue;
                    var c = color(p.x, p.y); var old = px[y * w + x];
                    // alpha-blend so the shadow stays soft under the body
                    float al = c.a / 255f;
                    px[y * w + x] = new Color32((byte)(c.r * al + old.r * (1 - al)), (byte)(c.g * al + old.g * (1 - al)), (byte)(c.b * al + old.b * (1 - al)), (byte)Mathf.Max(c.a, old.a));
                }
        }

        static void Outline(Color32[] px, int w, int h)
        {
            var copy = (Color32[])px.Clone(); var ink = new Color32(30, 26, 24, 255);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (copy[y * w + x].a > 200) continue;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                        if (nx >= 0 && ny >= 0 && nx < w && ny < h && copy[ny * w + nx].a > 200) { px[y * w + x] = ink; break; }
                    }
                }
        }
    }
}
