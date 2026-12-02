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
            if (_s == null) { _s = new Dictionary<string, Sprite>(); foreach (var e in sprites) _s[e.key] = e.sprite; }
            if (_s.TryGetValue(key, out var sp)) return sp;
            Debug.LogWarning($"[TTBT] Missing sprite '{key}'. Run TTBT > Rebuild Asset Library.");
            return _s[key] = null;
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

        /// <summary>Draw order key (row + col, row, layer) — TDD §6. Layers 0..19 inside one cell.</summary>
        public static int Order(int row, int col, int layer) => ((row + col) * 32 + row) * 20 + layer;

        public static bool InsideDiamond(Vector2 p, Vector3 centre) =>
            Mathf.Abs(p.x - centre.x) / HalfW + Mathf.Abs(p.y - centre.y) / HalfH <= 1f;
    }

    public static class Layer
    {
        public const int Terrain = 0, Tint = 1, Road = 2, RailBack = 3, Pipe = 4, Culvert = 5, RailFront = 6, Wire = 7, Pole = 8, Pump = 9, Building = 10, BuildingLit = 11, Height = 12, Arrow = 13, Ghost = 14, GhostPiece = 15;
    }
}
