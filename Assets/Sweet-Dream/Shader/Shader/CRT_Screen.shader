Shader "Sweet-Dream/CRT_Screen"
{
    Properties
    {
        _MainTex ("Video (RenderTexture)", 2D) = "black" {}
        [HDR] _Tint ("Tint", Color) = (0.8, 0.4, 1.1, 1)
        _Static ("Estatica", Range(0,1)) = 0.55
        _Scan ("Scanlines", Range(0,1)) = 0.5
        _ScanCount ("Scanline count", Float) = 220
        _Tear ("Cortes horizontales", Range(0,1)) = 0.6
        _Curve ("Curvatura", Range(0,0.3)) = 0.08
        _Aberr ("Aberracion", Range(0,0.02)) = 0.004
        _Glow ("Brillo", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "CRT"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Tint;
                float _Static, _Scan, _ScanCount, _Tear, _Curve, _Aberr, _Glow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

            half4 frag(Varyings i) : SV_Target
            {
                float t = _Time.y;
                float2 uv = i.uv;
                float2 c = uv * 2.0 - 1.0;
                c *= 1.0 + dot(c, c) * _Curve;
                uv = c * 0.5 + 0.5;
                float edge = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);

                // cortes horizontales que se desplazan
                float band = floor(uv.y * 14.0 + t * 3.0);
                float r = Hash(float2(band, floor(t * 8.0)));
                float tear = (r > 0.86 ? (r - 0.86) : 0.0) * _Tear * 4.0;
                uv.x += tear * (Hash(float2(band, t)) - 0.5) * 0.4;

                // video con aberracion cromatica
                float3 v;
                v.r = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv + float2(_Aberr, 0)).r;
                v.g = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).g;
                v.b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv - float2(_Aberr, 0)).b;

                // estatica: grano + rayas horizontales
                float grain = Hash(uv * float2(900.0, 600.0) + frac(t) * 97.0);
                float streak = Hash(float2(floor(uv.y * 260.0), floor(t * 30.0)));
                float stat = saturate(lerp(grain, streak, 0.45) * 1.3);
                float3 col = lerp(v, stat.xxx, _Static);

                // barra de rodillo
                float roll = frac(uv.y * 0.7 - t * 0.12);
                col += 0.12 * smoothstep(0.0, 0.05, roll) * (1.0 - smoothstep(0.05, 0.25, roll));

                col *= 1.0 - _Scan * 0.5 * (0.5 + 0.5 * sin(uv.y * _ScanCount * 6.2831853));
                col *= 0.93 + 0.07 * sin(t * 60.0);
                float2 d = uv - 0.5;
                col *= saturate(1.0 - dot(d, d) * 1.4);
                col *= _Tint.rgb * _Glow * edge;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
