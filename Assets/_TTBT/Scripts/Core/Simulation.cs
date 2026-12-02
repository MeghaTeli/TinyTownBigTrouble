using System.Collections.Generic;
using System.Linq;

namespace TTBT.Core
{
    public sealed class FrontierEntry
    {
        public Cell At, Next; public bool FromReservoir; public FrontierReason Why; public int Rise;
    }

    public sealed class DemandReport
    {
        public Demand Demand; public bool Met; public string Text;
        public Cell? PumpCell;   // set for the implicit "every pump is powered" demand
        public string Label => PumpCell.HasValue ? $"Power: pump at {PumpCell.Value}" : Demand.Label;
    }

    /// <summary>Result of one pure pass Simulate(GridModel). Deterministic: same layout, same result.</summary>
    public sealed class SimResult
    {
        public readonly HashSet<Cell> Live = new HashSet<Cell>();
        public readonly Dictionary<Cell, Cell?> LiveFrom = new Dictionary<Cell, Cell?>();
        public readonly HashSet<Cell> Powered = new HashSet<Cell>();
        public readonly HashSet<Cell> Wet = new HashSet<Cell>();
        public readonly Dictionary<Cell, Cell?> FlowFrom = new Dictionary<Cell, Cell?>();
        public readonly List<FrontierEntry> WaterFrontier = new List<FrontierEntry>();
        public readonly List<FrontierEntry> RoadFrontier = new List<FrontierEntry>();
        public readonly Dictionary<Cell, Cell> RoadParent = new Dictionary<Cell, Cell>();
        public bool[] Verdicts;
        public List<Cell> UnpoweredPumps = new List<Cell>();
        public List<DemandReport> Report = new List<DemandReport>();
        public bool Solved;

        public Cell Find(Cell a)
        {
            while (!RoadParent[a].Equals(a)) { RoadParent[a] = RoadParent[RoadParent[a]]; a = RoadParent[a]; }
            return a;
        }
        internal void Union(Cell a, Cell b) { var ra = Find(a); var rb = Find(b); if (!ra.Equals(rb)) RoadParent[ra] = rb; }
    }

    /// <summary>TDD §4: power, then water, roads independent; every pass is one BFS.</summary>
    public static class Simulation
    {
        static IEnumerable<Cell> Sorted(IEnumerable<Cell> s) => s.OrderBy(c => c.Key);

        public static SimResult Run(GridModel g)
        {
            var lv = g.Level; var res = new SimResult();

            // 1. power
            var q = new Queue<Cell>();
            foreach (var c in Sorted(lv.Touching('G')))
                if (g.UtilAt(c) == Utility.Cable) { res.Live.Add(c); res.LiveFrom[c] = null; q.Enqueue(c); }
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                for (int d = 0; d < 4; d++)
                {
                    var n = c.Step(d);
                    if (!res.Live.Contains(n) && g.UtilAt(n) == Utility.Cable) { res.Live.Add(n); res.LiveFrom[n] = c; q.Enqueue(n); }
                }
            }
            var pumps = g.Occupied.Where(kv => kv.Value.Util == Utility.Pump).Select(kv => kv.Key).Concat(lv.Objects('P')).ToList();
            foreach (var p in pumps) for (int d = 0; d < 4; d++) if (res.Live.Contains(p.Step(d))) { res.Powered.Add(p); break; }

            // 2. water
            foreach (var c in Sorted(lv.Touching('R')))
            {
                var u = g.UtilAt(c);
                if (u != Utility.Pipe && u != Utility.Pump) continue;
                if (lv.HeightOf(c) <= lv.ReservoirHeight) { res.Wet.Add(c); res.FlowFrom[c] = null; q.Enqueue(c); }
                else res.WaterFrontier.Add(new FrontierEntry { FromReservoir = true, Next = c, Why = FrontierReason.AboveReservoir });
            }
            while (q.Count > 0)
            {
                var c = q.Dequeue(); bool isPump = g.UtilAt(c) == Utility.Pump; int lift = isPump && res.Powered.Contains(c) ? 1 : 0;
                for (int d = 0; d < 4; d++)
                {
                    var n = c.Step(d);
                    if (res.Wet.Contains(n)) continue;
                    var u = g.UtilAt(n);
                    if (u != Utility.Pipe && u != Utility.Pump) continue;
                    int rise = lv.HeightOf(n) - lv.HeightOf(c);
                    if (rise <= lift) { res.Wet.Add(n); res.FlowFrom[n] = c; q.Enqueue(n); }
                    else res.WaterFrontier.Add(new FrontierEntry { At = c, Next = n, Rise = rise, Why = rise == 1 && isPump ? FrontierReason.PumpUnpowered : FrontierReason.TooHigh });
                }
            }

