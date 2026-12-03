using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TTBT.Game
{
    public enum Weather { Clear, Overcast, Rain, Storm, Fog }

    /// <summary>Time of day and weather for the whole town (Docs/Design/SURVEY_PLAN_BUILD.md §5.5).
    /// Drives one global 2D light (every world sprite uses the lit sprite material), the sky colour, a fog layer,
    /// a soft work light over the active district (the puzzle stays readable at night), and the values RainFX,
    /// AudioDirector and NightLamp read. Weather leans stormy while the district is broken and clears when it is solved.
    /// Debug keys: N jumps to the next part of the day, J to the next weather.</summary>
    public sealed class EnvironmentDirector : MonoBehaviour
    {
        public static EnvironmentDirector I { get; private set; }

        public Camera Cam; public BoardView Board;
        [Tooltip("Real minutes for one full day.")] public float DayLengthMinutes = 12f;
        [Range(0, 24)] public float Hour = 8.5f;
        public Weather Current = Weather.Overcast;
        [Tooltip("Seconds between weather changes (random in this range).")] public Vector2 WeatherSeconds = new Vector2(70, 140);

        /// <summary>0 = full day, 1 = deep night.</summary>
        public float Night { get; private set; }
        /// <summary>Blended weather values, 0..1.</summary>
        public float Rain { get; private set; }
        public float Fog { get; private set; }
        public float Wind { get; private set; }
        public float Gloom { get; private set; }   // how dark the clouds make the day
        public bool ThunderAllowed => _w.thunder > 0.5f;
        public string Label => $"{Mathf.FloorToInt(Hour):00}:{Mathf.FloorToInt(Hour % 1 * 60):00}  ·  {Current}";

        struct W { public float light, rain, fog, wind, gloom, thunder; }
        static W Params(Weather w) => w switch
        {
            Weather.Clear => new W { light = 1.00f, rain = 0, fog = 0.00f, wind = 0.15f, gloom = 0.00f },
            Weather.Overcast => new W { light = 0.82f, rain = 0, fog = 0.06f, wind = 0.35f, gloom = 0.35f },
            Weather.Rain => new W { light = 0.70f, rain = 0.6f, fog = 0.10f, wind = 0.55f, gloom = 0.55f },
            Weather.Storm => new W { light = 0.55f, rain = 1.0f, fog = 0.12f, wind = 1.00f, gloom = 0.85f, thunder = 1 },
            _ => new W { light = 0.78f, rain = 0, fog = 0.55f, wind = 0.05f, gloom = 0.40f },   // Fog
        };

        W _w; float _nextChange; Light2D _global, _work; SpriteRenderer _fog; Gradient _sun, _sky; AnimationCurve _sunI; bool _wasSolved;

        void OnEnable() { I = this; }
        void OnDisable() { if (I == this) I = null; }

        void Awake() { I = this; Setup(); _w = Params(Current); _nextChange = Time.time + Random.Range(WeatherSeconds.x, WeatherSeconds.y); }

        /// <summary>Builds (or reuses) the global light, work light and fog layer. TTBT > 5 calls it in edit mode.</summary>
        public void Setup()
        {
            I = this; BuildCurves();
            _global = MakeLight("Global Light 2D", transform); _global.lightType = Light2D.LightType.Global;
            _work = MakeLight("Work Light", transform); _work.lightType = Light2D.LightType.Point;
            _work.pointLightInnerRadius = 0.5f; _work.falloffIntensity = 0.6f; _work.color = new Color(1f, 0.93f, 0.8f);
            if (Cam)
            {
                var ft = Cam.transform.Find("Fog"); var f = ft ? ft.gameObject : new GameObject("Fog");
                f.transform.SetParent(Cam.transform, false); f.transform.localPosition = new Vector3(0, 0, 6);
                _fog = f.GetComponent<SpriteRenderer>(); if (!_fog) _fog = f.AddComponent<SpriteRenderer>();
                if (!_fog.sprite) _fog.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
                _fog.sortingOrder = 29990; _fog.transform.localScale = new Vector3(400, 400, 1);
                _fog.sharedMaterial = TTBTAssets.I.lineMaterial;   // unlit: fog must not be darkened by the lights it sits under
            }
            _w = Params(Current); Apply(0);
        }

        static Light2D MakeLight(string name, Transform parent)
        {
            var t = parent.Find(name); var go = t ? t.gameObject : new GameObject(name); go.transform.SetParent(parent, false);
            var l = go.GetComponent<Light2D>(); if (!l) l = go.AddComponent<Light2D>(); return l;
        }

        void BuildCurves()
        {
            if (_sun != null) return;
            Color night = new Color(0.36f, 0.42f, 0.66f), dawn = new Color(1f, 0.74f, 0.58f), day = new Color(1f, 0.98f, 0.94f), dusk = new Color(1f, 0.64f, 0.46f), twilight = new Color(0.56f, 0.5f, 0.76f);
            _sun = Grad((0, night), (5.2f, twilight), (6.6f, dawn), (9f, day), (16.5f, day), (18.6f, dusk), (20.2f, twilight), (22f, night), (24f, night));
            _sky = Grad((0, new Color32(14, 18, 34, 255)), (5.2f, new Color32(52, 46, 78, 255)), (6.6f, new Color32(196, 140, 120, 255)), (9f, new Color32(132, 170, 196, 255)),
                        (16.5f, new Color32(140, 172, 196, 255)), (18.6f, new Color32(200, 120, 90, 255)), (20.2f, new Color32(60, 48, 82, 255)), (22f, new Color32(14, 18, 34, 255)), (24f, new Color32(14, 18, 34, 255)));
            _sunI = new AnimationCurve(new Keyframe(0, 0.34f), new Keyframe(5.2f, 0.42f), new Keyframe(6.6f, 0.78f), new Keyframe(9f, 1.05f), new Keyframe(16.5f, 1.0f),
                                       new Keyframe(18.6f, 0.78f), new Keyframe(20.2f, 0.48f), new Keyframe(22f, 0.34f), new Keyframe(24f, 0.34f));
        }

        static Gradient Grad(params (float hour, Color c)[] keys)
        {
            // Unity gradients hold at most 8 colour keys; 24:00 equals 00:00, so the last key is implied by clamping.
            var g = new Gradient(); var n = Mathf.Min(8, keys.Length); var ck = new GradientColorKey[n];
            for (int i = 0; i < n; i++) ck[i] = new GradientColorKey(keys[i].c, keys[i].hour / 24f);
            g.SetKeys(ck, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) }); return g;
        }

        void Update()
        {
            var S = GameSession.I; if (!S || S.Level == null) return;
            float dt = Time.deltaTime;
            Hour = (Hour + dt * 24f / Mathf.Max(0.5f, DayLengthMinutes * 60f)) % 24f;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.nKey.wasPressedThisFrame) Hour = NextPhase(Hour);
            if (kb != null && kb.jKey.wasPressedThisFrame) SetWeather((Weather)(((int)Current + 1) % 5));
            // the district's state pulls the sky: solving it clears the weather at once
            bool solved = S.Sim != null && S.Sim.Solved;
            if (solved && !_wasSolved) SetWeather(Weather.Clear);
            _wasSolved = solved;
            if (Time.time > _nextChange) SetWeather(Pick(S.StormLevel));
            Apply(dt);
        }

        static float NextPhase(float h) => h < 6f ? 6f : h < 10f ? 10f : h < 17.8f ? 17.8f : h < 21f ? 21f : 6f;

        static Weather Pick(float storm)
        {
            // broken district: mostly rain and storm; repaired: mostly clear
            float[] wts = storm > 0.5f ? new[] { 0.5f, 1.5f, 3f, 3f, 1f } : new[] { 4f, 2f, 1f, 0.3f, 1f };
            float t = Random.value * System.Linq.Enumerable.Sum(wts);
            for (int i = 0; i < wts.Length; i++) { t -= wts[i]; if (t <= 0) return (Weather)i; }
            return Weather.Overcast;
        }

        public void SetWeather(Weather w) { Current = w; _nextChange = Time.time + Random.Range(WeatherSeconds.x, WeatherSeconds.y); }

        /// <summary>Blends towards the current weather and writes lights, sky and fog.</summary>
        void Apply(float dt)
        {
            var target = Params(Current); float k = dt <= 0 ? 1f : 1f - Mathf.Exp(-dt / 6f);   // ~6 s weather transitions
            _w.light = Mathf.Lerp(_w.light, target.light, k); _w.rain = Mathf.Lerp(_w.rain, target.rain, k); _w.fog = Mathf.Lerp(_w.fog, target.fog, k);
            _w.wind = Mathf.Lerp(_w.wind, target.wind, k); _w.gloom = Mathf.Lerp(_w.gloom, target.gloom, k); _w.thunder = target.thunder;
            Rain = _w.rain; Fog = _w.fog; Wind = _w.wind; Gloom = _w.gloom;

            float t = Hour / 24f; float sunI = _sunI.Evaluate(Hour);
            Night = Mathf.Clamp01(Mathf.InverseLerp(1.0f, 0.4f, sunI));
            var cloud = new Color(0.72f, 0.76f, 0.82f);
            var sun = Color.Lerp(_sun.Evaluate(t), cloud, _w.gloom * 0.6f);
            if (_global) { _global.color = sun; _global.intensity = sunI * _w.light; }
            if (_work)
            {
                // the active district always stays readable: a warm work light that rises with darkness
                float dark = Mathf.Clamp01(1f - sunI * _w.light);
                _work.intensity = Mathf.Lerp(0f, 0.95f, dark);
                if (Board && Board.TryGetBoardCentre(out var c, out var radius)) { _work.transform.position = c; _work.pointLightOuterRadius = radius; }
            }
            var sky = Color.Lerp(_sky.Evaluate(t), new Color32(40, 46, 54, 255), _w.gloom * 0.7f);
            if (Cam) Cam.backgroundColor = sky;
            if (_fog) { var fc = Color.Lerp(new Color(0.78f, 0.82f, 0.86f), new Color(0.2f, 0.24f, 0.32f), Night); fc.a = _w.fog * 0.42f; _fog.color = fc; }
        }
    }
}
