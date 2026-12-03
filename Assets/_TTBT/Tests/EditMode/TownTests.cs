using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Tests
{
    /// <summary>The town around the districts (Docs/Design/SURVEY_PLAN_BUILD.md §6 and §10).</summary>
    public class TownTests
    {
        static List<LevelData> _levels;
        static List<LevelData> Levels => _levels ??= LevelData.ListFromJson(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/levels.json")));

        static TownData Load(string json) { var t = TownData.FromJson(json); t.Bind(Levels); return t; }

        /// <summary>A 9 x 12 test town: grass, a street along row 7 and the depot at its east end.
        /// T1 (5 x 9) fits at origin (1,1) and parks at (7,4).</summary>
        static string SmallTown(string sites, params (int r, int c, char ch)[] edits)
        {
            var g = Enumerable.Range(0, 9).Select(_ => Enumerable.Repeat('g', 12).ToArray()).ToArray();
            for (int c = 0; c <= 10; c++) g[7][c] = 's';
            g[7][11] = 'D';
            foreach (var (r, c, ch) in edits) g[r][c] = ch;
            var rows = string.Join(",", g.Select(x => "\"" + new string(x) + "\""));
            return "{\"depot\":[7,11],\"sites\":[" + sites + "],\"rows\":[" + rows + "]}";
        }
        const string T1 = "{\"id\":\"T1\",\"origin\":[1,1],\"park\":[7,4],\"chapter\":1}";

        static List<string> Errors(string json) => Load(json).Validate(Levels);

        [Test]
        public void Town_RealTownIsValid()
        {
            var t = Load(File.ReadAllText(Path.Combine(Application.dataPath, "_TTBT/Levels/town.json")));
            var errs = t.Validate(Levels);
            Assert.IsEmpty(errs, string.Join("\n", errs));
            CollectionAssert.IsSubsetOf(new[] { "T1", "T2", "T3" }, t.Sites.Select(s => s.Id).ToList());
        }

        [Test]
        public void Town_SiteGeometryFollowsTheLevel()
        {
            var t = Load(SmallTown(T1)); var s = t.Site("T1");
            Assert.AreEqual((5, 9), (s.Rows, s.Cols));
            Assert.AreEqual((2, 2, 4, 8), (s.InnerTop, s.InnerLeft, s.InnerBottom, s.InnerRight));   // the level's '#' ring is town filler
            Assert.AreSame(s, t.SiteAt(3, 5)); Assert.IsNull(t.SiteAt(1, 1)); Assert.IsNull(t.SiteAt(5, 5));
        }

        [Test] public void Town_SmallTownIsValid() => Assert.IsEmpty(Errors(SmallTown(T1)));

        [Test]
        public void Town_ValidatorCatchesEachMistake()
        {
            StringAssert.Contains("overlap", string.Join("|", Errors(SmallTown(T1 + "," + T1.Replace("T1", "T2")))));
            StringAssert.Contains("placed 2 times", string.Join("|", Errors(SmallTown(T1 + "," + T1))));
            StringAssert.Contains("not a street", string.Join("|", Errors(SmallTown(T1.Replace("[7,4]", "[6,4]")))));
            StringAssert.Contains("hides playable cell", string.Join("|", Errors(SmallTown(T1, (5, 5, 'h')))));
            StringAssert.Contains("can't be reached", string.Join("|", Errors(SmallTown(T1, (7, 8, 'g')))));
            StringAssert.Contains("no such district", string.Join("|", Errors(SmallTown(T1.Replace("T1", "Z9")))));
            StringAssert.Contains("not a 'D' cell", string.Join("|", Errors(SmallTown(T1, (7, 11, 's')))));
        }

        [Test]
        public void Town_HousesBehindADistrictAreFine()
        {
            // north and west of the playable cells draw behind them, so tall filler there is allowed
            Assert.IsEmpty(Errors(SmallTown(T1, (0, 4, 'h'), (3, 0, 'm'), (1, 2, 'h'))));
        }
    }
}
