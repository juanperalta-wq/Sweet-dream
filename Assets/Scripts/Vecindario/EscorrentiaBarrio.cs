using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshFilter),typeof(MeshRenderer))]
public class EscorrentiaBarrio:MonoBehaviour {
 public LluviaBarrio lluvia;
 public Transform[] bajantes;
 public Vector3[] sumideros;
 [Range(0,1.5f)] public float caudal=1;
 Mesh mesh;
 MeshRenderer mr;
 MaterialPropertyBlock block;
 List<Vector3> vertices=new List<Vector3>();
 List<Vector4> uv=new List<Vector4>();
 static readonly Vector3 Y=Vector3.up, X=Vector3.right,Z=Vector3.forward;
 void V(Vector3 p,float x,float y,int kind,float strength=1){
 vertices.Add(p);uv.Add(new Vector4(x,y,kind,strength));
 }
 void Strip(Vector3 a,Vector3 b,Vector3 w,Vector3 end,float s,float e,int kind=0,float start=1,float stop=1){
 V(a-w,-1,s,kind,start);V(a+w,1,s,kind,start);V(b+end,1,e,kind,stop);V(b-end,-1,e,kind,stop);
 }
 void Impact(Vector3 p,float size){
 Strip(p-Z*size,p+Z*size,X*size,X*size,-1,1,3);
 for(int j=0;j<9;j++){
 float angle=j*2.4f;
 Vector3 d=(X*Mathf.Cos(angle)+Z*Mathf.Sin(angle))*size*.59f;
 Vector3 w=Vector3.Cross(d,Y).normalized*.0024f;
 Vector3 prev=p;
 for(int i=1;i<=6;i++){
 float f=i/6f;
 Vector3 q=p+d*f+Y*(f*(1-f)*size*(.63f+.47f*Mathf.Sin(angle)));
 Strip(prev,q,w,w,j*.43f+f*.16f-.027f,j*.43f+f*.16f,2);prev=q;
 }
 }
 }
 void Downpipe(Transform pipe,MeshRenderer[] walks){
 Vector3 d=-pipe.right;
 Vector3 origin=pipe.position;
 Vector3 mouth=origin+d*.178f+Y*.183f;
 float curb=0,ground=-.02f;
 foreach(var r in walks){
 if(!r.name.StartsWith("Acera"))continue;
 var bounds=r.bounds;
 var q=mouth+d*.14f;
 if(q.z<bounds.min.z||q.z>bounds.max.z||q.x<bounds.min.x||q.x>bounds.max.x)continue;
 ground=bounds.max.y;curb=d.x>0?bounds.max.x:bounds.min.x;break;
 }
 if(curb==0&&origin.z>90)ground=0;
 float fall=mouth.y-ground-.005f;
 float duration=(Mathf.Sqrt(.36f*.36f+19.62f*fall)-.36f)/9.81f;
 Vector3 prev=mouth,normal=Y*.013f;
 for(int i=1;i<=14;i++){
 float f=i/14f,t=f*duration;
 Vector3 p=mouth+d*t*.96f-Y*(t*.36f+4.905f*t*t);
 Vector3 n=(d*(.36f+9.81f*t)+Y*.96f).normalized*Mathf.Lerp(.014f,.009f,f);
 for(int j=0;j<10;j++){
 float a=j*.6283185f,b=a+.6283185f;
 Vector3 w=Z*Mathf.Lerp(.014f,.009f,f),old=Z*Mathf.Lerp(.014f,.009f,f-1/14f);
 V(prev+normal*Mathf.Cos(a)+old*Mathf.Sin(a),Mathf.Sin(a),(f-1/14f)*.28f,1);
 V(prev+normal*Mathf.Cos(b)+old*Mathf.Sin(b),Mathf.Sin(b),(f-1/14f)*.28f,1);
 V(p+n*Mathf.Cos(b)+w*Mathf.Sin(b),Mathf.Sin(b),f*.28f,1);
 V(p+n*Mathf.Cos(a)+w*Mathf.Sin(a),Mathf.Sin(a),f*.28f,1);
 }
 prev=p;normal=n;
 }
 Impact(prev,.145f);
 if(curb==0)return;
 float len=Mathf.Abs(curb-prev.x)+.008f;
 var hit=prev;
 for(int j=0;j<24;j++){
 float s=len*j/24,e=len*(j+1)/24;
 var p=hit+d*e+Z*.035f*Mathf.Sin(e*6);
 Strip(prev,p,Z*.071f,Z*.071f,s,e);prev=p;
 }
 var bottom=prev-Y*ground+d*.026f;
 Strip(prev,bottom,Z*.058f,Z*.042f,len,len+ground,1);Impact(bottom,.09f);
 }

