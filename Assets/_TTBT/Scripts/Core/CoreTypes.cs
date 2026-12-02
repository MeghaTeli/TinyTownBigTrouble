// Tiny Town Big Trouble — rules core. Plain C#, no UnityEngine reference (see TTBT.Core.asmdef).
// Mirrors WebBuild/js/core.js and Tools/solver/ttbt.py. Coordinates are (row, col) including the border.
using System;
using System.Collections.Generic;

namespace TTBT.Core
{
    public enum CellKind { Land, River, Block, Object }
    public enum RoadKind { None, Road, Ramp, Bridge }
    public enum Utility { None, Pipe, Cable, Pump }
    public enum Piece { Road, Ramp, Bridge, Pipe, Cable, Pump, Culvert }
    public enum DemandType { Road, Water, Power }

    /// <summary>Reason codes from TDD §3, in check order.</summary>
    public enum PlaceResult { Ok, NotPlaceable, WrongTerrain, Occupied, NeedsBridge, PumpOnRoad, OverBudget }

    public enum FrontierReason { None, AboveReservoir, TooHigh, PumpUnpowered, HeightGap, NoRamp }

    public readonly struct Cell : IEquatable<Cell>
    {
        public readonly int Row, Col;
        public Cell(int row, int col) { Row = row; Col = col; }
        public Cell Step(int dir) => dir switch { 0 => new Cell(Row - 1, Col), 1 => new Cell(Row, Col + 1), 2 => new Cell(Row + 1, Col), _ => new Cell(Row, Col - 1) };
        public bool Equals(Cell o) => Row == o.Row && Col == o.Col;
        public override bool Equals(object o) => o is Cell c && Equals(c);
        public override int GetHashCode() => Row * 64 + Col;
        public int Key => Row * 64 + Col;
        public override string ToString() => $"({Row},{Col})";
        public static readonly string[] DirNames = { "N", "E", "S", "W" };
    }

    /// <summary>What a cell holds. A culvert is implied when Road != None and Util != None (TDD §2).</summary>
    public readonly struct CellState : IEquatable<CellState>
    {
        public readonly RoadKind Road; public readonly Utility Util;
        public CellState(RoadKind road, Utility util) { Road = road; Util = util; }
        public bool IsEmpty => Road == RoadKind.None && Util == Utility.None;
        public bool HasCulvert => Road != RoadKind.None && Util != Utility.None;
        public static readonly CellState Empty = new CellState(RoadKind.None, Utility.None);
        public bool Equals(CellState o) => Road == o.Road && Util == o.Util;
        public override bool Equals(object o) => o is CellState s && Equals(s);
        public override int GetHashCode() => (int)Road * 8 + (int)Util;
        public override string ToString() => $"{Road}/{Util}";
    }

    [Serializable]
    public sealed class Demand
    {
        public DemandType Type;
        public char A, B;      // road endpoints (building letters)
        public char Target;    // water / power target
        public static string Name(char c) => c switch { 'H' => "Home", 'M' => "Market", 'C' => "Clinic", 'L' => "Mill", 'R' => "Reservoir", 'G' => "Generator", 'P' => "Fixed pump", _ => c.ToString() };
        public string Label => Type switch
        {
            DemandType.Road => $"Road: {Name(A)} to {Name(B)}",
            DemandType.Water => $"Water: {Name(Target)}",
            _ => $"Power: {Name(Target)}",
        };
        public bool Involves(char letter) => Type == DemandType.Road ? (A == letter || B == letter) : Target == letter;
    }

    public sealed class Budget
    {
        readonly int[] _n = new int[7];
        public int this[Piece p] { get => _n[(int)p]; set => _n[(int)p] = value; }
        public int Total { get { int t = 0; foreach (var v in _n) t += v; return t; } }
        public Budget Clone() { var b = new Budget(); Array.Copy(_n, b._n, 7); return b; }
        public static Piece? FromName(string s) => s switch
        {
            "road" => Piece.Road, "ramp" => Piece.Ramp, "bridge" => Piece.Bridge, "pipe" => Piece.Pipe,
            "cable" => Piece.Cable, "pump" => Piece.Pump, "culvert" => Piece.Culvert, _ => (Piece?)null
        };
        public static string ToName(Piece p) => p.ToString().ToLowerInvariant();
    }

    public static class Pieces
    {
        public static bool IsRoadLayer(Piece p) => p == Piece.Road || p == Piece.Ramp || p == Piece.Bridge;
        public static RoadKind ToRoad(Piece p) => p switch { Piece.Road => RoadKind.Road, Piece.Ramp => RoadKind.Ramp, Piece.Bridge => RoadKind.Bridge, _ => RoadKind.None };
        public static Utility ToUtil(Piece p) => p switch { Piece.Pipe => Utility.Pipe, Piece.Cable => Utility.Cable, Piece.Pump => Utility.Pump, _ => Utility.None };
        public static Piece FromRoad(RoadKind r) => r switch { RoadKind.Road => Piece.Road, RoadKind.Ramp => Piece.Ramp, _ => Piece.Bridge };
        public static Piece FromUtil(Utility u) => u switch { Utility.Pipe => Piece.Pipe, Utility.Cable => Piece.Cable, _ => Piece.Pump };
        public static readonly Piece[] Placeable = { Piece.Road, Piece.Ramp, Piece.Bridge, Piece.Pipe, Piece.Cable, Piece.Pump };
    }
}
