using System.Collections.Generic;
using System.Linq;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Draws the town around the active district (Docs/Design/SURVEY_PLAN_BUILD.md §6):
    /// filler cells from town.json, plus a static view of every other district placed in the town.
    /// The active district's playable cells are left empty; BoardView draws them at the same town origin.
    /// Every sprite sorts by z depth (Iso.ApplyDepth), so town and board interleave correctly.</summary>
    public sealed class TownView : MonoBehaviour
    {
        GameSession S => GameSession.I;
        TTBTAssets A => TTBTAssets.I;
        Transform _root; string _builtFor; Bounds _bounds; bool _hasBounds;
        readonly List<(NightLamp lamp, string site)> _lamps = new List<(NightLamp, string)>();
        static readonly Color Window = new Color(1f, 0.8f, 0.52f), Street = new Color(1f, 0.92f, 0.72f);

        static TownData _data; static List<LevelData> _boundTo;

        /// <summary>Survey and Plan dim the town around the district to about 60% (Docs/Design/SURVEY_PLAN_BUILD.md §5.2). 0 = full colour, 1 = dimmed.</summary>
        [System.NonSerialized] public float Dim;
        float _dimNow = -1f; SpriteRenderer[] _renderers = new SpriteRenderer[0];
        static readonly Color Dimmed = new Color(0.56f, 0.59f, 0.65f);

        /// <summary>The town, parsed once and sized from the levels. Null if the asset library has no town.json yet.</summary>
        public static TownData Data
        {
            get
            {
                var levels = GameSession.I ? GameSession.I.Levels : null;
                if (_data == null && TTBTAssets.I && TTBTAssets.I.townJson) _data = TownData.FromJson(TTBTAssets.I.townJson.text);
                if (_data != null && levels != null && _boundTo != levels) { _data.Bind(levels); _boundTo = levels; }
                return _data;
            }
        }

        /// <summary>Drops the cached town (editor: after town.json changes).</summary>
        public static void Reload() { _data = null; _boundTo = null; }

        public static TownSite SiteFor(string levelId) => levelId == null ? null : Data?.Site(levelId);

        /// <summary>True when the current district lives in the town (otherwise the old floating board is used).</summary>
        public bool Active => _root && _root.gameObject.activeSelf;

        /// <summary>World-space bounds of the town ground, for camera clamping.</summary>
        public bool TryGetBounds(out Bounds b) { b = _bounds; return Active && _hasBounds; }

        void OnEnable() { if (S) S.LevelLoaded += Build; }
        void OnDisable() { if (S) S.LevelLoaded -= Build; }

        /// <summary>Editor scene preview (TTBT > 5).</summary>
        public void BuildNow() { _builtFor = null; Build(); }

        static int Variant(int r, int c) => (int)(((uint)(r * 64 + c) * 2654435761u) % 3u);

        void Build()
        {
            var lv = S ? S.Level : null; var town = Data; var site = lv != null ? SiteFor(lv.Id) : null;
            if (town == null || site == null)
            {
                if (_root) _root.gameObject.SetActive(false);
                return;
            }
            // rebuild only when the active district or the solved set changed
            string key = lv.Id + "|" + string.Join(",", S.Save.Solved.Keys.OrderBy(k => k));
            if (_root && _builtFor == key) { _root.gameObject.SetActive(true); return; }
            _builtFor = key;

            UiKit.KillBaked(transform, "Town");
            _root = new GameObject("Town").transform; _root.SetParent(transform, false); UiKit.TagPreview(_root.gameObject);
            var levels = S.Levels.ToDictionary(l => l.Id);
            _hasBounds = false; _lamps.Clear();

            for (int r = 0; r < town.Height; r++)
                for (int c = 0; c < town.Width; c++)
                {
                    var other = town.SiteAt(r, c);
                    if (other == site) continue;                       // BoardView draws the active district
                    var cell = new GameObject($"Town {r},{c}").transform; cell.SetParent(_root, false);
                    if (other != null && levels.TryGetValue(other.Id, out var ol)) DrawSiteCell(cell, r, c, other, ol);
                    else DrawFiller(cell, town, r, c);
                }
            Iso.ApplyDepth(_root, 0);
            _renderers = _root.GetComponentsInChildren<SpriteRenderer>(true); _dimNow = -1f;   // repaint at the current dim
        }

        SpriteRenderer Put(Transform cell, int r, int c, int layer, string sprite, int height = 0, string name = null)
        {
            var go = new GameObject(name ?? sprite); go.transform.SetParent(cell, false);
            go.transform.localPosition = Iso.CellToWorld(r, c, height);
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = A.Sprite(sprite); sr.sortingOrder = Iso.Order(r, c, layer);
            return sr;
        }

        void Ground(Transform cell, int r, int c, string sprite)
        {
            var sr = Put(cell, r, c, Layer.Terrain, sprite, 0, "Terrain");
            if (!sr.sprite) return;
            if (_hasBounds) _bounds.Encapsulate(sr.bounds); else { _bounds = sr.bounds; _hasBounds = true; }
        }

        void DrawFiller(Transform cell, TownData town, int r, int c)
        {
            var t = town.Tile(r, c);
            switch (t)
            {
                case TownTile.River: Ground(cell, r, c, $"Terrain/river_v{Variant(r, c)}"); return;
                case TownTile.Rock: Ground(cell, r, c, "Terrain/rock_h1"); return;
            }
            int h = town.GroundHeight(r, c);
            Ground(cell, r, c, $"Terrain/land_h{h}_v{Variant(r, c)}");
            switch (t)
            {
                case TownTile.Street:
                    string m = "";
                    int[] dr = { -1, 0, 1, 0 }, dc = { 0, 1, 0, -1 };
                    for (int d = 0; d < 4; d++)
                    {
                        int nr = r + dr[d], nc = c + dc[d];
                        if (town.Inside(nr, nc) && town.Tile(nr, nc) == TownTile.Street && town.SiteAt(nr, nc) == null) m += Cell.DirNames[d];
                    }
                    Put(cell, r, c, Layer.Road, "Pieces/Road/road_" + (m.Length == 0 ? "none" : m), h, "Street");
                    if ((r + c) % 3 == 0) AddLamp(cell, r, c, h, 0.95f, Street, 0.75f, 4, 0.55f);   // streetlight
                    break;
                // Placeholders until the art pass (W6): district building sprites stand in for town houses.
                case TownTile.House: Put(cell, r, c, Layer.Building, "Buildings/home_storm", h, "House"); AddLamp(cell, r, c, h, 0.9f, Window, 0.6f, 5, 0.45f); break;
                case TownTile.Shop: Put(cell, r, c, Layer.Building, "Buildings/market_storm", h, "Shop"); AddLamp(cell, r, c, h, 1.0f, Window, 0.7f, 5, 0.45f); break;
                case TownTile.Depot: Put(cell, r, c, Layer.Building, "Buildings/mill_storm", h, "Depot"); break;
                case TownTile.Crates: Put(cell, r, c, Layer.Pump, $"Props/crate_wood_{(r + c) % 6}", h, "Crates"); break;
                case TownTile.Debris: Put(cell, r, c, Layer.Pump, "Props/debris_branch", h, "Debris"); break;
            }
        }

        /// <summary>Another district, seen from the town: its terrain and buildings, restored if it has been solved.
        /// (W5 adds the player's own built pieces.)</summary>
        void DrawSiteCell(Transform cell, int r, int c, TownSite s, LevelData l)
        {
            var lc = new Cell(r - s.OriginRow, c - s.OriginCol); var kind = l.Kind(lc); char ch = l.Char(lc);
            bool solved = S.Save.Solved.ContainsKey(l.Id);
            if (kind == CellKind.River) { Ground(cell, r, c, $"Terrain/river_v{Variant(r, c)}"); return; }
            if (kind == CellKind.Block) { Ground(cell, r, c, "Terrain/rock_h1"); return; }
            int h = kind == CellKind.Land ? l.HeightOf(lc) : 0;
            Ground(cell, r, c, $"Terrain/land_h{Mathf.Min(3, h)}_v{Variant(r, c)}");
            if (kind != CellKind.Object) return;
            string b = ch switch { 'H' => "home", 'M' => "market", 'C' => "clinic", 'L' => "mill", _ => null };
            if (ch == 'R') Put(cell, r, c, Layer.Building, "Buildings/reservoir", 0, "Reservoir");
            else if (ch == 'G') Put(cell, r, c, Layer.Building, "Buildings/generator", 0, "Generator");
            else if (b != null)
            {
                Put(cell, r, c, Layer.Building, $"Buildings/{b}_{(solved ? "restored" : "storm")}", 0, b);
                _lamps.Add((NightLamp.Add(cell, Iso.CellToWorld(r, c, 0) + new Vector3(0, 0.4f, 0), 1.15f, Window, 0.9f, solved), s.Id));
            }
        }

        /// <summary>A lamp that belongs to the nearest district within reach: it lights once that district is repaired.</summary>
        void AddLamp(Transform cell, int r, int c, int h, float radius, Color color, float strength, int reach, float lift)
        {
            var town = Data; TownSite best = null; int bestD = int.MaxValue;
            foreach (var s in town.Sites)
            {
                if (s.Rows == 0) continue;
                int dr = r < s.InnerTop ? s.InnerTop - r : r > s.InnerBottom ? r - s.InnerBottom : 0;
                int dc = c < s.InnerLeft ? s.InnerLeft - c : c > s.InnerRight ? c - s.InnerRight : 0;
                int d = Mathf.Max(dr, dc); if (d <= reach && d < bestD) { best = s; bestD = d; }
            }
            if (best == null) return;   // far from every district: stays dark (the storm took the power)
            var lamp = NightLamp.Add(cell, Iso.CellToWorld(r, c, h) + new Vector3(0, lift, 0), radius, color, strength, S.Save.Solved.ContainsKey(best.Id));
            _lamps.Add((lamp, best.Id));
        }

        void Update()
        {
            if (!Active || S == null || S.Save == null) return;
            float d = _dimNow < 0 ? Dim : Mathf.MoveTowards(_dimNow, Dim, Time.deltaTime * 2f);
            if (!Mathf.Approximately(d, _dimNow))
            {
                _dimNow = d; var col = Color.Lerp(Color.white, Dimmed, d);
                foreach (var r in _renderers) if (r) r.color = col;
            }
            foreach (var (lamp, site) in _lamps) if (lamp) lamp.On = S.Save.Solved.ContainsKey(site);
        }
    }
}
