using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Tests
{
    /// <summary>Routes for people on foot (Docs/Design/SURVEY_PLAN_BUILD.md §5.6, §7 and §10).</summary>
    public class PathfinderTests
    {
        /// <summary>'.' open, '#' wall, digits are heights; steps may change height by at most one.</summary>
        static (int rows, int cols, Func<Cell, Cell, bool> step) Map(params string[] m)
        {
            int? H(Cell c) { char ch = m[c.Row][c.Col]; return ch == '#' ? (int?)null : ch == '.' ? 0 : ch - '0'; }
            return (m.Length, m[0].Length, (a, b) => H(a).HasValue && H(b).HasValue && Math.Abs(H(a).Value - H(b).Value) <= 1);
        }

        static List<Cell> To(string[] m, Cell from, Cell to)
        {
            var (r, c, step) = Map(m);
            return Pathfinder.Find(r, c, from, to, x => x.Equals(to), step);
        }

        static void AssertLegal(List<Cell> p, Func<Cell, Cell, bool> step)
        {
            for (int i = 1; i < p.Count; i++)
            {
                Assert.AreEqual(1, Math.Abs(p[i].Row - p[i - 1].Row) + Math.Abs(p[i].Col - p[i - 1].Col), $"jump at step {i}");
                Assert.IsTrue(step(p[i - 1], p[i]), $"illegal step {p[i - 1]} -> {p[i]}");
            }
        }

        [Test]
        public void Path_OpenGroundIsAStraightCount()
        {
            var m = new[] { ".....", ".....", ".....", "....." };
            var p = To(m, new Cell(0, 0), new Cell(3, 4));
            Assert.AreEqual(3 + 4 + 1, p.Count);
            AssertLegal(p, Map(m).step);
        }

        [Test]
        public void Path_GoesRoundAWallTheShortWay()
        {
            var m = new[] { ".....", "####.", ".....", };
            var p = To(m, new Cell(0, 0), new Cell(2, 0));
            Assert.AreEqual(4 + 2 + 4 + 1, p.Count);
            AssertLegal(p, Map(m).step);
        }

        [Test]
        public void Path_ClimbsOneLevelAtATimeOnly()
        {
            // the direct way climbs 0 -> 2; the long way goes 0 -> 1 -> 2
            var m = new[] { "02", "12", };
            var p = To(m, new Cell(0, 0), new Cell(0, 1));
            CollectionAssert.AreEqual(new[] { new Cell(0, 0), new Cell(1, 0), new Cell(1, 1), new Cell(0, 1) }, p);
            Assert.IsNull(To(new[] { "02" }, new Cell(0, 0), new Cell(0, 1)), "a two-level step has no route");
        }

        [Test]
        public void Path_UnreachableAndAlreadyThere()
        {
            Assert.IsNull(To(new[] { ".#." }, new Cell(0, 0), new Cell(0, 2)));
            CollectionAssert.AreEqual(new[] { new Cell(0, 0) }, To(new[] { "..." }, new Cell(0, 0), new Cell(0, 0)));
            Assert.IsNull(To(new[] { "..." }, new Cell(5, 5), new Cell(0, 0)), "a start outside the map has no route");
        }

        [Test]
        public void Path_IsAlwaysAShortestRoute()
        {
            // compare A* with a plain breadth-first count on 200 random maps
            var rnd = new System.Random(7);
            for (int k = 0; k < 200; k++)
            {
                var m = Enumerable.Range(0, 8).Select(_ => new string(Enumerable.Range(0, 9).Select(__ => rnd.NextDouble() < 0.25 ? '#' : (char)('0' + rnd.Next(3))).ToArray())).ToArray();
                var (rows, cols, step) = Map(m);
                var a = new Cell(0, 0); var b = new Cell(rows - 1, cols - 1);
                var p = Pathfinder.Find(rows, cols, a, b, x => x.Equals(b), step);
                int bfs = Bfs(rows, cols, a, b, step);
                if (bfs < 0) { Assert.IsNull(p, $"map {k}: A* found a route BFS did not"); continue; }
                Assert.IsNotNull(p, $"map {k}: A* missed a route"); Assert.AreEqual(bfs + 1, p.Count, $"map {k}"); AssertLegal(p, step);
            }
        }

        static int Bfs(int rows, int cols, Cell a, Cell b, Func<Cell, Cell, bool> step)
        {
            var d = new Dictionary<Cell, int> { [a] = 0 }; var q = new Queue<Cell>(); q.Enqueue(a);
            while (q.Count > 0)
            {
                var c = q.Dequeue(); if (c.Equals(b)) return d[c];
                for (int i = 0; i < 4; i++)
                {
                    var n = c.Step(i);
                    if (n.Row < 0 || n.Col < 0 || n.Row >= rows || n.Col >= cols || d.ContainsKey(n) || !step(c, n)) continue;
                    d[n] = d[c] + 1; q.Enqueue(n);
                }
            }
            return -1;
        }

        // ---- the real town ----

        static List<LevelData> _levels;
        static List<LevelData> Levels => _levels ??= LevelData.ListFromJson(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/levels.json")));

        static (TownWalk walk, TownSite t1, LevelData lv) RealTown()
        {
            var town = TownData.FromJson(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/town.json"))); town.Bind(Levels);
            var t1 = town.Site("T1"); var lv = Levels.First(l => l.Id == "T1");
            return (new TownWalk(town, Levels) { ActiveSite = t1, ActiveGrid = new GridModel(lv) }, t1, lv);
        }

        static Cell TownCell(TownSite s, int r, int c) => new Cell(s.OriginRow + r, s.OriginCol + c);

        [Test]
        public void Walk_ForemanReachesEveryLandCellOfT1FromItsPark()
        {
            var (walk, t1, lv) = RealTown();
            var park = new Cell(t1.ParkRow, t1.ParkCol);
            Assert.IsTrue(walk.Height(park).HasValue, "the park is walkable");
            foreach (var c in lv.AllCells().Where(c => lv.Kind(c) == CellKind.Land))
            {
                var work = TownCell(t1, c.Row, c.Col);
                var p = walk.RouteToWork(park, work);
                Assert.IsNotNull(p, $"no walk to {c}");
                Assert.AreEqual(1, Math.Abs(p[p.Count - 1].Row - work.Row) + Math.Abs(p[p.Count - 1].Col - work.Col), $"{c}: ends next to the piece");
                AssertLegal(p, walk.CanStep);
            }
        }

        [Test]
        public void Walk_RiverNeedsABridgeAndBuildingsBlock()
        {
            var (walk, t1, lv) = RealTown();
            var river = new Cell(1, 6); Assert.AreEqual(CellKind.River, lv.Kind(river));
            Assert.IsNull(walk.Height(TownCell(t1, 1, 6)), "river without a bridge");
            walk.ActiveGrid.Set(river, new CellState(RoadKind.Bridge, Utility.None));
            Assert.AreEqual(0, walk.Height(TownCell(t1, 1, 6)), "a bridge can be crossed");
            Assert.IsNull(walk.Height(TownCell(t1, 1, 1)), "the Home blocks");
            Assert.IsNull(walk.Height(new Cell(0, 0)), "a town house blocks");
            Assert.AreEqual(0, walk.Height(new Cell(8, 0)), "a street is walkable");
        }

        [Test]
        public void Walk_StepsOffACellThatStoppedBeingWalkable()
        {
            var (walk, t1, _) = RealTown();
            var river = TownCell(t1, 1, 6);   // the foreman stood on a bridge that was then undone
            var p = walk.RouteToWork(river, TownCell(t1, 3, 2));
            Assert.IsNotNull(p); Assert.AreEqual(river, p[0]);
        }
    
        // ---- vans ----

        [Test]
        public void Drive_EveryParkCanBeReachedFromTheDepotOnStreets()
        {
            var town = TownData.FromJson(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/town.json"))); town.Bind(Levels);
            var drive = new TownDrive(town, Levels);
            var depot = new Cell(town.DepotRow, town.DepotCol);
            foreach (var s in town.Sites)
            {
                var p = drive.Route(depot, new Cell(s.ParkRow, s.ParkCol));
                Assert.IsNotNull(p, $"{s.Id}: no drive from the depot");
                AssertLegal(p, drive.CanStep);
                foreach (var c in p.Skip(1)) Assert.AreEqual(TownTile.Street, town.Tile(c.Row, c.Col), $"{s.Id}: {c} is not a street");
            }
        }

        /// <summary>A 9 x 12 town with T1 at (1,1) and a side street (5,3)-(6,3) that touches T1's bottom row at (4,3), local (3,2).</summary>
        static (TownDrive drive, LevelData lv) SideStreetTown()
        {
            var g = Enumerable.Range(0, 9).Select(_ => Enumerable.Repeat('g', 12).ToArray()).ToArray();
            for (int c = 0; c <= 10; c++) g[7][c] = 's';
            g[7][11] = 'D'; g[5][3] = 's'; g[6][3] = 's';
            var rows = string.Join(",", g.Select(x => "\"" + new string(x) + "\""));
            var town = TownData.FromJson("{\"depot\":[7,11],\"sites\":[{\"id\":\"T1\",\"origin\":[1,1],\"park\":[7,4],\"chapter\":1}],\"rows\":[" + rows + "]}");
            town.Bind(Levels);
            var lv = Levels.First(l => l.Id == "T1");
            return (new TownDrive(town, Levels) { ActiveSite = town.Site("T1"), ActiveGrid = new GridModel(lv) }, lv);
        }

        [Test]
        public void Drive_ABuiltRoadOpensARoute()
        {
            var (drive, lv) = SideStreetTown();
            var depot = new Cell(7, 11); var inside = new Cell(4, 3);
            Assert.AreEqual(0, lv.HeightOf(new Cell(3, 2)));
            Assert.IsNull(drive.Route(depot, inside), "no road yet: vans stay out of the district");
            drive.ActiveGrid.Set(new Cell(3, 2), new CellState(RoadKind.Road, Utility.None));
            var p = drive.Route(depot, inside);
            Assert.IsNotNull(p, "the built road is reachable from the street");
            CollectionAssert.AreEqual(new[] { new Cell(6, 3), new Cell(5, 3), new Cell(4, 3) }, p.Skip(p.Count - 3).ToList());
        }

        [Test]
        public void Drive_ClimbingNeedsARampOnTheLowerCell()
        {
            var (drive, lv) = SideStreetTown();
            Assert.AreEqual(1, lv.HeightOf(new Cell(3, 1)));
            drive.ActiveGrid.Set(new Cell(3, 2), new CellState(RoadKind.Road, Utility.None));
            drive.ActiveGrid.Set(new Cell(3, 1), new CellState(RoadKind.Road, Utility.None));
            Assert.IsNull(drive.Route(new Cell(7, 11), new Cell(4, 2)), "road to road one level up without a ramp");
            drive.ActiveGrid.Set(new Cell(3, 2), new CellState(RoadKind.Ramp, Utility.None));
            Assert.IsNotNull(drive.Route(new Cell(7, 11), new Cell(4, 2)), "a ramp on the lower cell lets the van climb");
        }
    }
}
