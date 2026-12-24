#ifndef SD_REALISMO
#define SD_REALISMO
#include "../AmbienteSD.hlsl"
void SDSD_Concrete_float(float3 P, float3 N, UnityTexture2D Albedo, UnityTexture2D Relieve, UnityTexture2D Oclusion, UnityTexture2D Rugosidad, float Escala, float Fuerza, float Juntas, float Humedad, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 axis=abs(N);
float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*Escala;
float3 al=SAMPLE_TEXTURE2D(Albedo.tex,Albedo.samplerstate,uv).rgb;
float lumin=dot(al,float3(.2126,.7152,.0722));
float3 bump=UnpackNormal(SAMPLE_TEXTURE2D(Relieve.tex,Relieve.samplerstate,uv));
Detalle=normalize(float3(bump.xy*Fuerza, max(.4,bump.z)));
Sombra=lerp(1.,SAMPLE_TEXTURE2D(Oclusion.tex,Oclusion.samplerstate,uv).r,.72);
Brillo=saturate((1-SAMPLE_TEXTURE2D(Rugosidad.tex,Rugosidad.samplerstate,uv).r)*.78);
Luz=0; Metal=0; ColorFinal=al;

float2 grid=float2(P.x,P.z)/1.42;
float2 d=abs(frac(grid+.5)-.5);
float dist=min(d.x,d.y);
float aa=max(.001,min(.03,length(fwidth(grid))*.5));
float edge=1-smoothstep(.003,.009+aa,dist);
float joint=Juntas*edge*saturate(.012/aa);
float tile=sdNoise(floor(grid)*3.13);
float dust=sdNoise(uv*1.7+.34*sdNoise(uv*7));
float damp=Humedad*smoothstep(.38,.8,dust);
float side=1-smoothstep(.04,.12,P.y);
float3 tint=float3(.27,.258,.234);
ColorFinal=tint*clamp(lumin*3.7,.4,1.55)*(.87+.21*tile*Juntas)*(1-.43*damp)*(1-.62*joint)*(1-side*.31);
Sombra*=1-.36*joint;
Brillo=saturate(Brillo*.56+.36*damp);

}
void SDSD_Ground_float(float3 P, float3 N, UnityTexture2D Albedo, UnityTexture2D Relieve, UnityTexture2D Oclusion, UnityTexture2D Rugosidad, float Escala, float Fuerza, UnityTexture2D Tierra, UnityTexture2D NormalTierra, UnityTexture2D Barro, float Hierba, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){
float3 axis=abs(N);
float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*Escala;
float3 al=SAMPLE_TEXTURE2D(Albedo.tex,Albedo.samplerstate,uv).rgb;
float lumin=dot(al,float3(.2126,.7152,.0722));
float3 bump=UnpackNormal(SAMPLE_TEXTURE2D(Relieve.tex,Relieve.samplerstate,uv));
Detalle=normalize(float3(bump.xy*Fuerza, max(.4,bump.z)));
Sombra=lerp(1.,SAMPLE_TEXTURE2D(Oclusion.tex,Oclusion.samplerstate,uv).r,.72);
Brillo=saturate((1-SAMPLE_TEXTURE2D(Rugosidad.tex,Rugosidad.samplerstate,uv).r)*.78);
Luz=0; Metal=0; ColorFinal=al;

float2 q=P.xz*.29;
float n=sdNoise(q+.38*sdNoise(q*2.65))*.65+.23*sdNoise(q*4)+.12*sdNoise(q*22);
float t=smoothstep(.31,.65,n+Hierba-.5);
float2 u=uv.yx*.71;
float3 earth=SAMPLE_TEXTURE2D(Tierra.tex,Tierra.samplerstate,u).rgb;
float3 b=UnpackNormal(SAMPLE_TEXTURE2D(NormalTierra.tex,NormalTierra.samplerstate,u));
ColorFinal=lerp(earth*float3(.71,.65,.58),al*float3(.56,.72,.48),t)*(.77+.4*n);
Detalle=normalize(lerp(float3(b.yx*Fuerza,b.z),Detalle,t));
Brillo=lerp(.44-.26*SAMPLE_TEXTURE2D(Barro.tex,Barro.samplerstate,u).r,Brillo*.68,t);

}
void SDSD_WindowGlass_float(float3 P, float3 N, float Calidez, float Persiana, float Profundidad, float Reflejo, out float3 ColorFinal, out float Brillo, out float3 Luz, out float3 Detalle, out float Metal, out float Sombra){

float3 v=normalize(_WorldSpaceCameraPos.xyz-P);
float3 R=reflect(-v,N);
float nd=abs(dot(v,N));
float rim=pow(1-saturate(nd),3);
float2 st=float2(abs(N.x)>abs(N.z)?P.z:P.x,P.y);
float2 offset=float2(abs(N.x)>abs(N.z)?v.z:v.x,v.y)*Profundidad/max(.3,nd);
float2 uv=st-offset;
float y=uv.y*12.;
float shade=smoothstep(.04,.2,frac(y))*(1-smoothstep(.78,.99,frac(y)));
shade=lerp(shade,.62,saturate(fwidth(y)*2));
float folds=.5+.5*cos(uv.x*26.+sin(uv.x*6.)*1.6);
float curtain=.68+.24*folds+.08*sdNoise(uv*8.);
float pattern=lerp(curtain,.54+.42*shade,Persiana);
float dirt=sdNoise(st*float2(16,2))*.6+.4*sdNoise(st*42.);
float sky=smoothstep(-.07,.38,R.y+.12*sdNoise(R.xz*14));
float glint=pow(saturate(dot(R,normalize(float3(.38,.18,.9)))),90);
float3 night=float3(.021,.034,.047);
float3 lamp=float3(1,.56,.245);
ColorFinal=lerp(night,lamp*.38,Calidez)*pattern+.014*dirt;
Luz=lerp(float3(.018,.029,.038),lamp,Calidez)*pattern*(.66+.28*sdNoise(uv*1.63))*(1-.49*rim);
Luz+=Reflejo*(.11+rim+.46*sky)*float3(.09,.146,.215)+glint*.084;
Metal=.24;Brillo=.96-.135*dirt;Sombra=1;Detalle=float3(0,0,1);

}

#endif
