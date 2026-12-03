using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Tests
{
    /// <summary>The crew's job list (Docs/Design/SURVEY_PLAN_BUILD.md §5.3 and §10), checked on every district's baked solution.</summary>
    public class BuildPlannerTests
    {
        static List<LevelData> _levels;
        static List<LevelData> Levels => _levels ??= LevelData.ListFromJson(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/levels.json")));

        static IEnumerable<(LevelData lv, GridModel plan, SimResult sim, List<BuildJob> jobs, Cell entry)> All()
        {
            foreach (var lv in Levels.Where(l => l.Solutions.Length > 0))
            {
                var plan = GridModel.FromDrawing(lv, lv.Solutions[0]); var sim = Simulation.Run(plan);
                var entry = BuildPlanner.EntryFrom(lv, new Cell(lv.Height, lv.Width / 2));   // a truck parked below the district
                yield return (lv, plan, sim, BuildPlanner.Plan(plan, sim, entry), entry);
            }
        }

        static bool IsRoad(Piece p) => Pieces.IsRoadLayer(p);

        [Test]
        public void Build_EveryLayerOnceAndTheResultIsThePlan()
        {
            foreach (var (lv, plan, _, jobs, _) in All())
            {
                int layers = plan.Occupied.Sum(kv => (kv.Value.Road != RoadKind.None ? 1 : 0) + (kv.Value.Util != Utility.None ? 1 : 0));
                Assert.AreEqual(layers, jobs.Count, $"{lv.Id}: one job per layer");
                var built = new GridModel(lv);
                foreach (var j in jobs) built.Set(j.Cell, j.After);
                foreach (var kv in plan.Occupied) Assert.AreEqual(kv.Value, built.Get(kv.Key), $"{lv.Id}: {kv.Key}");
                Assert.AreEqual(plan.OccupiedCount, built.OccupiedCount, lv.Id);
                Assert.IsTrue(Simulation.Run(built).Solved, $"{lv.Id}: the finished build works");
            }
        }

        [Test]
        public void Build_RoadsThenWaterThenPower()
        {
            foreach (var (lv, _, _, jobs, _) in All())
            {
                int Phase(BuildJob j) => IsRoad(j.Piece) ? 0 : j.Piece == Piece.Cable ? 2 : 1;
                for (int i = 1; i < jobs.Count; i++) Assert.LessOrEqual(Phase(jobs[i - 1]), Phase(jobs[i]), $"{lv.Id}: {jobs[i - 1]} before {jobs[i]}");
            }
        }

        [Test]
        public void Build_WaterAndPowerFollowTheirSource()
        {
            foreach (var (lv, plan, sim, jobs, _) in All())
            {
                var at = new Dictionary<(Cell, bool), int>();
                for (int i = 0; i < jobs.Count; i++) if (!IsRoad(jobs[i].Piece)) at[(jobs[i].Cell, jobs[i].Piece == Piece.Cable)] = i;
                foreach (var j in jobs.Where(j => !IsRoad(j.Piece)))
                {
                    bool cable = j.Piece == Piece.Cable; var from = cable ? sim.LiveFrom : sim.FlowFrom;
                    if (from.TryGetValue(j.Cell, out var p) && p.HasValue && at.TryGetValue((p.Value, cable), out var pi))
                        Assert.Less(pi, at[(j.Cell, cable)], $"{lv.Id}: {j} is built before the piece that feeds it");
                }
            }
        }

        [Test]
        public void Build_RoadsSpreadFromTheTruck()
        {
            foreach (var (lv, _, _, jobs, entry) in All())
            {
                var roads = jobs.Where(j => IsRoad(j.Piece)).ToList(); if (roads.Count == 0) continue;
                int D(Cell c) => System.Math.Abs(c.Row - entry.Row) + System.Math.Abs(c.Col - entry.Col);
                Assert.AreEqual(roads.Min(j => D(j.Cell)), D(roads[0].Cell), $"{lv.Id}: the first road is nearest the truck");
                // each road touches one already built, unless no unbuilt road touches the built ones (a new group starts)
                var done = new HashSet<Cell>();
                bool Touches(Cell c) => Enumerable.Range(0, 4).Any(d => done.Contains(c.Step(d)));
                for (int i = 0; i < roads.Count; i++)
                {
                    if (done.Count > 0 && !Touches(roads[i].Cell))
                        Assert.IsFalse(roads.Skip(i).Any(r => Touches(r.Cell)), $"{lv.Id}: {roads[i]} jumps away while road next to the built part is still waiting");
                    done.Add(roads[i].Cell);
                }
            }
        }

        [Test]
        public void Build_CulvertsAndTimes()
        {
            foreach (var (lv, plan, _, jobs, _) in All())
            {
                var culverts = plan.Occupied.Where(kv => kv.Value.HasCulvert).Select(kv => kv.Key).OrderBy(c => c.Key).ToList();
                CollectionAssert.AreEqual(culverts, jobs.Where(j => j.WithCulvert).Select(j => j.Cell).OrderBy(c => c.Key).ToList(), $"{lv.Id}: culvert jobs");
                Assert.IsTrue(jobs.Where(j => j.WithCulvert).All(j => !IsRoad(j.Piece)), $"{lv.Id}: a culvert goes with the utility that completes the cell");
                foreach (var j in jobs) Assert.AreEqual(BuildTimes.Of(j.Piece) + (j.WithCulvert ? BuildTimes.Culvert : 0), j.Seconds, 1e-6, $"{lv.Id}: {j}");
            }
        }

        [Test]
        public void Build_SamePlanSameOrder()
        {
            var lv = Levels.First(l => l.Solutions.Length > 0);
            var plan = GridModel.FromDrawing(lv, lv.Solutions[0]); var entry = new Cell(1, 1);
            var a = BuildPlanner.Plan(plan, Simulation.Run(plan), entry).Select(j => j.ToString()).ToList();
            var b = BuildPlanner.Plan(plan.Clone(), Simulation.Run(plan.Clone()), entry).Select(j => j.ToString()).ToList();
            CollectionAssert.AreEqual(a, b);
        }
    }
}
