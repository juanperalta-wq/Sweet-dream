#ifndef SD_REALISMO
#define SD_REALISMO
#include "../AmbienteSD.hlsl"
void SDMadera_float(float3 P, float3 N, UnityTexture2D Albedo, UnityTexture2D Relieve, UnityTexture2D Oclusion, UnityTexture2D Rugosidad, float Escala, float Fuerza, float Vertical, float Tono, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 axis=abs(N);
float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*Escala;

uv=lerp(uv,uv.yx,Vertical);
float3 al=SAMPLE_TEXTURE2D(Albedo.tex,Albedo.samplerstate,uv).rgb;
float lumin=dot(al,float3(.2126,.7152,.0722));
float3 bump=UnpackNormal(SAMPLE_TEXTURE2D(Relieve.tex,Relieve.samplerstate,uv));
Detalle=normalize(float3(bump.xy*Fuerza, max(.4,bump.z)));
Sombra=lerp(1.,SAMPLE_TEXTURE2D(Oclusion.tex,Oclusion.samplerstate,uv).r,.72);
Brillo=saturate((1-SAMPLE_TEXTURE2D(Rugosidad.tex,Rugosidad.samplerstate,uv).r)*.78);
Luz=0; Metal=0; ColorFinal=al;

float3 brown=lerp(float3(.17,.075,.034),float3(.36,.192,.086),Tono);
float grain=clamp(pow(max(lumin,.001)/.155,.56),.36,1.65);
ColorFinal=brown*grain*lerp(1.,clamp(al/max(lumin,.01),.42,1.7),.19);
Brillo=clamp(Brillo,.13,.44);

}
void SDUrbano_float(float3 P, float3 N, UnityTexture2D Albedo, UnityTexture2D Relieve, UnityTexture2D Oclusion, UnityTexture2D Rugosidad, float Escala, float Fuerza, UnityTexture2D Metalico, float Intensidad, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 axis=abs(N);
float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*Escala;
float3 al=SAMPLE_TEXTURE2D(Albedo.tex,Albedo.samplerstate,uv).rgb;
float lumin=dot(al,float3(.2126,.7152,.0722));
float3 bump=UnpackNormal(SAMPLE_TEXTURE2D(Relieve.tex,Relieve.samplerstate,uv));
Detalle=normalize(float3(bump.xy*Fuerza, max(.4,bump.z)));
Sombra=lerp(1.,SAMPLE_TEXTURE2D(Oclusion.tex,Oclusion.samplerstate,uv).r,.72);
Brillo=saturate((1-SAMPLE_TEXTURE2D(Rugosidad.tex,Rugosidad.samplerstate,uv).r)*.78);
Luz=0; Metal=0; ColorFinal=al;

Metal=SAMPLE_TEXTURE2D(Metalico.tex,Metalico.samplerstate,uv).r;
ColorFinal=al*Intensidad;

}
void SDFachada_float(float3 P, float3 N, UnityTexture2D Albedo, UnityTexture2D Relieve, UnityTexture2D Oclusion, UnityTexture2D Rugosidad, float Escala, float Fuerza, float Rojo, float Verde, float Azul, float Tejas, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 axis=abs(N);
float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*Escala;

if(Tejas>.5 && axis.y>.5)uv=float2(axis.x>axis.z?P.z:P.x,-P.y*2.65)*Escala;
float3 al=SAMPLE_TEXTURE2D(Albedo.tex,Albedo.samplerstate,uv).rgb;
float lumin=dot(al,float3(.2126,.7152,.0722));
float3 bump=UnpackNormal(SAMPLE_TEXTURE2D(Relieve.tex,Relieve.samplerstate,uv));
Detalle=normalize(float3(bump.xy*Fuerza, max(.4,bump.z)));
Sombra=lerp(1.,SAMPLE_TEXTURE2D(Oclusion.tex,Oclusion.samplerstate,uv).r,.72);
Brillo=saturate((1-SAMPLE_TEXTURE2D(Rugosidad.tex,Rugosidad.samplerstate,uv).r)*.78);
Luz=0; Metal=0; ColorFinal=al;

float foot=1-smoothstep(.0,1.15,P.y+.33*sdNoise(uv*3));
ColorFinal=float3(Rojo,Verde,Azul)*clamp(lumin*4.7,.25,1.6)*(1-.31*foot);
Brillo=min(.28,Brillo);

}
void SDVidrio_float(float3 P, float3 N, float Rojo, float Verde, float Azul, float Interior, float Polvo, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 v=normalize(_WorldSpaceCameraPos.xyz-P);
float rim=pow(1-saturate(abs(dot(v,N))),3);
float3 reflected=reflect(-v,N);
float sky=smoothstep(-.15,.55,reflected.y);
float3 tint=float3(Rojo,Verde,Azul);
Detalle=float3(0,0,1);Sombra=1;

float2 st=float2(P.x+P.z,P.y);
float dirt=sdNoise(st*float2(8,1.6))*Polvo;
float streak=smoothstep(.88,1.,sin(reflected.x*14+reflected.z*9+reflected.y*4));
ColorFinal=tint*(.53+.3*sky)+dirt*.054;
Brillo=.94-dirt;Metal=.32;
Luz=tint*Interior+float3(.09,.155,.21)*(.07+.28*sky+rim*.56+.085*streak)*(1-dirt);

}
void SDCarroceria_float(float3 P, float3 N, float Rojo, float Verde, float Azul, float Barniz, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 v=normalize(_WorldSpaceCameraPos.xyz-P);
float rim=pow(1-saturate(abs(dot(v,N))),3);
float3 reflected=reflect(-v,N);
float sky=smoothstep(-.15,.55,reflected.y);
float3 tint=float3(Rojo,Verde,Azul);
Detalle=float3(0,0,1);Sombra=1;

float grime=(1-smoothstep(.18,.73,P.y))*(.33+.48*sdNoise(P.xz*16));
ColorFinal=tint*(1-grime*.51);
Metal=.47;Brillo=Barniz-grime*.57;
Luz=(.025*sky+.035*rim)*float3(.52,.7,.96)*(1-grime);

}
void SDAsfaltoLluvia_float(float3 P, float3 N, UnityTexture2D Albedo, UnityTexture2D Relieve, UnityTexture2D Oclusion, UnityTexture2D Rugosidad, float Escala, float Fuerza, float Charcos, float Reflejo, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 axis=abs(N);
float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*Escala;
float3 al=SAMPLE_TEXTURE2D(Albedo.tex,Albedo.samplerstate,uv).rgb;
float lumin=dot(al,float3(.2126,.7152,.0722));
float3 bump=UnpackNormal(SAMPLE_TEXTURE2D(Relieve.tex,Relieve.samplerstate,uv));
Detalle=normalize(float3(bump.xy*Fuerza, max(.4,bump.z)));
Sombra=lerp(1.,SAMPLE_TEXTURE2D(Oclusion.tex,Oclusion.samplerstate,uv).r,.72);
Brillo=saturate((1-SAMPLE_TEXTURE2D(Rugosidad.tex,Rugosidad.samplerstate,uv).r)*.78);
Luz=0; Metal=0; ColorFinal=al;

float3 baseWet,shine,detail;float gloss;
Pavimento_float(P-float3(0,0,18),Charcos,Reflejo,baseWet,gloss,shine,detail);
ColorFinal=baseWet*clamp(lumin*7,.46,1.6);
Detalle=normalize(detail+float3(Detalle.xy*(1-gloss),0));
Brillo=lerp(Brillo,gloss,.91);Luz=shine;

}

#endif
