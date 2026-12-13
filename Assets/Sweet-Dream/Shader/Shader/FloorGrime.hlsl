#ifndef FLOOR_GRIME_INCLUDED
#define FLOOR_GRIME_INCLUDED

float FG_Hash(float2 p){ p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float2 FG_Hash2(float2 p){ float n = FG_Hash(p); return float2(n, FG_Hash(p + n + 19.19)); }
float FG_Noise(float2 p){
    float2 i = floor(p); float2 f = frac(p); f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(FG_Hash(i), FG_Hash(i + float2(1,0)), f.x), lerp(FG_Hash(i + float2(0,1)), FG_Hash(i + float2(1,1)), f.x), f.y);
}
float FG_Fbm(float2 p){
    float v = 0.0; float a = 0.5;
    for (int i = 0; i < 5; i++){ v += a * FG_Noise(p); p = p * 2.03 + 17.1; a *= 0.5; }
    return v;
}
// distancia al borde de celdas voronoi (cerca de 0 = grieta)
float FG_Edge(float2 p){
    float2 g = floor(p); float2 f = frac(p); float d1 = 8.0; float d2 = 8.0;
    for (int y = -1; y <= 1; y++){
        for (int x = -1; x <= 1; x++){
            float2 o = float2(x, y);
            float2 r = o + FG_Hash2(g + o) * 0.9 - f;
            float d = dot(r, r);
            if (d < d1){ d2 = d1; d1 = d; } else if (d < d2){ d2 = d; }
        }
    }
    return sqrt(d2) - sqrt(d1);
}

void FloorGrime_float(float3 P, float Scale, float Dirt, float Cracks, float Wet, float3 Light, float3 Dark, float3 CrackCol, out float3 Color, out float Smoothness)
{
    float2 uv = P.xz * Scale;
    float2 warp = float2(FG_Fbm(uv * 0.7), FG_Fbm(uv * 0.7 + 31.7)) - 0.5;

    float grain = FG_Noise(uv * 18.0) * 0.5 + FG_Noise(uv * 47.0) * 0.5;
    float blotch = FG_Fbm(uv * 0.6 + warp);
    float t = lerp(1.0, 0.2, saturate(Dirt));
    float grime = smoothstep(t - 0.15, t + 0.15, blotch);

    // juntas de losas
    float2 s = uv * 0.5 + warp * 0.15;
    float2 fs = frac(s);
    float jd = min(min(fs.x, 1.0 - fs.x), min(fs.y, 1.0 - fs.y));
    float joint = 1.0 - smoothstep(0.0, 0.03, jd);

    // grietas (voronoi) solo en zonas elegidas por ruido de baja frecuencia
    float e1 = FG_Edge(uv * 0.8 + warp * 1.5);
    float e2 = FG_Edge(uv * 2.6 + warp * 2.0 + 5.3);
    float crackMask = FG_Fbm(uv * 0.3 + 9.1);
    float zone = smoothstep(1.0 - Cracks - 0.1, 1.0 - Cracks + 0.1, crackMask + 0.2);
    float crack = (1.0 - smoothstep(0.0, 0.06, e1));
    crack = max(crack, (1.0 - smoothstep(0.0, 0.035, e2)) * 0.6);
    crack *= zone;

    // charcos / manchas humedas
    float pud = smoothstep(1.0 - Wet - 0.05, 1.0 - Wet + 0.05, FG_Fbm(uv * 0.35 + 77.0 + warp));

    float3 c = lerp(Light, Dark, grime * 0.85);
    c *= 0.85 + 0.3 * grain;
    c = lerp(c, c * 0.5, joint);
    c = lerp(c, CrackCol, crack);
    c *= lerp(1.0, 0.45, pud);
    Color = c;

    float sm = lerp(0.12 + grain * 0.1, 0.9, pud);
    sm = lerp(sm, 0.05, grime * 0.5);
    Smoothness = sm * (1.0 - crack);
}
#endif
