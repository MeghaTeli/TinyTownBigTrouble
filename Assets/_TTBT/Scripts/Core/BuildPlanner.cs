using System;
using System.Collections.Generic;
using System.Linq;

namespace TTBT.Core
{
    /// <summary>How long each piece takes the crew at 1x speed (Docs/Design/SURVEY_PLAN_BUILD.md §5.3).
    /// The one place to tune build times.</summary>
    public static class BuildTimes
    {
        public static float Road = 2.0f, Ramp = 3.0f, Bridge = 5.0f, Pipe = 1.5f, Pump = 4.0f, Cable = 1.0f, Culvert = 1.0f;

        public static float Of(Piece p) => p switch
        {
            Piece.Road => Road, Piece.Ramp => Ramp, Piece.Bridge => Bridge,
            Piece.Pipe => Pipe, Piece.Pump => Pump, Piece.Cable => Cable, Piece.Culvert => Culvert, _ => 1f
        };
    }

    /// <summary>One thing the crew builds: one layer of one cell. After is the cell's state once this job is done,
    /// so a partly built district is exactly the jobs done so far.</summary>
    public sealed class BuildJob
    {
        public Cell Cell; public Piece Piece; public bool WithCulvert; public float Seconds; public CellState After;
        public override string ToString() => $"{Piece}{(WithCulvert ? "+culvert" : "")} at {Cell}";
    }

    /// <summary>Turns a plan into the crew's job list, in the order that tells the story (§5.3):
    /// 1. road, ramps and bridges, spreading out from the road cell nearest the truck;
    /// 2. pipes and pumps in the order water reaches them (FlowFrom), dry ones after;
    /// 3. cables in the order power reaches them (LiveFrom), dead ones after.
    /// A culvert belongs to the utility job that completes its shared cell. Pure and deterministic.</summary>
    public static class BuildPlanner
    {
        public static List<BuildJob> Plan(GridModel plan, SimResult sim, Cell entry)
        {
            var jobs = new List<BuildJob>();
            var cells = plan.Occupied.ToDictionary(kv => kv.Key, kv => kv.Value);
            int Dist(Cell c) => Math.Abs(c.Row - entry.Row) + Math.Abs(c.Col - entry.Col);

            // 1. roads: breadth-first through touching road cells, from the one nearest the entry; then the next group
            var roads = new HashSet<Cell>(cells.Where(kv => kv.Value.Road != RoadKind.None).Select(kv => kv.Key));
            var seen = new HashSet<Cell>();
            while (seen.Count < roads.Count)
            {
                var start = roads.Where(c => !seen.Contains(c)).OrderBy(Dist).ThenBy(c => c.Row).ThenBy(c => c.Col).First();
                var q = new Queue<Cell>(); q.Enqueue(start); seen.Add(start);
                while (q.Count > 0)
                {
                    var c = q.Dequeue(); var st = cells[c];
                    jobs.Add(new BuildJob { Cell = c, Piece = Pieces.FromRoad(st.Road), Seconds = BuildTimes.Of(Pieces.FromRoad(st.Road)), After = new CellState(st.Road, Utility.None) });
                    for (int d = 0; d < 4; d++) { var n = c.Step(d); if (roads.Contains(n) && seen.Add(n)) q.Enqueue(n); }
                }
            }

            // 2 and 3. utilities in network order
            void Utilities(Func<Utility, bool> kind, Dictionary<Cell, Cell?> from)
            {
                var mine = cells.Where(kv => kind(kv.Value.Util)).Select(kv => kv.Key).ToList();
                int Depth(Cell c) { int d = 0; var k = c; while (from.TryGetValue(k, out var p) && p.HasValue && d < 10000) { k = p.Value; d++; } return d; }
                var ordered = mine.Where(from.ContainsKey).OrderBy(Depth).ThenBy(c => c.Row).ThenBy(c => c.Col)
                    .Concat(mine.Where(c => !from.ContainsKey(c)).OrderBy(Dist).ThenBy(c => c.Row).ThenBy(c => c.Col));
                foreach (var c in ordered)
                {
                    var st = cells[c]; var p = Pieces.FromUtil(st.Util);
                    jobs.Add(new BuildJob { Cell = c, Piece = p, WithCulvert = st.HasCulvert, Seconds = BuildTimes.Of(p) + (st.HasCulvert ? BuildTimes.Culvert : 0), After = st });
                }
            }
            Utilities(u => u == Utility.Pipe || u == Utility.Pump, sim.FlowFrom);
            Utilities(u => u == Utility.Cable, sim.LiveFrom);
            return jobs;
        }

        /// <summary>Where the crew starts: a point outside the district (the truck's park cell, in district coordinates)
        /// clamped onto the district's inner cells.</summary>
        public static Cell EntryFrom(LevelData lv, Cell outside)
        {
            int r = Math.Max(1, Math.Min(lv.Height - 2, outside.Row)), c = Math.Max(1, Math.Min(lv.Width - 2, outside.Col));
            return new Cell(r, c);
        }
    }
}
