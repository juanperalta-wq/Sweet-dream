Shader "SweetDream/Lluvia"
{
Properties{_Wet("Gotas",Range(0,1))=0 _Lens("Lente",Float)=0}
SubShader{
Tags{"RenderPipeline"="UniversalPipeline" "Queue"="Transparent+80" "RenderType"="Transparent"}
Pass{
Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
HLSLPROGRAM
#pragma vertex vert
#pragma fragment frag
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
float _Wet,_Lens;
struct V{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 col:COLOR;};
V vert(float3 p:POSITION,float2 uv:TEXCOORD0,float4 c:COLOR){
 V o;o.pos=TransformObjectToHClip(p);o.uv=uv;o.col=c;return o;
}
float rnd(float2 p){float3 a=frac(p.xyx*.1031);a+=dot(a,a.yzx+33.33);return frac((a.x+a.y)*a.z);}
float3 beads(float2 p,float t,float slide){
 float2 id=floor(p);float h=rnd(id);float a=frac(t*(.13+.13*h)+h*14);
 float2 q=frac(p)-float2(.21+.58*frac(h*72),lerp(.18+.64*frac(h*52),.82-.64*a*a,slide));
 q.x+=slide*.023*sin(a*11+h*35);q.y*=1-.39*slide;
 q/= .036+.071*frac(h*39);
 float m=(1-smoothstep(.72,1.,dot(q,q)))*smoothstep(.0,.11,a)*(1-smoothstep(.65,1.,a))*step(.58,h);
 return float3(q,m);
}
half4 frag(V i):SV_Target{
 if(_Lens<.5){
 float2 q=2*i.uv-1;
 float fade=1-abs(q.x);
 if(i.col.a>.5) return half4(i.col.rgb,.42*(i.col.a-.5)*(1-smoothstep(.03,.22,abs(length(q)-.77))));
 return half4(i.col.rgb,i.col.a*fade*(1-q.y*q.y));
 }
 float2 uv=GetNormalizedScreenSpaceUV(i.pos);
 float2 p=(uv-.5)*float2(_ScreenParams.x/_ScreenParams.y,1);
 float3 b=beads(p*7.6+.42,_Time.y,1);
 float3 s=beads(p*16.5+1.24,_Time.y,0);
 b=s.z>b.z?s:b;
 float m=b.z*_Wet*smoothstep(.04,.4,length(p));
 clip(m-.01);
 float3 col=SampleSceneColor(saturate(uv-b.xy*.014));
 float spec=pow(saturate(1-length(b.xy-float2(-.31,.43))),9);
 col=col*(.81+.27*b.y)+float3(.63,.78,1)*(spec*.74+.07*pow(length(b.xy),5));
 return half4(col,m*.88);
}
ENDHLSL
}
}
}