#ifndef SD_NEIGHBORHOOD
#define SD_NEIGHBORHOOD
float sdHash(float2 p){
 float3 q=frac(p.xyx*float3(.1031,.1030,.0973));
 q+=dot(q,q.yzx+33.33);
 return frac((q.x+q.y)*q.z);
}
float sdNoise(float2 p){
 float2 i=floor(p), f=frac(p); f=f*f*(3-2*f);
 return lerp(lerp(sdHash(i),sdHash(i+float2(1,0)),f.x),lerp(sdHash(i+float2(0,1)),sdHash(i+1),f.x),f.y);
}
// Reflected viewing ray against a finite horizontal neon strip.
float sdStrip(float3 p,float3 ray,float3 center,float radius,float blur){
 float t=(center.z-p.z)/max(.035,ray.z);
 float2 hit=p.xy+t*ray.xy-center.xy;
 hit.x=max(abs(hit.x)-radius,0);
 float d=length(hit*float2(1,.76));
 return smoothstep(.04,.2,ray.z)*step(0,t)*(1-smoothstep(10,25,t))*
 (.72*exp2(-d*d/(blur*blur))+.28*exp2(-d*1.7));
}
void Pavimento_float(float3 P,float Wet,float Strength,out float3 Albedo,out float Smooth,out float3 Glow,out float3 Normal){
 float2 u=P.xz;
 float n=sdNoise(u*.57)*.56+sdNoise(u*1.65)*.3+sdNoise(u*5.8)*.14;
 float pool=smoothstep(.45,.64,n+Wet-.55);
 float grain=(sdNoise(u*78)-.5)*(1-saturate(length(fwidth(u))*14));
 float2 bump=float2(sdNoise(u*7),sdNoise(u*9+12))-.5;
 Albedo=float3(.046,.056,.066)*(1+.4*grain+.24*(n-.5))*lerp(1,.48,pool);
 Smooth=lerp(.37,.91,pool);
 Normal=normalize(float3((bump+grain*.4)*lerp(.19,.033,pool),1));
 Glow=0;
 if(P.z>58 && P.z<97){
 float3 v=normalize(_WorldSpaceCameraPos.xyz-P);
 float3 r=reflect(-v,normalize(float3(bump.x*.042,1,bump.y*.042)));
 float blur=lerp(.69,.19,pool);
 float purple=sdStrip(P,r,float3(3,3.95,86.45),5,blur)+sdStrip(P,r,float3(-7,4.2,77.98),4.5,blur);
 purple+=sdStrip(P.zyx,r.zyx,float3(82,4.2,-2.48),4.0,blur);
 float cyan=sdStrip(P,r,float3(3,2.75,86.45),5,blur);
 Glow=(purple*float3(.84,.18,1.26)+cyan*float3(.045,1.04,.9))*Strength*(.16+.84*pool)*(.95+.2*grain)*smoothstep(.01,.18,v.y);
 }
}
void Bruma_float(float3 P,float Density,float Speed,out float3 Tint,out float Opacity){
 float2 uv=P.xz*float2(.29,.44)-_Time.y*Speed*float2(.22,.065);
 float wisps=sdNoise(uv)*.57+sdNoise(uv*2.37+P.y*2.1)*.3+sdNoise(uv*5.4+_Time.y*.025)*.13;
 float d=distance(_WorldSpaceCameraPos.xyz,P);
 float edge=(1-smoothstep(5.4,7.5,abs(P.x)))*smoothstep(1,6,P.z)*(1-smoothstep(79,85,P.z));
 float forecourt=(1-smoothstep(9,12.7,abs(P.x)))*smoothstep(72,79,P.z)*(1-smoothstep(86,89,P.z));
 Opacity=Density*smoothstep(.29,.78,wisps)*smoothstep(1.8,6,d)*(1-smoothstep(17,32,d))*max(edge,forecourt)*(1-smoothstep(.1,.79,P.y));
 Tint=lerp(float3(.10,.146,.19),float3(.17,.145,.24),forecourt);
}
#endif