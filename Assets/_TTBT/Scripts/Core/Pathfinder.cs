using System;
using System.Collections.Generic;

namespace TTBT.Core
{
    /// <summary>A* over a rectangle of cells with 4-way steps (Docs/Design/SURVEY_PLAN_BUILD.md §7).
    /// The caller says which steps are allowed and which cells count as arrived, so the same search serves
    /// walkers (any land within one level) and, later, vans (streets and built road).</summary>
    public static class Pathfinder
    {
        /// <summary>Shortest route from start to the nearest goal cell, start and goal included.
        /// Null when no goal can be reached; a one-cell route when start is already a goal.
        /// aim is where the goals are: the heuristic is the step count to it minus one, so goals next to aim stay exact.</summary>
        public static List<Cell> Find(int rows, int cols, Cell start, Cell aim, Func<Cell, bool> isGoal, Func<Cell, Cell, bool> canStep, int maxVisits = 20000)
        {
            bool Inside(Cell c) => c.Row >= 0 && c.Row < rows && c.Col >= 0 && c.Col < cols;
            if (!Inside(start)) return null;
            int Idx(Cell c) => c.Row * cols + c.Col;
            int H(Cell c) => Math.Max(0, Math.Abs(c.Row - aim.Row) + Math.Abs(c.Col - aim.Col) - 1);

            var g = new Dictionary<int, int>(); var from = new Dictionary<int, Cell>(); var closed = new HashSet<int>();
            var open = new Heap(); long seq = 0;
            g[Idx(start)] = 0; open.Push(H(start), seq++, start);
            int visits = 0;
            while (open.Count > 0)
            {
                var cur = open.Pop(); int ci = Idx(cur);
                if (!closed.Add(ci)) continue;
                if (isGoal(cur)) return Trace(cur);
                if (++visits > maxVisits) return null;
                for (int d = 0; d < 4; d++)
                {
                    var n = cur.Step(d); if (!Inside(n)) continue;
                    int ni = Idx(n); if (closed.Contains(ni) || !canStep(cur, n)) continue;
                    int ng = g[ci] + 1;
                    if (g.TryGetValue(ni, out var old) && old <= ng) continue;
                    g[ni] = ng; from[ni] = cur; open.Push(ng + H(n), seq++, n);
                }
            }
            return null;

            List<Cell> Trace(Cell end)
            {
                var path = new List<Cell> { end };
                while (from.TryGetValue(Idx(path[path.Count - 1]), out var p)) path.Add(p);
                path.Reverse(); return path;
            }
        }

