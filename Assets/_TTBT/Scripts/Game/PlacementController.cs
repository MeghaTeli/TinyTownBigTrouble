using TTBT.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TTBT.Game
{
    /// <summary>Mouse + keyboard. Converts the cursor to a cell, shows the ghost, places/removes. Owns no rules.</summary>
    public sealed class PlacementController : MonoBehaviour
    {
        public BoardView Board; public HudView Hud; public Camera Cam;
        public bool InputEnabled;
        Cell? _hover;
        GameSession S => GameSession.I;

        void Update()
        {
            if (!InputEnabled || S.Level == null || Mouse.current == null) { Board.SetGhost(null, default, S.Tool); Hud?.SetTooltip(null, false, Vector2.zero); return; }
            var kb = Keyboard.current; bool ctrl = kb != null && (kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed || kb.leftCommandKey.isPressed);
            if (kb != null && !Hud.ModalOpen)
            {
                for (int i = 0; i < 6; i++)
                    if (kb[Key.Digit1 + i].wasPressedThisFrame && S.Level.Budget[Pieces.Placeable[i]] > 0) { S.Tool = Pieces.Placeable[i]; Hud.RefreshToolbar(); }
                if (ctrl && kb.zKey.wasPressedThisFrame) { if (kb.shiftKey.isPressed) S.Redo(); else S.Undo(); }
                else if (ctrl && kb.yKey.wasPressedThisFrame) S.Redo();
                else if (kb.rKey.wasPressedThisFrame) S.ResetDistrict();
                else if (kb.hKey.wasPressedThisFrame) S.NextHint();
                else if (kb.spaceKey.wasPressedThisFrame) Hud.ShowReport();
                else if (kb.qKey.wasPressedThisFrame) Hud.ToggleOverlay("height");
                else if (kb.wKey.wasPressedThisFrame) Hud.ToggleOverlay("road");
                else if (kb.eKey.wasPressedThisFrame) Hud.ToggleOverlay("water");
                else if (kb.tKey.wasPressedThisFrame) Hud.ToggleOverlay("power");
            }
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { if (Hud.ModalOpen) Hud.CloseModal(); else Hud.Menus.ShowSelect(); return; }

            bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            Vector2 screen = Mouse.current.position.ReadValue();
            Vector2 world = Cam.ScreenToWorldPoint(screen);
            _hover = overUI || Hud.ModalOpen ? null : Board.Pick(world);
            if (_hover.HasValue)
            {
                var p = S.Preview(_hover.Value);
                Board.SetGhost(_hover, p, S.Tool);
                string text;
                if (p.Ok)
                {
                    var cur = S.Grid.Get(_hover.Value);
                    bool culvert = cur.Road != RoadKind.None && cur.Util == Utility.None && (S.Tool == Piece.Pipe || S.Tool == Piece.Cable);
                    text = $"{S.Tool} at {_hover.Value}, height {S.Level.HeightOf(_hover.Value)}.{(culvert ? " Spends a culvert." : "")}{(p.Warning != null ? " " + p.Warning : "")}";
                }
                else text = PlacementValidator.Sentence(p, S.Tool);
                Hud.SetTooltip(text, p.Ok, screen);
                if (Mouse.current.leftButton.wasPressedThisFrame) S.PlaceAt(_hover.Value);
                else if (Mouse.current.rightButton.wasPressedThisFrame) S.RemoveAt(_hover.Value);
            }
            else { Board.SetGhost(null, default, S.Tool); Hud.SetTooltip(null, false, screen); }
        }
    }

    /// <summary>Fits the orthographic camera to the board, leaving room for the HUD panels.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public BoardView Board; public Camera Cam;
        public float LeftInsetPx = 370, TopInsetPx = 70, BottomInsetPx = 120, RightInsetPx = 30;
        public float LeftInsetTitleFraction = 0.42f; public bool TitleMode;
        int _w, _h; float _target, _vel; Vector3 _pos, _posVel; bool _dirty;
        void OnEnable() => GameSession.I.LevelLoaded += MarkDirty;
        void OnDisable() { if (GameSession.I) GameSession.I.LevelLoaded -= MarkDirty; }
        void MarkDirty() => _dirty = true;

        public void Fit(bool instant = false) => FitTo(Screen.width, Screen.height, instant);

        /// <summary>Fit for a given screen size. The editor preview uses 1920x1080 and also sets the storm backdrop colour.</summary>
        public void FitTo(float W, float H, bool instant)
        {
            if (!Board || GameSession.I.Level == null) return;
            var b = Board.BoardBounds();
            if (!Application.isPlaying) Cam.backgroundColor = Color.Lerp(new Color32(46, 54, 60, 255), new Color32(22, 27, 34, 255), GameSession.I.StormLevel);
            float left = TitleMode ? W * LeftInsetTitleFraction : LeftInsetPx, top = TitleMode ? 20 : TopInsetPx, bottom = TitleMode ? 20 : BottomInsetPx;
            float aw = W - left - RightInsetPx, ah = H - top - bottom;
            float unitsPerPx = Mathf.Max(b.size.x / aw, b.size.y / ah);
            _target = H * unitsPerPx * 0.5f;
            // centre of the usable area, in pixels from screen centre, converted to units
            float cx = (left + aw * 0.5f - W * 0.5f) * unitsPerPx, cy = -(top + ah * 0.5f - H * 0.5f) * unitsPerPx;
            _pos = new Vector3(b.center.x - cx, b.center.y - cy, -10);
            if (instant) { Cam.orthographicSize = _target; Cam.transform.position = _pos; }
        }

        void LateUpdate()
        {
            if (Screen.width != _w || Screen.height != _h) { _w = Screen.width; _h = Screen.height; Fit(true); }
            if (_dirty) { _dirty = false; Fit(); }
            if (_target <= 0) return;
            Cam.orthographicSize = Mathf.SmoothDamp(Cam.orthographicSize, _target, ref _vel, 0.35f);
            Cam.transform.position = Vector3.SmoothDamp(Cam.transform.position, _pos, ref _posVel, 0.35f);
            // backdrop follows the storm: slate when stormy, warmer grey when restored
            float st = GameSession.I.StormLevel;
            Cam.backgroundColor = Color.Lerp(new Color32(46, 54, 60, 255), new Color32(22, 27, 34, 255), st);
        }
    }

    /// <summary>Screen-space rain and occasional lightning. Intensity follows GameSession.StormLevel.</summary>
    public sealed class RainFX : MonoBehaviour
    {
        public Camera Cam; ParticleSystem _ps; SpriteRenderer _flash; float _nextThunder, _flashA;
        public System.Action Thunder;

        void Start() => Setup();

        /// <summary>Builds (or reuses the scene-baked) rain and lightning under the camera. TTBT > 5 calls it in edit mode.</summary>
        public void Setup()
        {
            var t = Cam.transform.Find("Rain"); var go = t ? t.gameObject : new GameObject("Rain"); go.transform.SetParent(Cam.transform, false); go.transform.localPosition = new Vector3(0, 0, 5);
            _ps = go.GetComponent<ParticleSystem>(); if (!_ps) _ps = go.AddComponent<ParticleSystem>();
            var main = _ps.main; main.startLifetime = 1.2f; main.startSpeed = 0; main.maxParticles = 1500; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSize3D = true; main.startSizeX = 0.012f; main.startSizeY = 0.22f; main.startColor = new Color(0.78f, 0.84f, 0.9f, 0.35f); main.startRotation = -0.18f;
            var vel = _ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local; vel.x = 1.2f; vel.y = -7f; vel.z = 0f;
            var sh = _ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(30, 1, 1); sh.position = new Vector3(0, 8, 0);
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sortingOrder = 30000;
            r.sharedMaterial = TTBTAssets.I.rainMaterial ? TTBTAssets.I.rainMaterial : new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default"));
            var em = _ps.emission; em.rateOverTime = 900 * 0.85f;   // preview density; Update() follows the storm in Play
            var ft = Cam.transform.Find("Lightning"); var f = ft ? ft.gameObject : new GameObject("Lightning"); f.transform.SetParent(Cam.transform, false); f.transform.localPosition = new Vector3(0, 0, 5);
            _flash = f.GetComponent<SpriteRenderer>(); if (!_flash) _flash = f.AddComponent<SpriteRenderer>();
            if (!_flash.sprite) _flash.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            _flash.sortingOrder = 30001;
            _flash.transform.localScale = new Vector3(200, 200, 1); _flash.color = new Color(1, 1, 1, 0);
            _nextThunder = Time.time + 9f;
        }

        void Update()
        {
            var S = GameSession.I; float st = S.StormLevel; bool still = S.Save.ReduceMotion;
            var em = _ps.emission; em.rateOverTime = still ? 0 : 900 * st;
            var shape = _ps.shape; shape.scale = new Vector3(Cam.orthographicSize * Cam.aspect * 2.4f, 1, 1); shape.position = new Vector3(0, Cam.orthographicSize * 1.1f, 0);
            if (!still && st > 0.5f && Time.time > _nextThunder) { _nextThunder = Time.time + Random.Range(18f, 48f); _flashA = 0.18f; Invoke(nameof(Rumble), Random.Range(0.6f, 1.8f)); }
            _flashA *= 0.86f; _flash.color = new Color(0.86f, 0.9f, 1f, _flashA);
        }
        void Rumble() => Thunder?.Invoke();
    }
}
