#ifndef PARED_VIEJA_INCLUDED
#define PARED_VIEJA_INCLUDED

float PV_Hash(float2 p){ p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float PV_Noise(float2 p){
    float2 i = floor(p); float2 f = frac(p); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(PV_Hash(i), PV_Hash(i + float2(1,0)), f.x), lerp(PV_Hash(i + float2(0,1)), PV_Hash(i + float2(1,1)), f.x), f.y);
}
float PV_FBM(float2 p){ float a = 0.5; float s = 0.0; for (int k = 0; k < 5; k++){ s += a * PV_Noise(p); p = p * 2.03 + 17.1; a *= 0.5; } return s; }

void ParedVieja_float(
    UnityTexture2D AlbedoTex, UnityTexture2D NormalTex, UnityTexture2D AOTex, UnityTexture2D SmoothTex, UnityTexture2D HeightTex,
    float2 UV, float3 ViewDirTS, float3 WorldPos,
    float Tiling, float3 Tint, float NormalStrength, float AOStrength, float SmoothMin, float SmoothMax, float Parallax,
    float Dirt, float Streaks, float Damp, float FloorY, float Wear,
    out float3 BaseColor, out float3 NormalTS, out float Smoothness, out float Occlusion)
{
    float2 uv = UV * Tiling;
    float h0 = SAMPLE_TEXTURE2D(HeightTex.tex, HeightTex.samplerstate, uv).r;
    uv += (h0 - 0.5) * Parallax * ViewDirTS.xy / (ViewDirTS.z + 0.42);

    float3 alb = SAMPLE_TEXTURE2D(AlbedoTex.tex, AlbedoTex.samplerstate, uv).rgb;
    float4 nrm = SAMPLE_TEXTURE2D(NormalTex.tex, NormalTex.samplerstate, uv);
    float ao   = SAMPLE_TEXTURE2D(AOTex.tex, AOTex.samplerstate, uv).r;
    float sm   = SAMPLE_TEXTURE2D(SmoothTex.tex, SmoothTex.samplerstate, uv).r;
    float hgt  = SAMPLE_TEXTURE2D(HeightTex.tex, HeightTex.samplerstate, uv).r;

    // coordenadas de mundo para suciedad que no se repite (a lo largo de la pared horizontal = x+z)
    float along = WorldPos.x + WorldPos.z;
    float y = WorldPos.y - FloorY;

    float cavity = 1.0 - smoothstep(0.25, 0.65, hgt);                 // grietas y huecos

    // chorreras de agua / mugre que bajan desde arriba
    float streakN = PV_FBM(float2(along * 2.6, WorldPos.y * 0.28));
    float streak = saturate((streakN - 0.46) * 3.2) * Streaks;
    // humedad ascendente desde el piso (mancha oscura que sube) con borde irregular
    float edge = 0.55 + (PV_FBM(float2(along * 1.4, 3.3)) - 0.5) * 0.9;
    float damp = (1.0 - smoothstep(edge * 0.6, edge * 1.4, y)) * Damp;
    // manchas grandes de mugre + moho
    float blot = saturate((PV_FBM(float2(along * 0.45, WorldPos.y * 0.45) + 7.7) - 0.42) * 2.6) * Dirt;
    float mold = saturate((PV_FBM(float2(along * 1.1, WorldPos.y * 1.1) + 21.0) - 0.58) * 4.0) * damp;
    float scuff = saturate((PV_FBM(float2(along * 7.0, WorldPos.y * 7.0) + 5.0) - 0.5) * 2.2) * Wear;

    float3 col = alb * Tint;
    col = lerp(col, col * float3(0.33, 0.29, 0.25), blot * 0.8);
    col = lerp(col, col * float3(0.20, 0.19, 0.17), streak * 0.75);
    col = lerp(col, col * float3(0.38, 0.34, 0.30), damp * 0.7);      // pared humeda oscura
    col = lerp(col, float3(0.10, 0.16, 0.08), mold * 0.7);            // moho verdoso
    col *= 1.0 - scuff * 0.15;
    col *= lerp(1.0, 0.45, cavity * Dirt);                             // mugre en grietas

    // pintura/yeso envejecido mate; zonas humedas y chorreras mas brillantes
    float s = lerp(SmoothMin, SmoothMax, sm);
    s = lerp(s, 0.85, saturate(damp * 0.6 + streak * 0.4));
    s *= 1.0 - blot * 0.5;
    s *= 1.0 - scuff * 0.4;

    float3 n = UnpackNormalScale(nrm, NormalStrength);
    n = normalize(lerp(n, float3(0, 0, 1), damp * 0.35));

    BaseColor = col;
    NormalTS = n;
    Smoothness = saturate(s);
    Occlusion = lerp(1.0, ao, AOStrength) * lerp(1.0, 0.55, cavity * Dirt * 0.7);
}
#endif
