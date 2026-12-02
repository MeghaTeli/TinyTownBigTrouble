namespace TTBT.Core
{
    public readonly struct Placement
    {
        public readonly PlaceResult Result;
        public readonly CellState After;
        public readonly bool IsUpgrade;     // road->ramp or pipe->pump: one command, one undo (TDD §3)
        public readonly Piece? OverBudgetPiece;
        public readonly string Warning;     // RampNotAdjacent: warn, never block
        public bool Ok => Result == PlaceResult.Ok;
        public Placement(PlaceResult r, CellState after = default, bool upgrade = false, Piece? over = null, string warn = null)
        { Result = r; After = after; IsUpgrade = upgrade; OverBudgetPiece = over; Warning = warn; }
    }

    /// <summary>Pure function: can this piece go on this cell, and the plain reason if not. Order follows TDD §3.</summary>
    public static class PlacementValidator
    {
        public static Placement Check(GridModel g, Cell cell, Piece piece)
        {
            var lv = g.Level; var kind = lv.Kind(cell); var cur = g.Get(cell);
            if (kind == CellKind.Block || kind == CellKind.Object) return new Placement(PlaceResult.NotPlaceable);

            if (Pieces.IsRoadLayer(piece))
            {
                bool wantRiver = piece == Piece.Bridge;
                if (wantRiver ? kind != CellKind.River : kind != CellKind.Land) return new Placement(PlaceResult.WrongTerrain);
                var road = Pieces.ToRoad(piece);
                if (cur.Road == road) return new Placement(PlaceResult.Occupied);
                bool upgrade = false;
                if (cur.Road != RoadKind.None)
                {
                    bool swap = (cur.Road == RoadKind.Road && road == RoadKind.Ramp) || (cur.Road == RoadKind.Ramp && road == RoadKind.Road);
                    if (!swap) return new Placement(PlaceResult.Occupied);
                    upgrade = true;
                }
                if (cur.Util == Utility.Pump) return new Placement(PlaceResult.PumpOnRoad);
                if (g.Remaining(piece) < 1) return new Placement(PlaceResult.OverBudget, over: piece);
                if (cur.Util != Utility.None && cur.Road == RoadKind.None && g.Remaining(Piece.Culvert) < 1) return new Placement(PlaceResult.OverBudget, over: Piece.Culvert);
                string warn = null;
                if (piece == Piece.Ramp)
                {
                    bool any = false;
                    for (int d = 0; d < 4; d++) { var n = cell.Step(d); var k = lv.Kind(n); if ((k == CellKind.Land || k == CellKind.Object) && lv.HeightOf(n) == lv.HeightOf(cell) + 1) any = true; }
                    if (!any) warn = "No neighbour is one level higher; this ramp joins nothing new.";
                }
                return new Placement(PlaceResult.Ok, new CellState(road, cur.Util), upgrade, warn: warn);
            }

            // utilities
            var util = Pieces.ToUtil(piece);
            if (kind == CellKind.River && piece == Piece.Pump) return new Placement(PlaceResult.WrongTerrain);
            if (cur.Util == util) return new Placement(PlaceResult.Occupied);
            bool up = false;
            if (cur.Util != Utility.None)
            {
                if (cur.Util == Utility.Pipe && util == Utility.Pump) up = true;
                else return new Placement(PlaceResult.Occupied);
            }
            if (kind == CellKind.River && cur.Road != RoadKind.Bridge) return new Placement(PlaceResult.NeedsBridge);
            if (piece == Piece.Pump && cur.Road != RoadKind.None) return new Placement(PlaceResult.PumpOnRoad);
            if (g.Remaining(piece) < 1) return new Placement(PlaceResult.OverBudget, over: piece);
            if (cur.Road != RoadKind.None && cur.Util == Utility.None && g.Remaining(Piece.Culvert) < 1) return new Placement(PlaceResult.OverBudget, over: Piece.Culvert);
            return new Placement(PlaceResult.Ok, new CellState(cur.Road, util), up);
        }

        /// <summary>Right-click removal: the utility first, then the road layer.</summary>
        public static bool Removal(GridModel g, Cell cell, out CellState after, out Piece removed)
        {
            var cur = g.Get(cell); after = cur; removed = Piece.Road;
            if (cur.Util != Utility.None) { after = new CellState(cur.Road, Utility.None); removed = Pieces.FromUtil(cur.Util); return true; }
            if (cur.Road != RoadKind.None) { after = CellState.Empty; removed = Pieces.FromRoad(cur.Road); return true; }
            return false;
        }

        public static string Sentence(Placement p, Piece piece)
        {
            switch (p.Result)
            {
                case PlaceResult.NotPlaceable: return "Rock or a fixed building. Nothing can go here.";
                case PlaceResult.WrongTerrain:
                    return piece switch
                    {
                        Piece.Road => "Roads go on land. Use a bridge on the river.",
                        Piece.Ramp => "Ramps go on land.",
                        Piece.Bridge => "Bridges go on the river.",
                        Piece.Pump => "Pumps go on land.",
                        _ => "Pipes and cables go on land, or on a bridge.",
                    };
                case PlaceResult.Occupied: return "This cell already holds that layer.";
                case PlaceResult.NeedsBridge: return "A pipe or cable over the river needs a bridge under it.";
                case PlaceResult.PumpOnRoad: return "A pump cannot share a cell with a road.";
                case PlaceResult.OverBudget:
                    return p.OverBudgetPiece == Piece.Culvert ? "No culverts left. Sharing a road cell spends a culvert."
                        : $"No {Budget.ToName(p.OverBudgetPiece ?? piece)}s left.";
                default: return p.Warning ?? "";
            }
        }
    }
}
