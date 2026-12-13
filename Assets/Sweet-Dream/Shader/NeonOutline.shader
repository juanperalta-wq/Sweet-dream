Shader "Sweet-Dream/NeonOutline"
{
    Properties
    {
        [HDR] _Color ("Color neon", Color) = (2.4, 0.5, 3.2, 1)
        _Center ("Centro (objeto)", Vector) = (0,0,0,0)
        _Extents ("Extension (objeto)", Vector) = (1,1,1,0)
        _Thickness ("Grosor (objeto)", Float) = 0.02
        _Glow ("Brillo", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+1" }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "UniversalForward" }
            Cull Front
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Center;
                float4 _Extents;
                float _Thickness;
                float _Glow;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 e = max(_Extents.xyz, 1e-4);
                float3 p = _Center.xyz + (v.positionOS.xyz - _Center.xyz) * (1.0 + _Thickness / e);
                o.positionCS = TransformObjectToHClip(p);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float pulse = 1.0 + 0.18 * sin(_Time.y * 4.0);
                return half4(_Color.rgb * _Glow * pulse, 1);
            }
            ENDHLSL
        }
    }
}
