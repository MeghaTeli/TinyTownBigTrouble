using System;
using System.Collections.Generic;
using System.Linq;

namespace TTBT.Core
{
    /// <summary>One district, read from Assets/_TTBT/Levels/levels.json (same file the Python solver writes).</summary>
    public sealed class LevelData
    {
        public string Id, Name, Tier, HintRule, HintClue, Source;
        public string[] Rows;
        public int ReservoirHeight, FixedPumpHeight;
        public Demand[] Demands;
        public Budget Budget;
        public string[][] Solutions;      // baked layouts in LDD drawing notation
        public int Shortest, Distinct, GreedyWins, GreedyRuns;
        public bool Generated;

        public int Height => Rows.Length;
        public int Width => Rows[0].Length;
        readonly Dictionary<char, List<Cell>> _objects = new Dictionary<char, List<Cell>>();
        readonly Dictionary<char, HashSet<Cell>> _touch = new Dictionary<char, HashSet<Cell>>();

        public char Char(Cell c) => (c.Row >= 0 && c.Row < Height && c.Col >= 0 && c.Col < Width) ? Rows[c.Row][c.Col] : '#';

        public CellKind Kind(Cell c)
        {
            char ch = Char(c);
            if (ch >= '0' && ch <= '9') return CellKind.Land;
            if (ch == '~') return CellKind.River;
            if (ch == '#') return CellKind.Block;
            return CellKind.Object;
        }

        /// <summary>Logical height. River is 0; R and P use their listed heights; other objects 0 (they never carry a network).</summary>
        public int HeightOf(Cell c)
        {
            char ch = Char(c);
            if (ch >= '0' && ch <= '9') return ch - '0';
            if (ch == 'R') return ReservoirHeight;
            if (ch == 'P') return FixedPumpHeight;
            return 0;
        }

        public IReadOnlyList<Cell> Objects(char letter) => _objects.TryGetValue(letter, out var l) ? l : (IReadOnlyList<Cell>)Array.Empty<Cell>();

        /// <summary>Land or river cells orthogonally next to any object with this letter.</summary>
        public HashSet<Cell> Touching(char letter)
        {
            if (_touch.TryGetValue(letter, out var s)) return s;
            s = new HashSet<Cell>();
            foreach (var o in Objects(letter))
                for (int d = 0; d < 4; d++) { var n = o.Step(d); var k = Kind(n); if (k == CellKind.Land || k == CellKind.River) s.Add(n); }
            return _touch[letter] = s;
        }

        public IEnumerable<Cell> AllCells() { for (int r = 0; r < Height; r++) for (int c = 0; c < Width; c++) yield return new Cell(r, c); }

        void Index()
        {
            foreach (var c in AllCells()) { char ch = Char(c); if ("HMCLRGP".IndexOf(ch) >= 0) { if (!_objects.TryGetValue(ch, out var l)) _objects[ch] = l = new List<Cell>(); l.Add(c); } }
        }

        // ---------------- JSON ----------------
        public static List<LevelData> ListFromJson(string json)
        {
            var arr = (List<object>)MiniJson.Parse(json);
            return arr.Select(o => FromDict((Dictionary<string, object>)o)).ToList();
        }

        static int I(Dictionary<string, object> d, string k, int def = 0) => d.TryGetValue(k, out var v) && v != null ? Convert.ToInt32(v) : def;
        static string S(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string : null;

        public static LevelData FromDict(Dictionary<string, object> d)
        {
            var L = new LevelData
            {
                Id = S(d, "id"), Name = S(d, "name"), Tier = S(d, "tier"), Source = S(d, "source"),
                Rows = ((List<object>)d["rows"]).Cast<string>().ToArray(),
                ReservoirHeight = I(d, "reservoirHeight"), FixedPumpHeight = I(d, "fixedPumpHeight"),
                Generated = d.TryGetValue("generated", out var g) && g is bool b && b,
                Budget = new Budget(),
            };
            foreach (var kv in (Dictionary<string, object>)d["budget"]) { var p = Budget.FromName(kv.Key); if (p.HasValue) L.Budget[p.Value] = Convert.ToInt32(kv.Value); }
            L.Demands = ((List<object>)d["demands"]).Select(o =>
            {
                var x = (Dictionary<string, object>)o; var t = S(x, "type");
                var dm = new Demand { Type = t == "road" ? DemandType.Road : t == "water" ? DemandType.Water : DemandType.Power };
                if (dm.Type == DemandType.Road) { dm.A = S(x, "a")[0]; dm.B = S(x, "b")[0]; } else dm.Target = S(x, "target")[0];
                return dm;
            }).ToArray();
            L.Solutions = d.TryGetValue("solutions", out var so) ? ((List<object>)so).Select(r => ((List<object>)r).Cast<string>().ToArray()).ToArray() : new string[0][];
            if (d.TryGetValue("hints", out var h) && h is Dictionary<string, object> hd) { L.HintRule = S(hd, "rule"); L.HintClue = S(hd, "clue"); }
            if (d.TryGetValue("stats", out var st) && st is Dictionary<string, object> sd)
            {
                L.Shortest = I(sd, "shortest"); L.Distinct = I(sd, "distinct");
                if (sd.TryGetValue("greedy", out var gr) && gr is List<object> gl && gl.Count == 2) { L.GreedyWins = Convert.ToInt32(gl[0]); L.GreedyRuns = Convert.ToInt32(gl[1]); }
            }
            L.Index();
            return L;
        }
    }
}