        /// <summary>Binary min-heap on (f, insertion order), so ties resolve the same way every run.</summary>
        sealed class Heap
        {
            readonly List<(int f, long s, Cell c)> _a = new List<(int, long, Cell)>();
            public int Count => _a.Count;
            static bool Less((int f, long s, Cell c) x, (int f, long s, Cell c) y) => x.f < y.f || (x.f == y.f && x.s < y.s);
            public void Push(int f, long s, Cell c)
            {
                _a.Add((f, s, c)); int i = _a.Count - 1;
                while (i > 0) { int p = (i - 1) / 2; if (!Less(_a[i], _a[p])) break; (_a[i], _a[p]) = (_a[p], _a[i]); i = p; }
            }
            public Cell Pop()
            {
                var top = _a[0].c; int last = _a.Count - 1; _a[0] = _a[last]; _a.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < _a.Count && Less(_a[l], _a[m])) m = l;
                    if (r < _a.Count && Less(_a[r], _a[m])) m = r;
                    if (m == i) break; (_a[i], _a[m]) = (_a[m], _a[i]); i = m;
                }
                return top;
            }
        }
    }

    /// <summary>Where people on foot can go in the town (Docs/Design/SURVEY_PLAN_BUILD.md §5.6).
    /// Grass, streets and debris in the filler; land inside districts; a river cell only where the active district
    /// has a bridge. Houses, shops, the depot, crates, rock and district buildings block. One step may climb or drop one level.
    /// Coordinates are town cells.</summary>
    public sealed class TownWalk
    {
        readonly TownData _town; readonly Dictionary<string, LevelData> _levels = new Dictionary<string, LevelData>();
        public TownSite ActiveSite; public GridModel ActiveGrid;

        public TownWalk(TownData town, IEnumerable<LevelData> levels) { _town = town; foreach (var l in levels) _levels[l.Id] = l; }

        public int Rows => _town.Height;
        public int Cols => _town.Width;

        /// <summary>Ground height a walker stands at, or null when the cell can't be walked on.</summary>
        public int? Height(Cell t)
        {
            if (!_town.Inside(t.Row, t.Col)) return null;
            var s = _town.SiteAt(t.Row, t.Col);
            if (s != null && _levels.TryGetValue(s.Id, out var lv))
            {
                var c = new Cell(t.Row - s.OriginRow, t.Col - s.OriginCol);
                switch (lv.Kind(c))
                {
                    case CellKind.Land: return lv.HeightOf(c);
                    case CellKind.River: return s == ActiveSite && ActiveGrid != null && ActiveGrid.Get(c).Road == RoadKind.Bridge ? 0 : (int?)null;
                    default: return null;
                }
            }
            switch (_town.Tile(t.Row, t.Col))
            {
                case TownTile.Grass: case TownTile.Street: case TownTile.Debris: return _town.GroundHeight(t.Row, t.Col);
                default: return null;
            }
        }

        public bool CanStep(Cell a, Cell b)
        {
            var ha = Height(a); var hb = Height(b);
            return ha.HasValue && hb.HasValue && Math.Abs(ha.Value - hb.Value) <= 1;
        }

        /// <summary>A walk from 'from' to a cell next to 'work', so the walker faces the piece it builds.
        /// Falls back to standing on 'work' itself when no neighbour can be reached. Null when neither works.</summary>
        public List<Cell> RouteToWork(Cell from, Cell work)
        {
            bool Next(Cell c) => Math.Abs(c.Row - work.Row) + Math.Abs(c.Col - work.Col) == 1 && Height(c).HasValue;
            // a walker left standing on a cell that just stopped being walkable (an undone bridge) may still step off it
            bool Step(Cell a, Cell b) => a.Equals(from) && !Height(from).HasValue ? Height(b).HasValue : CanStep(a, b);
            var p = Pathfinder.Find(Rows, Cols, from, work, Next, Step);
            if (p != null) return p;
            return Height(work).HasValue ? Pathfinder.Find(Rows, Cols, from, work, c => c.Equals(work), Step) : null;
        }
    }
    /// <summary>Where vans and trucks can drive (Docs/Design/SURVEY_PLAN_BUILD.md §5.1): town streets and the depot,
    /// plus every road, ramp and bridge built in the active district. Built road uses the puzzle's own height rule
    /// (same level, or one level with a ramp on the lower cell, as in Simulation), so a repaired district opens new routes.
    /// Coordinates are town cells.</summary>
    public sealed class TownDrive
    {
        readonly TownData _town; readonly Dictionary<string, LevelData> _levels = new Dictionary<string, LevelData>();
        public TownSite ActiveSite; public GridModel ActiveGrid;

        public TownDrive(TownData town, IEnumerable<LevelData> levels) { _town = town; foreach (var l in levels) _levels[l.Id] = l; }

        public int Rows => _town.Height;
        public int Cols => _town.Width;

        RoadKind BuiltRoad(Cell t, out int height)
        {
            height = 0;
            if (ActiveSite == null || ActiveGrid == null || !ActiveSite.ContainsInner(t.Row, t.Col) || !_levels.TryGetValue(ActiveSite.Id, out var lv)) return RoadKind.None;
            var c = new Cell(t.Row - ActiveSite.OriginRow, t.Col - ActiveSite.OriginCol);
            height = lv.HeightOf(c); return ActiveGrid.Get(c).Road;
        }

        /// <summary>Road height at a cell, or null when a van can't be there.</summary>
        public int? Height(Cell t)
        {
            if (!_town.Inside(t.Row, t.Col)) return null;
            if (_town.SiteAt(t.Row, t.Col) != null) return BuiltRoad(t, out var h) != RoadKind.None ? h : (int?)null;
            var tile = _town.Tile(t.Row, t.Col);
            return tile == TownTile.Street || tile == TownTile.Depot ? _town.GroundHeight(t.Row, t.Col) : (int?)null;
        }

        public bool CanStep(Cell a, Cell b)
        {
            var ha = Height(a); var hb = Height(b);
            if (!ha.HasValue || !hb.HasValue) return false;
            if (ha == hb) return true;
            if (Math.Abs(ha.Value - hb.Value) != 1) return false;
            var lo = ha < hb ? a : b;
            return BuiltRoad(lo, out _) == RoadKind.Ramp;
        }

        /// <summary>Shortest drive, or null. A van left on road that was just removed may still drive off it.</summary>
        public List<Cell> Route(Cell from, Cell to)
        {
            bool Step(Cell a, Cell b) => a.Equals(from) && !Height(from).HasValue ? Height(b).HasValue : CanStep(a, b);
            return Height(to).HasValue ? Pathfinder.Find(Rows, Cols, from, to, c => c.Equals(to), Step) : null;
        }
    }
}
