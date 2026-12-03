using System.Collections.Generic;
using System.Linq;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Draws GridModel + SimResult. Connectivity is never read back from sprites (TDD rule of the codebase).</summary>
    public sealed class BoardView : MonoBehaviour
    {
        public bool ShowHeights = true, ShowRoad, ShowWater, ShowPower;

        sealed class CellView
        {
            public SpriteRenderer Terrain, Tint, Grid, Road, Culvert, Pump, Pole, Hub, Storm, Lit, HeightChip, Arrow;
            public readonly SpriteRenderer[] Rails = new SpriteRenderer[4];
            public readonly LineRenderer[] PipeOuter = new LineRenderer[4], PipeInner = new LineRenderer[4], Wire = new LineRenderer[4];
            public float RestoreT, LitSince = -10f; public bool WasOk; public NightLamp Lamp;
        }

        readonly Dictionary<Cell, CellView> _views = new Dictionary<Cell, CellView>();
        readonly Dictionary<Cell, int> _visH = new Dictionary<Cell, int>();
        readonly Dictionary<LineRenderer, float> _lineZ = new Dictionary<LineRenderer, float>();
        Transform _root; Material _lineMat; SpriteRenderer _ghost, _ghostPiece;
        int _offset;   // draw-order offset of this district's town origin (Iso.OriginOffset)
        Cell? _flash; float _flashT;

        /// <summary>Plan mode in the town (Docs/Design/SURVEY_PLAN_BUILD.md §5.2): planned pieces draw as pale blue blueprints until built.</summary>
        public bool Blueprint { get => _bp; set { if (_bp == value) return; _bp = value; Refresh(); } }
        /// <summary>Survey and Plan: a fine blueprint grid over the district's cells (fades in and out).</summary>
        [System.NonSerialized] public bool ShowGrid;
        bool _bp; float _gridA = -1f; static Sprite _gridSprite;
        static readonly Color BlueprintSprite = new Color(0.62f, 0.8f, 1f, 0.8f), BlueprintLine = new Color(0.55f, 0.78f, 1f);
        Color Bp(Color c, bool solid = false) => _bp && !solid ? new Color(Mathf.Lerp(c.r, BlueprintLine.r, 0.5f), Mathf.Lerp(c.g, BlueprintLine.g, 0.5f), Mathf.Lerp(c.b, BlueprintLine.b, 0.5f), 0.85f) : c;
        GameSession S => GameSession.I;
        TTBTAssets A => TTBTAssets.I;

        static readonly Color PipeWet = new Color32(111, 176, 216, 255), PipeDry = new Color32(139, 147, 155, 255),
            PipeWetDark = new Color32(47, 95, 128, 255), PipeDryDark = new Color32(85, 92, 99, 255),
            WireLive = new Color32(240, 190, 70, 255), WireDead = new Color32(74, 79, 86, 255);

        void OnEnable() { S.LevelLoaded += Build; S.Simulated += Refresh; S.HintFlash += c => { _flash = c; _flashT = Time.time; }; }
        void OnDisable() { if (S) { S.LevelLoaded -= Build; S.Simulated -= Refresh; } }

        Material LineMat => A.lineMaterial ? A.lineMaterial : _lineMat ? _lineMat : (_lineMat = new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default")));

        /// <summary>Editor scene preview: builds the current GameSession district as real scene objects (TTBT > 5).</summary>
        public void BuildNow() => Build();

        public int VisualHeight(Cell c) => _visH.TryGetValue(c, out var h) ? h : S.Level.HeightOf(c);

        SpriteRenderer SR(Transform parent, string name, int order, string sprite = null)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>(); sr.sortingOrder = order; if (sprite != null) sr.sprite = A.Sprite(sprite);
            return sr;
        }

        LineRenderer LR(Transform parent, string name, int order, float width)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>(); lr.useWorldSpace = true; lr.positionCount = 2; lr.widthMultiplier = width;
            lr.material = LineMat; lr.sortingOrder = order; lr.numCapVertices = 4; lr.enabled = false; return lr;
        }

        static int Variant(Cell c) => (int)(((uint)c.Key * 2654435761u) % 3u);

        void Build()
        {
            UiKit.KillBaked(transform, "Board");   // old runtime board, or the preview baked into the scene
            _root = new GameObject("Board").transform; _root.SetParent(transform, false); UiKit.TagPreview(_root.gameObject);
            _views.Clear(); _visH.Clear(); _lineZ.Clear();
            var lv = S.Level;
            // Survey, Plan, Build: a district that has a town site sits at its town origin, inside the town (TownView draws the rest).
            var site = TownView.SiteFor(lv.Id);
            _root.localPosition = site != null ? Iso.CellToWorld(site.OriginRow, site.OriginCol, 0) : Vector3.zero;
            _offset = site != null ? Iso.OriginOffset(site.OriginRow, site.OriginCol) : 0;
            foreach (var c in lv.AllCells())
            {
                if (lv.Kind(c) != CellKind.Object) continue;
                char ch = lv.Char(c);
                if (ch == 'R' || ch == 'P') { _visH[c] = lv.HeightOf(c); continue; }
                var hs = Enumerable.Range(0, 4).Select(c.Step).Where(n => lv.Kind(n) == CellKind.Land).Select(lv.HeightOf).ToList();
                _visH[c] = hs.Count > 0 ? Mathf.RoundToInt((float)hs.Average()) : 0;
            }
            for (int r = 1; r < lv.Height - 1; r++)
                for (int col = 1; col < lv.Width - 1; col++)
                {
                    var c = new Cell(r, col); var v = new CellView(); var kind = lv.Kind(c); int h = VisualHeight(c);
                    var t = new GameObject($"Cell {c}").transform; t.SetParent(_root, false);
                    var ground = Iso.CellToWorld(r, col, 0); var top = Iso.CellToWorld(r, col, h);
                    // Positions are local to _root, so a district can sit anywhere in the town (Docs/Design/SURVEY_PLAN_BUILD.md).
                    SR(t, "Shadow", Iso.Order(r, col, 0) - 100000, "Terrain/shadow").transform.localPosition = ground + new Vector3(0.07f, -0.1f, 0);
                    string terrain = kind == CellKind.Block ? "Terrain/rock_h1" : kind == CellKind.River ? $"Terrain/river_v{Variant(c)}" : $"Terrain/land_h{Mathf.Min(3, h)}_v{Variant(c)}";
                    v.Terrain = SR(t, "Terrain", Iso.Order(r, col, Layer.Terrain), terrain); v.Terrain.transform.localPosition = ground;
                    Transform piece = new GameObject("Top").transform; piece.SetParent(t, false); piece.localPosition = top;
                    v.Tint = SR(piece, "Tint", Iso.Order(r, col, Layer.Tint));
                    if (kind == CellKind.Land || kind == CellKind.River) { v.Grid = SR(piece, "BlueprintGrid", Iso.Order(r, col, Layer.Tint)); v.Grid.sprite = GridSprite(); v.Grid.color = new Color(1, 1, 1, Mathf.Max(0, _gridA)); }
                    v.Road = SR(piece, "Road", Iso.Order(r, col, Layer.Road));
                    for (int d = 0; d < 4; d++) v.Rails[d] = SR(piece, "Rail" + Cell.DirNames[d], Iso.Order(r, col, d < 1 || d == 3 ? Layer.RailBack : Layer.RailFront), $"Pieces/Bridge/bridge_rail_{Cell.DirNames[d]}");
                    v.Culvert = SR(piece, "Culvert", Iso.Order(r, col, Layer.Culvert), "Pieces/Culvert/culvert");
                    v.Hub = SR(piece, "PipeHub", Iso.Order(r, col, Layer.Pipe) + 1);
                    v.Pole = SR(piece, "Pole", Iso.Order(r, col, Layer.Pole));
                    v.Pump = SR(piece, "Pump", Iso.Order(r, col, Layer.Pump));
                    v.Arrow = SR(piece, "FlowArrow", Iso.Order(r, col, Layer.Arrow));
                    v.HeightChip = SR(piece, "Height", Iso.Order(r, col, Layer.Height), $"../UI/Icons/height_{Mathf.Clamp(lv.HeightOf(c), 0, 3)}");
                    v.HeightChip.transform.localPosition = new Vector3(-0.24f, 0f, 0); v.HeightChip.transform.localScale = Vector3.one * 0.22f;
                    for (int d = 0; d < 4; d++)
                    {
                        v.PipeOuter[d] = LR(piece, "PipeO" + d, Iso.Order(r, col, Layer.Pipe), 0.066f);
                        v.PipeInner[d] = LR(piece, "PipeI" + d, Iso.Order(r, col, Layer.Pipe) + 1, 0.047f);
                        v.Wire[d] = LR(piece, "Wire" + d, Iso.Order(r, col, Layer.Wire), 0.014f);
                    }
                    if (kind == CellKind.Object)
                    {
                        char ch = lv.Char(c);
                        string b = ch switch { 'H' => "home", 'M' => "market", 'C' => "clinic", 'L' => "mill", _ => null };
                        if (ch == 'R') SR(piece, "Reservoir", Iso.Order(r, col, Layer.Building), "Buildings/reservoir");
                        else if (ch == 'G') SR(piece, "Generator", Iso.Order(r, col, Layer.Building), "Buildings/generator");
                        else if (b != null)
                        {
                            v.Storm = SR(piece, "Storm", Iso.Order(r, col, Layer.Building), $"Buildings/{b}_storm");
                            v.Lit = SR(piece, "Restored", Iso.Order(r, col, Layer.BuildingLit), $"Buildings/{b}_restored");
                            v.Lit.color = new Color(1, 1, 1, 0);
                            v.Lamp = NightLamp.Add(piece, new Vector3(0, 0.4f, 0), 1.15f, new Color(1f, 0.82f, 0.55f), 0.9f, false);   // lit windows at night
                        }
                    }
                    _views[c] = v;
                }
            var gt = new GameObject("Ghost").transform; gt.SetParent(_root, false);
            _ghost = SR(gt, "GhostTile", 0); _ghostPiece = SR(gt, "GhostPiece", 0); _ghostPiece.color = new Color(1, 1, 1, 0.55f);
            Iso.ApplyDepth(_root, _offset, _lineZ);   // sortingOrder -> z, so the board sorts with the town around it
            Refresh();
        }

        string RoadMask(Cell c)
        {
            var g = S.Grid; var m = "";
            for (int d = 0; d < 4; d++) { var n = c.Step(d); if (g.Get(n).Road != RoadKind.None && Mathf.Abs(VisualHeight(n) - VisualHeight(c)) <= 1) m += Cell.DirNames[d]; }
            return m;
        }

        public string RampDir(Cell c)
        {
            var lv = S.Level; int h = VisualHeight(c);
            for (int pass = 0; pass < 2; pass++)
                for (int d = 0; d < 4; d++)
                {
                    var n = c.Step(d); var k = lv.Kind(n);
                    if ((k == CellKind.Land || k == CellKind.Object) && VisualHeight(n) == h + 1 && (pass == 1 || S.Grid.Get(n).Road != RoadKind.None)) return Cell.DirNames[d];
                }
            return "N";
        }

        /// <summary>Cell centre in world space (line renderers draw in world space), following wherever _root sits.</summary>
        Vector3 Centre(Cell c, float lift) => _root.TransformPoint(Iso.CellToWorld(c.Row, c.Col, VisualHeight(c)) + new Vector3(0, lift, 0));

        /// <summary>World position of a cell's top, raised by lift (ReactionFX puts its effects here).</summary>
        public Vector3 CellWorld(Cell c, float lift) => _root ? Centre(c, lift) : Vector3.zero;

        /// <summary>Centre and a radius that covers the district (EnvironmentDirector's work light).</summary>
        public bool TryGetBoardCentre(out Vector3 centre, out float radius)
        {
            centre = Vector3.zero; radius = 0; if (!_root || _views.Count == 0) return false;
            var b = BoardBounds(); centre = new Vector3(b.center.x, b.center.y, 0); radius = Mathf.Max(b.size.x, b.size.y) * 0.62f; return true;
        }

        void Refresh()
        {
            if (!_root) return;
            var lv = S.Level; var g = S.Grid; var sim = S.ShownSim; var bg = S.Building ? S.BuiltGrid : null;
            foreach (var kv in _views)
            {
                var c = kv.Key; var v = kv.Value; var st = g.Get(c); var u = g.UtilAt(c); char ch = lv.Char(c);
                // while the crew builds, a finished layer is solid and the rest stays blueprint
                bool roadSolid = bg != null && bg.Get(c).Road != RoadKind.None, utilSolid = bg != null && bg.Get(c).Util != Utility.None;
                // tints (outline + colour, never colour alone)
                string tint = null;
                if (ShowPower && sim.Live.Contains(c)) tint = "Overlays/net_power";
                if (ShowWater && sim.Wet.Contains(c)) tint = "Overlays/net_water";
                if (ShowRoad && st.Road != RoadKind.None) tint = "Overlays/net_road";
                v.Tint.sprite = tint != null ? A.Sprite(tint) : null;
                // road layer
                string mask = RoadMask(c);
                v.Road.sprite = st.Road switch
                {
                    RoadKind.Road => A.Sprite("Pieces/Road/road_" + (mask.Length == 0 ? "none" : mask)),
                    RoadKind.Ramp => A.Sprite("Pieces/Ramp/ramp_up_" + RampDir(c)),
                    RoadKind.Bridge => A.Sprite("Pieces/Bridge/bridge_deck_" + (mask.IndexOfAny(new[] { 'N', 'S' }) >= 0 && mask.IndexOfAny(new[] { 'E', 'W' }) >= 0 ? "X" : mask.IndexOfAny(new[] { 'E', 'W' }) >= 0 ? "EW" : "NS")),
                    _ => null
                };
                for (int d = 0; d < 4; d++) v.Rails[d].enabled = st.Road == RoadKind.Bridge && !mask.Contains(Cell.DirNames[d]);
                v.Culvert.enabled = st.HasCulvert;
                // pipes: half-lines from my centre to the midpoint with each joined neighbour
                bool wet = sim.Wet.Contains(c), isPipe = u == Utility.Pipe || u == Utility.Pump;
                v.Hub.sprite = isPipe ? A.Sprite(wet ? "Pieces/Pipe/pipe_wet_hub" : "Pieces/Pipe/pipe_dry_hub") : null;
                bool live = sim.Live.Contains(c), isCable = u == Utility.Cable;
                v.Pole.sprite = isCable ? A.Sprite(live ? "Pieces/Cable/pole_live" : "Pieces/Cable/pole_dead") : null;
                for (int d = 0; d < 4; d++)
                {
                    var n = c.Step(d); var un = g.UtilAt(n); char chn = lv.Char(n);
                    bool pj = isPipe && (un == Utility.Pipe || un == Utility.Pump || chn == 'R' || (lv.Kind(n) == CellKind.Object && lv.Demands.Any(x => x.Type == DemandType.Water && x.Target == chn)));
                    v.PipeOuter[d].enabled = v.PipeInner[d].enabled = pj;
                    if (pj)
                    {
                        var a = Centre(c, 0.031f); var b = (a + Centre(n, 0.031f)) * 0.5f;
                        Line(v.PipeOuter[d], a, b); Line(v.PipeInner[d], a, b);
                        v.PipeOuter[d].startColor = v.PipeOuter[d].endColor = Bp(wet ? PipeWetDark : PipeDryDark, utilSolid);
                        v.PipeInner[d].startColor = v.PipeInner[d].endColor = Bp(wet ? PipeWet : PipeDry, utilSolid);
                    }
                    bool wj = isCable && (un == Utility.Cable || un == Utility.Pump || chn == 'G' || (lv.Kind(n) == CellKind.Object && lv.Demands.Any(x => x.Type == DemandType.Power && x.Target == chn)));
                    v.Wire[d].enabled = wj;
                    if (wj)
                    {
                        var a = Centre(c, 0.195f); var b = (a + Centre(n, un == Utility.Cable ? 0.195f : 0.12f)) * 0.5f;
                        Line(v.Wire[d], a, b); v.Wire[d].startColor = v.Wire[d].endColor = Bp(live ? WireLive : WireDead, utilSolid);
                    }
                }
                v.Pump.sprite = u == Utility.Pump ? A.Sprite($"Pieces/Pump/{(ch == 'P' ? "fixedpump" : "pump")}_{(sim.Powered.Contains(c) ? "on" : "off")}") : null;
                // blueprint: planned pieces in pale blue (the fixed pump belongs to the district, not the plan)
                var rc = _bp && !roadSolid ? BlueprintSprite : Color.white; var uc = _bp && !utilSolid ? BlueprintSprite : Color.white;
                v.Road.color = rc; foreach (var rail in v.Rails) rail.color = rc;
                v.Culvert.color = v.Hub.color = v.Pole.color = uc;
                v.Pump.color = ch == 'P' ? Color.white : uc;
                v.HeightChip.enabled = ShowHeights && (lv.Kind(c) == CellKind.Land || ch == 'R' || ch == 'P');
                // flow arrows: drawn on the upstream cell pointing at this one
                v.Arrow.sprite = null;
            }
            if (ShowWater)
                foreach (var kv in sim.FlowFrom)
                    if (kv.Value.HasValue && _views.TryGetValue(kv.Value.Value, out var fv))
                        for (int d = 0; d < 4; d++) if (kv.Value.Value.Step(d).Equals(kv.Key)) fv.Arrow.sprite = A.Sprite("Overlays/flow_arrow_" + Cell.DirNames[d]);
            if (!Application.isPlaying)   // no Update() in edit mode: show restored buildings at once
                foreach (var kv in _views)
                    if (kv.Value.Lit) { kv.Value.RestoreT = BuildingRestored(lv.Char(kv.Key)) ? 1 : 0; kv.Value.Lit.color = new Color(1, 1, 1, kv.Value.RestoreT); }
        }

        void Line(LineRenderer lr, Vector3 a, Vector3 b)
        {
            float z = _lineZ.TryGetValue(lr, out var q) ? q : 0f; a.z = z; b.z = z; lr.SetPositions(new[] { a, b });
        }

        bool BuildingRestored(char letter)
        {
            bool any = false, ok = true; var lv = S.Level;
            var sim = S.ShownSim;   // while building, a building lights when its finished network reaches it
            for (int i = 0; i < lv.Demands.Length; i++) if (lv.Demands[i].Involves(letter)) { any = true; ok &= sim.Verdicts[i]; }
            return any && ok;
        }

        void Update()
        {
            if (!_root || S.Level == null) return;
            float ga = Mathf.MoveTowards(Mathf.Max(0, _gridA), ShowGrid ? 1f : 0f, Time.deltaTime * 2.5f);
            if (!Mathf.Approximately(ga, _gridA)) { _gridA = ga; foreach (var gv in _views.Values) if (gv.Grid) gv.Grid.color = new Color(1, 1, 1, ga * 0.55f); }
            foreach (var kv in _views)
            {
                var v = kv.Value; if (!v.Lit) continue;
                bool ok = BuildingRestored(S.Level.Char(kv.Key)) && (!S.DeferSolve || S.Built || S.Building);   // in the town a plan lights nothing until it is built
                if (ok && !v.WasOk) v.LitSince = Time.time; v.WasOk = ok;
                v.RestoreT = Mathf.MoveTowards(v.RestoreT, ok ? 1 : 0, Time.deltaTime * 2.5f);
                // a building coming back flickers on, like its power catching (not with Reduce motion)
                float k = Time.time - v.LitSince; bool still = S.Save != null && S.Save.ReduceMotion;
                float flick = !still && k < 0.7f ? (Mathf.PerlinNoise(k * 20f, kv.Key.Key * 0.37f) > 0.4f ? 1f : 0.2f) : 1f;
                v.Lit.color = new Color(1, 1, 1, v.RestoreT * flick);
                if (v.Lamp) v.Lamp.On = ok;
            }
            if (_flash.HasValue && _views.TryGetValue(_flash.Value, out var fv2))
            {
                float k = Time.time - _flashT;
                fv2.Tint.sprite = k < 1.6f && Mathf.Sin(k * 18) > 0 ? A.Sprite("Overlays/hover") : null;
                if (k >= 1.6f) { _flash = null; Refresh(); }
            }
        }

        public void SetGhost(Cell? cell, Placement p, Piece tool)
        {
            if (!_ghost) return;
            if (!cell.HasValue) { _ghost.sprite = null; _ghostPiece.sprite = null; return; }
            var c = cell.Value; var pos = Iso.CellToWorld(c.Row, c.Col, VisualHeight(c));
            _ghost.transform.localPosition = _ghostPiece.transform.localPosition = pos;
            SetZ(_ghost.transform, Iso.Order(c.Row, c.Col, Layer.Ghost)); SetZ(_ghostPiece.transform, Iso.Order(c.Row, c.Col, Layer.GhostPiece));
            _ghost.sprite = A.Sprite(p.Ok ? "Overlays/ghost_valid" : "Overlays/ghost_invalid");
            _ghostPiece.sprite = !p.Ok ? null : tool switch
            {
                Piece.Road => A.Sprite("Pieces/Road/road_none"),
                Piece.Ramp => A.Sprite("Pieces/Ramp/ramp_up_" + RampDir(c)),
                Piece.Bridge => A.Sprite("Pieces/Bridge/bridge_deck_NS"),
                Piece.Pipe => A.Sprite("Pieces/Pipe/pipe_dry_hub"),
                Piece.Cable => A.Sprite("Pieces/Cable/pole_dead"),
                Piece.Pump => A.Sprite("Pieces/Pump/pump_off"),
                _ => null
            };
        }

        void SetZ(Transform t, int localOrder) { var p = t.position; t.position = new Vector3(p.x, p.y, Iso.Depth(localOrder + _offset)); }

        /// <summary>TDD §6 picking: test each cell's top diamond at its own height; the nearest-to-camera hit wins.</summary>
        public Cell? Pick(Vector2 world)
        {
            if (S.Level == null || !_root) return null;
            Vector2 local = _root.InverseTransformPoint(world);   // cells are laid out local to _root
            Cell? best = null; int bestD = -1;
            foreach (var c in _views.Keys)
                if (Iso.InsideDiamond(local, Iso.CellToWorld(c.Row, c.Col, VisualHeight(c))) && c.Row + c.Col > bestD) { best = c; bestD = c.Row + c.Col; }
            return best;
        }

        public Bounds BoardBounds()
        {
            var b = new Bounds(Vector3.zero, Vector3.zero); bool first = true;
            foreach (var v in _views.Values)
            {
                var r = v.Terrain.bounds; if (first) { b = r; first = false; } else b.Encapsulate(r);
            }
            b.Encapsulate(b.max + new Vector3(0, 0.6f, 0)); // room for buildings and poles
            return b;
        }

        public void Redraw() => Refresh();

        /// <summary>One cell's blueprint grid: a thin pale-blue diamond outline with a fine centre cross, drawn in code.</summary>
        static Sprite GridSprite()
        {
            if (_gridSprite) return _gridSprite;
            const int W = 100, H = 50; var px = new Color32[W * H];
            var line = new Color32(150, 205, 255, 255); var faint = new Color32(150, 205, 255, 110);
            for (int x = 0; x < W; x++)
            {
                // diamond edges: |x - 50| / 50 + |y - 25| / 25 = 1, about 1.4 px thick
                for (int y = 0; y < H; y++)
                {
                    float d = Mathf.Abs(x + 0.5f - 50f) / 50f + Mathf.Abs(y + 0.5f - 25f) / 25f;
                    if (d <= 1f && d >= 1f - 0.056f) px[y * W + x] = line;
                    else if (d < 0.94f && ((Mathf.Abs(x + 0.5f - 50f) < 0.6f && Mathf.Abs(y + 0.5f - 25f) < 5f) || (Mathf.Abs(y + 0.5f - 25f) < 0.5f && Mathf.Abs(x + 0.5f - 50f) < 10f))) px[y * W + x] = faint;
                }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Blueprint grid" };
            tex.SetPixels32(px); tex.Apply(false, true);
            return _gridSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
