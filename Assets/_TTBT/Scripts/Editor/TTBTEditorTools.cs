using System.Collections.Generic;
using System.IO;
using System.Linq;
using TTBT.Core;
using TMPro;
using TTBT.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.TextCore.LowLevel;

namespace TTBT.EditorTools
{
    /// <summary>Every PNG under Assets/_TTBT/Art imports as a Sprite with the pivot written by the art generator
    /// (Art/Sprites/sprites_manifest.json). World art: 256 PPU (one tile = 1 unit). UI art: 100 PPU, panels 9-sliced.</summary>
    public sealed class TTBTImportSettings : AssetPostprocessor
    {
        const string Root = "Assets/_TTBT/Art/";
        static Dictionary<string, (Vector2 pivot, string family)> _man;

        static Dictionary<string, (Vector2 pivot, string family)> Manifest()
        {
            if (_man != null) return _man;
            _man = new Dictionary<string, (Vector2 pivot, string family)>();
            var path = Root + "Sprites/sprites_manifest.json";
            if (!File.Exists(path)) return _man;
            var d = (Dictionary<string, object>)MiniJson.Parse(File.ReadAllText(path));
            foreach (var kv in d)
            {
                var e = (Dictionary<string, object>)kv.Value; var p = (List<object>)e["pivot"];
                _man[kv.Key] = (new Vector2(System.Convert.ToSingle(p[0]), System.Convert.ToSingle(p[1])), (string)e["family"]);
            }
            return _man;
        }

