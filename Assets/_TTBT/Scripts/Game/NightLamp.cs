using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace TTBT.Game
{
    /// <summary>A small warm light that glows at dusk and night: lit windows in restored buildings, streetlights on
    /// repaired streets. Owners switch <see cref="On"/>; brightness follows EnvironmentDirector.Night. When it first
    /// comes on it flickers briefly, like a bulb catching (skipped with Reduce motion).</summary>
    [ExecuteAlways]
    public sealed class NightLamp : MonoBehaviour
    {
        public bool On = true; public float Strength = 1f;
        Light2D _l; float _level, _onSince = -10f; bool _wasOn; float _seed;

        public static NightLamp Add(Transform parent, Vector3 localPos, float radius, Color color, float strength, bool on)
        {
            var go = new GameObject("NightLamp"); go.transform.SetParent(parent, false); go.transform.localPosition = localPos;
            var l = go.AddComponent<Light2D>(); l.lightType = Light2D.LightType.Point;
            l.pointLightOuterRadius = radius; l.pointLightInnerRadius = radius * 0.15f; l.falloffIntensity = 0.75f; l.color = color; l.intensity = 0;
            var n = go.AddComponent<NightLamp>(); n._l = l; n.Strength = strength; n.On = on; n._wasOn = on; n._seed = Random.value * 100f;
            return n;
        }

        void LateUpdate()
        {
            if (!_l) _l = GetComponent<Light2D>(); if (!_l) return;
            var env = EnvironmentDirector.I; float night = env ? Mathf.Max(env.Night, env.Gloom * 0.5f) : 0f;
            if (On && !_wasOn) _onSince = Time.time; _wasOn = On;
            float target = On ? night * Strength : 0f;
            _level = Application.isPlaying ? Mathf.MoveTowards(_level, target, Time.deltaTime * 2f) : target;
            float k = Time.time - _onSince; bool still = GameSession.I && GameSession.I.Save != null && GameSession.I.Save.ReduceMotion;
            float flicker = !still && k < 0.8f ? (Mathf.PerlinNoise(k * 22f, _seed) > 0.42f ? 1f : 0.1f) : 1f;
            _l.intensity = _level * flicker;
            _l.enabled = _l.intensity > 0.01f;
        }
    }
}
