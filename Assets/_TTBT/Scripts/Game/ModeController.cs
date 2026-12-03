using System.Collections.Generic;
using System.Linq;
using TTBT.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TTBT.Game
{
    /// <summary>Travel, Survey and Plan (Docs/Design/SURVEY_PLAN_BUILD.md §5; W2 part two and W3).
    /// Survey: on arriving at a district the camera settles on it, the town around dims and the blueprint grid fades in
    /// (about 1.4 s, any key or click skips it). Plan: the puzzle, with planned pieces as blueprints, until Build.
    /// Esc or "‹ Van" in Plan steps back into the van: Travel. In Travel, click a street to drive there
    /// (click a district to drive to its park), and Shift drives faster. Arriving at a district's park cell starts planning there.
    /// Site markers (a cone and a pulsing ring at each park) show in Travel: orange = to fix, green = repaired, grey = locked.
    /// Esc in Travel opens the district list. Districts that aren't in the town keep the old flow.</summary>
    public sealed class ModeController : MonoBehaviour
    {
        public enum Mode { Plan, Travel, Survey }
        public static ModeController I { get; private set; }
        public static bool Travelling => I && I.Current == Mode.Travel;
        /// <summary>True when puzzle input is off: in the van or while surveying.</summary>
        public static bool BlocksPlanning => I && I.Current != Mode.Plan;
        public float SurveySeconds = 1.4f;

        public CameraRig Rig; public HudView Hud; public PlacementController Placement; public Van Van; public Foreman Foreman; public BoardView Board; public Camera Cam;
        public Mode Current { get; private set; } = Mode.Plan;

        GameSession S => GameSession.I;
        Transform _markers; TownData _markersFor; readonly List<(TownSite site, SpriteRenderer cone, SpriteRenderer ring)> _marks = new List<(TownSite, SpriteRenderer, SpriteRenderer)>();
        static Sprite _coneSprite; int _modeFrame = -1; float _surveyUntil; TownView _town;

        void OnEnable() { I = this; if (S) S.LevelLoaded += OnLoaded; }
        void OnDisable() { if (S) S.LevelLoaded -= OnLoaded; if (Van) Van.Arrived -= OnArrived; if (I == this) I = null; }

        /// <summary>Scenes built before W2 part two have no van or mode controller: add them next to the board.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureInScene()
        {
            if (FindFirstObjectByType<ModeController>()) return;
            var board = FindFirstObjectByType<BoardView>(); if (!board) return;
            var parent = board.transform.parent;
            var van = FindFirstObjectByType<Van>();
            if (!van) { van = new GameObject("Van").AddComponent<Van>(); van.transform.SetParent(parent, false); van.Board = board; }
            var mc = new GameObject("Modes").AddComponent<ModeController>(); mc.transform.SetParent(parent, false);
            mc.Board = board; mc.Van = van; mc.Rig = FindFirstObjectByType<CameraRig>(); mc.Hud = FindFirstObjectByType<HudView>();
            mc.Placement = FindFirstObjectByType<PlacementController>(); mc.Cam = mc.Rig ? mc.Rig.Cam : Camera.main;
            if (GameSession.I && GameSession.I.Level != null) { van.OnLoaded(); mc.OnLoaded(); }
        }

        void Start() { if (Van) { Van.Arrived -= OnArrived; Van.Arrived += OnArrived; } }

        bool SiteHere => Application.isPlaying && S.Level != null && TownView.SiteFor(S.Level.Id) != null;
        bool InTown => SiteHere && Van && Van.Drive != null;
        bool Focused => Placement && Placement.InputEnabled && !(Hud && Hud.ModalOpen);   // no menu screen or modal open

        void OnLoaded() { BuildMarkers(); if (SiteHere) ToSurvey(); else ToPlan(); }

        /// <summary>Step out at the district: the camera settles, the town dims, the grid fades in. Then Plan.</summary>
        public void ToSurvey()
        {
            Current = Mode.Survey; _modeFrame = Time.frameCount;
            bool still = S.Save != null && S.Save.ReduceMotion;
            _surveyUntil = Time.time + (still ? 0f : SurveySeconds);
            if (Van) Van.Stop();
            if (Rig) { Rig.FollowTarget(null); if (Application.isPlaying) Rig.Fit(); }
        }

        /// <summary>"Plan here" in the van: works when parked at a district's park cell.</summary>
        public void PlanHere() { if (Current == Mode.Travel && !Van.Moving) OnArrived(Van.At); }

        bool ParkedAtSite => Van && !Van.Moving && Van.Drive != null && TownView.Data != null && TownView.Data.Sites.Any(s => s.ParkRow == Van.At.Row && s.ParkCol == Van.At.Col);

        public bool CanTravel => InTown && Focused && !S.Building;   // the foreman stays while his crew works

        public void ToTravel()
        {
            if (!CanTravel) return;
            Current = Mode.Travel; _modeFrame = Time.frameCount;
            if (Rig) Rig.FollowTarget(Van.Figure);
            if (Hud) Hud.Toast("In the van. Click a street to drive, or a district to go to it. Shift: faster. Esc: district list.");
        }

        public void ToPlan()
        {
            bool fromSurvey = Current == Mode.Survey;
            Current = Mode.Plan; _modeFrame = Time.frameCount;
            if (Van) Van.Stop();
            if (Rig && !fromSurvey) { Rig.FollowTarget(null); if (Application.isPlaying) Rig.Fit(); }   // Survey already framed it
        }

        /// <summary>What each mode looks like: dimmed town, blueprint grid and pieces, foreman in or out of the van, HUD panels.</summary>
        void ApplyLook()
        {
            if (!_town) _town = FindFirstObjectByType<TownView>();
            bool town = SiteHere, planning = town && (Current == Mode.Survey || Current == Mode.Plan) && !S.Built;
            if (_town) _town.Dim = planning ? 1f : 0f;
            if (Board) { Board.ShowGrid = planning; Board.Blueprint = town && S.DeferSolve && !S.Built; }
            if (Foreman) Foreman.Hidden = Current == Mode.Travel;
            if (Hud) Hud.SetMode(Current, InTown, ParkedAtSite, S.Building);
        }

        void Update()
        {
            if (!Foreman) Foreman = TTBT.Game.Foreman.Main;
            if (S == null || S.Level == null) return;
            ApplyLook();
            UpdateMarkers();
            if (Current == Mode.Survey)
            {
                var k = Keyboard.current; var m = Mouse.current;
                bool skip = Time.frameCount != _modeFrame && ((k != null && k.anyKey.wasPressedThisFrame) || (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame)));
                if (Time.time >= _surveyUntil || skip) ToPlan();
                return;
            }
            if (Current != Mode.Travel) return;
            if (!InTown) { ToPlan(); return; }
            if (!Focused || Time.frameCount == _modeFrame) return;   // the key that switched modes is not read twice
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { if (Van.Moving) Van.Stop(); Hud.Menus.ShowSelect(); return; }
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && !Van.Moving) { OnArrived(Van.At); return; }
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current && EventSystem.current.IsPointerOverGameObject()) return;
            Vector2 w = Cam.ScreenToWorldPoint(mouse.position.ReadValue());
            if (!PickTownCell(w, out var cell)) return;
            if (!Destination(cell, out var dest)) { Hud.Toast("The van drives on streets. Click a street or a district."); return; }
            if (!Van.DriveTo(dest)) Hud.Toast("No street leads there yet.");
        }

        /// <summary>The town cell under a world point, trying each ground height from the top.</summary>
        bool PickTownCell(Vector2 w, out Cell cell)
        {
            var town = TownView.Data; cell = default; if (town == null) return false;
            if (Board) w -= (Vector2)Board.transform.position;
            for (int h = 3; h >= 0; h--)
            {
                float y = w.y - h * Iso.Step;
                int c = Mathf.RoundToInt(w.x - 2 * y), r = Mathf.RoundToInt(-2 * y - w.x);
                if (!town.Inside(r, c)) continue;
                var t = new Cell(r, c);
                int ground = Van.Drive.Height(t) ?? town.GroundHeight(r, c);
                var s = town.SiteAt(r, c);
                if (s != null && S.Levels.FirstOrDefault(l => l.Id == s.Id) is LevelData lv) ground = lv.HeightOf(new Cell(r - s.OriginRow, c - s.OriginCol));
                if (ground == h || h == 0) { cell = t; return true; }
            }
            return false;
        }

        /// <summary>Where a click sends the van: the street itself, a district's park, or the nearest street within two cells.</summary>
        bool Destination(Cell clicked, out Cell dest)
        {
            var town = TownView.Data; dest = clicked;
            if (Van.Drive.Height(clicked).HasValue) return true;
            var site = town.Sites.FirstOrDefault(s => s.Rows > 0 && clicked.Row >= s.OriginRow && clicked.Row < s.OriginRow + s.Rows && clicked.Col >= s.OriginCol && clicked.Col < s.OriginCol + s.Cols);
            if (site != null) { dest = new Cell(site.ParkRow, site.ParkCol); return true; }
            for (int d = 1; d <= 2; d++)
                for (int dr = -d; dr <= d; dr++)
                    foreach (int dc in new[] { d - System.Math.Abs(dr), -(d - System.Math.Abs(dr)) })
                    {
                        var n = new Cell(clicked.Row + dr, clicked.Col + dc);
                        if (Van.Drive.Height(n).HasValue) { dest = n; return true; }
                    }
            return false;
        }

        void OnArrived(Cell at)
        {
            if (Current != Mode.Travel) return;
            var site = TownView.Data?.Sites.FirstOrDefault(s => s.ParkRow == at.Row && s.ParkCol == at.Col);
            if (site == null) return;
            if (site.Id == S.Level.Id) { ToSurvey(); return; }
            var lv = S.Levels.FirstOrDefault(l => l.Id == site.Id);
            if (lv == null) return;
            if (!S.Save.IsUnlocked(lv)) { Hud.Toast($"{lv.Id} is still locked. Finish the districts before it first."); return; }
            Van.KeepPositionOnLoad = true;
            S.Load(lv);   // LevelLoaded starts Survey, framed on the new district
        }

        // ---- site markers ----

        void BuildMarkers()
        {
            var town = TownView.Data;
            if (town == null || !Application.isPlaying) { if (_markers) _markers.gameObject.SetActive(false); return; }
            if (_markers && _markersFor == town) return;
            if (_markers) Destroy(_markers.gameObject);
            _markers = new GameObject("Site markers").transform; _markers.SetParent(transform, false); _markersFor = town; _marks.Clear();
            foreach (var s in town.Sites)
            {
                if (s.Rows == 0) continue;
                var ring = Marker(s, "Ring", TTBTAssets.I.TrySprite("Overlays/hover"), s.ParkRow, s.ParkCol, Layer.Ghost);
                // the cone stands on the cell between the park and the district
                var cone = Marker(s, "Cone", Cone(), s.ParkRow - 1, s.ParkCol, Layer.Actor);
                _marks.Add((s, cone, ring));
            }
        }

        SpriteRenderer Marker(TownSite s, string name, Sprite sp, int r, int c, int layer)
        {
            var go = new GameObject($"{s.Id} {name}"); go.transform.SetParent(_markers, false);
            var p = Iso.CellToWorld(r, c, TownView.Data.GroundHeight(r, c)); if (Board) p = Board.transform.TransformPoint(p);
            go.transform.position = new Vector3(p.x, p.y, Iso.Depth(Iso.Order(r, c, layer)));
            var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = sp; return sr;
        }

        void UpdateMarkers()
        {
            if (!_markers) return;
            bool show = Current == Mode.Travel && InTown;
            _markers.gameObject.SetActive(show);
            if (!show) return;
            bool still = S.Save != null && S.Save.ReduceMotion;
            float pulse = still ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            foreach (var (site, cone, ring) in _marks)
            {
                var lv = S.Levels.FirstOrDefault(l => l.Id == site.Id); if (lv == null) continue;
                bool solved = S.Save.Solved.ContainsKey(site.Id), locked = !S.Save.IsUnlocked(lv);
                var col = locked ? new Color(0.6f, 0.62f, 0.66f) : solved ? new Color(0.45f, 0.85f, 0.5f) : new Color(1f, 0.6f, 0.2f);
                cone.color = locked ? new Color(0.7f, 0.7f, 0.72f) : Color.white;
                if (ring) { ring.color = new Color(col.r, col.g, col.b, locked ? 0.35f : 0.35f + 0.45f * pulse); ring.transform.localScale = Vector3.one * (solved || locked ? 1f : 1f + 0.08f * pulse); }
            }
        }

        static Sprite Cone()
        {
            if (_coneSprite) return _coneSprite;
            const int W = 20, H = 28; var px = new Color32[W * H];
            Color32 orange = new Color32(240, 110, 30, 255), white = new Color32(245, 245, 240, 255), base_ = new Color32(60, 56, 52, 255), ink = new Color32(30, 26, 24, 255);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float cx = x + 0.5f - W / 2f;
                    if (y < 4) { if (Mathf.Abs(cx) <= 8.5f) px[y * W + x] = base_; continue; }
                    float half = Mathf.Lerp(6.5f, 1.2f, (y - 4) / (float)(H - 6));
                    if (y < H - 2 && Mathf.Abs(cx) <= half) px[y * W + x] = (y >= 11 && y <= 14) || (y >= 19 && y <= 21) ? white : orange;
                }
            var copy = (Color32[])px.Clone();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (copy[y * W + x].a == 0)
                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                            if (nx >= 0 && ny >= 0 && nx < W && ny < H && copy[ny * W + nx].a != 0) { px[y * W + x] = ink; break; }
                        }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "Cone" };
            tex.SetPixels32(px); tex.Apply(false, true);
            return _coneSprite = UnityEngine.Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 2f / H), 110f);
        }
    }
}
