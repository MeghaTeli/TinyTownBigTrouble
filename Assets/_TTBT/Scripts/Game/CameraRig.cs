using UnityEngine;

namespace TTBT.Game
{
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
}
