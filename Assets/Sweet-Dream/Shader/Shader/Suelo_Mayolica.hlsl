#ifndef SUELO_MAYOLICA_INCLUDED
#define SUELO_MAYOLICA_INCLUDED

float MH_Hash(float2 p){ p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float MH_Noise(float2 p){
    float2 i = floor(p); float2 f = frac(p); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(MH_Hash(i), MH_Hash(i + float2(1,0)), f.x), lerp(MH_Hash(i + float2(0,1)), MH_Hash(i + float2(1,1)), f.x), f.y);
}
float MH_FBM(float2 p){ float a = 0.5; float s = 0.0; for (int k = 0; k < 4; k++){ s += a * MH_Noise(p); p = p * 2.03 + 17.1; a *= 0.5; } return s; }

void MayolicaFloor_float(
    UnityTexture2D AlbedoTex, UnityTexture2D NormalTex, UnityTexture2D AOTex, UnityTexture2D SmoothTex, UnityTexture2D HeightTex,
    float2 UV, float3 ViewDirTS, float3 WorldPos,
    float Tiling, float3 Tint, float NormalStrength, float AOStrength, float SmoothMin, float SmoothMax, float Parallax, float Dirt, float Wear,
    float Wetness, float TileVariation, float JointDirt, float TilesPerTexture,
    out float3 BaseColor, out float3 NormalTS, out float Smoothness, out float Occlusion)
{
    float2 uv = WorldPos.xz * Tiling; // mapeo planar en mundo
    float h0 = SAMPLE_TEXTURE2D(HeightTex.tex, HeightTex.samplerstate, uv).r;
    uv += (h0 - 0.5) * Parallax * ViewDirTS.xy / (ViewDirTS.z + 0.42);

    float3 alb = SAMPLE_TEXTURE2D(AlbedoTex.tex, AlbedoTex.samplerstate, uv).rgb;
    float4 nrm = SAMPLE_TEXTURE2D(NormalTex.tex, NormalTex.samplerstate, uv);
    float ao   = SAMPLE_TEXTURE2D(AOTex.tex, AOTex.samplerstate, uv).r;
    float sm   = SAMPLE_TEXTURE2D(SmoothTex.tex, SmoothTex.samplerstate, uv).r;
    float hgt  = SAMPLE_TEXTURE2D(HeightTex.tex, HeightTex.samplerstate, uv).r;

    // identidad de cada baldosa
    float2 cell = floor(uv * TilesPerTexture);
    float r1 = MH_Hash(cell + 3.7); float r2 = MH_Hash(cell + 41.3); float r3 = MH_Hash(cell + 9.1);

    // mascara de juntas: la altura baja = junta
    float joint = 1.0 - smoothstep(0.30, 0.55, hgt);

    float2 w = WorldPos.xz;
    float low  = MH_FBM(w * 0.35);
    float mid  = MH_FBM(w * 1.7 + 5.3);
    float high = MH_FBM(w * 9.0 + 11.7);
    float grime = saturate((low - 0.38) * 2.4 + (mid - 0.5) * 0.7) * Dirt;
    float scuff = saturate((high - 0.45) * 2.0) * Wear;

    // charcos / humedad: zonas bajas de ruido + acumulacion en juntas
    float pud = saturate((MH_FBM(w * 0.55 + 31.0) - (1.0 - Wetness * 0.8)) * 7.0);
    pud = saturate(pud + joint * Wetness * 0.5);

    float3 col = alb * Tint;
    // cada baldosa distinta: brillo y tinte propios
    col *= 1.0 + (r1 - 0.5) * 0.45 * TileVariation;
    col *= lerp(float3(1,1,1), float3(1.06, 0.97, 0.88), (r2 - 0.5) * TileVariation + 0.0);
    col = lerp(col, col * float3(0.30, 0.26, 0.22), grime * 0.85);
    col *= 1.0 - scuff * 0.18;
    col *= lerp(1.0, 0.30, joint * JointDirt);          // mugre acumulada en juntas
    col *= lerp(1.0, 0.50, pud);                         // humedad oscurece

    float s = lerp(SmoothMin, SmoothMax, saturate(pow(sm, 1.4)));
    s *= 1.0 - (r3 * TileVariation) * 0.55;              // baldosas mas gastadas = mas mates
    s *= 1.0 - grime * 0.8;
    s *= 1.0 - scuff * 0.5;
    s *= 1.0 - joint * JointDirt * 0.85;
    s = lerp(s, 0.97, pud);                              // charcos casi espejo

    float3 n = UnpackNormalScale(nrm, NormalStrength);
    n = normalize(lerp(n, float3(0, 0, 1), pud * 0.85)); // el agua aplana la superficie

    BaseColor = col;
    NormalTS = n;
    Smoothness = saturate(s);
    Occlusion = lerp(1.0, ao, AOStrength) * lerp(1.0, 0.55, joint * JointDirt * 0.6);
}
#endif