 void Drain(Vector3 pit){
 float axis=pit.x>20?30:pit.x<-14?-22.5f:0;
 Vector3 street=X*Mathf.Sign(axis-pit.x);
 pit.y=.006f;
 foreach(float sign in new[]{-1f,1f}){
 var along=sign*Z;float len=99;
 foreach(var other in sumideros)if(Mathf.Abs(other.x-pit.x)<.04f&&(other.z-pit.z)*sign>0)len=Mathf.Min(len,Mathf.Abs(other.z-pit.z)*.5f);
 if(len>14)len=3.9f;
 Vector3 prev=pit+along*len-street*.18f;
 for(int j=1;j<=36;j++){
 float f=j/36f;
 float z=Mathf.Lerp(len,.43f,f);
 float turn=Mathf.SmoothStep(0,1,Mathf.Clamp01((1.32f-z)/.89f));
 Vector3 p=pit+along*z-street*(.18f*(1-turn)+.016f*Mathf.Sin(z*8));
 float width=.082f+.04f*turn;
 Strip(prev,p,X*width,X*width,(j-1)*(len-.43f)/36,j*(len-.43f)/36,0,Mathf.Lerp(.33f,1,Mathf.Clamp01((j-1)*.18f)),Mathf.Lerp(.33f,1,Mathf.Clamp01(j*.18f)));
 prev=p;
 }
 var rim=pit+along*.381f+Y*.011f;
 var gap=pit+along*.288f+Y*.012f;
 Strip(prev,rim,X*.12f,X*.12f,len-.43f,len-.38f);
 Strip(rim,gap,X*.115f,X*.09f,len-.38f,len-.288f);
 Strip(gap,gap-Y*.166f,X*.084f,X*.047f,0,.166f,1,1,.15f);
 }
 }
 void Start(){
 var walks=FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
 foreach(var pipe in bajantes)if(pipe)Downpipe(pipe,walks);
 foreach(var pit in sumideros)Drain(pit);
 mesh=new Mesh{name="Agua pluvial",indexFormat=IndexFormat.UInt32};
 mesh.SetVertices(vertices);mesh.SetUVs(0,uv);int[] indices=new int[vertices.Count];for(int i=0;i<indices.Length;i++)indices[i]=i;
 mesh.SetIndices(indices,MeshTopology.Quads,0);mesh.RecalculateBounds();
 GetComponent<MeshFilter>().sharedMesh=mesh;
 mr=GetComponent<MeshRenderer>();mr.shadowCastingMode=ShadowCastingMode.Off;
 block=new MaterialPropertyBlock();vertices=null;uv=null;
 }
 void LateUpdate(){
 float amount=lluvia&&lluvia.isActiveAndEnabled?Mathf.Clamp01(lluvia.intensidad/.29f)*caudal:0;
 mr.enabled=amount>.001f;
 block.SetFloat("_Caudal",amount);mr.SetPropertyBlock(block);
 }
 void OnDisable(){if(mr)mr.enabled=false;}
 void OnDestroy(){if(mesh)Destroy(mesh);}
}