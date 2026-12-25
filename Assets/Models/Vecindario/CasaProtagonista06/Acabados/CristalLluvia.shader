Shader "SweetDream/Casa06/CristalLluvia" {
Properties {
_Tint("Tinte", Color)=(0.34,0.46,0.52,1)
_Alpha("Opacidad frontal", Range(0,0.6))=0.09
_Borde("Reflejo lateral",Range(0,1))=0.38
}
SubShader {
Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
Pass {
Blend SrcAlpha OneMinusSrcAlpha
ZWrite Off
Cull Back
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
CBUFFER_START(UnityPerMaterial)
float4 _Tint;
float _Alpha, _Borde;
CBUFFER_END
struct V {float4 pos:SV_POSITION;float3 world:TEXCOORD0; float3 normal:TEXCOORD1;};
V vert(float4 pos:POSITION,float3 normal:NORMAL){
 V o;o.world=TransformObjectToWorld(pos.xyz);o.pos=TransformWorldToHClip(o.world);o.normal=TransformObjectToWorldNormal(normal);return o;}
half4 frag(V i):SV_Target{
 float3 v=GetWorldSpaceNormalizeViewDir(i.world), n=normalize(i.normal);
 float f=pow(1-saturate(dot(v,n)),3);
 float2 p=i.world.xy*float2(59,37);
 float2 cell=floor(p);
 float h=frac(sin(dot(cell,float2(73.61,28.34)))*713.13);
 float2 q=frac(p)-.19-.61*float2(h,frac(h*53.3));
 float wet=(1-smoothstep(.018,.109,length(q)))*step(.85,h);
 half4 raw=SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0,samplerunity_SpecCube0,reflect(-v,n),1.4);
 float3 reflection=raw.rgb*unity_SpecCube0_HDR.x;
 return half4(_Tint.rgb*.21+min(reflection,1.2)*.64+wet*.18,saturate(_Alpha+_Borde*f+.19*wet));
}
ENDHLSL
}
}
}