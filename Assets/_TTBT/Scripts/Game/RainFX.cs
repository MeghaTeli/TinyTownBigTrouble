using UnityEngine;

namespace TTBT.Game
{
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
