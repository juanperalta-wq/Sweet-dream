#ifndef SUELO_MAYOLICA_V2_INCLUDED
#define SUELO_MAYOLICA_V2_INCLUDED

// Sweet Dream | ceramic tile floor, Unity URP / Shader Graph.
// All packed/data maps must use linear sampling. NormalTex must be a Normal Map.

float SDM2Hash(float2 cell)
{
    cell = frac(cell * float2(123.34, 456.21));
    cell += dot(cell, cell + 45.32);
    return frac(cell.x * cell.y);
}

float SDM2Noise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(
        lerp(SDM2Hash(i), SDM2Hash(i + float2(1, 0)), f.x),
        lerp(SDM2Hash(i + float2(0, 1)), SDM2Hash(i + float2(1, 1)), f.x), f.y);
}

// Quarter-turns preserve square tile proportions. Inverse rotation is used for normals.
float2 SDM2Rotate(float2 p, float turn)
{
    if (turn < 0.5) return p;
    if (turn < 1.5) return float2(-p.y, p.x);
    if (turn < 2.5) return -p;
    return float2(p.y, -p.x);
}

float SDM2Mod2(float value)
{
    return value - 2.0 * floor(value * 0.5);
}

void MayolicaFloorV2_float(
    UnityTexture2D AlbedoTex, UnityTexture2D NormalTex, UnityTexture2D AOTex,
    UnityTexture2D SmoothTex, UnityTexture2D HeightTex,
    float2 UV, float3 ViewDirTS, float3 WorldPos,
    float Tiling, float3 Tint, float NormalStrength, float AOStrength,
    float SmoothMin, float SmoothMax, float Parallax, float Dirt, float Wear,
    float Wetness, float TileVariation, float JointDirt, float TilesPerTexture,
    float DirtScale, float3 DirtColor, float WearScale, float PuddleScale,
    float PuddleCoverage, float WaterSmoothness, float WaterDarkening,
    float WaterNormalFlatten, float RandomizeTiles, float VariationSeed,
    float GroutSmoothness,
    out float3 BaseColor, out float3 NormalTS, out float Smoothness, out float Occlusion)
{
    float2 baseUV = UV * max(Tiling, 0.001);
    float tileCount = clamp(round(TilesPerTexture), 1.0, 32.0);
    float2 grid = baseUV * tileCount;
    float2 cell = floor(grid);
    float2 local = frac(grid);
    float2 edge = min(local, 1.0 - local);
    float nearestEdge = min(edge.x, edge.y);
    float2 dx = ddx(baseUV);
    float2 dy = ddy(baseUV);
    float footprint = max(length(dx), length(dy)) * tileCount;

    // Choose a different source tile of the SAME checkerboard parity.
    // Do not remap odd-sized atlases; they cannot preserve this pattern at every repeat.
    float2 seed = cell + VariationSeed * float2(17.13, 37.71);
    float2 sourceCell = cell;
    float turn = 0.0;
    bool remap = false;
    [branch] if (RandomizeTiles > 0.001 && tileCount >= 2.0 && SDM2Mod2(tileCount) < 0.5)
    {
        remap = SDM2Hash(seed + float2(12.6, 73.2)) < saturate(RandomizeTiles);
        if (remap)
        {
            float parity = SDM2Mod2(cell.x + cell.y);
            float row = min(floor(SDM2Hash(seed + float2(4.1, 18.9)) * tileCount), tileCount - 1.0);
            float pair = min(floor(SDM2Hash(seed + float2(83.7, 9.3)) * (tileCount * 0.5)), tileCount * 0.5 - 1.0);
            sourceCell = float2(2.0 * pair + SDM2Mod2(parity - row), row);
            turn = floor(SDM2Hash(seed + float2(31.9, 52.7)) * 4.0);
        }
    }

    // Explicit gradients ignore discontinuities in the randomized atlas coordinates.
    // Rotate gradients as well so anisotropic filtering remains correctly oriented.
    float2 sampleDx = SDM2Rotate(dx, turn);
    float2 sampleDy = SDM2Rotate(dy, turn);
    float2 mappedLocal = SDM2Rotate(local - 0.5, turn) + 0.5;
    float2 sampleUV = (sourceCell + mappedLocal) / tileCount;

    // Offset parallax: stable tile identity, view-angle fade and bounded displacement.
    float height = SAMPLE_TEXTURE2D_GRAD(HeightTex.tex, HeightTex.samplerstate, sampleUV, sampleDx, sampleDy).r;
    [branch] if (Parallax > 0.00001)
    {
        float3 viewTS = ViewDirTS / max(length(ViewDirTS), 0.0001);
        float facing = saturate(viewTS.z);
        float angleFade = smoothstep(0.08, 0.40, facing);
        float mipFade = 1.0 - smoothstep(0.06, 0.40, footprint);
        float2 offset = (height - 0.5) * clamp(Parallax, 0.0, 0.10)
            * viewTS.xy * angleFade * mipFade / max(facing, 0.35);
        // Offsets near a tile edge are limited to avoid showing the
        // neighbouring atlas tile, while the normal/height retain the grout detail.
        float2 localOffset = clamp(offset * tileCount, -0.15, 0.15);
        float2 shifted = local + localOffset;
        if (remap)
            shifted = saturate(shifted);
        mappedLocal = SDM2Rotate(shifted - 0.5, turn) + 0.5;
        sampleUV = (sourceCell + mappedLocal) / tileCount;
        height = SAMPLE_TEXTURE2D_GRAD(HeightTex.tex, HeightTex.samplerstate, sampleUV, sampleDx, sampleDy).r;
    }

    float3 albedo = SAMPLE_TEXTURE2D_GRAD(AlbedoTex.tex, AlbedoTex.samplerstate, sampleUV, sampleDx, sampleDy).rgb;
    float4 packedNormal = SAMPLE_TEXTURE2D_GRAD(NormalTex.tex, NormalTex.samplerstate, sampleUV, sampleDx, sampleDy);
    float ao = SAMPLE_TEXTURE2D_GRAD(AOTex.tex, AOTex.samplerstate, sampleUV, sampleDx, sampleDy).r;
    float smoothMap = SAMPLE_TEXTURE2D_GRAD(SmoothTex.tex, SmoothTex.samplerstate, sampleUV, sampleDx, sampleDy).r;
    float3 normal = UnpackNormalScale(packedNormal, max(NormalStrength, 0.0));
    normal.xy = SDM2Rotate(normal.xy, turn < 0.5 ? 0.0 : 4.0 - turn);
    normal = normalize(normal);

    // Grout inferred from the actual height and occlusion maps, after parallax.
    float joint = (1.0 - smoothstep(0.24, 0.55, height))
        * (1.0 - smoothstep(0.70, 0.98, ao));

    // Gentle per-tile variation; world-space effects hide large-scale repetition.
    float interior = smoothstep(0.008, 0.045, nearestEdge);
    float identityFade = 1.0 - smoothstep(0.07, 0.40, footprint);
    float strength = saturate(TileVariation) * interior * identityFade;
    float tone = 0.5;
    float age = 0.0;
    float3 tileTint = float3(1.0, 1.0, 1.0);
    [branch] if (TileVariation > 0.001)
    {
        tone = SDM2Hash(seed + float2(3.7, 11.2));
        age = SDM2Hash(seed + float2(41.3, 2.9));
        float warmth = SDM2Hash(seed + float2(9.1, 29.6));
        tileTint = lerp(float3(0.95, 0.99, 1.04), float3(1.06, 1.01, 0.94), warmth);
    }

    float2 world = WorldPos.xz;
    float grime = 0.0;
    float scuff = 0.0;
    float jointGrime = saturate(JointDirt) * joint;
    [branch] if (Dirt > 0.001)
    {
        float2 p = world * max(DirtScale, 0.01);
        float coarse = SDM2Noise(p * 0.63 + 13.5);
        float fine = SDM2Noise(p * 2.15 + 5.3);
        grime = saturate(Dirt) * smoothstep(0.40, 0.78, 0.72 * coarse + 0.28 * fine);
    }
    [branch] if (Wear > 0.001)
    {
        float2 p = world * max(WearScale, 0.01);
        float traffic = SDM2Noise(p * float2(0.84, 0.27) + 8.1);
        float marks = SDM2Noise(p * 5.3 + 11.7);
        float detailFade = 1.0 - smoothstep(0.15, 0.65, max(length(ddx(p)), length(ddy(p))) * 5.3);
        scuff = saturate(Wear) * smoothstep(0.43, 0.76, 0.75 * traffic + 0.25 * lerp(0.5, marks, detailFade));
    }

    // Separate water coverage, intensity and finish. No procedural water work when disabled.
    float wet = 0.0;
    float pool = 0.0;
    [branch] if (Wetness > 0.001 && PuddleCoverage > 0.001)
    {
        float2 p = world * max(PuddleScale, 0.01);
        float basin = 0.78 * SDM2Noise(p * 0.60 + 31.0)
            + 0.22 * SDM2Noise(p * 1.85 + 12.2);
        // Continuous puddle edge; independent of the underlying checkerboard pattern.
        float waterline = lerp(0.91, 0.24, saturate(PuddleCoverage));
        float rim = max(fwidth(basin), 0.012);
        float intensity = saturate(Wetness);
        float coverageFade = smoothstep(0.0, 0.08, PuddleCoverage);
        wet = smoothstep(waterline - 0.085 - rim, waterline + rim, basin) * intensity * coverageFade;
        pool = smoothstep(waterline + rim, waterline + 0.080 + rim, basin) * wet;
    }

    float3 color = albedo * Tint * lerp(float3(1, 1, 1), tileTint * lerp(0.83, 1.14, tone), strength);
    color *= lerp(float3(1, 1, 1), saturate(DirtColor), grime);
    color *= (1.0 - 0.33 * jointGrime) * (1.0 - 0.07 * scuff);
    BaseColor = color * (1.0 - saturate(WaterDarkening) * wet);

    // The source smoothness map is intentionally not inverted (use SmoothMap, not Roughness).
    float low = saturate(min(SmoothMin, SmoothMax));
    float high = saturate(max(SmoothMin, SmoothMax));
    float glaze = smoothstep(0.12, 0.60, smoothMap);
    float dry = lerp(lerp(low, high, glaze), saturate(GroutSmoothness), joint);
    float dullness = saturate(0.32 * age * strength + 0.48 * grime + 0.64 * scuff + 0.36 * jointGrime);
    dry = lerp(dry, min(dry, 0.10), dullness);
    float filmTarget = max(dry, saturate(WaterSmoothness) * 0.76);
    float waterTarget = max(dry, saturate(WaterSmoothness));
    Smoothness = saturate(lerp(lerp(dry, filmTarget, wet), waterTarget, pool));
    NormalTS = normalize(lerp(normal, float3(0, 0, 1), saturate(WaterNormalFlatten) * pool));
    Occlusion = saturate(lerp(1.0, ao, saturate(AOStrength)) * (1.0 - 0.15 * jointGrime));
}


