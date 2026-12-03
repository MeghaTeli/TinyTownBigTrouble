using System.Collections.Generic;
using System.Linq;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Runs a build (Docs/Design/SURVEY_PLAN_BUILD.md §5.3, W4). Pressing Build sends a truck with a crew of two
    /// from the depot along the streets. It stops next to the van at the district's park, and the workers take the
    /// BuildPlanner jobs in order: roads first, then water from the reservoir out, then power from the generator out.
    /// Each finished job becomes real in GameSession.BuiltGrid, so water and power visibly follow the workers.
    /// When the last piece is done the district is repaired, the workers climb back in and the truck drives home.
    /// Speed 1x / 2x / 4x and Skip come from the HUD; Reduce motion skips at once.</summary>
    public sealed class CrewDirector : MonoBehaviour
    {
        public static CrewDirector I { get; private set; }
        public BoardView Board; public CameraRig Rig;
        [Tooltip("Truck speed in cells per second at 1x.")] public float TruckSpeed = 3.2f;

        public enum Phase { None, Driving, Working, Returning }
        public Phase Current { get; private set; }
        public float Speed { get; private set; } = 1f;
        public int Done { get; private set; }
        public int Total => _jobs?.Count ?? 0;
        public float Progress => Total == 0 ? 1f : _secondsDone / Mathf.Max(0.01f, _secondsTotal);
        public string Stage => Current switch
        {
            Phase.Driving => "The crew is on the way",
            Phase.Working => $"Building: {Done} of {Total} pieces",
            _ => ""
        };

        GameSession S => GameSession.I;
        static readonly Color32[] Vests = { new Color32(236, 196, 40, 255), new Color32(120, 190, 90, 255) };
        List<BuildJob> _jobs; int _next; float _secondsDone, _secondsTotal;
        TownSite _site; TownData _town; TownDrive _drive;
        Transform _truck; SpriteRenderer _truckSr; List<Cell> _route; int _seg; float _segT; int _facing = 2;
        readonly List<Foreman> _workers = new List<Foreman>(); int _aboard;

        void OnEnable() { I = this; if (S) { S.BuildStarted += Begin; S.LevelLoaded += Cleanup; } }
        void OnDisable() { if (S) { S.BuildStarted -= Begin; S.LevelLoaded -= Cleanup; } if (I == this) I = null; }

        /// <summary>Scenes built before W4 have no crew: add one next to the board.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureInScene()
        {
            if (FindFirstObjectByType<CrewDirector>()) return;
            var board = FindFirstObjectByType<BoardView>(); if (!board) return;
            var c = new GameObject("Crew").AddComponent<CrewDirector>(); c.transform.SetParent(board.transform.parent, false);
            c.Board = board; c.Rig = FindFirstObjectByType<CameraRig>();
        }

        void Begin()
        {
            Cleanup();
            _town = TownView.Data; _site = S.Level != null ? TownView.SiteFor(S.Level.Id) : null;
            if (_town == null || _site == null || (S.Save != null && S.Save.ReduceMotion)) { S.FinishBuild(); return; }
            var park = new Cell(_site.ParkRow, _site.ParkCol);
            var entry = BuildPlanner.EntryFrom(S.Level, new Cell(park.Row - _site.OriginRow, park.Col - _site.OriginCol));
            _jobs = BuildPlanner.Plan(S.Grid, S.Sim, entry); _next = 0; Done = 0;
            _secondsDone = 0; _secondsTotal = _jobs.Sum(j => j.Seconds);
            if (_jobs.Count == 0) { S.FinishBuild(); return; }
            SetSpeed(1f);

            _drive = new TownDrive(_town, S.Levels) { ActiveSite = _site, ActiveGrid = S.BuiltGrid };
            var depot = new Cell(_town.DepotRow, _town.DepotCol);
            _route = _drive.Route(depot, park);
            // stop one cell short of the park, next to the van
            if (_route != null && _route.Count > 2) _route.RemoveAt(_route.Count - 1);
            MakeTruck();
            if (_route == null || _route.Count < 2) { PlaceTruck(park, park, 0); Arrive(park); return; }
            _seg = 0; _segT = 0; Current = Phase.Driving; PlaceTruck(_route[0], _route[0], 0);
            if (Rig) Rig.FollowTarget(_truck);
        }

        public void SetSpeed(float s)
        {
            Speed = s;
            foreach (var w in _workers) if (w) w.SpeedScale = s;
        }

        /// <summary>Finishes everything now: every remaining piece is built, the crew goes home.</summary>
        public void Skip()
        {
            if (Current == Phase.None || Current == Phase.Returning) return;
            Cleanup();
            if (Rig) Rig.Fit();
            if (S.Building) S.FinishBuild();
        }

        void Update()
        {
            if (Current == Phase.None) return;
            if (Current == Phase.Driving || Current == Phase.Returning && _aboard >= _workers.Count) DriveTruck();
            if (Current == Phase.Working)
                foreach (var w in _workers)
                {
                    if (!w || !w.Free || _next >= _jobs.Count) continue;
                    var job = _jobs[_next++];
                    w.Assign(new Cell(job.Cell.Row + _site.OriginRow, job.Cell.Col + _site.OriginCol), job.Seconds, () => OnJobDone(job));
                }
        }

        void OnJobDone(BuildJob job)
        {
            if (Current != Phase.Working) return;
            Done++; _secondsDone += job.Seconds;
            S.BuildPiece(job);
            if (Done >= _jobs.Count) Finish();
        }

        void Finish()
        {
            S.FinishBuild();
            // the workers climb back in, then the truck drives home
            Current = Phase.Returning; _aboard = 0;
            var truckCell = _route != null && _route.Count > 0 ? _route[_route.Count - 1] : new Cell(_site.ParkRow, _site.ParkCol);
            foreach (var w in _workers.ToList())
            {
                var worker = w;
                worker.Assign(truckCell, 0f, () => { _aboard++; if (worker) Destroy(worker.gameObject); });
            }
            if (_drive != null && _route != null && _route.Count > 1)
            {
                _drive.ActiveGrid = S.Grid;
                var back = _drive.Route(truckCell, new Cell(_town.DepotRow, _town.DepotCol));
                _route = back; _seg = 0; _segT = 0;
            }
            else _route = null;
        }

        void DriveTruck()
        {
            if (!_truck) return;
            if (_route == null || _route.Count < 2) { if (Current == Phase.Returning) Cleanup(); return; }
            _segT += Time.deltaTime * TruckSpeed * Speed;
            while (_segT >= 1f)
            {
                _segT -= 1f; _seg++;
                if (_seg >= _route.Count - 1)
                {
                    var end = _route[_route.Count - 1]; PlaceTruck(end, end, 0);
                    if (Current == Phase.Driving) Arrive(end); else Cleanup();
                    return;
                }
            }
            var a = _route[_seg]; var b = _route[_seg + 1];
            int dr = b.Row - a.Row, dc = b.Col - a.Col; _facing = dr < 0 ? 0 : dc > 0 ? 1 : dr > 0 ? 2 : 3;
            PlaceTruck(a, b, _segT);
        }

        void Arrive(Cell at)
        {
            Current = Phase.Working;
            if (Rig) { Rig.FollowTarget(null); Rig.Fit(); }
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject($"Worker {i + 1}"); go.SetActive(false); go.transform.SetParent(transform, false);
                var w = go.AddComponent<Foreman>(); w.IsWorker = true; w.Board = Board; w.SpeedScale = Speed;
                go.SetActive(true);
                w.StartAsWorker(_site, at, Vests[i]);
                _workers.Add(w);
            }
        }

        void Cleanup()
        {
            foreach (var w in _workers) if (w) Destroy(w.gameObject);
            _workers.Clear();
            if (_truck) Destroy(_truck.gameObject);
            _truck = null; Current = Phase.None;
            if (Rig) Rig.FollowTarget(null);
        }

        // ---- the truck ----

        void MakeTruck()
        {
            _truck = new GameObject("Crew truck").transform; _truck.SetParent(transform, false);
            _truckSr = new GameObject("Body").AddComponent<SpriteRenderer>(); _truckSr.transform.SetParent(_truck, false);
        }

        int GroundAt(Cell t) => _drive.Height(t) ?? _town.GroundHeight(t.Row, t.Col);

        void PlaceTruck(Cell a, Cell b, float k)
        {
            var wa = Iso.CellToWorld(a.Row, a.Col, GroundAt(a)); var wb = Iso.CellToWorld(b.Row, b.Col, GroundAt(b));
            var p = Board ? Board.transform.TransformPoint(Vector3.Lerp(wa, wb, k)) : Vector3.Lerp(wa, wb, k);
            int order = Mathf.Max(Iso.Order(a.Row, a.Col, Layer.Actor), Iso.Order(b.Row, b.Col, Layer.Actor));
            _truck.position = new Vector3(p.x, p.y, Iso.Depth(order));
            _truckSr.sprite = Van.BoxSprite(_facing, truck: true);
        }
    }
}
