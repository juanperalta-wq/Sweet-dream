Shader "SweetDream/BrisaAgrupada"
{
 Properties{_BaseColor("Tinte",Color)=(1,1,1,1) _Brisa("Brisa",Range(0,1))=.5}
 SubShader{
 Tags{"RenderPipeline"="UniversalPipeline" "RenderType"="Opaque"}
 Pass{
 Tags{"LightMode"="UniversalForwardOnly"}
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma multi_compile_fog
 #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
 #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
 CBUFFER_START(UnityPerMaterial)
 float4 _BaseColor;
 float _Brisa;
 CBUFFER_END
 struct Out{float4 clipPos:SV_POSITION;float3 pos:TEXCOORD0;half3 n:TEXCOORD1;half fog:TEXCOORD2;half3 pigment:TEXCOORD3;};
 Out vert(float3 positionOS:POSITION,float3 normalOS:NORMAL,half4 paint:COLOR){
 Out o;o.pigment=paint.rgb;float3 p=TransformObjectToWorld(positionOS);
 float gust=sin(_Time.y*1.44+p.x*.39+p.z*.47)+.33*sin(_Time.y*3.26+p.z*1.81+p.x*.82);
 float h=max(0,p.y);float bend=(min(h,.65)*.081+h*.018)*_Brisa*paint.a;
 p.xz+=float2(1,.36)*gust*bend;
 o.pos=p;o.clipPos=TransformWorldToHClip(p);o.n=TransformObjectToWorldNormal(normalOS);
 o.fog=ComputeFogFactor(o.clipPos.z);return o;}
 half4 frag(Out i):SV_Target{
 float3 n=normalize(i.n);Light sun=GetMainLight();
 half3 color=SampleSH(n)+sun.color*(.42+.55*abs(dot(n,sun.direction)));
 InputData inputData=(InputData)0;inputData.positionWS=i.pos;inputData.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(i.clipPos);
 uint count=GetAdditionalLightsCount();
 LIGHT_LOOP_BEGIN(count)
 Light lamp=GetAdditionalLight(lightIndex,i.pos);
 color+=lamp.color*lamp.distanceAttenuation*(.28+.64*abs(dot(n,lamp.direction)));
 LIGHT_LOOP_END
 return half4(MixFog(i.pigment*color*saturate(.64+i.pos.y*.46),i.fog),1);
 }
 ENDHLSL
 }
 }
}