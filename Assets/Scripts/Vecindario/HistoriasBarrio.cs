using UnityEngine;
public sealed class HistoriasBarrio:MonoBehaviour {
 public LoreManager lore;
 public Renderer casa, coche;
 public Material ventana,ambar;
 public int panel=3;
 public Renderer[] jardines, arboles;
 public Renderer derecha, cercana;
 Material vidrio, aviso, segunda;
 int variante;
 bool terminada;
 float visible, mirada;
 Vector3 punto;
 public static int Elegir(float valor) => valor < .4f ? 0 : valor < .7f ? 1 : 2;
 void Preparar(int opcion){
 variante=opcion;
 if(opcion==0)return;
 Renderer destino=opcion==1?derecha:cercana;
 if(!destino){variante=0;return;}
 var materiales=destino.sharedMaterials;
 var m=destino.GetComponent<MeshFilter>().sharedMesh;
 punto=destino.transform.TransformPoint(m.GetSubMesh(5).bounds.center);
 segunda=new Material(ventana);
 segunda.SetFloat("_Centro",punto.z);
 segunda.SetFloat("_Giro",opcion==1?.39f:0f);
 materiales[5]=segunda;
 destino.sharedMaterials=materiales;
 }
 void Otra(Vector3 p){
 if(!segunda||terminada)return;
 Vector3 delta=punto-p;
 if(p.z<punto.z-5){terminada=true;segunda.SetFloat("_Luz",0);return;}
 if(delta.sqrMagnitude>18*18||Mathf.Abs(p.x)>6.8f)return;
 segunda.SetFloat("_Sombra",1);
 float foco=Vector3.Dot(cam.transform.forward,delta.normalized);
 if(foco>.6f)visible+=Time.deltaTime;
 mirada=foco>.973f?mirada+Time.deltaTime:0;
 if(variante==1?mirada>.28f:visible>3.1f){
 terminada=true;
 segunda.SetFloat("_Sombra",0);
 segunda.SetFloat("_Luz",0);
 }
 }
 Camera cam;
 bool apagada;
 float reloj;
 void Start(){
 cam=Camera.main;Preparar(Elegir((float)new System.Random().NextDouble()));
 vidrio=new Material(ventana); aviso=new Material(ambar);
 var casas=casa.sharedMaterials;casas[panel]=vidrio;casa.sharedMaterials=casas;
 var auto=coche.sharedMaterials;auto[6]=auto[7]=aviso;coche.sharedMaterials=auto;
 }
 void Update(){
 if(!cam)return;
 Vector3 p=cam.transform.position;
 if(!apagada&&lore.PasoActual==LoreManager.Paso.VolverACasa){
 vidrio.SetFloat("_Sombra",1);
 if((p-new Vector3(7.99f,1.72f,68.35f)).sqrMagnitude<76.56f || p.z<64){
 apagada=true;vidrio.SetFloat("_Luz",0);
 }}
 if(apagada&&lore.PasoActual==LoreManager.Paso.VolverACasa)Otra(p);
 float phase=Mathf.Repeat(Time.time,1.22f);
 float pulse=Mathf.SmoothStep(0,1,phase/.07f)*Mathf.SmoothStep(0,1,(.55f-phase)/.12f);
 aviso.SetColor("_EmissionColor",new Color(1,.214f,.018f)*pulse*3.6f);
 if(Time.time>=reloj){reloj=Time.time+.28f;Distancia(jardines,p,32);Distancia(arboles,p,78);}
 }
 static void Distancia(Renderer[] objetos,Vector3 p,float limite){
 foreach(var r in objetos)if(r){float d=limite+(r.enabled?3:0);bool visible=r.bounds.SqrDistance(p)<d*d;if(visible!=r.enabled)r.enabled=visible;}
 }
 void OnDestroy(){if(segunda)Destroy(segunda);if(vidrio)Destroy(vidrio);if(aviso)Destroy(aviso);}
}