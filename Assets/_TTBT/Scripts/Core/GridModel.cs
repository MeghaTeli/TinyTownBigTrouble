using System.Collections.Generic;

namespace TTBT.Core
{
    /// <summary>Mutable per-cell state on top of an immutable LevelData. No rules live here.</summary>
    public sealed class GridModel
    {
        public readonly LevelData Level;
        readonly Dictionary<Cell, CellState> _cells = new Dictionary<Cell, CellState>();
        public event System.Action Changed;

        public GridModel(LevelData level) { Level = level; }

        public CellState Get(Cell c) => _cells.TryGetValue(c, out var s) ? s : CellState.Empty;

        public void Set(Cell c, CellState s, bool notify = true)
        {
            if (s.IsEmpty) _cells.Remove(c); else _cells[c] = s;
            if (notify) Changed?.Invoke();
        }

        public IEnumerable<KeyValuePair<Cell, CellState>> Occupied => _cells;
        public int OccupiedCount => _cells.Count;

        public void Clear() { _cells.Clear(); Changed?.Invoke(); }

        public Budget Used()
        {
            var n = new Budget();
            foreach (var s in _cells.Values)
            {
                if (s.Road != RoadKind.None) n[Pieces.FromRoad(s.Road)]++;
                if (s.Util != Utility.None) n[Pieces.FromUtil(s.Util)]++;
                if (s.HasCulvert) n[Piece.Culvert]++;
            }
            return n;
        }

        public int Remaining(Piece p) => Level.Budget[p] - Used()[p];

        /// <summary>Utility as the networks see it: a fixed pump 'P' is always a pump.</summary>
        public Utility UtilAt(Cell c) => Level.Char(c) == 'P' ? Utility.Pump : Get(c).Util;

        public GridModel Clone()
        {
            var g = new GridModel(Level);
            foreach (var kv in _cells) g._cells[kv.Key] = kv.Value;
            return g;
        }

        /// <summary>Reads a solution drawing (LDD legend: = / B o + U % &, plus $ and ! for a ramp sharing with a pipe or cable).</summary>
        public static GridModel FromDrawing(LevelData lv, string[] rows)
        {
            var g = new GridModel(lv);
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                {
                    var cell = new Cell(r, c); bool river = lv.Kind(cell) == CellKind.River;
                    var bridgeOr = river ? RoadKind.Bridge : RoadKind.None;
                    CellState? s = rows[r][c] switch
                    {
                        '=' => new CellState(RoadKind.Road, Utility.None),
                        '/' => new CellState(RoadKind.Ramp, Utility.None),
                        'B' => new CellState(RoadKind.Bridge, Utility.None),
                        'o' => new CellState(bridgeOr, Utility.Pipe),
                        '+' => new CellState(bridgeOr, Utility.Cable),
                        'U' => new CellState(RoadKind.None, Utility.Pump),
                        '%' => new CellState(river ? RoadKind.Bridge : RoadKind.Road, Utility.Pipe),
                        '&' => new CellState(river ? RoadKind.Bridge : RoadKind.Road, Utility.Cable),
                        '$' => new CellState(RoadKind.Ramp, Utility.Pipe),   // extension: ramp + pipe through a culvert
                        '!' => new CellState(RoadKind.Ramp, Utility.Cable),  // extension: ramp + cable through a culvert
                        _ => null,
                    };
                    if (s.HasValue) g._cells[cell] = s.Value;
                }
            return g;
        }
    }
}
