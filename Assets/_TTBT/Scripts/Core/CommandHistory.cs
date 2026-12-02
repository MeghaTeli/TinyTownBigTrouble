using System.Collections.Generic;

namespace TTBT.Core
{
    public sealed class CellChange { public Cell Cell; public CellState Before, After; }

    public sealed class Command
    {
        public readonly List<CellChange> Changes = new List<CellChange>();
        public string Label;
        public static Command Single(Cell c, CellState before, CellState after, string label)
        { var cmd = new Command { Label = label }; cmd.Changes.Add(new CellChange { Cell = c, Before = before, After = after }); return cmd; }
    }

    /// <summary>TDD §5: stores before/after states; undo and redo never re-run placement rules, so they cannot diverge.
    /// Budget is derived from the grid, so restoring cells restores budgets (QA UR-01/02).</summary>
    public sealed class CommandHistory
    {
        readonly Stack<Command> _undo = new Stack<Command>(), _redo = new Stack<Command>();
        public int UndoCount => _undo.Count; public int RedoCount => _redo.Count;

        public void Do(GridModel g, Command c)
        {
            foreach (var ch in c.Changes) g.Set(ch.Cell, ch.After, false);
            _undo.Push(c); _redo.Clear(); // UR-04
            g.Set(c.Changes[0].Cell, c.Changes[0].After); // single notify
        }

        public bool Undo(GridModel g)
        {
            if (_undo.Count == 0) return false;
            var c = _undo.Pop();
            for (int i = c.Changes.Count - 1; i >= 0; i--) g.Set(c.Changes[i].Cell, c.Changes[i].Before, i == 0);
            _redo.Push(c); return true;
        }

        public bool Redo(GridModel g)
        {
            if (_redo.Count == 0) return false;
            var c = _redo.Pop();
            for (int i = 0; i < c.Changes.Count; i++) g.Set(c.Changes[i].Cell, c.Changes[i].After, i == c.Changes.Count - 1);
            _undo.Push(c); return true;
        }

        public void Clear() { _undo.Clear(); _redo.Clear(); }
    }
}
