void CasaTextil_float(float3 P,float3 N,UnityTexture2D A,UnityTexture2D B,UnityTexture2D O,UnityTexture2D R,float E,float F,float r,float g,float b,float K,out float3 C,out float S,out float3 L,out float3 D,out float M,out float H){
 float3 axis=abs(N);
 float2 uv=(axis.y>.65?P.xz:(axis.x>axis.z?P.zy:P.xy))*E;
 float3 al=SAMPLE_TEXTURE2D(A.tex,A.samplerstate,uv).rgb;
 float rough=SAMPLE_TEXTURE2D(R.tex,R.samplerstate,uv).r;
 float3 norm=UnpackNormal(SAMPLE_TEXTURE2D(B.tex,B.samplerstate,uv));
 D=normalize(float3(norm.xy*F,max(.45,norm.z)));
 float3 tint=float3(r,g,b);
 float lum=dot(al,float3(.2126,.7152,.0722));
 H=1;L=0;M=0;
 float2 w=sin(uv*940)*saturate(1-length(fwidth(uv))*145);C=tint*(.92+.15*lum+K*.048*w.x*w.y);S=.10+.12*(1-rough);
}