        public static string KeyFor(string assetPath)
        {
            var rel = assetPath.Substring(Root.Length); rel = rel.Substring(0, rel.Length - Path.GetExtension(rel).Length);
            return rel.StartsWith("Sprites/") ? rel.Substring("Sprites/".Length) : "../" + rel;   // "../UI/Icons/x" like the manifest
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root) || !assetPath.EndsWith(".png")) return;
            var ti = (TextureImporter)assetImporter; var key = KeyFor(assetPath);
            bool ui = key.StartsWith("../");
            Manifest().TryGetValue(key, out var m);
            ti.textureType = TextureImporterType.Sprite; ti.spriteImportMode = SpriteImportMode.Single;
            ti.spritePixelsPerUnit = ui ? 100 : 256; ti.alphaIsTransparency = true; ti.mipmapEnabled = false;
            ti.filterMode = FilterMode.Bilinear; ti.wrapMode = TextureWrapMode.Clamp; ti.textureCompression = TextureImporterCompression.Uncompressed;
            var s = new TextureImporterSettings(); ti.ReadTextureSettings(s);
            s.spriteMeshType = SpriteMeshType.FullRect;
            if (m.family != null) { s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = m.pivot; }
            else if (key.StartsWith("Actors/")) { s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = new Vector2(0.5f, ActorSpriteRenderer.PivotY); }   // feet on the cell centre
            if (m.family == "ui9") s.spriteBorder = new Vector4(24, 24, 24, 24);
            ti.SetTextureSettings(s);
        }
    }

    public static class TTBTMenus
    {
        const string Base = "Assets/_TTBT/";

        [MenuItem("TTBT/1. Reimport Art (apply pivots)", priority = 1)]
        public static void ReimportArt()
        {
            foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { Base + "Art" }))
                AssetDatabase.ImportAsset(AssetDatabase.GUIDToAssetPath(g), ImportAssetOptions.ForceUpdate);
            Debug.Log("[TTBT] Art reimported with manifest pivots.");
        }

        [MenuItem("TTBT/2. Rebuild Asset Library", priority = 2)]
        public static void BuildLibrary()
        {
            Directory.CreateDirectory(Base + "Resources");
            const string path = Base + "Resources/TTBTAssets.asset";
            var lib = AssetDatabase.LoadAssetAtPath<TTBTAssets>(path);
            if (!lib) { lib = ScriptableObject.CreateInstance<TTBTAssets>(); AssetDatabase.CreateAsset(lib, path); }
            lib.sprites.Clear(); lib.clips.Clear();
            foreach (var g in AssetDatabase.FindAssets("t:Sprite", new[] { Base + "Art" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
                if (sp) lib.sprites.Add(new TTBTAssets.SpriteEntry { key = TTBTImportSettings.KeyFor(p), sprite = sp });
            }
            foreach (var g in AssetDatabase.FindAssets("t:AudioClip", new[] { Base + "Audio" }))
            {
                var p = AssetDatabase.GUIDToAssetPath(g); var rel = p.Substring((Base + "Audio/").Length); rel = rel.Substring(0, rel.Length - Path.GetExtension(rel).Length);
                lib.clips.Add(new TTBTAssets.ClipEntry { key = rel, clip = AssetDatabase.LoadAssetAtPath<AudioClip>(p) });
            }
            lib.levelsJson = AssetDatabase.LoadAssetAtPath<TextAsset>(Base + "Levels/levels.json");
            lib.townJson = AssetDatabase.LoadAssetAtPath<TextAsset>(Base + "Levels/town.json"); TownView.Reload();
            lib.headingFont = AssetDatabase.LoadAssetAtPath<Font>(Base + "Fonts/SpaceGrotesk-Bold.ttf");
            lib.bodyFont = AssetDatabase.LoadAssetAtPath<Font>(Base + "Fonts/AtkinsonHyperlegible-Regular.ttf");
            lib.bodyBoldFont = AssetDatabase.LoadAssetAtPath<Font>(Base + "Fonts/AtkinsonHyperlegible-Bold.ttf");
            EnsureSavedAssets(lib);
            EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets();
            Debug.Log($"[TTBT] Asset library: {lib.sprites.Count} sprites, {lib.clips.Count} clips, levels {(lib.levelsJson ? "ok" : "MISSING")}, town {(lib.townJson ? "ok" : "MISSING")}, fonts {(lib.headingFont && lib.bodyFont ? "ok" : "MISSING")}.");
        }

        /// <summary>Font assets and materials saved to disk, so objects baked into the scene keep them after a reload.</summary>
        static void EnsureSavedAssets(TTBTAssets lib)
        {
            Directory.CreateDirectory(Base + "Fonts/TMP"); Directory.CreateDirectory(Base + "Materials");
            lib.headingTMP = SaveFont(lib.headingFont, Base + "Fonts/TMP/SpaceGrotesk-Bold SDF.asset");
            lib.bodyTMP = SaveFont(lib.bodyFont, Base + "Fonts/TMP/AtkinsonHyperlegible-Regular SDF.asset");
            lib.bodyBoldTMP = SaveFont(lib.bodyBoldFont, Base + "Fonts/TMP/AtkinsonHyperlegible-Bold SDF.asset");
            lib.lineMaterial = SaveMat(Base + "Materials/TTBT_Lines.mat");
            lib.rainMaterial = SaveMat(Base + "Materials/TTBT_Rain.mat");
            UiKit.ResetFontCache();
        }

        static TMP_FontAsset SaveFont(Font f, string path)
        {
            var fa = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path); if (fa || !f) return fa;
            fa = TMP_FontAsset.CreateFontAsset(f, 80, 8, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, false);
            fa.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(fa, path);
            fa.atlasTextures[0].name = fa.name + " Atlas"; AssetDatabase.AddObjectToAsset(fa.atlasTextures[0], fa);
            fa.material.name = fa.name + " Material"; AssetDatabase.AddObjectToAsset(fa.material, fa);
            var ascii = new string(Enumerable.Range(32, 95).Select(i => (char)i).ToArray());
            fa.TryAddCharacters(ascii + "–—·‹›…×", out _);
            EditorUtility.SetDirty(fa); return fa;
        }

        static Material SaveMat(string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (m) return m;
            var sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default"); if (!sh) sh = Shader.Find("Sprites/Default");
            m = new Material(sh); AssetDatabase.CreateAsset(m, path); return m;
        }

        [MenuItem("TTBT/3. Build Game Scene", priority = 3)]
        public static void BuildScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = 3; cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color32(22, 27, 34, 255); camGo.transform.position = new Vector3(0, -2, CameraRig.CamZ); cam.farClipPlane = 1000; camGo.AddComponent<AudioListener>();
            var es = new GameObject("EventSystem"); es.AddComponent<EventSystem>(); es.AddComponent<InputSystemUIInputModule>();
            var game = new GameObject("Game");
            game.AddComponent<GameSession>();
            var town = new GameObject("TownView").AddComponent<TownView>(); town.transform.SetParent(game.transform);
            var board = new GameObject("BoardView").AddComponent<BoardView>(); board.transform.SetParent(game.transform);
            var rig = game.AddComponent<CameraRig>(); rig.Board = board; rig.Town = town; rig.Cam = cam;
            var rain = game.AddComponent<RainFX>(); rain.Cam = cam;
            var audio = new GameObject("Audio").AddComponent<AudioDirector>(); audio.transform.SetParent(game.transform);
            var hud = new GameObject("HUD").AddComponent<HudView>(); hud.transform.SetParent(game.transform);
            var menus = new GameObject("Menus").AddComponent<MenuView>(); menus.transform.SetParent(game.transform);
            var env = new GameObject("Environment").AddComponent<EnvironmentDirector>(); env.transform.SetParent(game.transform); env.Cam = cam; env.Board = board;
            var fx = new GameObject("ReactionFX").AddComponent<ReactionFX>(); fx.transform.SetParent(game.transform); fx.Board = board;
            var foreman = new GameObject("Foreman").AddComponent<Foreman>(); foreman.transform.SetParent(game.transform); foreman.Board = board;
            var van = new GameObject("Van").AddComponent<Van>(); van.transform.SetParent(game.transform); van.Board = board;
            var crew = new GameObject("Crew").AddComponent<CrewDirector>(); crew.transform.SetParent(game.transform); crew.Board = board; crew.Rig = rig;
            var modes = new GameObject("Modes").AddComponent<ModeController>(); modes.transform.SetParent(game.transform);
            modes.Board = board; modes.Van = van; modes.Foreman = foreman; modes.Rig = rig; modes.Hud = hud; modes.Cam = cam;
            var input = game.AddComponent<PlacementController>();
            input.Board = board; input.Hud = hud; input.Cam = cam; modes.Placement = input;
            hud.Board = board; hud.Menus = menus; hud.Rig = rig;
            menus.Hud = hud; menus.Placement = input; menus.Rig = rig; menus.Audio = audio;
            rig.TitleMode = false;
            BakePreview();
            Directory.CreateDirectory(Base + "Scenes");
            const string sp = Base + "Scenes/Game.unity";
            EditorSceneManager.SaveScene(scene, sp);
            var list = EditorBuildSettings.scenes.Where(s => s.path != sp).ToList(); list.Insert(0, new EditorBuildSettingsScene(sp, true));
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[TTBT] Game scene built with a live preview of every element, and added to Build Settings. Press Play.");
        }

        /// <summary>Puts the whole game into the open scene as real objects you can see and select before Play:
        /// board (terrain, buildings, roads, pipes, cables, pumps), HUD, title screen, district map, rain, audio sources, fitted camera.
        /// Choose the district and screen on the Game object (GameSession > Scene preview), then run this again.
        /// Baked board and UI are tagged EditorOnly: Play replaces them with live copies, and player builds leave them out.</summary>
        [MenuItem("TTBT/5. Refresh Scene Preview", priority = 5)]
        public static void BakePreview()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[TTBT] Stop Play mode first."); return; }
            var s = Object.FindFirstObjectByType<GameSession>();
            if (!s) { Debug.LogWarning("[TTBT] No Game scene open. Run TTBT > 3. Build Game Scene first."); return; }
            var lib = TTBTAssets.I;
            if (!lib) { Debug.LogError("[TTBT] Asset library missing. Run TTBT > 2. Rebuild Asset Library first."); return; }
            if (!lib.headingTMP || !lib.lineMaterial) { EnsureSavedAssets(lib); EditorUtility.SetDirty(lib); AssetDatabase.SaveAssets(); }
            UiKit.ResetFontCache();

            var d = s.EditorPreview();
            var board = Object.FindFirstObjectByType<BoardView>(); var hud = Object.FindFirstObjectByType<HudView>();
            var menus = Object.FindFirstObjectByType<MenuView>(); var rig = Object.FindFirstObjectByType<CameraRig>();
            var rain = Object.FindFirstObjectByType<RainFX>(); var audio = Object.FindFirstObjectByType<AudioDirector>();
            var town = Object.FindFirstObjectByType<TownView>();
            if (!lib.townJson) Debug.LogWarning("[TTBT] No town in the asset library. Run TTBT > 2. Rebuild Asset Library, then TTBT > 3. Build Game Scene.");
            else if (!town) Debug.LogWarning("[TTBT] The scene has no TownView. Run TTBT > 3. Build Game Scene again.");
            TownView.Reload(); if (town) town.BuildNow();
            if (board) board.BuildNow();
            if (menus) menus.EditorPreview(s.previewScreen);
            if (hud) hud.EditorPreview(s.previewScreen == GameSession.PreviewScreen.InDistrict);
            if (rig) { rig.TitleMode = s.previewScreen == GameSession.PreviewScreen.Title; rig.FitTo(1920, 1080, true); }
            if (rain && rain.Cam) rain.Setup();
            var env = Object.FindFirstObjectByType<EnvironmentDirector>(); if (env) env.Setup();   // time of day and weather from its Hour / Current fields
            if (audio) audio.EditorPreview();
            EditorSceneManager.MarkSceneDirty(s.gameObject.scene);
            Debug.Log($"[TTBT] Scene preview: {d.Id} {d.Name}, {s.previewScreen}, {(s.previewSolved ? "solved layout" : "storm start")}. Save the scene to keep it.");
        }

        [MenuItem("TTBT/6. Validate Town", priority = 6)]
        public static void ValidateTown()
        {
            var levels = LevelData.ListFromJson(File.ReadAllText(Base + "Levels/levels.json"));
            var town = TownData.FromJson(File.ReadAllText(Base + "Levels/town.json")); town.Bind(levels);
            var errs = town.Validate(levels);
            foreach (var e in errs) Debug.LogError("[TTBT] Town: " + e);
            Debug.Log(errs.Count == 0
                ? $"[TTBT] Town ok: {town.Height}x{town.Width} cells, {town.Sites.Count} districts placed ({string.Join(", ", town.Sites.Select(s => s.Id))}), depot at ({town.DepotRow},{town.DepotCol})."
                : $"[TTBT] Town has {errs.Count} problems.");
        }

        [MenuItem("TTBT/4. Validate Levels (quick)", priority = 4)]
        public static void ValidateLevels()
        {
            var levels = LevelData.ListFromJson(File.ReadAllText(Base + "Levels/levels.json"));
            int bad = 0;
            foreach (var l in levels)
                foreach (var rows in l.Solutions)
                {
                    var g = GridModel.FromDrawing(l, rows); var r = Simulation.Run(g); var used = g.Used();
                    bool within = System.Enum.GetValues(typeof(Piece)).Cast<Piece>().All(p => used[p] <= l.Budget[p]);
                    if (!r.Solved || !within)
                    {
                        bad++;
                        var why = r.Report.Where(x => !x.Met).Select(x => x.Text)
                            .Concat(System.Enum.GetValues(typeof(Piece)).Cast<Piece>().Where(p => used[p] > l.Budget[p])
                                .Select(p => $"over budget: {used[p]} {Budget.ToName(p)} used, {l.Budget[p]} allowed"));
                        Debug.LogError($"[TTBT] {l.Id}: baked layout fails ({string.Join(" | ", why)})");
                    }
                }
            Debug.Log(bad == 0 ? $"[TTBT] All {levels.Count} districts: every baked layout is solved and inside budget." : $"[TTBT] {bad} baked layouts failed.");
        }
    }
}
