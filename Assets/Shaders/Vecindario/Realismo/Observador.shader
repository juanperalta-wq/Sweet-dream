Shader "SweetDream/Observador" {
Properties{_Centro("Centro",Float)=68.35 _Giro("Giro",Float)=0 _Sombra("Sombra",Float)=0 _Luz("Luz",Float)=1}
SubShader{Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
Pass{Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#pragma multi_compile_fog
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
float _Sombra,_Luz,_Centro,_Giro;
struct V{float4 clip:SV_POSITION;float3 w:TEXCOORD0;float fog:TEXCOORD1;};
V vert(float3 p:POSITION){V o;o.w=TransformObjectToWorld(p);o.clip=TransformWorldToHClip(o.w);o.fog=ComputeFogFactor(o.clip.z);return o;}
float shape(float2 q,float2 radius){return 1-smoothstep(.85,1.1,length(q/radius));}
half4 frag(V i):SV_Target{
 float3 v=normalize(_WorldSpaceCameraPos.xyz-i.w);
 float2 p=i.w.zy-float2(_Centro,1.72);
 float2 q=p-v.zy*.115/max(.45,abs(v.x))-float2(.21,0);
 float2 h=q-float2(.015+_Giro*.16,.175);float head=shape(mul(float2x2(cos(_Giro),-sin(_Giro),sin(_Giro),cos(_Giro)),h),float2(.119,.17));
 float neck=shape(q-float2(0,.016),float2(.072,.152));
 float shoulders=shape(q+float2(0,.22),float2(.27,.196));
 float body=shape(q+float2(0,.49),float2(.25,.48));
 float s=max(max(head,neck),max(shoulders,body));
 float curtain=.82+.1*sin(32*p.x+sin(11*p.x))+.04*cos(67*p.x);
 float3 light=float3(.62,.32,.137)*curtain*(1-.5*length(p))*(1-.965*s*_Sombra);
 float3 glass=float3(.012,.024,.035)+.036*pow(1-abs(v.x),2);
 return half4(MixFog(glass+_Luz*light,i.fog),1);
}
ENDHLSL
}}}