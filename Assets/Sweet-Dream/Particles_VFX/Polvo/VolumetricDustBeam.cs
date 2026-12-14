using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;

namespace SweetDream.Effects
{
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Sweet Dream/Volumetric Dust Beam")]
    public sealed class VolumetricDustBeam : MonoBehaviour
    {
        internal static readonly List<VolumetricDustBeam> Active = new();

        [InspectorName("Light Source (Spot or Point)"), SerializeField] private Light spotLight;
        [SerializeField] private VisualEffectAsset dustGraph;

        [Tooltip("Visibility of airborne dust in the room's ambient light.")]
        [SerializeField, Range(0, 1)] private float ambientDustVisibility = 0.32f;

        [Header("Volumetric light")]
        [SerializeField, Min(0)] private float volumetricIntensity = 1.25f;
        [SerializeField, Range(0, 3)] private float dustDensity = 0.38f;
        [SerializeField, Min(0)] private float scatteringIntensity = 1.15f;
        [SerializeField, Range(-0.65f, 0.8f)] private float scatteringAnisotropy = 0.27f;
        [SerializeField, Min(0.01f)] private float noiseScale = 0.72f;
        [SerializeField, Min(0)] private float noiseSpeed = 0.11f;
        [SerializeField, Range(0.02f, 1)] private float edgeSoftness = 0.55f;
        [SerializeField, Range(0, 8)] private float distanceFalloff = 2.0f;
        [InspectorName("Use Light Shadows"), SerializeField] private bool useSpotShadows = true;
        [SerializeField, Range(8, 64)] private int qualitySteps = 32;

        [Header("Individual dust motes")]
        [Tooltip("Approximate live particle budget before the spotlight mask.")]
        [SerializeField, Range(0, 320)] private int dustParticleCount = 185;
        [SerializeField, Range(0, 2)] private float turbulenceStrength = 0.13f;
        [SerializeField, Range(0, 1)] private float particleOpacity = 0.56f;

        private VisualEffect dust;

        private static readonly int BeamGeometry = Shader.PropertyToID("BeamGeometry");
        private static readonly int BeamMotes = Shader.PropertyToID("BeamMotes");
        private static readonly int BeamTint = Shader.PropertyToID("BeamTint");
        private static readonly int DustRate = Shader.PropertyToID("DustRate");
        private static readonly int DustTurbulence = Shader.PropertyToID("DustTurbulence");

        internal Light Source => spotLight ? spotLight : GetComponentInParent<Light>();
        internal bool UseSpotShadows => useSpotShadows;

        internal bool TryGetSource(out Light light)
        {
            light = Source;
            return light && (light.type == LightType.Spot || light.type == LightType.Point) && light.range > 0.05f;
        }

        internal static float SpotPower(Light light) => light.isActiveAndEnabled ? Mathf.Max(0, light.intensity) : 0;

        internal Vector4 AmbientDust
        {
            get
            {
                Color room = RenderSettings.ambientLight;
                if (RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Trilight)
                    room = (RenderSettings.ambientSkyColor + RenderSettings.ambientEquatorColor * 2 + RenderSettings.ambientGroundColor) / 4;
                else if (RenderSettings.ambientMode == UnityEngine.Rendering.AmbientMode.Skybox)
                {
                    var probe = RenderSettings.ambientProbe;
                    room = new Color(probe[0, 0], probe[1, 0], probe[2, 0]) * RenderSettings.ambientIntensity;
                }
                float peak = Mathf.Max(0, room.maxColorComponent);
                float visibility = ambientDustVisibility * Mathf.Pow(Mathf.Clamp01(peak), 0.35f);
                Color tint = Color.Lerp(Color.white, room / Mathf.Max(peak, 0.0001f), 0.65f);
                return new Vector4(tint.r, tint.g, tint.b, visibility);
            }
        }

        internal bool HasVolume => volumetricIntensity > 0 && scatteringIntensity > 0 && dustDensity > 0;
        internal Vector4 DensitySettings => new(dustDensity, volumetricIntensity * scatteringIntensity, scatteringAnisotropy, distanceFalloff);
        internal Vector4 NoiseSettings => new(noiseScale, noiseSpeed, Mathf.Clamp(qualitySteps, 8, 64), Time.time);
        internal float InnerCos(Light light)
        {
            float outer = Mathf.Cos(0.5f * light.spotAngle * Mathf.Deg2Rad);
            float inner = Mathf.Cos(0.5f * Mathf.Min(light.innerSpotAngle, light.spotAngle) * Mathf.Deg2Rad);
            return Mathf.Min(1, Mathf.Max(inner, outer + (1 - outer) * edgeSoftness));
        }

        internal static Color LightColor(Light light)
        {
            Color rgb = QualitySettings.activeColorSpace == ColorSpace.Linear ? light.color.linear : light.color;
            if (light.useColorTemperature)
                rgb *= Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
            return rgb;
        }

        private void OnEnable()
        {
            if (!Active.Contains(this))
                Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
            ReleaseDust();
        }

        private void LateUpdate()
        {
            if (!Application.IsPlaying(gameObject))
                return;

            if (!dustGraph || dustParticleCount == 0 || !TryGetSource(out var light))
            {
                ReleaseDust();
                return;
            }

            bool restart = !dust || dust.visualEffectAsset != dustGraph;
            if (!dust)
            {
                var emitter = new GameObject("Motas de polvo") { hideFlags = HideFlags.DontSave };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(emitter, gameObject.scene);
                emitter.layer = gameObject.layer;
                dust = emitter.AddComponent<VisualEffect>();
                dust.visualEffectAsset = dustGraph;
            }
            else if (dust.visualEffectAsset != dustGraph)
                dust.visualEffectAsset = dustGraph;

            bool point = light.type == LightType.Point;
            float angle = point ? 0 : Mathf.Min(89, light.spotAngle * 0.5f) * Mathf.Deg2Rad;
            float scale = point ? light.range / 3.2f :
                Mathf.Max(0.02f, light.range * Mathf.Max(1f / 5.8f, Mathf.Sin(angle) / 2.9f));
            float offset = point ? 0 : light.range * 0.47f;
            var lamp = light.transform;
            dust.transform.SetPositionAndRotation(lamp.position + lamp.forward * offset, point ? Quaternion.identity : lamp.rotation);
            dust.transform.localScale = Vector3.one * scale;
            dust.SetVector4(BeamGeometry, new Vector4(light.range / scale, -offset / scale,
                point ? -1 : Mathf.Cos(angle), point ? 1 : InnerCos(light)));
            float power = SpotPower(light);
            float intensity = power / (1.0f + power);
            dust.SetVector4(BeamMotes, new Vector4(1, particleOpacity * intensity, distanceFalloff,
                particleOpacity * AmbientDust.w));
            var rgb = LightColor(light);
            dust.SetVector4(BeamTint, new Vector4(rgb.r, rgb.g, rgb.b, 1));
            dust.SetFloat(DustRate, dustParticleCount / 12f);
            dust.SetFloat(DustTurbulence, turbulenceStrength);
            if (restart)
                dust.Reinit();
        }

        private void ReleaseDust()
        {
            if (!dust)
                return;

            var emitter = dust.gameObject;
            dust = null;
            emitter.SetActive(false);
            if (Application.isPlaying)
                Destroy(emitter);
            else
                DestroyImmediate(emitter);
        }
    }
}
