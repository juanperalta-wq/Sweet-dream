using UnityEngine;
using UnityEngine.Rendering;
public sealed class LluviaBarrio : MonoBehaviour {
 public Material agua;
 public AudioClip ambiente;
 [Range(0,1)] public float gotas=.85f;
 [Range(0,.4f)] public float volumen=.12f;
 [Range(0,.48f)] public float intensidad=.29f;
 public float humedad {get;private set;}
 const int N=2400, S=205;
 Vector3[] v=new Vector3[(N+S)*4];
 Vector2[] uv=new Vector2[(N+S)*4];
 Color[] col=new Color[(N+S)*4];
 Vector3[] seed=new Vector3[N+S];
 Camera cam;
 AudioSource audioLluvia;
 Mesh mesh;
 Material lens;
 GameObject screen;
 MeshRenderer mr;
 int count;
 void Start(){
 cam=Camera.main;
 if(!cam||!agua){enabled=false;return;}
 mesh=new Mesh{name="Precipitacion local"};mesh.MarkDynamic();
 gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
 mr=gameObject.AddComponent<MeshRenderer>();mr.sharedMaterial=agua;mr.shadowCastingMode=ShadowCastingMode.Off;
 var r=new System.Random(826);int[] ix=new int[v.Length];
 for(int i=0;i<seed.Length;i++){
 seed[i]=new Vector3((float)r.NextDouble(),(float)r.NextDouble(),(float)r.NextDouble());
 int j=i*4;uv[j]=Vector2.zero;uv[j+1]=Vector2.right;uv[j+2]=Vector2.one;uv[j+3]=Vector2.up;
 }
 for(int j=0;j<ix.Length;j++)ix[j]=j;
 mesh.vertices=v;mesh.uv=uv;mesh.SetIndices(ix,MeshTopology.Quads,0);
 screen=new GameObject("Condensacion");screen.transform.SetParent(cam.transform,false);
 screen.AddComponent<MeshFilter>().sharedMesh=Resources.GetBuiltinResource<Mesh>("Quad.fbx");
 var sr=screen.AddComponent<MeshRenderer>();sr.shadowCastingMode=ShadowCastingMode.Off;
 lens=new Material(agua);lens.SetFloat("_Lens",1);lens.renderQueue=3190;sr.sharedMaterial=lens;
 if(ambiente){audioLluvia=gameObject.AddComponent<AudioSource>();audioLluvia.loop=true;audioLluvia.clip=ambiente;audioLluvia.volume=0;audioLluvia.priority=210;audioLluvia.Play();}
 }
 static float Roof(float x,float z){
 if(Mathf.Abs(x)<4.31f&&Mathf.Abs(z+4)<4.31f)return 3.34f;
 if(Mathf.Abs(x+7)<4.52f&&Mathf.Abs(z-100)<4.03f)return 4.4f;
 if(Mathf.Abs(x-3)<5.1f&&Mathf.Abs(z-108)<3.6f)return 4.6f;
 return 0;
 }
 void Quad(Vector3 p,Vector3 a,Vector3 b,Color c){
 int i=count;v[i]=p-a-b;v[i+1]=p+a-b;v[i+2]=p+a+b;v[i+3]=p-a+b;
 col[i]=col[i+1]=col[i+2]=col[i+3]=c;count+=4;
 }
 void LateUpdate(){
 if(!cam)return;
 var tr=cam.transform;var p=tr.position;float t=Time.time;
 bool inside=Roof(p.x,p.z)>p.y;
 humedad=Mathf.MoveTowards(humedad,inside?0:gotas,Time.deltaTime*(inside?.53f:.34f));
 screen.SetActive(humedad>.01f);lens.SetFloat("_Wet",humedad);
 float dist=cam.nearClipPlane+.022f;float h=2.06f*dist*Mathf.Tan(cam.fieldOfView*.008726646f);
 screen.transform.localPosition=Vector3.forward*dist;screen.transform.localScale=new Vector3(h*cam.aspect,h,1);
 if(audioLluvia)audioLluvia.volume=Mathf.MoveTowards(audioLluvia.volume,volumen*(inside?.26f:1),Time.deltaTime*.13f);
 count=0;Vector3 right=tr.right;Vector3 forward=tr.forward;
 for(int i=0;i<N+S;i++){
 var s=seed[i];bool ring=i>=N;float span=ring?14:26;
 float x=p.x+Mathf.Repeat(s.x*span-p.x+(ring?0:t*.84f),span)-span*.5f;
 float z=p.z+Mathf.Repeat(s.z*span-p.z,span)-span*.5f;
 float dx=x-p.x,dz=z-p.z;float d=Mathf.Sqrt(dx*dx+dz*dz);
 if(d>span*.5f||d<.63f)continue;
 if(dx*forward.x+dz*forward.z+(ring?-p.y*forward.y:Mathf.Max(-p.y*forward.y,(9-p.y)*forward.y))<-.3f)continue;float roof=Roof(x,z);
 if(ring){
 if(roof>0||!(Mathf.Abs(x)<4||Mathf.Abs(x-30)<3||Mathf.Abs(x+22.5f)<3||(z>92&&z<113&&Mathf.Abs(x)<12)))continue;
 float f=Mathf.Repeat(t*2.4f+s.y,1);float r=.015f+.115f*f;
 Quad(new Vector3(x,.012f,z),Vector3.right*r,Vector3.forward*r,new Color(.28f,.42f,.53f,.51f+.48f*(1-f)));
 if(f<.24f)Quad(new Vector3(x,.035f,z),right*.009f,Vector3.up*.035f,new Color(.53f,.68f,.79f,.32f));
 }else{
 float y=Mathf.Repeat(s.y*9-t*(8.7f+3*s.z),9);
 if(y<roof+.18f)continue;
 var c=Color.Lerp(new Color(.51f,.63f,.8f),new Color(.94f,.78f,.58f),.5f+.5f*Mathf.Cos(z*.56f));
 c.a=intensidad*(1-d/14)*(.52f+.48f*s.x);
 Quad(new Vector3(x,y,z),right*(.004f+.0012f*d),new Vector3(-.01f,.088f+.071f*s.x,0),c);
 }}
 mesh.SetVertices(v,0,v.Length,UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);mesh.SetColors(col);var sub=mesh.GetSubMesh(0);sub.indexCount=count;sub.vertexCount=v.Length;mesh.SetSubMesh(0,sub,UnityEngine.Rendering.MeshUpdateFlags.DontRecalculateBounds);mesh.bounds=new Bounds(p,Vector3.one*38);
 }
 void OnEnable(){if(mr)mr.enabled=true;if(audioLluvia)audioLluvia.Play();}
 void OnDisable(){if(screen)screen.SetActive(false);if(mr)mr.enabled=false;if(audioLluvia)audioLluvia.Stop();}
 void OnDestroy(){if(screen)Destroy(screen);if(mesh)Destroy(mesh);if(lens)Destroy(lens);}
}