using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Every sprite, clip, font and the level file in one asset. Filled by the menu
    /// "TTBT > Rebuild Asset Library" (Editor/AssetLibraryBuilder.cs) — you never wire these by hand.</summary>
    [CreateAssetMenu(menuName = "TTBT/Asset Library", fileName = "TTBTAssets")]
    public sealed class TTBTAssets : ScriptableObject
    {
        [Serializable] public struct SpriteEntry { public string key; public Sprite sprite; }
        [Serializable] public struct ClipEntry { public string key; public AudioClip clip; }

        public TextAsset levelsJson;
        [Tooltip("The town around the districts (Levels/town.json). Docs/Design/SURVEY_PLAN_BUILD.md §6.")] public TextAsset townJson;
        public Font headingFont, bodyFont, bodyBoldFont;
        [Tooltip("Saved TextMeshPro font assets (made by TTBT > 2). Scene-baked UI needs saved fonts or its text goes blank after a reload.")]
        public TMP_FontAsset headingTMP, bodyTMP, bodyBoldTMP;
        [Tooltip("Saved materials for pipe/cable lines and rain, so baked scene objects keep them.")]
        public Material lineMaterial, rainMaterial;
        public List<SpriteEntry> sprites = new List<SpriteEntry>();
        public List<ClipEntry> clips = new List<ClipEntry>();

        Dictionary<string, Sprite> _s; Dictionary<string, AudioClip> _c;

        public Sprite Sprite(string key)
        {
            IndexSprites();
            if (_s.TryGetValue(key, out var sp)) return sp;
            Debug.LogWarning($"[TTBT] Missing sprite '{key}'. Run TTBT > Rebuild Asset Library.");
            return _s[key] = null;
        }

        void IndexSprites() { if (_s == null) { _s = new Dictionary<string, Sprite>(); foreach (var e in sprites) _s[e.key] = e.sprite; } }

        /// <summary>Like Sprite, but null without a warning (optional art such as actor frames).</summary>
        public Sprite TrySprite(string key)
        {
            IndexSprites();
            return _s.TryGetValue(key, out var sp) ? sp : null;
        }

        public AudioClip Clip(string key)
        {
            if (_c == null) { _c = new Dictionary<string, AudioClip>(); foreach (var e in clips) _c[e.key] = e.clip; }
            return _c.TryGetValue(key, out var c) ? c : null;
        }

        static TTBTAssets _inst;
        public static TTBTAssets I => _inst ? _inst : (_inst = Resources.Load<TTBTAssets>("TTBTAssets"));
    }

    /// <summary>Projection from TDD §6, in world units: a 256x128 px tile at 256 PPU is 1 x 0.5 units; one height level is 32 px.</summary>
    public static class Iso
    {
        public const float HalfW = 0.5f, HalfH = 0.25f, Step = 0.125f;

        public static Vector3 CellToWorld(int row, int col, int height) =>
            new Vector3((col - row) * HalfW, -(col + row) * HalfH + height * Step, 0f);

        /// <summary>Draw order key (row + col, row, layer) — TDD §6. Layers 0..19 inside one cell.
        /// Row is weighted by 128 (was 32) so towns up to 128 rows keep diagonals apart. Linear in row and col,
        /// so a district at town origin (r0, c0) adds the constant <see cref="OriginOffset"/> to every local order.</summary>
        public static int Order(int row, int col, int layer) => ((row + col) * 128 + row) * 20 + layer;

        public static int OriginOffset(int row0, int col0) => ((row0 + col0) * 128 + row0) * 20;

        /// <summary>World z for a draw order (Docs/Design/SURVEY_PLAN_BUILD.md §7.2, plan A). Every world sprite keeps
        /// sortingOrder 0; with the 2D renderer's orthographic transparency sort, a nearer z draws later. The town
        /// overflows Unity's 16-bit sortingOrder (max 32767); z does not. 5e-5 per step keeps a 128x128 town within ±33.</summary>
        public const float DepthStep = 5e-5f;
        public static float Depth(int order) => -order * DepthStep;

        /// <summary>Moves every renderer under root from sortingOrder to z depth (orders shifted by offset).
        /// Line renderers draw in world space, so their z is remembered in lineZ and applied when their points are set.</summary>
        public static void ApplyDepth(Transform root, int offset, Dictionary<LineRenderer, float> lineZ = null)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                float z = Depth(r.sortingOrder + offset); r.sortingOrder = 0;
                if (r is LineRenderer lr) { if (lineZ != null) lineZ[lr] = z; continue; }
                var t = r.transform; var p = t.position; t.position = new Vector3(p.x, p.y, z);
            }
        }

        public static bool InsideDiamond(Vector2 p, Vector3 centre) =>
            Mathf.Abs(p.x - centre.x) / HalfW + Mathf.Abs(p.y - centre.y) / HalfH <= 1f;
    }

    public static class Layer
    {
        public const int Terrain = 0, Tint = 1, Road = 2, RailBack = 3, Pipe = 4, Culvert = 5, RailFront = 6, Wire = 7, Pole = 8, Pump = 9, Building = 10, BuildingLit = 11, Height = 12, Arrow = 13, Ghost = 14, GhostPiece = 15, Actor = 17;
    }
}
