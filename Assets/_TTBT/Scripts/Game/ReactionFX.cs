using System.Collections.Generic;
using System.Linq;
using TTBT.Core;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>The town answers what you build (Docs/Design/SURVEY_PLAN_BUILD.md §5.6): a dust puff where road goes down,
    /// a splash where water newly arrives, sparks where power newly reaches, and a warm burst when a building comes back.
    /// It compares each simulation with the one before, so place, remove, undo, redo and hints all react the same way.
    /// Particles are made in code (no art); Reduce motion turns them off.</summary>
    public sealed class ReactionFX : MonoBehaviour
    {
        public BoardView Board;
        GameSession S => GameSession.I;
        ParticleSystem _dust, _splash, _spark, _glow;
        Dictionary<Cell, CellState> _cells = new Dictionary<Cell, CellState>();
        HashSet<Cell> _wet = new HashSet<Cell>(), _live = new HashSet<Cell>();
        bool[] _verdicts = new bool[0]; bool _skip = true;
        static Texture2D _dot;

        void OnEnable() { S.LevelLoaded += OnLoaded; S.Simulated += OnSimulated; S.BuildStarted += OnLoaded; S.BuiltEvent += OnLoaded; }
        void OnDisable() { if (S) { S.LevelLoaded -= OnLoaded; S.Simulated -= OnSimulated; S.BuildStarted -= OnLoaded; S.BuiltEvent -= OnLoaded; } }

        void Awake()
        {
            _dust = Make("Dust", new Color(0.62f, 0.55f, 0.46f, 0.7f), 0.55f, 0.16f, 0.9f, -0.15f);
            _splash = Make("Splash", new Color(0.55f, 0.78f, 0.95f, 0.85f), 0.45f, 0.07f, 1.4f, 2.2f);
            _spark = Make("Sparks", new Color(1f, 0.82f, 0.35f, 1f), 0.35f, 0.045f, 2.0f, 1.2f);
            _glow = Make("Glow", new Color(1f, 0.86f, 0.55f, 0.55f), 0.9f, 0.6f, 0.15f, -0.05f);
        }

        void OnLoaded() { _skip = true; }   // a new district or a reset: take a fresh snapshot, no effects

        void OnSimulated()
        {
            if (!Board || S.Grid == null || S.Sim == null) return;
            // while building, react to the crew finishing pieces (BuiltGrid), not to the plan
            var grid = S.Building ? S.BuiltGrid : S.Grid; var sim = S.ShownSim;
            var now = grid.Occupied.ToDictionary(kv => kv.Key, kv => kv.Value);
            bool fx = !_skip && Application.isPlaying && !(S.Save != null && S.Save.ReduceMotion);
            if (fx)
            {
                foreach (var kv in now)
                {
                    _cells.TryGetValue(kv.Key, out var before);
                    if (before.Equals(kv.Value)) continue;
                    var p = Board.CellWorld(kv.Key, 0.02f);
                    if (kv.Value.Road != before.Road) Burst(_dust, p, kv.Value.Road == RoadKind.Bridge ? 10 : 16, 0.18f);
                    if (kv.Value.Util != before.Util) Burst(_dust, p + new Vector3(0, 0.05f, 0), 6, 0.08f);
                }
                foreach (var c in _cells.Keys.Where(c => !now.ContainsKey(c))) Burst(_dust, Board.CellWorld(c, 0.02f), 6, 0.12f);   // removed
                foreach (var c in sim.Wet.Where(c => !_wet.Contains(c))) Burst(_splash, Board.CellWorld(c, 0.05f), 7, 0.05f);
                foreach (var c in sim.Live.Where(c => !_live.Contains(c))) Burst(_spark, Board.CellWorld(c, 0.2f), 8, 0.03f);
                foreach (var c in sim.Powered.Where(c => !_live.Contains(c) && !_wet.Contains(c))) Burst(_spark, Board.CellWorld(c, 0.15f), 6, 0.03f);
                var lv = S.Level; var v = sim.Verdicts;
                for (int i = 0; i < v.Length && i < _verdicts.Length; i++)
                    if (v[i] && !_verdicts[i])
                        foreach (var letter in new[] { lv.Demands[i].A, lv.Demands[i].B, lv.Demands[i].Target })
                            foreach (var b in lv.Objects(letter)) Burst(_glow, Board.CellWorld(b, 0.45f), 3, 0.05f);
            }
            _cells = now; _wet = new HashSet<Cell>(sim.Wet); _live = new HashSet<Cell>(sim.Live);
            _verdicts = (bool[])sim.Verdicts.Clone(); _skip = false;
        }

        static void Burst(ParticleSystem ps, Vector3 at, int count, float spread)
        {
            var e = new ParticleSystem.EmitParams { applyShapeToPosition = true };
            for (int i = 0; i < count; i++)
            {
                e.position = at + (Vector3)(Random.insideUnitCircle * spread);
                ps.Emit(e, 1);
            }
        }

        ParticleSystem Make(string name, Color color, float life, float size, float speed, float gravity)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.7f, life); main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size); main.startColor = color; main.gravityModifier = gravity; main.maxParticles = 400;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.01f; sh.rotation = new Vector3(-90, 0, 0);
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = g;
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 0.6f, 1, 1.3f));
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sortingOrder = 100;   // above the depth-sorted world (order 0)
            var mat = new Material(TTBTAssets.I.rainMaterial ? TTBTAssets.I.rainMaterial : new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"))) { name = "TTBT_FX_" + name, mainTexture = Dot() };
            r.sharedMaterial = mat;
            return ps;
        }

        /// <summary>A soft round dot for every effect.</summary>
        static Texture2D Dot()
        {
            if (_dot) return _dot;
            const int N = 32; _dot = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2 - 1, dy = (y + 0.5f) / N * 2 - 1; float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    _dot.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
            _dot.Apply(); return _dot;
        }
    }
}
