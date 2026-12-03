using System;
using System.Collections.Generic;
using System.Linq;

namespace TTBT.Core
{
    /// <summary>What a town cell holds outside the districts (Docs/Design/SURVEY_PLAN_BUILD.md §6).</summary>
    public enum TownTile { Grass, Street, River, Rock, House, Shop, Debris, Crates, Depot }

    /// <summary>One district placed in the town. Its level grid's (0,0) sits on town cell (OriginRow, OriginCol);
    /// the level's playable cells are its inner cells (1..H-2, 1..W-2), so the level's '#' border ring is town filler.</summary>
    public sealed class TownSite
    {
        public string Id; public int OriginRow, OriginCol, ParkRow, ParkCol, Chapter;
        public int Rows, Cols;   // the level's full size, border included (filled in by Bind)
        public int InnerTop => OriginRow + 1; public int InnerLeft => OriginCol + 1;
        public int InnerBottom => OriginRow + Rows - 2; public int InnerRight => OriginCol + Cols - 2;
        public bool ContainsInner(int r, int c) => r >= InnerTop && r <= InnerBottom && c >= InnerLeft && c <= InnerRight;
    }

    /// <summary>The town around the districts, read from Assets/_TTBT/Levels/town.json. Pure C#, no Unity.
    /// Town coordinates are plain (row, col) ints: Cell.Key only works up to 64 columns, the town may be wider.</summary>
    public sealed class TownData
    {
        public int Height, Width;
        public string[] Rows;
        public int DepotRow, DepotCol;
        public readonly List<TownSite> Sites = new List<TownSite>();

        /// <summary>Legend for town.json rows.</summary>
        public static TownTile TileOf(char ch) => ch switch
        {
            's' => TownTile.Street, 'w' => TownTile.River, 'r' => TownTile.Rock, 'h' => TownTile.House, 'm' => TownTile.Shop,
            'd' => TownTile.Debris, 'c' => TownTile.Crates, 'D' => TownTile.Depot, _ => TownTile.Grass,
        };

        public bool Inside(int r, int c) => r >= 0 && r < Height && c >= 0 && c < Width;
        public char Char(int r, int c) => Inside(r, c) ? Rows[r][c] : 'g';
        public TownTile Tile(int r, int c) => TileOf(Char(r, c));

        /// <summary>Ground height of a filler cell: digits 1-3 are grass hills, everything else is level 0.</summary>
        public int GroundHeight(int r, int c) { char ch = Char(r, c); return ch >= '1' && ch <= '3' ? ch - '0' : 0; }

        /// <summary>True for filler that stands taller than one height level (houses, shops, the depot).</summary>
        public static bool IsTall(TownTile t) => t == TownTile.House || t == TownTile.Shop || t == TownTile.Depot;

        public TownSite Site(string id) => Sites.FirstOrDefault(s => s.Id == id);
        public TownSite SiteAt(int r, int c) => Sites.FirstOrDefault(s => s.Rows > 0 && s.ContainsInner(r, c));

        /// <summary>Gives every site its level's size. Sites whose level is missing keep size 0 (Validate reports them).</summary>
        public void Bind(IEnumerable<LevelData> levels)
        {
            var byId = levels.ToDictionary(l => l.Id);
            foreach (var s in Sites) if (byId.TryGetValue(s.Id, out var l)) { s.Rows = l.Height; s.Cols = l.Width; }
        }

        // ---------------- validation (TTBT > Validate Town, and the Core tests) ----------------

