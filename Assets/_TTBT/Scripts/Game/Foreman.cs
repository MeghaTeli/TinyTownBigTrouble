using System.Collections.Generic;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>The foreman builds in front of you (Docs/Design/SURVEY_PLAN_BUILD.md §5.6, W2).
    /// Each piece you place or remove becomes a job: he walks there on foot (TownWalk, through the town and the district)
    /// and does a short build action next to it. The rules have already changed; he only catches up, so the puzzle never waits.
    /// Jobs queue (oldest dropped past MaxQueue) and he hurries when several are waiting.
    /// Art: frames from TTBT > 7 (Actors/Foreman/{walking|idle|hammering}_{dir}_{ff}) when they exist,
    /// otherwise a stand-in figure drawn in code.</summary>
    public sealed class Foreman : MonoBehaviour
    {
        public BoardView Board;
        public string ActorName = "Foreman";
        [Tooltip("Cells per second.")] public float WalkSpeed = 2.4f;
        public float WorkSeconds = 0.9f;
        public int MaxQueue = 3;
        public float FramesPerSecond = 12f;
        /// <summary>True while travelling: the foreman rides in the van.</summary>
        [System.NonSerialized] public bool Hidden;
        /// <summary>A crew worker (W4): takes jobs from CrewDirector instead of following your placements. Set before the object is enabled.</summary>
        [System.NonSerialized] public bool IsWorker;
        /// <summary>Crew speed (1x, 2x, 4x). Workers walk and work this much faster.</summary>
        [System.NonSerialized] public float SpeedScale = 1f;
        /// <summary>The foreman who follows your placements (not a crew worker).</summary>
        public static Foreman Main { get; private set; }
        Color32 _vest = new Color32(236, 116, 34, 255);

        struct Job { public Cell Work; public float Seconds; public System.Action Done; }

        static readonly string[] Dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };   // same as ActorSpriteRenderer
        static readonly string[] WorkClips = { "hammering", "digging", "working", "work" };

        enum Mode { Idle, Walk, Work }
        GameSession S => GameSession.I;
        TownWalk _walk; TownData _walkFor; TownSite _site; string _levelId;
        Cell _at; List<Cell> _path; int _seg; float _segT; Mode _mode; float _modeT;
        readonly Queue<Job> _jobs = new Queue<Job>(); Cell _work; Job _job;
        int _facing = 4;   // S, towards the camera
        Transform _root; SpriteRenderer _body, _shadow, _tool;
        readonly Dictionary<string, Sprite[]> _frames = new Dictionary<string, Sprite[]>();
        static readonly Dictionary<uint, Sprite> _standIns = new Dictionary<uint, Sprite>(); static Sprite _shadowSprite, _toolSprite;

        /// <summary>Scenes built before W2 have no foreman: add one next to the board.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureInScene()
        {
            if (Main || FindFirstObjectByType<Foreman>()) return;
            var board = FindFirstObjectByType<BoardView>(); if (!board) return;
            var f = new GameObject("Foreman").AddComponent<Foreman>(); f.transform.SetParent(board.transform.parent, false); f.Board = board;
            if (GameSession.I && GameSession.I.Level != null) f.OnLoaded();
        }

        void OnEnable() { if (IsWorker) return; Main = this; if (S) { S.LevelLoaded += OnLoaded; S.Worked += OnWorked; } }
        void OnDisable() { if (IsWorker) return; if (Main == this) Main = null; if (S) { S.LevelLoaded -= OnLoaded; S.Worked -= OnWorked; } }

        /// <summary>Crew worker setup: stands at a town cell of this site, in a vest of its own colour.</summary>
        public void StartAsWorker(TownSite site, Cell at, Color32 vest)
        {
            var town = TownView.Data; _site = site; _vest = vest;
            _live = town != null && site != null; if (!_live) return;
            Make(); _root.gameObject.SetActive(true);
            _walk = new TownWalk(town, S.Levels) { ActiveSite = site, ActiveGrid = WalkGrid }; _walkFor = town;
            _at = at; _facing = 4; _jobs.Clear(); SetMode(Mode.Idle); Place(_at, _at, 0f);
        }

        /// <summary>Walk next to a town cell, work there for some seconds (at 1x), then call done.</summary>
        public void Assign(Cell work, float seconds, System.Action done) => _jobs.Enqueue(new Job { Work = work, Seconds = seconds, Done = done });

        public bool Free => _mode == Mode.Idle && _jobs.Count == 0;
        public Cell At => _at;

        // a bridge the crew hasn't finished can't be walked on yet
        GridModel WalkGrid => S.Building && S.BuiltGrid != null ? S.BuiltGrid : S.Grid;

        bool _live;
        bool Active => _live && _root && _walk != null && _site != null;

        void Make()
        {
            if (_root) return;
            _root = new GameObject("Figure").transform; _root.SetParent(transform, false);
            _shadow = Part("Shadow", ShadowSprite()); _shadow.color = new Color(0, 0, 0, 0.35f);
            _body = Part("Body", null);
            _tool = Part("Tool", ToolSprite()); _tool.transform.localPosition = new Vector3(0.09f, 0.2f, 0);
        }

        SpriteRenderer Part(string name, Sprite sp)
        {
            var go = new GameObject(name); go.transform.SetParent(_root, false);
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = sp; return sr;
        }

        void OnLoaded()
        {
            _frames.Clear();
            var town = TownView.Data; _site = S.Level != null ? TownView.SiteFor(S.Level.Id) : null;
            _live = town != null && _site != null && Application.isPlaying;
            if (!_live) { if (_root) _root.gameObject.SetActive(false); return; }
            Make(); _root.gameObject.SetActive(!Hidden);
            if (_walkFor != town) { _walk = new TownWalk(town, S.Levels); _walkFor = town; }
            _walk.ActiveSite = _site; _walk.ActiveGrid = S.Grid;
            _jobs.Clear();
            if (S.Level.Id != _levelId)
            {
                // a new district: he starts where the van will park (W2 part two drives him there)
                _levelId = S.Level.Id; _at = new Cell(_site.ParkRow, _site.ParkCol); _facing = 4;
                SetMode(Mode.Idle);
            }
            else if (_mode == Mode.Walk) { _at = _path[Mathf.Min(_seg + 1, _path.Count - 1)]; SetMode(Mode.Idle); }   // a reset: stop where he is
            else SetMode(Mode.Idle);
            Place(_at, _at, 0f);
        }

        void OnWorked(Cell c, bool removed)
        {
            if (!Active) return;
            _jobs.Enqueue(new Job { Work = new Cell(c.Row + _site.OriginRow, c.Col + _site.OriginCol), Seconds = WorkSeconds });
            while (_jobs.Count > MaxQueue) _jobs.Dequeue();   // too far behind: skip the oldest
        }

        void SetMode(Mode m) { _mode = m; _modeT = 0; }

        float Hurry => IsWorker ? SpeedScale : 1f + 0.6f * _jobs.Count;

        void Update()
        {
            if (!Active) return;
            if (_root.gameObject.activeSelf == Hidden) _root.gameObject.SetActive(!Hidden);
            if (Hidden) return;
            _walk.ActiveGrid = WalkGrid;   // a reset makes a new grid
            float dt = Time.deltaTime; _modeT += dt;
            switch (_mode)
            {
                case Mode.Idle:
                    if (_jobs.Count > 0) StartJob();
                    Place(_at, _at, 0f);
                    break;
                case Mode.Walk:
                    _segT += dt * WalkSpeed * Hurry;
                    while (_segT >= 1f)
                    {
                        _segT -= 1f; _seg++; _at = _path[_seg];
                        if (_seg >= _path.Count - 1) { Face(_at, _work); SetMode(Mode.Work); break; }
                    }
                    if (_mode == Mode.Walk) { Face(_path[_seg], _path[_seg + 1]); Place(_path[_seg], _path[_seg + 1], _segT); }
                    else Place(_at, _at, 0f);
                    break;
                case Mode.Work:
                    Place(_at, _at, 0f);
                    if (_modeT * Hurry >= _job.Seconds) { var done = _job.Done; SetMode(Mode.Idle); done?.Invoke(); }
                    break;
            }
            Animate();
        }

        void StartJob()
        {
            _job = _jobs.Dequeue(); _work = _job.Work;
            _path = _walk.RouteToWork(_at, _work);
            if (_path == null || _path.Count <= 1) { Face(_at, _work); SetMode(Mode.Work); return; }   // already there, or no way in: work from here
            _seg = 0; _segT = 0; SetMode(Mode.Walk);
        }

        /// <summary>8-way facing from a grid step. Grid north (row - 1) is the model's forward in the sprite renderer.</summary>
        void Face(Cell from, Cell to)
        {
            int dr = to.Row - from.Row, dc = to.Col - from.Col; if (dr == 0 && dc == 0) return;
            float a = Mathf.Atan2(dc, -dr) * Mathf.Rad2Deg;
            _facing = ((Mathf.RoundToInt(a / 45f) % 8) + 8) % 8;
        }

        int GroundAt(Cell t)
        {
            var h = _walk.Height(t); if (h.HasValue) return h.Value;
            var local = new Cell(t.Row - _site.OriginRow, t.Col - _site.OriginCol);
            if (_site.ContainsInner(t.Row, t.Col) && Board) return Board.VisualHeight(local);
            return _walkFor.GroundHeight(t.Row, t.Col);
        }

        /// <summary>Stands between two cells (k = 0..1), sorted as the nearer of the two so he never slips behind the ground ahead.</summary>
        void Place(Cell a, Cell b, float k)
        {
            var wa = Iso.CellToWorld(a.Row, a.Col, GroundAt(a)); var wb = Iso.CellToWorld(b.Row, b.Col, GroundAt(b));
            var p = Board ? Board.transform.TransformPoint(Vector3.Lerp(wa, wb, k)) : Vector3.Lerp(wa, wb, k);
            int order = Mathf.Max(Iso.Order(a.Row, a.Col, Layer.Actor), Iso.Order(b.Row, b.Col, Layer.Actor));
            _root.position = new Vector3(p.x, p.y, Iso.Depth(order));
            _shadow.transform.localPosition = new Vector3(0, 0, Iso.DepthStep * 0.5f);   // just behind the body
        }

        // ---- look ----

        Sprite[] Frames(string clip)
        {
            string key = clip + "_" + Dirs[_facing];
            if (_frames.TryGetValue(key, out var f)) return f;
            var list = new List<Sprite>();
            for (int i = 0; i < 64; i++) { var sp = TTBTAssets.I.TrySprite($"Actors/{ActorName}/{key}_{i:00}"); if (!sp) break; list.Add(sp); }
            return _frames[key] = list.ToArray();
        }

        Sprite[] ClipFrames()
        {
            if (_mode == Mode.Walk) return Frames("walking");
            if (_mode == Mode.Work) foreach (var c in WorkClips) { var f = Frames(c); if (f.Length > 0) return f; }
            return Frames("idle");
        }

        void Animate()
        {
            bool still = S.Save != null && S.Save.ReduceMotion;
            var frames = ClipFrames();
            var body = _body.transform;
            if (frames.Length > 0)
            {
                // real art: play the clip, nothing else moves
                _body.sprite = frames[(int)(_modeT * FramesPerSecond) % frames.Length]; _body.flipX = false;
                body.localPosition = Vector3.zero; body.localScale = Vector3.one; _tool.enabled = false;
                return;
            }
            // stand-in: one drawing, mirrored to face left or right, with a bob for walking and a hammer for work
            _body.sprite = StandIn(_vest);
            float screenX = _facing switch { 1 or 2 or 3 => 1f, 5 or 6 or 7 => -1f, _ => 0f };
            if (screenX != 0) _body.flipX = screenX < 0;
            float t = _modeT * Hurry; float lift = 0, squash = 1;
            if (!still && _mode == Mode.Walk) lift = Mathf.Abs(Mathf.Sin(t * Mathf.PI * 3.2f)) * 0.025f;
            if (!still && _mode == Mode.Work) squash = 1f - 0.06f * Mathf.Max(0, Mathf.Sin(t * Mathf.PI * 4f));
            if (!still && _mode == Mode.Idle) squash = 1f + 0.012f * Mathf.Sin(Time.time * 2f);
            body.localPosition = new Vector3(0, lift, 0); body.localScale = new Vector3(1, squash, 1);
            float side = _body.flipX ? -1f : 1f;
            _tool.enabled = _mode == Mode.Work; _tool.flipX = _body.flipX;
            _tool.transform.localPosition = new Vector3(0.085f * side, 0.2f * squash, -Iso.DepthStep * 0.5f);
            float swing = still ? -20f : Mathf.Lerp(40f, -70f, Mathf.Max(0, Mathf.Sin(t * Mathf.PI * 4f)));
            _tool.transform.localRotation = Quaternion.Euler(0, 0, swing * side);
        }

        // ---- stand-in art, drawn once in code ----

        const float StandInPPU = 120f;

        static Sprite StandIn(Color32 vest)
        {
            uint key = (uint)(vest.r << 16 | vest.g << 8 | vest.b);
            if (_standIns.TryGetValue(key, out var cached) && cached) return cached;
            const int W = 32, H = 58;
            var px = new Color32[W * H];
            Color32 boots = new Color32(58, 42, 32, 255), trousers = new Color32(52, 62, 84, 255),
                    stripe = new Color32(236, 232, 150, 255), sleeve = new Color32(70, 84, 112, 255), skin = new Color32(214, 160, 120, 255),
                    hat = new Color32(246, 196, 40, 255), hatShade = new Color32(206, 150, 22, 255);
            void Rect(int x0, int y0, int x1, int y1, Color32 c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) px[y * W + x] = c; }
            void Disc(float cx, float cy, float r, Color32 c, float minY = -1)
            {
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                        if (y >= minY && (x + 0.5f - cx) * (x + 0.5f - cx) + (y + 0.5f - cy) * (y + 0.5f - cy) <= r * r) px[y * W + x] = c;
            }
            Rect(10, 2, 14, 5, boots); Rect(18, 2, 22, 5, boots);
            Rect(10, 6, 14, 21, trousers); Rect(18, 6, 22, 21, trousers); Rect(10, 18, 22, 22, trousers);
            Rect(5, 24, 8, 37, sleeve); Rect(24, 24, 27, 37, sleeve); Rect(5, 22, 8, 23, skin); Rect(24, 22, 27, 23, skin);
            Rect(9, 22, 23, 39, vest); Rect(9, 28, 23, 30, stripe); Rect(15, 31, 17, 39, stripe);
            Rect(14, 40, 18, 41, skin);
            Disc(16, 46, 6.2f, skin);
            Disc(16, 48, 7.4f, hat, 48); Rect(7, 47, 25, 48, hatShade);
            // dark outline round the figure so it reads on any ground
            var outline = new Color32(30, 26, 24, 255); var copy = (Color32[])px.Clone();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    if (copy[y * W + x].a != 0) continue;
                    bool edge = false;
                    for (int d = 0; d < 4 && !edge; d++) { int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0); edge = nx >= 0 && ny >= 0 && nx < W && ny < H && copy[ny * W + nx].a != 0; }
                    if (edge) px[y * W + x] = outline;
                }
            return _standIns[key] = Make(px, W, H, new Vector2(0.5f, 2f / H), StandInPPU, "Worker stand-in");
        }

        static Sprite ShadowSprite()
        {
            if (_shadowSprite) return _shadowSprite;
            const int W = 32, H = 16; var px = new Color32[W * H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    float dx = (x + 0.5f) / W * 2 - 1, dy = (y + 0.5f) / H * 2 - 1, d = dx * dx + dy * dy;
                    px[y * W + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(1 - d) * 255));
                }
            return _shadowSprite = Make(px, W, H, new Vector2(0.5f, 0.5f), StandInPPU, "Foreman shadow");
        }

        static Sprite ToolSprite()
        {
            if (_toolSprite) return _toolSprite;
            const int W = 10, H = 18; var px = new Color32[W * H];
            Color32 handle = new Color32(120, 80, 44, 255), head = new Color32(120, 124, 132, 255), dark = new Color32(30, 26, 24, 255);
            for (int y = 0; y < 13; y++) { px[y * W + 4] = handle; px[y * W + 5] = handle; px[y * W + 3] = dark; px[y * W + 6] = dark; }
            for (int y = 12; y < 17; y++) for (int x = 0; x < W; x++) px[y * W + x] = (y == 12 || y == 16 || x == 0 || x == W - 1) ? dark : head;
            return _toolSprite = Make(px, W, H, new Vector2(0.5f, 0.05f), StandInPPU, "Foreman tool");
        }

        static Sprite Make(Color32[] px, int w, int h, Vector2 pivot, float ppu, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = name };
            tex.SetPixels32(px); tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), pivot, ppu); sp.name = name; return sp;
        }
    }
}
