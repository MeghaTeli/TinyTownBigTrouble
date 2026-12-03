using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Owns the current district: grid, history, simulation, stats and the save. No drawing, no input.</summary>
    [DefaultExecutionOrder(-100)]
    public sealed class GameSession : MonoBehaviour
    {
        public static GameSession I { get; private set; }

        public enum PreviewScreen { Title, DistrictMap, InDistrict }
        [Header("Scene preview (editor only; apply with TTBT > 5. Refresh Scene Preview)")]
        [Tooltip("District shown in the scene before you press Play, e.g. T1, M4, E1.")] public string previewDistrict = "E1";
        [Tooltip("Which screen's UI is switched on in the preview. The other screens are built too, just inactive.")] public PreviewScreen previewScreen = PreviewScreen.InDistrict;
        [Tooltip("On: the district's verified solution is placed (pipes, cables, lit buildings). Off: the storm-damaged start state.")] public bool previewSolved = true;

        public List<LevelData> Levels { get; private set; }
        public LevelData Level { get; private set; }
        public GridModel Grid { get; private set; }
        public CommandHistory History { get; } = new CommandHistory();
        public SimResult Sim { get; private set; }
        public Piece Tool { get; set; } = Piece.Road;
        public ProgressSave Save { get; private set; }
        public int HintStep { get; private set; }
        public string HintText { get; private set; }

        public int Placements, Undos, Resets, HintsUsed; float _t0; bool _solvedShown;

        /// <summary>Survey, Plan, Build (Docs/Design/SURVEY_PLAN_BUILD.md §5.2–5.3): in the town a working plan is not yet a repair.
        /// While DeferSolve is on, a solved plan only enables Build; the district counts as solved (save, solved card, clear sky)
        /// when Build() is called. Off for districts that are not in the town, which keep the old instant flow.</summary>
        public bool DeferSolve { get; set; }
        /// <summary>The plan has been built: it is locked (no edits) until the district is loaded again.</summary>
        public bool Built { get; private set; }
        /// <summary>The district is repaired: solved, and built when building is needed.</summary>
        public bool Restored => Sim != null && Sim.Solved && (Built || !DeferSolve);
        public event Action BuiltEvent;
        /// <summary>The crew is building (W4): the plan is locked and BuiltGrid holds the pieces finished so far.</summary>
        public bool Building { get; private set; }
        public GridModel BuiltGrid { get; private set; }
        public SimResult BuiltSim { get; private set; }
        /// <summary>What the town shows: while building, only the finished pieces carry water and power.</summary>
        public SimResult ShownSim => Building ? BuiltSim : Sim;
        public event Action BuildStarted;

        public event Action LevelLoaded, Simulated, Solved;
        public event Action<string> Toast;
        public event Action<string> Sfx;              // AudioDirector listens
        public event Action<Cell> HintFlash;
        /// <summary>A piece was placed (false) or removed (true) at this district cell by the player or a hint. The foreman walks there.</summary>
        public event Action<Cell, bool> Worked;

        string SavePath => Path.Combine(Application.persistentDataPath, "ttbt_save.json");

        void Awake() => Init();

        /// <summary>Edit-mode setup for the scene preview: same data as Play, no save file read or written.</summary>
        public LevelData EditorPreview()
        {
            I = this; Levels = LevelData.ListFromJson(TTBTAssets.I.levelsJson.text); Save = ProgressSave.FromJson(null, out _);
            var d = Levels.FirstOrDefault(x => x.Id == previewDistrict) ?? Levels[0];
            if (previewSolved) LoadBackdrop(d); else Load(d);
            return d;
        }

        void Init()
        {
            I = this;
            Levels = LevelData.ListFromJson(TTBTAssets.I.levelsJson.text);
            string json = File.Exists(SavePath) ? File.ReadAllText(SavePath) : null;
            Save = ProgressSave.FromJson(json, out var notice);
            if (notice != null) Debug.LogWarning(notice); // HUD shows it once via Toast after start
            _pendingNotice = notice;
        }
        string _pendingNotice;
        void Start() { if (_pendingNotice != null) Toast?.Invoke(_pendingNotice); }

        public void WriteSave() { try { File.WriteAllText(SavePath, Save.ToJson()); } catch (Exception e) { Debug.LogError(e); } }

        public void Load(LevelData d)
        {
            Level = d; Grid = new GridModel(d); History.Clear(); HintStep = 0; HintText = null; _solvedShown = false; Built = false; Building = false; BuiltGrid = null; BuiltSim = null;
            DeferSolve = Application.isPlaying && ModeController.I && TownView.SiteFor(d.Id) != null;   // in the town: plan, then build
            Placements = Undos = Resets = HintsUsed = 0; _t0 = Time.realtimeSinceStartup;
            Tool = Pieces.Placeable.FirstOrDefault(p => d.Budget[p] > 0);
            Sim = Simulation.Run(Grid);
            LevelLoaded?.Invoke(); Simulated?.Invoke();
        }

        /// <summary>Runs on every placement and every undo (TDD §7: microseconds for 60 cells).</summary>
        void Resimulate()
        {
            var prev = Sim; Sim = Simulation.Run(Grid);
            for (int i = 0; i < Sim.Verdicts.Length; i++)
            {
                if (Sim.Verdicts[i] && !prev.Verdicts[i])
                {
                    Sfx?.Invoke("SFX/sfx_demand_met");
                    if (Level.Demands[i].Type == DemandType.Water) Sfx?.Invoke("SFX/sfx_water_arrives");
                    if (Level.Demands[i].Type == DemandType.Power) Sfx?.Invoke("SFX/sfx_power_on");
                }
                else if (!Sim.Verdicts[i] && prev.Verdicts[i]) Sfx?.Invoke("SFX/sfx_demand_lost");
            }
            Simulated?.Invoke();
            if (Sim.Solved && !_solvedShown && !DeferSolve) OnSolved();
        }

        public Placement Preview(Cell c) => PlacementValidator.Check(Grid, c, Tool);

        /// <summary>Starts building the plan (§5.3). CrewDirector runs the crew and calls BuildPiece for each finished job, then FinishBuild.
        /// Without a crew in the scene the build finishes at once.</summary>
        public void Build()
        {
            if (Built || Building || Sim == null || !Sim.Solved) return;
            Building = true; BuiltGrid = new GridModel(Level); BuiltSim = Simulation.Run(BuiltGrid);
            Sfx?.Invoke("SFX/sfx_place");
            BuildStarted?.Invoke(); Simulated?.Invoke();
            if (!CrewDirector.I) FinishBuild();
        }

        /// <summary>One crew job is done: that layer of that cell is now real.</summary>
        public void BuildPiece(BuildJob job)
        {
            if (!Building) return;
            BuiltGrid.Set(job.Cell, job.After); BuiltSim = Simulation.Run(BuiltGrid);
            Simulated?.Invoke();
        }

        /// <summary>The last piece is done (or Skip): the district is repaired.</summary>
        public void FinishBuild()
        {
            if (!Building) return;
            Building = false; Built = true; BuiltGrid = null; BuiltSim = null;
            Sfx?.Invoke("SFX/sfx_place");
            BuiltEvent?.Invoke(); Simulated?.Invoke();
            if (!_solvedShown) OnSolved();
        }

        bool Locked() { if (!Built && !Building) return false; Toast?.Invoke("This district is built. Load it again from the district list to plan it anew."); return true; }

        public void PlaceAt(Cell c)
        {
            if (Locked()) return;
            var p = PlacementValidator.Check(Grid, c, Tool);
            if (!p.Ok) { Sfx?.Invoke("SFX/sfx_invalid"); Toast?.Invoke(PlacementValidator.Sentence(p, Tool)); return; }
            History.Do(Grid, Command.Single(c, Grid.Get(c), p.After, Tool.ToString()));
            Placements++; Sfx?.Invoke(p.IsUpgrade ? "SFX/sfx_upgrade" : "SFX/sfx_place"); Worked?.Invoke(c, false); Resimulate();
        }

        public void RemoveAt(Cell c)
        {
            if (Locked()) return;
            if (!PlacementValidator.Removal(Grid, c, out var after, out _)) return;
            History.Do(Grid, Command.Single(c, Grid.Get(c), after, "remove"));
            Placements++; Sfx?.Invoke("SFX/sfx_remove"); Worked?.Invoke(c, true); Resimulate();
        }

        public void Undo() { if (Built || Building) return; if (History.Undo(Grid)) { Undos++; Sfx?.Invoke("SFX/sfx_undo"); Resimulate(); } }
        public void Redo() { if (Built || Building) return; if (History.Redo(Grid)) { Sfx?.Invoke("SFX/sfx_redo"); Resimulate(); } }

        public void ResetDistrict()
        {
            if (Locked() || (Grid.OccupiedCount == 0 && History.UndoCount == 0)) return;
            Grid = new GridModel(Level); History.Clear(); Resets++; HintStep = 0; HintText = null;
            Sfx?.Invoke("SFX/sfx_reset"); LevelLoaded?.Invoke(); Resimulate();
        }

        public void NextHint()
        {
            if (Locked()) return;
            HintStep = Math.Min(3, HintStep + 1); HintsUsed = Math.Max(HintsUsed, HintStep);
            if (HintStep == 1) HintText = "<b>Rule.</b> " + Level.HintRule;
            else if (HintStep == 2) HintText = "<b>Clue.</b> " + Level.HintClue;
            else
            {
                var h = HintService.NextPiece(Grid);
                if (!h.HasValue) HintText = "<b>Piece.</b> Your layout already holds every piece of a valid answer that can be placed now. Remove pieces that are not part of it.";
                else
                {
                    var hp = h.Value; var p = PlacementValidator.Check(Grid, hp.Cell, hp.Piece);
                    History.Do(Grid, Command.Single(hp.Cell, Grid.Get(hp.Cell), p.After, "hint")); // QA UR-09: undo removes it
                    HintText = $"<b>Piece.</b> {hp.Piece} at {hp.Cell} is part of a verified layout. Placed for you; undo removes it.";
                    HintFlash?.Invoke(hp.Cell); Worked?.Invoke(hp.Cell, false); Resimulate();
                }
            }
            Sfx?.Invoke("SFX/sfx_hint"); Simulated?.Invoke();
        }

        void OnSolved()
        {
            _solvedShown = true;
            Save.Record(Level.Id, new ProgressSave.Entry { Hints = HintsUsed, Undos = Undos, Resets = Resets, Placements = Placements, Ms = (long)((Time.realtimeSinceStartup - _t0) * 1000) });
            WriteSave();
            Sfx?.Invoke("SFX/sfx_solved"); Sfx?.Invoke("SFX/sfx_town_restored");
            Solved?.Invoke();
        }

        public void UiSfx(string key) => Sfx?.Invoke(key);

        /// <summary>Title-screen backdrop: a finished district, no input, no saving.</summary>
        public void LoadBackdrop(LevelData d)
        {
            Level = d; Grid = d.Solutions.Length > 0 ? GridModel.FromDrawing(d, d.Solutions[0]) : new GridModel(d); History.Clear(); _solvedShown = true; Built = true; Building = false; BuiltGrid = null; BuiltSim = null;
            Sim = Simulation.Run(Grid); LevelLoaded?.Invoke(); Simulated?.Invoke();
        }

        public float ElapsedSeconds => Time.realtimeSinceStartup - _t0;

        public LevelData NextUnlocked()
        {
            int i = Levels.IndexOf(Level);
            for (int k = i + 1; k < Levels.Count; k++) if (Save.IsUnlocked(Levels[k])) return Levels[k];
            return null;
        }

        /// <summary>0 = calm, 1 = full storm. Drives rain, ambience and lighting.</summary>
        public float StormLevel
        {
            get
            {
                if (Sim == null || Level == null) return 0.85f;
                if (Restored) return 0.05f;
                // in the town a plan changes nothing outside; while building, the finished networks ease the storm
                var shown = Building ? BuiltSim : DeferSolve ? null : Sim;
                float met = shown == null ? 0f : shown.Verdicts.Count(v => v) / (float)Mathf.Max(1, shown.Verdicts.Length);
                return 1f - met * 0.6f;
            }
        }
    }
}
