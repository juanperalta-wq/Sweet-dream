#ifndef SUELO_MAYOLICA_INCLUDED
#define SUELO_MAYOLICA_INCLUDED

float MayolicaHash(float2 cell)
{
    cell = frac(cell * float2(123.34, 456.21));
    cell += dot(cell, cell + 45.32);
    return frac(cell.x * cell.y);
}

float MayolicaNoise(float2 noiseUV)
{
    float2 cell = floor(noiseUV);
    float2 blend = frac(noiseUV);
    blend = blend * blend * (3.0 - 2.0 * blend);

    float bottom = lerp(MayolicaHash(cell), MayolicaHash(cell + float2(1, 0)), blend.x);
    float top = lerp(MayolicaHash(cell + float2(0, 1)), MayolicaHash(cell + float2(1, 1)), blend.x);
    return lerp(bottom, top, blend.y);
}

void MayolicaFloor_float(
    UnityTexture2D AlbedoTex, UnityTexture2D NormalTex, UnityTexture2D AOTex,
    UnityTexture2D SmoothTex, UnityTexture2D HeightTex,
    float2 UV, float3 ViewDirTS, float3 WorldPos,
    float Tiling, float3 Tint, float NormalStrength, float AOStrength,
    float SmoothMin, float SmoothMax, float Parallax, float Dirt, float Wear,
    float Wetness, float TileVariation, float JointDirt, float TilesPerTexture,
    out float3 BaseColor, out float3 NormalTS, out float Smoothness, out float Occlusion)
{
    float2 tileUV = UV * max(Tiling, 0.001);
    float height = SAMPLE_TEXTURE2D(HeightTex.tex, HeightTex.samplerstate, tileUV).r;
    float facing = saturate(ViewDirTS.z);
    float relief = smoothstep(0.05, 0.35, facing);
    float2 uv = tileUV + (height - 0.5) * saturate(Parallax) * ViewDirTS.xy
        * relief / max(facing, 0.35);

    float3 albedo = SAMPLE_TEXTURE2D(AlbedoTex.tex, AlbedoTex.samplerstate, uv).rgb;
    float4 packedNormal = SAMPLE_TEXTURE2D(NormalTex.tex, NormalTex.samplerstate, uv);
    float ao = SAMPLE_TEXTURE2D(AOTex.tex, AOTex.samplerstate, uv).r;
    float smoothMap = SAMPLE_TEXTURE2D(SmoothTex.tex, SmoothTex.samplerstate, uv).r;

    // Keep tile identity independent of camera movement and parallax.
    float2 grid = tileUV * max(round(TilesPerTexture), 1.0);
    float2 cell = floor(grid);
    float2 cellUV = frac(grid);
    float2 edge = min(cellUV, 1.0 - cellUV);
    float interior = smoothstep(0.005, 0.045, min(edge.x, edge.y));
    float tileStrength = saturate(TileVariation) * interior
        * (1.0 - smoothstep(0.06, 0.28, max(fwidth(grid.x), fwidth(grid.y))));
    float tone = MayolicaHash(cell + 3.7);
    float age = MayolicaHash(cell + 41.3);
    float warmth = MayolicaHash(cell + 9.1);
    float3 tileTint = lerp(float3(0.94, 0.99, 1.06), float3(1.08, 1.01, 0.91), warmth);

    float joint = (1.0 - smoothstep(0.25, 0.53, height))
        * (1.0 - smoothstep(0.72, 0.99, ao));
    float2 world = WorldPos.xz;
    float mottling = MayolicaNoise(world * 0.55);
    float flecks = MayolicaNoise(world * 2.3 + 5.3);
    float grime = saturate(Dirt) * smoothstep(0.4, 0.81, 0.7 * mottling + 0.3 * flecks);
    float jointGrime = saturate(JointDirt) * joint;
    float traffic = MayolicaNoise(world * float2(0.85, 0.24) + 8.1);
    float marks = MayolicaNoise(world * 8.0 + 11.7);
    float scuff = saturate(Wear) * smoothstep(0.42, 0.77, 0.68 * traffic + 0.32 * marks);

    // A feathered waterline surrounds a smoother pool. Wetness zero stays dry.
    float wetness = saturate(Wetness);
    float basin = 0.76 * MayolicaNoise(world * 0.58 + 31.0)
        + 0.24 * MayolicaNoise(world * 1.65 + 12.2) + 0.05 * joint;
    float waterline = lerp(0.90, 0.28, wetness);
    float rim = max(fwidth(basin), 0.018);
    float wet = smoothstep(waterline - 0.07 - rim, waterline, basin) * smoothstep(0.0, 0.14, wetness);
    float pool = smoothstep(waterline, waterline + 0.055 + rim, basin) * wet;

    float3 color = albedo * Tint * lerp(float3(1, 1, 1), tileTint * lerp(0.74, 1.22, tone), tileStrength);
    color *= lerp(float3(1, 1, 1), float3(0.55, 0.46, 0.37), grime);
    color *= (1.0 - 0.46 * jointGrime) * (1.0 - 0.12 * scuff);
    BaseColor = color * lerp(1.0, 0.59, wet);

    float glaze = smoothstep(0.17, 0.46, smoothMap) * (1.0 - joint);
    float drySmoothness = lerp(SmoothMin, SmoothMax, glaze);
    float dullness = saturate(0.50 * age * tileStrength + 0.55 * grime + 0.72 * scuff + 0.72 * jointGrime);
    drySmoothness = lerp(drySmoothness, min(SmoothMin, 0.10), dullness);
    Smoothness = saturate(lerp(lerp(drySmoothness, max(drySmoothness, 0.70), wet), 0.98, pool));

    float3 normal = UnpackNormalScale(packedNormal, NormalStrength);
    NormalTS = normalize(lerp(normal, float3(0, 0, 1), 0.92 * pool));
    Occlusion = lerp(1.0, ao, saturate(AOStrength)) * (1.0 - 0.23 * jointGrime);
}
#endif
