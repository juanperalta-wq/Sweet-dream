Shader "SweetDream/Casa06/Contacto" {
Properties { _Humedad("Humedad",Float)=0 }
SubShader {
Tags { "Queue"="Transparent-30" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
Pass {
Blend DstColor Zero
ZWrite Off
Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
CBUFFER_START(UnityPerMaterial)
float _Humedad;
CBUFFER_END
struct V{float4 p:SV_POSITION;float2 uv:TEXCOORD0;float3 w:TEXCOORD1;float4 c:COLOR;};
V vert(float4 p:POSITION,float2 uv:TEXCOORD0,float4 c:COLOR){
V o;o.w=TransformObjectToWorld(p.xyz);o.p=TransformWorldToHClip(o.w);o.uv=uv;o.c=c;return o;}
float h(float2 p){float3 a=frac(p.xyx*.1031);a+=dot(a,a.yzx+33.33);return frac((a.x+a.y)*a.z);}
float noise(float2 p){float2 i=floor(p),u=frac(p);u=u*u*(3-2*u);return lerp(lerp(h(i),h(i+float2(1,0)),u.x),lerp(h(i+float2(0,1)),h(i+1),u.x),u.y);}
half4 frag(V i):SV_Target{
float2 a=abs(2*i.uv-1);
if(_Humedad<.5){
float2 d=saturate((1-a)/max(i.c.rg,.01));
float k=smoothstep(0,1,d.x)*smoothstep(0,1,d.y)*i.c.b;
return half4(1-k,1-k*.98,1-k*.94,1);}
float2 p=float2(i.w.x+i.w.z,i.w.y);
float n=.54*noise(p*6)+.26*noise(p*19)+.14*noise(p*66)+.06*noise(p*195);
float edge=(1-smoothstep(.48,1.,a.x))*(1-smoothstep(.69,1.,a.y));
float mask=edge*smoothstep(.18,.67,n-.37*i.uv.y)*i.c.b;
return half4(1-mask*float3(.89,.87,.99),1);}
ENDHLSL
}
}
}