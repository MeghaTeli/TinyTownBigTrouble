using System.Collections.Generic;
using System.Linq;

namespace TTBT.Core
{
    public readonly struct HintPiece { public readonly Cell Cell; public readonly Piece Piece; public HintPiece(Cell c, Piece p) { Cell = c; Piece = p; } }

    /// <summary>TDD §5: step 1 rule, step 2 clue, step 3 one piece from the baked layout that overlaps the player's most.</summary>
    public static class HintService
    {
        static readonly Piece[] Pref = { Piece.Bridge, Piece.Road, Piece.Ramp, Piece.Pump, Piece.Pipe, Piece.Cable };

        public static HintPiece? NextPiece(GridModel g)
        {
            GridModel best = null; int bestScore = -1;
            foreach (var rows in g.Level.Solutions)
            {
                var s = GridModel.FromDrawing(g.Level, rows); int score = 0;
                foreach (var kv in s.Occupied)
                {
                    var c = g.Get(kv.Key);
                    if (c.Road == kv.Value.Road && c.Road != RoadKind.None) score++;
                    if (c.Util == kv.Value.Util && c.Util != Utility.None) score++;
                }
                if (score > bestScore) { bestScore = score; best = s; }
            }
            if (best == null) return null;
            var cands = new List<(Cell cell, Piece p, bool upgrade)>();
            foreach (var kv in best.Occupied.OrderBy(k => k.Key.Key))
            {
                var c = g.Get(kv.Key);
                if (kv.Value.Road != RoadKind.None && c.Road != kv.Value.Road) cands.Add((kv.Key, Pieces.FromRoad(kv.Value.Road), c.Road != RoadKind.None));
                if (kv.Value.Util != Utility.None && c.Util != kv.Value.Util) cands.Add((kv.Key, Pieces.FromUtil(kv.Value.Util), c.Util != Utility.None));
            }
            foreach (var x in cands.OrderBy(x => x.upgrade ? 1 : 0).ThenBy(x => System.Array.IndexOf(Pref, x.p)))
                if (PlacementValidator.Check(g, x.cell, x.p).Ok) return new HintPiece(x.cell, x.p);
            return null;
        }
    }
}
