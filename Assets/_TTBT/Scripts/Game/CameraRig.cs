using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TTBT.Game
{
    /// <summary>Fits the orthographic camera to the district, leaving room for the HUD panels.
    /// In the town (Docs/Design/SURVEY_PLAN_BUILD.md §5.1) the player can also look around:
    /// arrow keys or middle-mouse drag pan, the mouse wheel zooms towards the pointer, F frames the district again.
    /// The view centre is clamped to the town, and zoom is clamped between one-district and whole-town.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public const float CamZ = -50f;   // world sprites use z in about ±33 for depth sorting (Iso.Depth)

        public BoardView Board; public TownView Town; public Camera Cam;
        public float LeftInsetPx = 370, TopInsetPx = 70, BottomInsetPx = 120, RightInsetPx = 30;
        public float LeftInsetTitleFraction = 0.42f; public bool TitleMode;
        [Header("Look around (town)")]
        public float PanSpeed = 1.6f;          // screen heights per second
        public float MinSize = 1.2f, WheelStep = 0.12f;
        [Header("Follow (travel)")]
        public float TravelSize = 3.4f, FollowAfterLookSeconds = 1.5f;
        Transform _follow; float _lastLook = -10f;
        int _w, _h; float _target, _vel, _maxSize = 12f; Vector3 _pos, _posVel; bool _dirty, _dragging; Vector2 _dragLast;
        void OnEnable() => GameSession.I.LevelLoaded += MarkDirty;
        void OnDisable() { if (GameSession.I) GameSession.I.LevelLoaded -= MarkDirty; }
        void MarkDirty() => _dirty = true;

        public void Fit(bool instant = false) => FitTo(Screen.width, Screen.height, instant);

        /// <summary>Fit for a given screen size. The editor preview uses 1920x1080 and also sets the storm backdrop colour.</summary>
        public void FitTo(float W, float H, bool instant)
        {
            if (!Board || GameSession.I.Level == null) return;
            var b = Board.BoardBounds();
            if (!Application.isPlaying && !EnvironmentDirector.I) Cam.backgroundColor = Color.Lerp(new Color32(46, 54, 60, 255), new Color32(22, 27, 34, 255), GameSession.I.StormLevel);
            float left = TitleMode ? W * LeftInsetTitleFraction : LeftInsetPx, top = TitleMode ? 20 : TopInsetPx, bottom = TitleMode ? 20 : BottomInsetPx;
            float aw = W - left - RightInsetPx, ah = H - top - bottom;
            float unitsPerPx = Mathf.Max(b.size.x / aw, b.size.y / ah);
            _target = H * unitsPerPx * 0.5f;
            // centre of the usable area, in pixels from screen centre, converted to units
            float cx = (left + aw * 0.5f - W * 0.5f) * unitsPerPx, cy = -(top + ah * 0.5f - H * 0.5f) * unitsPerPx;
            _pos = new Vector3(b.center.x - cx, b.center.y - cy, CamZ);
            UpdateMaxSize(W / H);
            if (instant) { Cam.orthographicSize = _target; Cam.transform.position = _pos; }
        }

        /// <summary>Largest zoom-out: the whole town (or 1.6x the district when there is no town) fits on screen.</summary>
        void UpdateMaxSize(float aspect)
        {
            if (Town && Town.TryGetBounds(out var tb)) _maxSize = Mathf.Max(_target, Mathf.Max(tb.size.y * 0.5f, tb.size.x * 0.5f / aspect) * 1.02f);
            else _maxSize = Mathf.Max(_target * 1.6f, MinSize);
        }

        /// <summary>Follows a moving thing (the van) softly; looking around pauses it for a moment. Null stops following.</summary>
        public void FollowTarget(Transform t)
        {
            _follow = t;
            if (t) { UpdateMaxSize(Cam.aspect); _target = Mathf.Clamp(Mathf.Max(_target, TravelSize), MinSize, Mathf.Max(MinSize, _maxSize)); _lastLook = -10f; }
        }

        bool CanLook => Application.isPlaying && !TitleMode && GameSession.I.Level != null && (!Town || Town.Active);

        void HandleInput()
        {
            var kb = Keyboard.current; var mouse = Mouse.current; float dt = Time.unscaledDeltaTime;
            bool overUI = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            if (kb != null)
            {
                var dir = new Vector2((kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0), (kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0));
                if (dir != Vector2.zero) _lastLook = Time.unscaledTime;
                if (dir != Vector2.zero) _pos += (Vector3)(dir.normalized * PanSpeed * 2f * Cam.orthographicSize * dt);
                if (kb.fKey.wasPressedThisFrame) { if (_follow) _lastLook = -10f; else Fit(); return; }   // F: back to the van, or frame the district
            }
            if (mouse == null) return;
            // middle-mouse drag: the ground follows the pointer
            if (mouse.middleButton.wasPressedThisFrame && !overUI) { _dragging = true; _dragLast = mouse.position.ReadValue(); }
            if (!mouse.middleButton.isPressed) _dragging = false;
            if (_dragging)
            {
                var p = mouse.position.ReadValue(); float upp = 2f * Cam.orthographicSize / Screen.height;
                _pos -= (Vector3)((p - _dragLast) * upp); _dragLast = p; _lastLook = Time.unscaledTime;
                Clamp(); Cam.transform.position = _pos; _posVel = Vector3.zero;
            }
            // wheel zoom towards the pointer
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0 && !overUI)
            {
                UpdateMaxSize(Cam.aspect);
                float old = _target, next = Mathf.Clamp(old * (wheel > 0 ? 1f - WheelStep : 1f + WheelStep), MinSize, _maxSize);
                var mp = mouse.position.ReadValue();
                // world point under the pointer, measured at the target camera (so repeated wheel steps compose)
                var offset = new Vector2((mp.x / Screen.width - 0.5f) * 2f * old * Cam.aspect, (mp.y / Screen.height - 0.5f) * 2f * old);
                var under = (Vector2)_pos + offset;
                _target = next; _pos = (Vector3)(under - offset * (next / old)) + new Vector3(0, 0, CamZ);
            }
        }

        /// <summary>Keeps the view centre over the town (or near the district when there is no town).</summary>
        void Clamp()
        {
            Bounds b;
            if (Town && Town.TryGetBounds(out var tb)) b = tb;
            else if (Board && GameSession.I.Level != null) { b = Board.BoardBounds(); b.Expand(2f); }
            else return;
            _pos.x = Mathf.Clamp(_pos.x, b.min.x, b.max.x); _pos.y = Mathf.Clamp(_pos.y, b.min.y, b.max.y); _pos.z = CamZ;
        }

        void LateUpdate()
        {
            if (Screen.width != _w || Screen.height != _h) { _w = Screen.width; _h = Screen.height; Fit(true); }
            if (_dirty) { _dirty = false; Fit(); }
            if (_target <= 0) return;
            if (CanLook)
            {
                HandleInput();
                if (_follow && !_dragging && Time.unscaledTime - _lastLook > FollowAfterLookSeconds) _pos = new Vector3(_follow.position.x, _follow.position.y, CamZ);
                Clamp();
            }
            Cam.orthographicSize = Mathf.SmoothDamp(Cam.orthographicSize, _target, ref _vel, 0.25f);
            if (!_dragging) Cam.transform.position = Vector3.SmoothDamp(Cam.transform.position, _pos, ref _posVel, 0.25f);
            // backdrop follows the storm (EnvironmentDirector paints the sky instead when it is in the scene)
            if (!EnvironmentDirector.I) Cam.backgroundColor = Color.Lerp(new Color32(46, 54, 60, 255), new Color32(22, 27, 34, 255), GameSession.I.StormLevel);
        }
    }
}