// Optional precision fallback; internal atlas math remains float for stable UVs.
void MayolicaFloorV2_half(
    UnityTexture2D AlbedoTex, UnityTexture2D NormalTex, UnityTexture2D AOTex,
    UnityTexture2D SmoothTex, UnityTexture2D HeightTex,
    half2 UV, half3 ViewDirTS, half3 WorldPos,
    half Tiling, half3 Tint, half NormalStrength, half AOStrength,
    half SmoothMin, half SmoothMax, half Parallax, half Dirt, half Wear,
    half Wetness, half TileVariation, half JointDirt, half TilesPerTexture,
    half DirtScale, half3 DirtColor, half WearScale, half PuddleScale,
    half PuddleCoverage, half WaterSmoothness, half WaterDarkening,
    half WaterNormalFlatten, half RandomizeTiles, half VariationSeed,
    half GroutSmoothness,
    out half3 BaseColor, out half3 NormalTS, out half Smoothness, out half Occlusion)
{
    float3 c, n;
    float sm, oc;
    MayolicaFloorV2_float(
        AlbedoTex, NormalTex, AOTex, SmoothTex, HeightTex,
        UV, ViewDirTS, WorldPos, Tiling, Tint, NormalStrength, AOStrength,
        SmoothMin, SmoothMax, Parallax, Dirt, Wear, Wetness, TileVariation, JointDirt,
        TilesPerTexture, DirtScale, DirtColor, WearScale, PuddleScale,
        PuddleCoverage, WaterSmoothness, WaterDarkening, WaterNormalFlatten,
        RandomizeTiles, VariationSeed, GroutSmoothness, c, n, sm, oc);
    BaseColor = c;
    NormalTS = n;
    Smoothness = sm;
    Occlusion = oc;
}

#endif
