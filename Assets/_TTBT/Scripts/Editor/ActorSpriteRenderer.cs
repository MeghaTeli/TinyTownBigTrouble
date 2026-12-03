using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace TTBT.EditorTools
{
    /// <summary>Mixamo FBX files dropped into Assets/_TTBT/ArtSource/Mixamo import as Generic rigs (one skeleton,
    /// so every animation file binds to the character by bone path). Walk and idle clips loop.</summary>
    public sealed class MixamoImportSettings : AssetPostprocessor
    {
        public const string Root = "Assets/_TTBT/ArtSource/Mixamo/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.importAnimation = true; mi.importCameras = false; mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(Root)) return;
            var mi = (ModelImporter)assetImporter; var clips = mi.defaultClipAnimations;
            string file = Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            bool loop = file.Contains("walk") || file.Contains("idle") || file.Contains("run") || file.Contains("dig") || file.Contains("hammer") || file.Contains("work");
            foreach (var c in clips) { c.loopTime = loop; c.lockRootRotation = true; c.lockRootHeightY = true; c.lockRootPositionXZ = true; }
            mi.clipAnimations = clips;
        }
    }

    /// <summary>TTBT > 7. Render Actor Sprites: films a 3D character (e.g. from Mixamo) from the game's exact isometric
    /// angle in 8 directions and saves one 256 x 256 PNG per frame to Art/Sprites/Actors/&lt;Name&gt;/.
    /// Angle: a 2:1 tile diamond means the camera looks down 30 degrees; yaw -45 puts grid north at screen up-right.
    /// Feet sit at 20% from the bottom of every frame (the importer sets that pivot), so sprites stand on the cell centre.
    /// Docs/Design/SURVEY_PLAN_BUILD.md §8.</summary>
    public sealed class ActorSpriteRenderer : EditorWindow
    {
        public static readonly string[] Dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        public const float PivotY = 0.2f;

        [SerializeField] GameObject model;
        [SerializeField] List<Object> animations = new List<Object>();   // animation FBX files (or clips)
        [SerializeField] string actorName = "Foreman";
        [SerializeField] int framesPerClip = 12, cellPx = 256;
        [SerializeField] float metersPerCell = 3f;
        [SerializeField] Color keyLight = new Color(1f, 0.96f, 0.9f), fillLight = new Color(0.55f, 0.62f, 0.75f);
        Vector2 _scroll;

        [MenuItem("TTBT/7. Render Actor Sprites…", priority = 7)]
        static void Open() => GetWindow<ActorSpriteRenderer>("Actor Sprites");

        void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.HelpBox("1. Put the Mixamo character FBX (With Skin) and animation FBXs (Without Skin, In Place) in " + MixamoImportSettings.Root +
                                    "\n2. Drag the character FBX into Model and the animation FBX files into Animations.\n3. Render. Then run TTBT > 2. Rebuild Asset Library.", MessageType.Info);
            model = (GameObject)EditorGUILayout.ObjectField("Model", model, typeof(GameObject), false);
            var so = new SerializedObject(this); EditorGUILayout.PropertyField(so.FindProperty("animations"), true); so.ApplyModifiedProperties();
            actorName = EditorGUILayout.TextField("Actor name", actorName);
            framesPerClip = EditorGUILayout.IntSlider("Frames per clip", framesPerClip, 4, 32);
            cellPx = EditorGUILayout.IntPopup("Frame size (px)", cellPx, new[] { "128", "256", "512" }, new[] { 128, 256, 512 });
            metersPerCell = EditorGUILayout.Slider(new GUIContent("Metres per tile", "How many metres one town tile is wide along its side. Bigger = smaller character."), metersPerCell, 1.5f, 6f);
            keyLight = EditorGUILayout.ColorField("Key light", keyLight); fillLight = EditorGUILayout.ColorField("Fill light", fillLight);
            var found = Clips();
            EditorGUILayout.LabelField("Clips found", found.Count == 0 ? "none" : string.Join(", ", found.Select(c => c.key)));
            using (new EditorGUI.DisabledScope(!model || found.Count == 0 || string.IsNullOrWhiteSpace(actorName)))
                if (GUILayout.Button("Render", GUILayout.Height(32))) Render();
            EditorGUILayout.EndScrollView();
        }

        /// <summary>Every clip in the dropped files. Mixamo names every clip "mixamo.com", so each takes its file's name (Walking.fbx -> walking).</summary>
        List<(string key, AnimationClip clip)> Clips()
        {
            var list = new List<(string, AnimationClip)>();
            foreach (var o in animations.Where(o => o))
            {
                string path = AssetDatabase.GetAssetPath(o), file = Clean(Path.GetFileNameWithoutExtension(path));
                var inFile = o is AnimationClip ac ? new[] { ac } : AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToArray();
                for (int i = 0; i < inFile.Length; i++) list.Add((inFile.Length == 1 ? file : $"{file}{i + 1}", inFile[i]));
            }
            return list;
        }

        void Render()
        {
            var clips = Clips();
            int rendererIndex = EnsureForwardRenderer();
            if (rendererIndex < 0) return;
            string outDir = $"Assets/_TTBT/Art/Sprites/Actors/{actorName}";
            Directory.CreateDirectory(outDir);
            var scene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(cellPx, cellPx, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            var tex = new Texture2D(cellPx, cellPx, TextureFormat.RGBA32, false);
            int written = 0;
            try
            {
                var actor = (GameObject)PrefabUtility.InstantiatePrefab(model, scene); actor.transform.position = Vector3.zero;
                ConvertMaterials(actor);
                foreach (var smr in actor.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.updateWhenOffscreen = true;
                var cam = MakeCamera(scene, rendererIndex);
                MakeLight(scene, "Key", keyLight, 1.15f, Quaternion.Euler(50, -110, 0));
                MakeLight(scene, "Fill", fillLight, 0.45f, Quaternion.Euler(25, 60, 0));
                foreach (var (clipKey, clip) in clips)
                {
                    for (int d = 0; d < 8; d++)
                    {
                        actor.transform.rotation = Quaternion.Euler(0, 45f * d, 0);   // model faces +Z = grid north
                        for (int f = 0; f < framesPerClip; f++)
                        {
                            if (EditorUtility.DisplayCancelableProgressBar("Render Actor Sprites", $"{clipKey} {Dirs[d]} {f + 1}/{framesPerClip}", (float)written / (clips.Count * 8 * framesPerClip))) return;
                            float t = clip.length * f / framesPerClip;
                            clip.SampleAnimation(actor, t);
                            actor.transform.position = Vector3.zero;   // in-place: keep the feet on the pivot
                            Capture(cam, rt, tex);
                            File.WriteAllBytes($"{outDir}/{clipKey}_{Dirs[d]}_{f:00}.png", tex.EncodeToPNG());
                            written++;
                        }
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                EditorSceneManager.ClosePreviewScene(scene);
                rt.Release(); DestroyImmediate(rt); DestroyImmediate(tex);
            }
            AssetDatabase.Refresh();
            Debug.Log($"[TTBT] Rendered {written} frames of {actorName} to {outDir} ({clips.Count} clips x 8 directions x {framesPerClip}). Now run TTBT > 2. Rebuild Asset Library.");
        }

        static string Clean(string s)
        {
            s = s.Replace("mixamo.com", "").Replace("|", "_"); var c = new string(s.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray()).Trim('_').ToLowerInvariant();
            return string.IsNullOrEmpty(c) ? "clip" : c;
        }

        Camera MakeCamera(Scene scene, int rendererIndex)
        {
            var go = new GameObject("Capture Camera"); SceneManager.MoveGameObjectToScene(go, scene);
            var cam = go.AddComponent<Camera>(); cam.scene = scene; cam.enabled = false;
            cam.orthographic = true; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.allowHDR = false; cam.allowMSAA = true; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            var data = go.AddComponent<UniversalAdditionalCameraData>(); data.SetRenderer(rendererIndex); data.renderPostProcessing = false;
            // 2:1 diamond: tile width = side * sqrt2, so pixels per metre along the screen = cellPx / (metresPerCell * sqrt2)
            float pxPerMetre = cellPx / (metersPerCell * Mathf.Sqrt(2f));
            cam.orthographicSize = cellPx * 0.5f / pxPerMetre;
            go.transform.rotation = Quaternion.Euler(30f, -45f, 0f);
            // put the feet (world origin) at PivotY of the frame
            float up = (0.5f - PivotY) * cellPx / pxPerMetre;
            go.transform.position = Vector3.zero - go.transform.forward * 30f + go.transform.up * up;
            return cam;
        }

        static void MakeLight(Scene scene, string name, Color c, float intensity, Quaternion rot)
        {
            var go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, scene);
            var l = go.AddComponent<Light>(); l.type = LightType.Directional; l.color = c; l.intensity = intensity; l.shadows = LightShadows.None;
            go.transform.rotation = rot;
        }

        static void Capture(Camera cam, RenderTexture rt, Texture2D tex)
        {
            var req = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
        }

        /// <summary>Mixamo materials import with the built-in Standard shader (pink in URP). Swap each for URP Lit with the same texture and colour.</summary>
        static void ConvertMaterials(GameObject go)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = r.sharedMaterials.Select(m =>
                {
                    if (!m || m.shader == lit) return m;
                    var n = new Material(lit) { name = m.name + " (URP)" };
                    var t = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                    if (t) n.SetTexture("_BaseMap", t);
                    n.SetColor("_BaseColor", m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                    n.SetFloat("_Smoothness", 0.15f);
                    return n;
                }).ToArray();
            }
        }

        /// <summary>The game uses the 2D renderer, which cannot light 3D meshes. Adds a 3D (Universal) renderer to the
        /// pipeline asset once, for this tool's camera only; the game cameras keep using renderer 0.</summary>
        static int EnsureForwardRenderer()
        {
            var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (!asset) { Debug.LogError("[TTBT] No URP asset is active."); return -1; }
            const string path = "Assets/Settings/ActorCaptureRenderer.asset";
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            if (!data)
            {
                data = CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(data, path);
                AssetDatabase.SaveAssets();
            }
            var so = new SerializedObject(asset); var list = so.FindProperty("m_RendererDataList");
            for (int i = 0; i < list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == data) return i;
            list.InsertArrayElementAtIndex(list.arraySize); list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = data;
            so.ApplyModifiedProperties(); EditorUtility.SetDirty(asset); AssetDatabase.SaveAssets();
            Debug.Log("[TTBT] Added ActorCaptureRenderer (3D) to the URP asset's renderer list, for sprite capture only.");
            return list.arraySize - 1;
        }
    }
}
