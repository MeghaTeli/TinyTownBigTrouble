using System.Linq;
using UnityEngine;

namespace TTBT.Game
{
    /// <summary>Music crossfades by screen/tier; storm ambience thins as demands are met; water and pump beds scale with the network.</summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        AudioSource _musicA, _musicB, _storm, _water, _hum, _sfx; bool _aActive = true; string _current;
        GameSession S => GameSession.I;

        /// <summary>Reuses the AudioSource children baked into the scene; creates any that are missing.</summary>
        AudioSource Src(string n, bool loop)
        {
            var t = transform.Find(n); var go = t ? t.gameObject : new GameObject(n); go.transform.SetParent(transform, false);
            var a = go.GetComponent<AudioSource>(); if (!a) a = go.AddComponent<AudioSource>(); a.loop = loop; a.playOnAwake = false; return a;
        }

        void Awake() => Setup();

        /// <summary>Editor scene preview: every audio source exists in the scene with its clip assigned (nothing plays).</summary>
        public void EditorPreview()
        {
            Setup(); var A = TTBTAssets.I;
            _musicA.clip = A.Clip("Music/mus_title_loop"); _musicB.clip = A.Clip("Music/mus_planning_loop");
            _storm.clip = A.Clip("Ambience/amb_storm_loop"); _water.clip = A.Clip("Ambience/amb_water_flow_loop"); _hum.clip = A.Clip("Ambience/amb_pump_hum_loop");
        }

        void Setup()
        {
            _musicA = Src("MusicA", true); _musicB = Src("MusicB", true); _storm = Src("Storm", true); _water = Src("Water", true); _hum = Src("PumpHum", true); _sfx = Src("SFX", false);
        }

        void Start()
        {
            Loop(_storm, "Ambience/amb_storm_loop"); Loop(_water, "Ambience/amb_water_flow_loop"); Loop(_hum, "Ambience/amb_pump_hum_loop");
            S.Sfx += Play;
            S.LevelLoaded += () => Music(S.Level.Tier == "expert" || S.Level.Tier == "blackout" ? "Music/mus_expert_loop" : "Music/mus_planning_loop");
            var rain = FindFirstObjectByType<RainFX>(); if (rain) rain.Thunder = () => Play($"Ambience/sfx_thunder_{Random.Range(1, 4)}", 0.5f * S.StormLevel * S.Save.Ambience / Mathf.Max(0.01f, S.Save.Sfx));
            Music("Music/mus_title_loop");
        }

        void Loop(AudioSource a, string key) { a.clip = TTBTAssets.I.Clip(key); a.volume = 0; if (a.clip) a.Play(); }

        public void Music(string key)
        {
            if (_current == key) return; _current = key;
            var next = _aActive ? _musicB : _musicA; _aActive = !_aActive;
            next.clip = TTBTAssets.I.Clip(key); next.volume = 0; if (next.clip) next.Play();
        }

        public void Play(string key) => Play(key, 1f);
        public void Play(string key, float vol) { var c = TTBTAssets.I.Clip(key); if (c) _sfx.PlayOneShot(c, Mathf.Clamp01(vol * S.Save.Sfx)); }

        void Update()
        {
            var save = S.Save; float dt = Time.deltaTime;
            var on = _aActive ? _musicA : _musicB; var off = _aActive ? _musicB : _musicA;
            on.volume = Mathf.MoveTowards(on.volume, save.Music * 0.6f, dt * 0.4f);
            off.volume = Mathf.MoveTowards(off.volume, 0, dt * 0.6f); if (off.volume <= 0 && off.isPlaying) off.Stop();
            _storm.volume = Mathf.MoveTowards(_storm.volume, save.Ambience * 0.55f * Mathf.Max(0.15f, EnvironmentDirector.I ? Mathf.Max(EnvironmentDirector.I.Rain, EnvironmentDirector.I.Wind * 0.4f) : S.StormLevel), dt * 0.5f);
            bool playing = S.Level != null && S.Sim != null;
            _water.volume = Mathf.MoveTowards(_water.volume, playing ? Mathf.Min(1, save.Ambience * 0.04f * S.Sim.Wet.Count) : 0, dt);
            _hum.volume = Mathf.MoveTowards(_hum.volume, playing ? Mathf.Min(1, save.Ambience * 0.05f * S.Sim.Powered.Count) : 0, dt);
        }
    }
}
