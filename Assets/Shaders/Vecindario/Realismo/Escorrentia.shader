Shader "SweetDream/Escorrentia"{
Properties{_Caudal("Caudal",Range(0,1))=1}
SubShader{
Tags{"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+34" "RenderType"="Transparent"}
Pass{
Blend SrcAlpha OneMinusSrcAlpha
ZWrite Off Cull Off
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#include "../AmbienteSD.hlsl"
float _Caudal;
struct V{float4 p:SV_POSITION;float4 uv:TEXCOORD0;float3 world:TEXCOORD1;};
V vert(float3 p:POSITION,float4 uv:TEXCOORD0){
 V o;o.world=TransformObjectToWorld(p);o.p=TransformWorldToHClip(o.world);o.uv=uv;return o;
}
half4 frag(V i):SV_Target{
 float x=i.uv.x, y=i.uv.y, k=i.uv.z, t=_Time.y;
 float d=distance(_WorldSpaceCameraPos,i.world);
 float fade=1-smoothstep(6.,16.,d);
 if(k<.5){
  float2 st=GetNormalizedScreenSpaceUV(i.p);
  float2 p=float2(x*2.4,y*3.9-t*1.72);
  float warp=sdNoise(i.world.xz*8.7)-.5;
  float rip=sdNoise(p+warp);
  float fine=sdNoise(float2(x*9.3,y*11.2-t*5.8)+2*rip);
  float slope=(rip-.5)*.72+(fine-.5)*.28;
  float edge=abs(x+warp*.32+slope*.12);
  float mask=1-smoothstep(.36,.99,edge);
  clip(mask*fade-.005);
  float2 shift=float2(slope,.45*(fine-.5))*.006/max(1,d*.67);
  float3 floorCol=SampleSceneColor(saturate(st+shift));
  float grazing=1-saturate(abs(normalize(_WorldSpaceCameraPos.xyz-i.world).y));
  float glint=smoothstep(.76,.96,fine)*smoothstep(.38,.8,rip);
  float3 c=floorCol*(.76+.26*rip)+float3(.46,.64,.78)*(.012+.044*grazing+.11*glint);
  return half4(c,mask*fade*i.uv.w*saturate(_Caudal*.81));
 }
 float flow=y-t*(k>.5?1.34:.56);
 float phase=flow*36+x*3+sin(flow*16+x*9)+.53*sin(flow*43-x*23);
 float waveSum=sin(phase)+.59*sin(phase*1.71+x*7);
 float glint=smoothstep(.94,1.55,waveSum);
 float edge=abs(x+.075*sin(y*19+t*2)+.04*sin(phase*.38));
 float3 tint=lerp(float3(.29,.42,.55),float3(.53,.46,.31),.48+.42*sin(i.world.z*.56));
 float3 color=tint*(.095+glint*.36+.08*waveSum);
 float a=(1-smoothstep(.55,1.,edge))*(.39+.24*glint);
 if(k>.5){a=.53+.12*waveSum;color=tint*(.36+.72*glint+.12*waveSum);}
 if(k>1.5){a*=smoothstep(.1,.65,sin(phase*.61));color=tint*1.4;}
 if(k>2.5){float r=length(float2(x,y));float ripple=pow(saturate(cos(r*23-t*12)),12);color=tint*(.08+ripple*.68);a=(1-smoothstep(.48,1.,r))*.61;}
 return half4(color, saturate(a*_Caudal*fade*i.uv.w));
}
ENDHLSL
}
}
}