#ifndef FACTORY_WALL_INCLUDED
#define FACTORY_WALL_INCLUDED

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

float FW_Hash(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float FW_Noise(float2 p)
{
    float2 cell = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(FW_Hash(cell), FW_Hash(cell + float2(1, 0)), f.x),
        lerp(FW_Hash(cell + float2(0, 1)), FW_Hash(cell + 1), f.x), f.y);
}

float FW_FBM(float2 p)
{
    return 0.57 * FW_Noise(p)
         + 0.29 * FW_Noise(p * 2.03 + 17.1)
         + 0.14 * FW_Noise(p * 4.11 + 41.3);
}

float2 FW_Mirror(float2 uv)
{
    return 1.0 - abs(1.0 - frac(uv * 0.5) * 2.0);
}

float4 FW_S(UnityTexture2D textureMap, float2 uv, float2 dx, float2 dy)
{
    return SAMPLE_TEXTURE2D_GRAD(textureMap.tex, sampler_TrilinearClamp, uv, dx, dy);
}

void FactoryWall_float(
    UnityTexture2D AlbedoTex, UnityTexture2D NormalTex, UnityTexture2D SmoothTex, UnityTexture2D AOTex, UnityTexture2D HeightTex, UnityTexture2D WetTex,
    float2 UV, float3 ViewDirWS, float3 WorldPos, float3 NormalWS, float3 TangentWS, float3 BitangentWS,
    float WorldSpaceUV, float2 Tiling, float2 Offset, float TextureScale, float SectionBaseY, float SectionHeight, float VerticalMirror,
    float3 BaseTint, float ColorIntensity, float Saturation, float Brightness,
    float NormalStrength, float MetallicStrength, float SmoothStrength, float AOStrength, float HeightStrength, float EnableParallax,
    float EnableWetness, float WetAmount, float3 WetColor, float WetSmoothness, float WetNoiseScale, float WetThreshold, float WetContrast, float WetNormalStrength, float WetMaskInfluence,
    float EnableGrunge, float3 GrungeColor, float GrungeIntensity, float GrungeScale, float GrungeContrast, float MoldAmount, float3 MoldColor,
    UnityTexture2D GrungeTex, float DrySmoothness, float RunoffSmoothness, float LockPaintStripe,
    out float3 BaseColor, out float3 NormalTS, out float Metallic, out float Smoothness, out float Occlusion)
{
    float3 normal = normalize(NormalWS);
    float3 tangent = normalize(TangentWS - normal * dot(TangentWS, normal));
    float3 crossTangent = cross(normal, tangent);
    float3 bitangent = crossTangent * (dot(crossTangent, BitangentWS) < 0.0 ? -1.0 : 1.0);
    float3 across = cross(float3(0, 1, 0), normal);
    across = dot(across, across) > 1e-4 ? normalize(across) : tangent;
    float3 up = cross(normal, across);
    // Preview meshes use their own UVs. The world projection expects a flat wall.
#if defined(SHADERGRAPH_PREVIEW) || defined(SHADERGRAPH_PREVIEW_MAIN)
    const bool worldUV = false;
#else
    bool worldUV = WorldSpaceUV > 0.5;
#endif
    bool paintStripe = LockPaintStripe > 0.5;
    bool mirrorV = !paintStripe && VerticalMirror > 0.5;

    float section = max(SectionHeight, 0.01);
    float scale = max(TextureScale, 0.01);
    float aspect = AlbedoTex.texelSize.z / max(AlbedoTex.texelSize.w, 1.0);
    float2 wall = float2(dot(WorldPos, across), WorldPos.y);
    float2 rawUV = worldUV ? float2(wall.x / (section * aspect), (wall.y - SectionBaseY) / section) : UV;
    // The painted band uses the section's original V from bottom to top.
    float bandV = rawUV.y;
    rawUV = rawUV * Tiling / scale + Offset;
    if (paintStripe) rawUV.y = bandV;

    float2 dx = ddx(rawUV);
    float2 dy = ddy(rawUV);
    UNITY_BRANCH if (EnableParallax > 0.5 && HeightStrength > 0.0)
    {
        float2 heightUV = FW_Mirror(rawUV);
        if (!mirrorV) heightUV.y = saturate(rawUV.y);
        float2 heightSign = 1.0 - 2.0 * step(1.0, frac(rawUV * 0.5) * 2.0);
        if (!mirrorV) heightSign.y = 1.0;
        float height = FW_S(HeightTex, heightUV, dx * heightSign, dy * heightSign).r - 0.5;
        float3 view = normalize(ViewDirWS);
        float2 viewUV = worldUV ? float2(dot(view, across), dot(view, up)) : float2(dot(view, tangent), dot(view, bitangent));
        float2 shift = height * HeightStrength * viewUV / max(0.24, dot(view, normal));
        if (paintStripe)
        {
            // Keep the two paint boundaries in the supplied Albedo in place.
            float stripeDistance = min(abs(bandV - 0.682), abs(bandV - 0.876));
            shift.y *= smoothstep(0.008, 0.028, stripeDistance);
        }
        rawUV += clamp(shift, -0.035, 0.035);
    }

    float2 uv = FW_Mirror(rawUV);
    if (!mirrorV) uv.y = saturate(rawUV.y);
    float2 signUV = 1.0 - 2.0 * step(1.0, frac(rawUV * 0.5) * 2.0);
    if (!mirrorV) signUV.y = 1.0;
    dx *= signUV;
    dy *= signUV;

    float3 col = FW_S(AlbedoTex, uv, dx, dy).rgb * BaseTint * ColorIntensity;
    float luminance = dot(col, float3(0.2126, 0.7152, 0.0722));
    col = lerp(luminance.xxx, col, Saturation) * Brightness;

    float ao = FW_S(AOTex, uv, dx, dy).r;
    float mappedSmoothness = FW_S(SmoothTex, uv, dx, dy).r;
    float surfaceSmoothness = saturate(DrySmoothness + (mappedSmoothness - 0.5) * 0.22 * SmoothStrength);
    float2 noiseUV = worldUV ? wall : UV * float2(section * aspect, section);

    float wet = 0.0;
    float damp = 0.0;
    float runoff = 0.0;
    UNITY_BRANCH if (EnableWetness > 0.5 && WetAmount > 0.0)
    {
        float mask = FW_S(WetTex, uv, dx, dy).r;
        float2 flowUV = noiseUV * WetNoiseScale * float2(1.0, 0.22);
        float flow = FW_FBM(flowUV);
        float pattern = lerp(flow, mask, WetMaskInfluence);
        float threshold = WetThreshold + (0.4 - WetAmount) * 0.48;
        float width = rcp(max(WetContrast, 1.0));
        float coverage = smoothstep(0.0, 0.25, WetAmount);
        wet = smoothstep(threshold - width * 0.45, threshold + width * 0.45, pattern) * coverage;
        damp = smoothstep(threshold - width * 1.25, threshold, pattern) * coverage;
        runoff = smoothstep(threshold + width * 0.35, threshold + width * 1.4, pattern)
               * smoothstep(0.30, 0.65, flow);
    }

    float normalMipScale = lerp(1.0, 1.65, wet);
    float3 n = UnpackNormalScale(FW_S(NormalTex, uv, dx * normalMipScale, dy * normalMipScale), NormalStrength);
    n.xy *= signUV;
    // Fade the perpendicular slope across a mirrored seam at the pixel footprint.
    float2 seam = min(uv, 1.0 - uv);
    float2 footprint = clamp(abs(dx) + abs(dy), 0.0015, 0.12);
    n.x *= smoothstep(0.0, footprint.x, seam.x);
    if (mirrorV) n.y *= smoothstep(0.0, footprint.y, seam.y);
    n = normalize(n);

    float dirt = 0.0;
    UNITY_BRANCH if (EnableGrunge > 0.5 && (GrungeIntensity > 0.0 || MoldAmount > 0.0))
    {
        float mask = FW_S(GrungeTex, uv, dx, dy).r;
        float2 grungeUV = noiseUV * GrungeScale;
        float grain = FW_FBM(grungeUV + 3.1);
        float streaks = FW_Noise(grungeUV * float2(1.7, 0.35) + 8.7);
        float shaped = saturate((lerp(grain, streaks, 0.4) - 0.5) * GrungeContrast + 0.5);
        dirt = saturate((shaped + (1.0 - ao) * 0.75) * GrungeIntensity * mask);
        float mold = smoothstep(0.55, 0.8, grain) * MoldAmount
                   * saturate(0.25 + damp + (1.0 - ao) * 0.70) * mask;
        col = lerp(col, col * GrungeColor, dirt);
        col = lerp(col, col * MoldColor, mold * 0.60);
        surfaceSmoothness *= 1.0 - max(dirt * 0.28, mold * 0.40);
    }

    col = lerp(col, col * 0.90, damp);
    col = lerp(col, col * WetColor, wet);
    surfaceSmoothness = lerp(surfaceSmoothness, lerp(WetSmoothness, RunoffSmoothness, runoff), wet);
    n.xy *= lerp(1.0, WetNormalStrength, wet);

    if (worldUV)
    {
        float3 nWorld = across * n.x + up * n.y + normal * n.z;
        n = float3(dot(nWorld, tangent), dot(nWorld, bitangent), dot(nWorld, normal));
    }

    BaseColor = max(col, 0.0);
    NormalTS = normalize(n);
    Metallic = saturate(MetallicStrength);
    Smoothness = saturate(surfaceSmoothness);
    Occlusion = saturate(lerp(1.0, ao, AOStrength) * (1.0 - dirt * 0.12));
}
#endif
