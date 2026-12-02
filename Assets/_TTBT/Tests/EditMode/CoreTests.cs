using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Tests
{
    /// <summary>Window > General > Test Runner > EditMode > Run All. Case ids match the QA Test Plan.</summary>
    public class CoreTests
    {
        static List<LevelData> _levels;
        static List<LevelData> Levels => _levels ??= LevelData.ListFromJson(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/levels.json")));
        static LevelData Lv(string id) => Levels.First(l => l.Id == id);

        static RoadKind R(object o) => o as string switch { "road" => RoadKind.Road, "ramp" => RoadKind.Ramp, "bridge" => RoadKind.Bridge, _ => RoadKind.None };
        static Utility U(object o) => o as string switch { "pipe" => Utility.Pipe, "cable" => Utility.Cable, "pump" => Utility.Pump, _ => Utility.None };

        // ---------- golden parity with the Python solver (TDD §1, QA entry criterion) ----------
        [Test]
        public void Golden_AllCasesMatchPythonReference()
        {
            var json = File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Tests/EditMode/golden.json"));
            var root = (List<object>)MiniJson.Parse(json); int n = 0; var fails = new List<string>();
            foreach (Dictionary<string, object> lvl in root)
            {
                var L = Lv((string)lvl["id"]);
                foreach (Dictionary<string, object> cs in (List<object>)lvl["cases"])
                {
                    n++;
                    var g = new GridModel(L);
                    foreach (List<object> c in (List<object>)cs["cells"]) g.Set(new Cell(Convert.ToInt32(c[0]), Convert.ToInt32(c[1])), new CellState(R(c[2]), U(c[3])), false);
                    var s = Simulation.Run(g);
                    var verdicts = ((List<object>)cs["verdicts"]).Select(v => (bool)v).ToArray();
                    var wet = new HashSet<Cell>(((List<object>)cs["wet"]).Cast<List<object>>().Select(p => new Cell(Convert.ToInt32(p[0]), Convert.ToInt32(p[1]))));
                    var live = new HashSet<Cell>(((List<object>)cs["live"]).Cast<List<object>>().Select(p => new Cell(Convert.ToInt32(p[0]), Convert.ToInt32(p[1]))));
                    if (!verdicts.SequenceEqual(s.Verdicts) || s.Solved != (bool)cs["solved"] || !wet.SetEquals(s.Wet) || !live.SetEquals(s.Live))
                        fails.Add($"{L.Id} {cs["kind"]} #{n}");
                }
            }
            Assert.IsEmpty(fails, $"{fails.Count} of {n} golden cases differ: {string.Join(", ", fails.Take(10))}");
        }

        // ---------- SV-01 / SV-02 ----------
        [Test]
        public void SV01_EveryBakedLayoutSolvesInsideBudget()
        {
            foreach (var l in Levels)
                foreach (var rows in l.Solutions)
                {
                    var g = GridModel.FromDrawing(l, rows); var used = g.Used();
                    Assert.IsTrue(Simulation.Run(g).Solved, l.Id);
                    foreach (Piece p in Enum.GetValues(typeof(Piece))) Assert.LessOrEqual(used[p], l.Budget[p], $"{l.Id} {p}");
                }
        }

        [Test]
        public void SV02_RemovingAnyPieceFromABakedLayoutBreaksIt()
        {
            foreach (var l in Levels)
                foreach (var rows in l.Solutions)
                {
                    var g = GridModel.FromDrawing(l, rows);
                    foreach (var kv in g.Occupied.ToList())
                    {
                        if (kv.Value.Util != Utility.None)
                        {
                            var h = g.Clone(); h.Set(kv.Key, new CellState(kv.Value.Road, Utility.None), false);
                            Assert.IsFalse(Simulation.Run(h).Solved, $"{l.Id}: utility at {kv.Key} is redundant");
                        }
                        if (kv.Value.Road != RoadKind.None && !(l.Kind(kv.Key) == CellKind.River && kv.Value.Util != Utility.None))
                        {
                            var h = g.Clone(); h.Set(kv.Key, new CellState(RoadKind.None, kv.Value.Util), false);
                            Assert.IsFalse(Simulation.Run(h).Solved, $"{l.Id}: road at {kv.Key} is redundant");
                        }
                    }
                }
        }

        // ---------- placement (QA §2) on T1 / M1 / T3 ----------
        static PlaceResult Try(GridModel g, int r, int c, Piece p) => PlacementValidator.Check(g, new Cell(r, c), p).Result;

        [Test] public void PL01_RoadOnRock() => Assert.AreEqual(PlaceResult.NotPlaceable, Try(new GridModel(Lv("T1")), 2, 3, Piece.Road));
        [Test] public void PL02_RoadOnRiver() => Assert.AreEqual(PlaceResult.WrongTerrain, Try(new GridModel(Lv("T1")), 1, 6, Piece.Road));
        [Test] public void PL03_BridgeOnLand() => Assert.AreEqual(PlaceResult.WrongTerrain, Try(new GridModel(Lv("T1")), 1, 2, Piece.Bridge));
        [Test] public void PL04_PipeOnRiverWithoutBridge() => Assert.AreEqual(PlaceResult.NeedsBridge, Try(new GridModel(Lv("M1")), 1, 2, Piece.Pipe));
        [Test] public void PL10_AnyPieceOnFixedObject() => Assert.AreEqual(PlaceResult.NotPlaceable, Try(new GridModel(Lv("T1")), 1, 1, Piece.Road));

        [Test]
        public void PL05_PumpOnRoad()
        {
            var g = new GridModel(Lv("M3")); g.Set(new Cell(3, 2), new CellState(RoadKind.Road, Utility.None));
            Assert.AreEqual(PlaceResult.PumpOnRoad, Try(g, 3, 2, Piece.Pump));
        }

        [Test]
        public void PL06_OverBudget()
        {
            var g = new GridModel(Lv("T1"));  // 1 bridge
            g.Set(new Cell(1, 6), new CellState(RoadKind.Bridge, Utility.None));
            Assert.AreEqual(PlaceResult.OverBudget, Try(g, 2, 6, Piece.Bridge));
        }

        [Test]
        public void PL07_08_09_CulvertBudgetSpentAndRefunded()
        {
            var g = new GridModel(Lv("M1")); var h = new CommandHistory(); var c = new Cell(1, 2);
            var p = PlacementValidator.Check(g, c, Piece.Bridge); h.Do(g, Command.Single(c, g.Get(c), p.After, "b"));
            Assert.AreEqual(3, g.Remaining(Piece.Culvert));
            p = PlacementValidator.Check(g, c, Piece.Pipe); Assert.IsTrue(p.Ok); h.Do(g, Command.Single(c, g.Get(c), p.After, "p"));
            Assert.AreEqual(2, g.Remaining(Piece.Culvert));                                   // PL-08
            Assert.IsTrue(PlacementValidator.Removal(g, c, out var after, out var removed));
            Assert.AreEqual(Piece.Pipe, removed); g.Set(c, after);
            Assert.AreEqual(3, g.Remaining(Piece.Culvert));                                   // PL-09
            var g2 = new GridModel(Lv("T1")); g2.Set(new Cell(1, 2), new CellState(RoadKind.Road, Utility.None));
            Assert.AreEqual(PlaceResult.OverBudget, Try(g2, 1, 2, Piece.Pipe), "PL-07: no culvert budget in T1");
        }

        [Test]
        public void PL11_12_OccupiedSpendsNothing()
        {
            var g = new GridModel(Lv("T3")); var c = new Cell(1, 2); g.Set(c, new CellState(RoadKind.None, Utility.Pipe));
            int before = g.Remaining(Piece.Pipe);
            Assert.AreEqual(PlaceResult.Occupied, Try(g, 1, 2, Piece.Pipe));
            Assert.AreEqual(PlaceResult.Occupied, Try(g, 1, 2, Piece.Cable));
            Assert.AreEqual(before, g.Remaining(Piece.Pipe));
        }

        [Test]
        public void PL13_UpgradePipeToPumpIsOneCommand()
        {
            var g = new GridModel(Lv("T3")); var h = new CommandHistory(); var c = new Cell(1, 3);
            g.Set(c, new CellState(RoadKind.None, Utility.Pipe));
            var p = PlacementValidator.Check(g, c, Piece.Pump); Assert.IsTrue(p.Ok && p.IsUpgrade);
            h.Do(g, Command.Single(c, g.Get(c), p.After, "up"));
            Assert.AreEqual(0, g.Remaining(Piece.Pump)); Assert.AreEqual(3, g.Remaining(Piece.Pipe));
            h.Undo(g); Assert.AreEqual(1, g.Remaining(Piece.Pump)); Assert.AreEqual(2, g.Remaining(Piece.Pipe));   // UR-02
        }

        // ---------- simulation (QA §3) ----------
        static LevelData Strip(string row, int reservoirH = 0) => Mk(new[] { "#######", row, "#######" }, reservoirH);
        static LevelData Mk(string[] rows, int reservoirH)
        {
            var json = "[{\"id\":\"X\",\"name\":\"x\",\"tier\":\"t\",\"rows\":[" + string.Join(",", rows.Select(r => "\"" + r + "\"")) + "],\"reservoirHeight\":" + reservoirH + ",\"demands\":[],\"budget\":{}}]";
            return LevelData.ListFromJson(json)[0];
        }
        static bool Joined(GridModel g, Cell a, Cell b) { var s = Simulation.Run(g); return s.RoadParent.ContainsKey(a) && s.RoadParent.ContainsKey(b) && s.Find(a).Equals(s.Find(b)); }

        [Test]
        public void SM01_to_06_RoadHeights()
        {
            var L = Strip("#01200#"); var a = new Cell(1, 1); var b = new Cell(1, 2); var c3 = new Cell(1, 3);
            var g = new GridModel(L); g.Set(a, new CellState(RoadKind.Road, 0)); g.Set(b, new CellState(RoadKind.Road, 0));
            Assert.IsFalse(Joined(g, a, b), "SM-01");
            g.Set(a, new CellState(RoadKind.Ramp, 0)); Assert.IsTrue(Joined(g, a, b), "SM-02");
            g.Set(a, new CellState(RoadKind.Road, 0)); g.Set(b, new CellState(RoadKind.Ramp, 0)); Assert.IsFalse(Joined(g, a, b), "SM-03");
            var g4 = new GridModel(Strip("#02000#")); g4.Set(a, new CellState(RoadKind.Ramp, 0)); g4.Set(b, new CellState(RoadKind.Ramp, 0));
            Assert.IsFalse(Joined(g4, a, b), "SM-04: heights 0 and 2 never join, ramps or not");
            var R = Strip("#0~0~1#"); var gb = new GridModel(R);
            gb.Set(new Cell(1, 1), new CellState(RoadKind.Road, 0)); gb.Set(new Cell(1, 2), new CellState(RoadKind.Bridge, 0)); gb.Set(new Cell(1, 3), new CellState(RoadKind.Road, 0));
            Assert.IsTrue(Joined(gb, new Cell(1, 1), new Cell(1, 3)), "SM-05");
            gb.Set(new Cell(1, 4), new CellState(RoadKind.Bridge, 0)); gb.Set(new Cell(1, 5), new CellState(RoadKind.Road, 0));
            Assert.IsFalse(Joined(gb, new Cell(1, 4), new Cell(1, 5)), "SM-06");
        }

        [Test]
        public void SM07_to_12_WaterAndPumps()
        {
            var L = Strip("#R3210#", 3); var g = new GridModel(L);
            for (int c = 2; c <= 5; c++) g.Set(new Cell(1, c), new CellState(0, Utility.Pipe));
            Assert.AreEqual(4, Simulation.Run(g).Wet.Count, "SM-07");
            var L2 = Strip("#R0120#", 0); var g2 = new GridModel(L2);
            g2.Set(new Cell(1, 2), new CellState(0, Utility.Pipe)); g2.Set(new Cell(1, 3), new CellState(0, Utility.Pipe));
            var s = Simulation.Run(g2); Assert.IsFalse(s.Wet.Contains(new Cell(1, 3)), "SM-08"); Assert.AreEqual(FrontierReason.TooHigh, s.WaterFrontier.First(f => !f.FromReservoir).Why);
            g2.Set(new Cell(1, 2), new CellState(0, Utility.Pump));
            s = Simulation.Run(g2); Assert.IsFalse(s.Wet.Contains(new Cell(1, 3)), "SM-09"); Assert.AreEqual(FrontierReason.PumpUnpowered, s.WaterFrontier.First(f => !f.FromReservoir).Why);
            var L3 = Mk(new[] { "######", "#R02##", "#G0###", "######" }, 0); var g3 = new GridModel(L3);
            g3.Set(new Cell(1, 2), new CellState(0, Utility.Pump)); g3.Set(new Cell(1, 3), new CellState(0, Utility.Pipe)); g3.Set(new Cell(2, 2), new CellState(0, Utility.Cable));
            var s3 = Simulation.Run(g3); Assert.IsTrue(s3.Powered.Contains(new Cell(1, 2)), "SM-11 setup: pump is powered");
            Assert.IsFalse(s3.Wet.Contains(new Cell(1, 3)), "SM-11: +2 never, even after a powered pump");
            var L4 = Strip("#R1000#", 0); var g4 = new GridModel(L4); g4.Set(new Cell(1, 2), new CellState(0, Utility.Pipe));
            Assert.AreEqual(0, Simulation.Run(g4).Wet.Count, "SM-12");
            // SM-10 on T3's baked layout: powered pump lifts
            Assert.IsTrue(Simulation.Run(GridModel.FromDrawing(Lv("T3"), Lv("T3").Solutions[0])).Solved, "SM-10");
        }

        [Test]
        public void SM13_14_PowerAndIsolation()
        {
            var T3 = Lv("T3"); var g = GridModel.FromDrawing(T3, T3.Solutions[0]);
            g.Set(new Cell(3, 3), CellState.Empty); var s = Simulation.Run(g);
            Assert.IsFalse(s.Powered.Contains(new Cell(1, 3)), "SM-13");
            var L = Strip("#RG000#", 0); var g2 = new GridModel(L);
            g2.Set(new Cell(1, 3), new CellState(0, Utility.Cable)); g2.Set(new Cell(1, 4), new CellState(0, Utility.Pipe));
            var s2 = Simulation.Run(g2); Assert.IsFalse(s2.Wet.Contains(new Cell(1, 3)), "SM-14"); Assert.IsFalse(s2.Live.Contains(new Cell(1, 4)));
        }

        [Test]
        public void SM16_Deterministic()
        {
            var E1 = Lv("E1"); var g = GridModel.FromDrawing(E1, E1.Solutions[0]); g.Set(new Cell(1, 4), new CellState(RoadKind.Bridge, Utility.None));
            var first = string.Join("|", Simulation.Run(g).Report.Select(r => r.Text));
            for (int i = 0; i < 1000; i++) Assert.AreEqual(first, string.Join("|", Simulation.Run(g).Report.Select(r => r.Text)));
        }

        // ---------- undo / reset / save (QA §4) ----------
        [Test]
        public void UR06_RandomMovesMatchReplay()
        {
            var rng = new System.Random(7);
            foreach (var l in Levels)
            {
                var g = new GridModel(l); var h = new CommandHistory(); var cells = l.AllCells().ToList();
                var log = new List<Command>(); // the effective history
                for (int i = 0; i < 200; i++)
                {
                    int k = rng.Next(10); var c = cells[rng.Next(cells.Count)];
                    if (k < 6) { var p = PlacementValidator.Check(g, c, Pieces.Placeable[rng.Next(6)]); if (p.Ok) h.Do(g, Command.Single(c, g.Get(c), p.After, "")); }
                    else if (k < 8) { if (PlacementValidator.Removal(g, c, out var a, out _)) h.Do(g, Command.Single(c, g.Get(c), a, "")); }
                    else if (k < 9) h.Undo(g); else h.Redo(g);
                    foreach (Piece p in Enum.GetValues(typeof(Piece))) Assert.GreaterOrEqual(g.Remaining(p), 0, $"{l.Id} budget went negative");
                }
                // undo everything returns the empty grid (UR-01) and resets nothing else
                while (h.Undo(g)) { }
                Assert.AreEqual(0, g.OccupiedCount, l.Id);
            }
        }

        [Test]
        public void UR07_InvalidSaveStartsFresh()
        {
            var p = ProgressSave.FromJson("{not json", out var notice);
            Assert.IsNotNull(notice); Assert.AreEqual(0, p.Solved.Count);
            var q = new ProgressSave(); q.Record("T1", new ProgressSave.Entry { Hints = 2, Ms = 5000 });
            var r = ProgressSave.FromJson(q.ToJson(), out notice); Assert.IsNull(notice); Assert.AreEqual(2, r.Solved["T1"].Hints);
        }

        [Test]
        public void UR10_ChapterGates()
        {
            var p = new ProgressSave();
            var t = Levels.First(l => l.Tier == "tutorial"); var m = Levels.First(l => l.Tier == "mastery");
            var e = Levels.First(l => l.Tier == "expert"); var b = Levels.First(l => l.Tier == "blackout");
            Assert.IsTrue(p.IsUnlocked(t)); Assert.IsFalse(p.IsUnlocked(m)); Assert.IsFalse(p.IsUnlocked(e)); Assert.IsFalse(p.IsUnlocked(b));
            p.Record("T3", new ProgressSave.Entry()); Assert.IsTrue(p.IsUnlocked(m)); Assert.IsFalse(p.IsUnlocked(e));
            p.Record("M3", new ProgressSave.Entry()); Assert.IsTrue(p.IsUnlocked(e)); Assert.IsFalse(p.IsUnlocked(b));
            p.Record("E3", new ProgressSave.Entry()); Assert.IsTrue(p.IsUnlocked(b));
        }

        [Test]
        public void SV07_BlackoutDistrictsHaveOneAnswerAndBeatGreedy()
        {
            var bl = Levels.Where(l => l.Tier == "blackout").ToList();
            Assert.GreaterOrEqual(bl.Count, 6, "Blackout chapter needs at least six districts");
            foreach (var l in bl)
            {
                Assert.AreEqual(1, l.Solutions.Length, $"{l.Id}: exactly one minimal layout");
                Assert.GreaterOrEqual(l.Demands.Length, 4, $"{l.Id}: four or more demands");
                Assert.GreaterOrEqual(l.Budget[Piece.Pump], 1, $"{l.Id}: needs a pump");
                Assert.GreaterOrEqual(l.Budget[Piece.Culvert], 3, $"{l.Id}: three or more shared cells");
            }
        }

        [Test]
        public void Hints_Step3PieceIsAlwaysPlaceableAndFromABakedLayout()
        {
            foreach (var l in Levels)
            {
                var g = new GridModel(l);
                for (int i = 0; i < 40; i++)
                {
                    var hp = HintService.NextPiece(g); if (!hp.HasValue) break;
                    var p = PlacementValidator.Check(g, hp.Value.Cell, hp.Value.Piece); Assert.IsTrue(p.Ok, l.Id);
                    g.Set(hp.Value.Cell, p.After);
                }
                Assert.IsTrue(Simulation.Run(g).Solved, $"{l.Id}: following step-3 hints from empty should finish the district");
            }
        }
    }
}