            // 3. roads (union-find)
            foreach (var kv in g.Occupied) if (kv.Value.Road != RoadKind.None) res.RoadParent[kv.Key] = kv.Key;
            foreach (var a in res.RoadParent.Keys.OrderBy(c => c.Key).ToList())
                for (int d = 1; d <= 2; d++) // E and S: each pair once
                {
                    var b = a.Step(d);
                    if (!res.RoadParent.ContainsKey(b)) continue;
                    int ha = lv.HeightOf(a), hb = lv.HeightOf(b);
                    var lo = ha < hb ? a : b;
                    if (ha == hb || (System.Math.Abs(ha - hb) == 1 && g.Get(lo).Road == RoadKind.Ramp)) res.Union(a, b);
                    else res.RoadFrontier.Add(new FrontierEntry { At = a, Next = b, Rise = System.Math.Abs(ha - hb), Why = System.Math.Abs(ha - hb) >= 2 ? FrontierReason.HeightGap : FrontierReason.NoRamp });
                }

            // 4. demands
            res.Verdicts = new bool[lv.Demands.Length];
            for (int i = 0; i < lv.Demands.Length; i++)
            {
                var dm = lv.Demands[i];
                bool ok;
                if (dm.Type == DemandType.Road)
                {
                    var A = new HashSet<Cell>(lv.Touching(dm.A).Where(res.RoadParent.ContainsKey).Select(res.Find));
                    ok = lv.Touching(dm.B).Where(res.RoadParent.ContainsKey).Any(c => A.Contains(res.Find(c)));
                }
                else if (dm.Type == DemandType.Water) ok = lv.Touching(dm.Target).Any(res.Wet.Contains);
                else ok = lv.Touching(dm.Target).Any(res.Live.Contains);
                res.Verdicts[i] = ok;
                res.Report.Add(new DemandReport { Demand = dm, Met = ok, Text = Explain(g, res, dm, ok) });
            }
            res.UnpoweredPumps = pumps.Where(p => !res.Powered.Contains(p)).OrderBy(c => c.Key).ToList();
            foreach (var p in res.UnpoweredPumps)
                res.Report.Add(new DemandReport { Demand = new Demand { Type = DemandType.Power, Target = 'P' }, PumpCell = p, Met = false, Text = $"{(lv.Char(p) == 'P' ? "Fixed pump" : "Pump")} at {p} has no live cable beside it. Every pump must be powered." });
            res.Solved = res.Verdicts.All(v => v) && res.UnpoweredPumps.Count == 0;
            return res;
        }

        static string Explain(GridModel g, SimResult s, Demand d, bool met)
        {
            var lv = g.Level;
            if (met) return d.Label + " — connected.";
            if (d.Type == DemandType.Water)
            {
                if (s.Wet.Count == 0)
                {
                    var near = lv.Touching('R').Where(c => g.UtilAt(c) == Utility.Pipe || g.UtilAt(c) == Utility.Pump).ToList();
                    if (near.Count == 0) return $"{d.Label}: no pipe touches the Reservoir.";
                    var hi = near.Where(c => lv.HeightOf(c) > lv.ReservoirHeight).OrderBy(c => c.Key).Cast<Cell?>().FirstOrDefault();
                    if (hi.HasValue) return $"{d.Label}: the pipe at {hi} is height {lv.HeightOf(hi.Value)}, above the Reservoir ({lv.ReservoirHeight}). Water cannot start there.";
                }
                var f = s.WaterFrontier.FirstOrDefault(x => !x.FromReservoir);
                if (f != null)
                    return f.Why == FrontierReason.PumpUnpowered
                        ? $"{d.Label}: wet cells stop at {f.At}; next cell {f.Next} is 1 higher and the pump at {f.At} has no power."
                        : $"{d.Label}: wet cells stop at {f.At}; next cell {f.Next} is {f.Rise} higher and has no powered pump.";
                return $"{d.Label}: water never reaches a cell beside the {Demand.Name(d.Target)}.";
            }
            if (d.Type == DemandType.Power)
            {
                if (!lv.Touching('G').Any(c => g.UtilAt(c) == Utility.Cable)) return $"{d.Label}: no cable touches the Generator.";
                return $"{d.Label}: live cables never reach a cell beside the {Demand.Name(d.Target)}.";
            }
            var ta = lv.Touching(d.A).Where(s.RoadParent.ContainsKey).ToList();
            var tb = lv.Touching(d.B).Where(s.RoadParent.ContainsKey).ToList();
            if (ta.Count == 0) return $"{d.Label}: no road touches the {Demand.Name(d.A)}.";
            if (tb.Count == 0) return $"{d.Label}: no road touches the {Demand.Name(d.B)}.";
            var compA = new HashSet<Cell>(ta.Select(s.Find));
            var rf = s.RoadFrontier.FirstOrDefault(x => compA.Contains(s.Find(x.At)) || compA.Contains(s.Find(x.Next)));
            if (rf != null)
            {
                if (rf.Why == FrontierReason.HeightGap) return $"{d.Label}: road at {rf.At} and {rf.Next} differ by {rf.Rise} levels. A gap of two never joins.";
                var lo = lv.HeightOf(rf.At) < lv.HeightOf(rf.Next) ? rf.At : rf.Next;
                return $"{d.Label}: road at {rf.At} and {rf.Next} differ by 1 level; the lower cell {lo} needs a ramp.";
            }
            return $"{d.Label}: the road from the {Demand.Name(d.A)} is not joined to the road at the {Demand.Name(d.B)}.";
        }
    }
}
