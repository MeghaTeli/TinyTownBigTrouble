using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Screen-space rain, splashes on the ground, and lightning in storms. Amount, wind slant and thunder come from
    /// EnvironmentDirector (weather); without one they fall back to GameSession.StormLevel.</summary>
    public sealed class RainFX : MonoBehaviour
    {
        public Camera Cam; ParticleSystem _ps, _splash; SpriteRenderer _flash; float _nextThunder, _flashA;
        public System.Action Thunder;
        static Material _ringMat;

        void Start() => Setup();

        /// <summary>Builds (or reuses the scene-baked) rain, splashes and lightning under the camera. TTBT > 5 calls it in edit mode.</summary>
        public void Setup()
        {
            var unlit = TTBTAssets.I.rainMaterial ? TTBTAssets.I.rainMaterial : new Material(Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default"));
            // drops: thin streaks, slanted by the wind
            _ps = Child("Rain", out var go);
            var main = _ps.main; main.startLifetime = 1.2f; main.startSpeed = 0; main.maxParticles = 2500; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startSize3D = true; main.startSizeX = 0.008f; main.startSizeY = 0.26f; main.startColor = new Color(0.8f, 0.86f, 0.94f, 0.28f); main.startRotation = -0.18f;
            var vel = _ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local; vel.x = 1.2f; vel.y = -9f; vel.z = 0f;
            var sh = _ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(30, 1, 1); sh.position = new Vector3(0, 8, 0);
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sortingOrder = 30000; r.sharedMaterial = unlit;
            var em = _ps.emission; em.rateOverTime = 900 * 0.85f;   // preview density; Update() follows the weather in Play
            // splashes: small flat rings that open and fade where drops land
            _splash = Child("Splashes", out var sgo);
            var sm = _splash.main; sm.startLifetime = 0.28f; sm.startSpeed = 0; sm.maxParticles = 600; sm.simulationSpace = ParticleSystemSimulationSpace.Local;
            sm.startSize3D = true; sm.startSizeX = 0.09f; sm.startSizeY = 0.045f; sm.startColor = new Color(0.85f, 0.9f, 0.97f, 0.45f);
            var ssh = _splash.shape; ssh.shapeType = ParticleSystemShapeType.Box; ssh.scale = new Vector3(20, 12, 0.1f); ssh.position = Vector3.zero;
            var sol = _splash.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 0.3f, 1, 1.6f));
            var col = _splash.colorOverLifetime; col.enabled = true;
            var fade = new Gradient(); fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
            col.color = fade;
            var sr = sgo.GetComponent<ParticleSystemRenderer>(); sr.sortingOrder = 29995; sr.sharedMaterial = RingMaterial(unlit);
            // lightning: a full-screen flash, unlit so night does not swallow it
            var ft = Cam.transform.Find("Lightning"); var f = ft ? ft.gameObject : new GameObject("Lightning"); f.transform.SetParent(Cam.transform, false); f.transform.localPosition = new Vector3(0, 0, 5);
            _flash = f.GetComponent<SpriteRenderer>(); if (!_flash) _flash = f.AddComponent<SpriteRenderer>();
            if (!_flash.sprite) _flash.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            _flash.sortingOrder = 30001; _flash.sharedMaterial = unlit;
            _flash.transform.localScale = new Vector3(400, 400, 1); _flash.color = new Color(1, 1, 1, 0);
            _nextThunder = Time.time + 9f;
        }

        ParticleSystem Child(string name, out GameObject go)
        {
            var t = Cam.transform.Find(name); go = t ? t.gameObject : new GameObject(name); go.transform.SetParent(Cam.transform, false); go.transform.localPosition = new Vector3(0, 0, 5);
            var ps = go.GetComponent<ParticleSystem>(); return ps ? ps : go.AddComponent<ParticleSystem>();
        }

        /// <summary>A soft ellipse ring, drawn once in code (no art needed).</summary>
        static Material RingMaterial(Material baseMat)
        {
            if (_ringMat) return _ringMat;
            const int W = 32, H = 16; var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    float dx = (x + 0.5f) / W * 2 - 1, dy = (y + 0.5f) / H * 2 - 1; float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.78f) / 0.2f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, a * a));
                }
            tex.Apply();
            _ringMat = new Material(baseMat) { name = "TTBT_RainRing", mainTexture = tex };
            return _ringMat;
        }

        void Update()
        {
            var S = GameSession.I; var env = EnvironmentDirector.I; bool still = S.Save.ReduceMotion;
            float rain = env ? env.Rain : S.StormLevel, wind = env ? env.Wind : 0.5f;
            bool thunder = env ? env.ThunderAllowed : S.StormLevel > 0.5f;
            float size = Cam.orthographicSize;
            var main = _ps.main; main.startLifetime = size * 2.5f / 9f;   // drops cross the whole view at any zoom
            var vel = _ps.velocityOverLifetime; float vx = 0.3f + wind * 2.8f; vel.x = vx; main.startRotation = -Mathf.Atan2(vx, 9f);
            var em = _ps.emission; em.rateOverTime = still ? 0 : 1400 * rain * Mathf.Clamp(size / 4f, 0.6f, 3f);
            var shape = _ps.shape; shape.scale = new Vector3(size * Cam.aspect * 2.6f, 1, 1); shape.position = new Vector3(-vx * 0.4f, size * 1.1f, 0);
            var sem = _splash.emission; sem.rateOverTime = still ? 0 : 320 * rain * Mathf.Clamp(size / 4f, 0.6f, 3f);
            var ssh = _splash.shape; ssh.scale = new Vector3(size * Cam.aspect * 2f, size * 2f, 0.1f);
            if (!still && thunder && Time.time > _nextThunder) { _nextThunder = Time.time + Random.Range(14f, 40f); _flashA = 0.22f; Invoke(nameof(Rumble), Random.Range(0.6f, 1.8f)); }
            _flashA *= 0.86f; _flash.color = new Color(0.86f, 0.9f, 1f, _flashA);
        }
        void Rumble() => Thunder?.Invoke();
    }
}