        /// <summary>Every problem with the town layout, in plain sentences. Empty = valid. Call Bind first.</summary>
        public List<string> Validate(IEnumerable<LevelData> levels)
        {
            var errs = new List<string>(); var ids = new HashSet<string>(levels.Select(l => l.Id));
            if (Rows == null || Height == 0) { errs.Add("town has no rows"); return errs; }
            for (int r = 0; r < Height; r++) if (Rows[r].Length != Width) errs.Add($"row {r} is {Rows[r].Length} long, expected {Width}");
            if (!Inside(DepotRow, DepotCol) || Tile(DepotRow, DepotCol) != TownTile.Depot) errs.Add($"depot ({DepotRow},{DepotCol}) is not a 'D' cell");
            foreach (var g in Sites.GroupBy(s => s.Id).Where(g => g.Count() > 1)) errs.Add($"{g.Key} is placed {g.Count()} times");
            foreach (var s in Sites)
            {
                if (!ids.Contains(s.Id) || s.Rows == 0) { errs.Add($"{s.Id}: no such district in levels.json"); continue; }
                if (!Inside(s.OriginRow, s.OriginCol) || !Inside(s.OriginRow + s.Rows - 1, s.OriginCol + s.Cols - 1))
                    errs.Add($"{s.Id}: does not fit inside the town ({s.Rows}x{s.Cols} at ({s.OriginRow},{s.OriginCol}))");
                if (Tile(s.ParkRow, s.ParkCol) != TownTile.Street) errs.Add($"{s.Id}: park cell ({s.ParkRow},{s.ParkCol}) is not a street");
                else if (DistanceToRing(s, s.ParkRow, s.ParkCol) > 2) errs.Add($"{s.Id}: park cell ({s.ParkRow},{s.ParkCol}) is more than 2 cells from the district");
                // occlusion: tall filler draws in front of cells behind it (north/west) and rises about 1.5 units, i.e. ~6 diagonals.
                // So nothing tall may stand in the band south/east of a playable cell: dr, dc >= 0, dr + dc <= 5, |dc - dr| <= 1.
                for (int r = s.InnerTop; r <= s.InnerBottom; r++)
                    for (int c = s.InnerLeft; c <= s.InnerRight; c++)
                        for (int dr = 0; dr <= 5; dr++)
                            for (int dc = 0; dc <= 5 - dr; dc++)
                            {
                                if (dr + dc == 0 || Math.Abs(dc - dr) > 1) continue;
                                int nr = r + dr, nc = c + dc;
                                if (Inside(nr, nc) && SiteAt(nr, nc) == null && IsTall(Tile(nr, nc))) errs.Add($"{s.Id}: tall filler at ({nr},{nc}) hides playable cell ({r},{c})");
                            }
            }
            for (int i = 0; i < Sites.Count; i++)
                for (int j = i + 1; j < Sites.Count; j++)
                {
                    TownSite a = Sites[i], b = Sites[j];
                    if (a.Rows == 0 || b.Rows == 0) continue;
                    bool overlap = a.InnerTop <= b.InnerBottom && b.InnerTop <= a.InnerBottom && a.InnerLeft <= b.InnerRight && b.InnerLeft <= a.InnerRight;
                    if (overlap) errs.Add($"{a.Id} and {b.Id} overlap");
                }
            if (Inside(DepotRow, DepotCol))
                foreach (var s in Sites.Where(s => Tile(s.ParkRow, s.ParkCol) == TownTile.Street))
                    if (!StreetReachable(DepotRow, DepotCol, s.ParkRow, s.ParkCol)) errs.Add($"{s.Id}: park cell ({s.ParkRow},{s.ParkCol}) can't be reached by street from the depot");
            return errs.Distinct().ToList();
        }

        static int DistanceToRing(TownSite s, int r, int c)
        {
            int top = s.OriginRow, left = s.OriginCol, bottom = s.OriginRow + s.Rows - 1, right = s.OriginCol + s.Cols - 1;
            int dr = r < top ? top - r : r > bottom ? r - bottom : 0, dc = c < left ? left - c : c > right ? c - right : 0;
            return Math.Max(dr, dc);
        }

        /// <summary>Breadth-first search over street cells, starting from the streets next to the depot. (W2 replaces this with Pathfinder.)</summary>
        public bool StreetReachable(int fromRow, int fromCol, int toRow, int toCol)
        {
            var seen = new HashSet<int>(); var q = new Queue<(int, int)>();
            void Push(int r, int c) { if (Inside(r, c) && (Tile(r, c) == TownTile.Street || (r == fromRow && c == fromCol)) && seen.Add(r * 4096 + c)) q.Enqueue((r, c)); }
            Push(fromRow, fromCol);
            while (q.Count > 0)
            {
                var (r, c) = q.Dequeue(); if (r == toRow && c == toCol) return true;
                Push(r - 1, c); Push(r + 1, c); Push(r, c - 1); Push(r, c + 1);
            }
            return false;
        }

        // ---------------- JSON ----------------

        static int[] Pair(object o) { var l = (List<object>)o; return new[] { Convert.ToInt32(l[0]), Convert.ToInt32(l[1]) }; }

        public static TownData FromJson(string json)
        {
            var d = (Dictionary<string, object>)MiniJson.Parse(json);
            var t = new TownData { Rows = ((List<object>)d["rows"]).Cast<string>().ToArray() };
            t.Height = t.Rows.Length; t.Width = t.Height > 0 ? t.Rows[0].Length : 0;
            var dep = Pair(d["depot"]); t.DepotRow = dep[0]; t.DepotCol = dep[1];
            foreach (var o in (List<object>)d["sites"])
            {
                var s = (Dictionary<string, object>)o; var or = Pair(s["origin"]); var pk = Pair(s["park"]);
                t.Sites.Add(new TownSite { Id = (string)s["id"], OriginRow = or[0], OriginCol = or[1], ParkRow = pk[0], ParkCol = pk[1], Chapter = Convert.ToInt32(s["chapter"]) });
            }
            return t;
        }
    }
}
