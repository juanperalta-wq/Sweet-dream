using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace SweetDream.Effects
{
    public sealed class VolumetricDustFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader volumeShader;
        [Tooltip("PC or mobile limit. Lower values reduce work when several lights overlap.")]
        [SerializeField, Range(8, 64)] private int stepLimit = 64;
        [Tooltip("Use the URP spot shadow atlas with Forward or Forward+. Disable for a Deferred renderer that strips transparent shadows.")]
        [SerializeField] private bool sampleSpotShadows = true;
        private Material material;
        private BeamPass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            material = volumeShader ? CoreUtils.CreateEngineMaterial(volumeShader) : null;
            pass = material ? new BeamPass(material, stepLimit, sampleSpotShadows) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null || VolumetricDustBeam.Active.Count == 0)
                return;

            var cameraData = renderingData.cameraData;
            var type = cameraData.cameraType;
            if ((type != CameraType.Game && type != CameraType.SceneView) ||
                cameraData.renderType == CameraRenderType.Overlay)
                return;

            int layerMask = cameraData.camera.cullingMask;
            foreach (var beam in VolumetricDustBeam.Active)
            {
                if (beam && beam.HasVolume && (layerMask & (1 << beam.gameObject.layer)) != 0 &&
                    beam.TryGetSource(out var light) &&
                    (VolumetricDustBeam.SpotPower(light) > 0 || beam.AmbientDust.w > 0))
                {
                    renderer.EnqueuePass(pass);
                    return;
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(material);
            material = null;
            pass = null;
        }

        private sealed class BeamPass : ScriptableRenderPass
        {
            private static readonly int BeamApex = Shader.PropertyToID("_DustApex");
            private static readonly int BeamAxis = Shader.PropertyToID("_DustAxis");
            private static readonly int BeamColor = Shader.PropertyToID("_DustColor");
            private static readonly int BeamDensity = Shader.PropertyToID("_DustDensity");
            private static readonly int BeamNoise = Shader.PropertyToID("_DustNoise");
            private static readonly int BeamRect = Shader.PropertyToID("_DustRect");
            private static readonly int RoomLight = Shader.PropertyToID("_RoomLight");
            private static readonly int InnerCone = Shader.PropertyToID("_DustInnerCos");
            private static readonly int ShadowIndex = Shader.PropertyToID("_DustShadowIndex");
            private static readonly MaterialPropertyBlock Properties = new();
            private readonly Plane[] planes = new Plane[6];
            private readonly Material material;
            private readonly int stepLimit;
            private readonly bool sampleShadows;

            private sealed class Draw
            {
                public Material material;
                public Vector4 apex, axis, color, density, noise, rect, roomLight;
                public int shadowIndex;
                public float innerCos;
            }

            public BeamPass(Material material, int stepLimit, bool sampleShadows)
            {
                this.material = material;
                this.stepLimit = stepLimit;
                this.sampleShadows = sampleShadows;
                // The depth copy and shadow atlas are ready and transparencies are still pending.
                renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.BeforeRenderingTransparents - 1);
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (!resources.cameraDepthTexture.IsValid() || !resources.activeColorTexture.IsValid())
                    return;

                var camera = frameData.Get<UniversalCameraData>().camera;
                var lights = frameData.Get<UniversalLightData>();
                var sceneDepth = resources.cameraDepthTexture;
                var shadowAtlas = resources.additionalShadowsTexture;
                GeometryUtility.CalculateFrustumPlanes(camera, planes);

                foreach (var beam in VolumetricDustBeam.Active)
                {
                    if (!beam || !beam.HasVolume || !beam.TryGetSource(out var light) ||
                        (camera.cullingMask & (1 << beam.gameObject.layer)) == 0)
                        continue;

                    var position = light.transform.position;
                    bool point = light.type == LightType.Point;
                    var axis = point ? Vector3.zero : light.transform.forward;
                    var roomLight = beam.AmbientDust;
                    float power = VolumetricDustBeam.SpotPower(light);
                    if (power <= 0 && roomLight.w <= 0)
                        continue;
                    float angle = point ? 0 : Mathf.Min(89, light.spotAngle * 0.5f) * Mathf.Deg2Rad;
                    var bounds = point ? new Bounds(position, Vector3.one * (2 * light.range)) :
                        ConeBounds(position, axis, light.range, angle);
                    if (!point && roomLight.w > 0)
                        bounds.Encapsulate(new Bounds(position + axis * (light.range * 0.5f), Vector3.one * (light.range * 1.4f)));
                    if (!camera.stereoEnabled && !GeometryUtility.TestPlanesAABB(planes, bounds))
                        continue;

                    var tint = VolumetricDustBeam.LightColor(light);
                    var noise = beam.NoiseSettings;
                    noise.z = Mathf.Min(noise.z, stepLimit);
                    var rect = ScreenRectangle(camera, bounds);

                    using var builder = renderGraph.AddRasterRenderPass<Draw>("Sweet Dream / Dust light scattering", out var draw);
                    draw.material = material;
                    draw.apex = new Vector4(position.x, position.y, position.z, light.range);
                    draw.axis = new Vector4(axis.x, axis.y, axis.z, point ? -1 : Mathf.Cos(angle));
                    draw.color = new Vector4(tint.r, tint.g, tint.b, power);
                    draw.roomLight = roomLight;
                    draw.density = beam.DensitySettings;
                    draw.noise = noise;
                    draw.rect = rect;
                    draw.shadowIndex = power > 0 && sampleShadows && beam.UseSpotShadows && shadowAtlas.IsValid() &&
                        light.shadows != LightShadows.None ? FindAdditionalLight(lights, light) : -1;
                    builder.UseTexture(sceneDepth, AccessFlags.Read);
                    if (draw.shadowIndex >= 0)
                        builder.UseTexture(shadowAtlas, AccessFlags.Read);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    // URP binds the depth copy and shadow atlas to their shader globals.
                    draw.innerCos = point ? 1 : beam.InnerCos(light);
                    builder.SetRenderFunc(static (Draw data, RasterGraphContext ctx) =>
                    {
                        Properties.Clear();
                        Properties.SetVector(BeamApex, data.apex);
                        Properties.SetVector(BeamAxis, data.axis);
                        Properties.SetVector(BeamColor, data.color);
                        Properties.SetVector(BeamDensity, data.density);
                        Properties.SetVector(BeamNoise, data.noise);
                        Properties.SetVector(BeamRect, data.rect);
                        Properties.SetVector(RoomLight, data.roomLight);
                        Properties.SetFloat(ShadowIndex, data.shadowIndex);
                        Properties.SetFloat(InnerCone, data.innerCos);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.material, 0, MeshTopology.Triangles, 6, 1, Properties);
                    });
                }
            }

            private static int FindAdditionalLight(UniversalLightData lights, Light wanted)
            {
                int index = 0;
                for (int i = 0; i < lights.visibleLights.Length && index < UniversalRenderPipeline.maxVisibleAdditionalLights; i++)
                {
                    if (i == lights.mainLightIndex)
                        continue;
                    if (lights.visibleLights[i].light == wanted)
                        return index;
                    index++;
                }
                return -1;
            }

            private static Bounds ConeBounds(Vector3 apex, Vector3 axis, float range, float angle)
            {
                // A box containing the finite cone, conservatively clipped to the light's range sphere.
                Vector3 end = apex + axis * range;
                float radius = range * Mathf.Tan(angle);
                Vector3 radial = radius * new Vector3(Mathf.Sqrt(Mathf.Max(0, 1 - axis.x * axis.x)),
                    Mathf.Sqrt(Mathf.Max(0, 1 - axis.y * axis.y)), Mathf.Sqrt(Mathf.Max(0, 1 - axis.z * axis.z)));
                var box = new Bounds();
                box.SetMinMax(Vector3.Max(Vector3.Min(apex, end - radial), apex - Vector3.one * range),
                    Vector3.Min(Vector3.Max(apex, end + radial), apex + Vector3.one * range));
                return box;
            }

            private static Vector4 ScreenRectangle(Camera camera, Bounds bounds)
            {
                if (camera.stereoEnabled)
                    return new Vector4(0, 0, 1, 1);

                var min = bounds.min;
                var max = bounds.max;
                var lower = Vector2.one;
                var upper = Vector2.zero;
                for (int i = 0; i < 8; i++)
                {
                    var point = new Vector3((i & 1) == 0 ? min.x : max.x,
                        (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                    var viewport = camera.WorldToViewportPoint(point);
                    if (viewport.z < camera.nearClipPlane)
                        return new Vector4(0, 0, 1, 1);

                    lower = Vector2.Min(lower, viewport);
                    upper = Vector2.Max(upper, viewport);
                }
                return new Vector4(Mathf.Clamp01(lower.x - 0.002f), Mathf.Clamp01(lower.y - 0.002f),
                    Mathf.Clamp01(upper.x + 0.002f), Mathf.Clamp01(upper.y + 0.002f));
            }
        }
    }
}
