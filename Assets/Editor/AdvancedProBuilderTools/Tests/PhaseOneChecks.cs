using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.SceneManagement;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    public static class PhaseOneChecks
    {
        public const string TestPath="Assets/Scenes/AdvancedProBuilderTools_Test.unity";

        public static string[] Run(bool saveGallery)
        {
            var old=SceneManager.GetActiveScene();
            if(saveGallery && (AssetDatabase.LoadAssetAtPath<SceneAsset>(TestPath)||System.IO.File.Exists(TestPath)))
                throw new InvalidOperationException("La escena de pruebas ya existe. Se puede ejecutar Run(false) para repetir las pruebas sin sobrescribirla.");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var selection=Selection.objects;
            SceneManager.SetActiveScene(scene);
            bool saved=false;
            var checks=new List<string>();
            Require(Application.unityVersion.StartsWith("6000."),"Esta verificación está preparada para Unity 6.");

            void Check(bool ok,string label)
            {
                if(!ok)throw new InvalidOperationException(label);
                checks.Add(label);
            }

            try
            {
                var bevel=Cube("Advanced Chamfer · 4 segments",new Vector3(2,2,2),new Vector3(0,1,0));
                var materialA=AssetDatabase.LoadAssetAtPath<Material>("Assets/Sweet-Dream/LevelDesign/GreyboxMaterials/02 Interior.mat");
                var materialB=AssetDatabase.LoadAssetAtPath<Material>("Assets/Sweet-Dream/LevelDesign/GreyboxMaterials/05 Columnas.mat");
                if(materialA&&materialB)
                {
                    bevel.GetComponent<MeshRenderer>().sharedMaterials=new[]{materialA,materialB};
                    bevel.faces[^1].submeshIndex=1;
                    bevel.ToMesh();bevel.Refresh();
                }
                bevel.SetSelectedEdges(new[]{bevel.faces[0].edges[0]});
                int originalCount=bevel.faceCount;
                using(var d=Build(bevel,m=>Chamfer.Apply(m,.22f,4,.85f,Chamfer.Profile.Round,true,Chamfer.Miter.Planar)))
                {
                    Check(bevel.faceCount==originalCount&&d.mesh.GetSelectedFaces().Length==4,"Chamfer: 4 segmentos y preview sin cambios en el original");
                    Apply(d,"Test Chamfer");
                }
                Validate(bevel);
                Check(Incidence(bevel).Values.All(e=>e.Count==2),"Chamfer: sólido cerrado");
                Check(ChamferPreservesSeparateSeams(),"Chamfer: conserva dos uniones coincidentes pero independientes");
                if(materialA&&materialB)
                    Check(bevel.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(new[]{materialA,materialB})&&
                        bevel.faces.Select(f=>f.submeshIndex).Distinct().Count()==2,"Chamfer: materiales conservados");

                var recess=Cube("Inset y extrusión negativa",new Vector3(3,2,2),new Vector3(4,1,0));
                recess.SetSelectedFaces(new[]{recess.faces.OrderByDescending(f=>Vector3.Dot(Normal(recess,f),Vector3.up)).First()});
                using(var d=Build(recess,m=>ExtrudeInset.Inset(m,.50f,true,true)))Apply(d,"Test Inset");
                Check(recess.faceCount==10 && recess.GetSelectedFaces().Length==1,"Inset uniforme: cuatro bordes y cara interior");
                using(var d=Build(recess,m=>ExtrudeInset.Extrude(m,ExtrudeInset.Direction.LocalNormal,ExtrudeInset.Axis.Y,-.45f,3,false)))
                    Apply(d,"Test Negative Extrude");
                Check(recess.faceCount==22&&recess.GetSelectedFaces()[0].distinctIndexes.All(i=>Mathf.Abs(recess.positions[i].y-.55f)<Epsilon),
                    "Extrusión negativa: tres segmentos y −0.45 m sobre una cavidad");
                Undo.FlushUndoRecordObjects();Undo.PerformUndo();
                Check(recess.faceCount==10&&recess.GetComponent<MeshFilter>().sharedMesh.vertexCount==recess.vertexCount,"Undo: topología y malla compilada");
                Undo.PerformRedo();Check(recess.faceCount==22,"Redo: cavidad restaurada");

                var moved=Flat("Shift Drag · Face",new[]{0f},new Vector3(8,0,0));
                moved.transform.rotation=Quaternion.Euler(0,25,0);
                moved.transform.localScale=new Vector3(1.5f,1,.75f);
                moved.SetSelectedFaces(moved.faces);
                using(var d=Build(moved,m=>ExtrudeInset.Extrude(m,ExtrudeInset.Direction.Group,ExtrudeInset.Axis.Y,1.1f,2,false,Vector3.up*1.1f)))
                    Apply(d,"Test Face Drag");
                Check(moved.faceCount==9&&moved.GetSelectedFaces()[0].distinctIndexes.All(i=>Mathf.Abs(moved.transform.TransformPoint(moved.positions[i]).y-1.1f)<Epsilon),
                    "Shift Drag: ruta de cara aplicada en un eje mundial y a distancia exacta");

                var extended=Flat("Shift Drag · Edge",new[]{0f},new Vector3(12,0,0));
                extended.SetSelectedEdges(new[]{extended.faces[0].edges.First(e=>extended.positions[e.a].x>1.9f&&extended.positions[e.b].x>1.9f)});
                using(var d=Build(extended,m=>ExtrudeInset.Extrude(m,ExtrudeInset.Direction.Group,ExtrudeInset.Axis.X,1.3f,2,true,Vector3.right*1.3f)))
                    Apply(d,"Test Edge Drag");
                Check(extended.faceCount==3&&extended.selectedEdges.Count==1&&Mathf.Abs(extended.positions.Max(v=>v.x)-3.3f)<Epsilon,
                    "Shift Drag: arista abierta, dos caras y 1.30 m");

                var merge=Flat("Remove Edge · conserva superficie",new[]{0f,2f},new Vector3(0,0,5));
                SelectSeam(merge);
                using(var d=Build(merge,m=>DissolveBridge.Dissolve(m,false)))Apply(d,"Test Dissolve");
                Check(merge.faceCount==1&&merge.faces[0].edges.Count==6,"Remove Edge: une caras y conserva el contorno");

                var clean=Flat("Remove Edge and Vertices",new[]{0f,2f},new Vector3(0,0,8));
                SelectSeam(clean);
                using(var d=Build(clean,m=>DissolveBridge.Dissolve(m,true)))Apply(d,"Test Dissolve with vertices");
                Check(clean.faceCount==1&&clean.faces[0].edges.Count==4,"Remove Edge and Vertices: elimina vértices colineales");

                var bridge=Flat("Advanced Bridge · 3 segments",new[]{0f,4f},new Vector3(5,0,6));
                bridge.SetSelectedEdges(bridge.faces.SelectMany(f=>f.edges).Where(e=>new[]{2f,4f}.Any(x=>
                    Mathf.Abs(bridge.positions[e.a].x-x)<Epsilon&&Mathf.Abs(bridge.positions[e.b].x-x)<Epsilon)));
                using(var d=Build(bridge,m=>DissolveBridge.Bridge(m,3,0,1.1f,false)))Apply(d,"Test Bridge");
                Check(bridge.faceCount==5&&Incidence(bridge).Values.Count(e=>e.Count==2)==4,"Bridge: tres caras cosidas entre bordes abiertos");

                Wall(false,new Vector3(12,1.5f,7));
                Wall(true,new Vector3(16,1.5f,7));
                Check(OpeningFromSelectedFace(),"Through Opening: recorta una pared editada al llegar a la cara opuesta");

                Check(typeof(SweetDream.ProBuilderExtensions.AdvancedConnectEdges).GetMethods(
                        System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)
                    .Any(m=>m.GetCustomAttributes(typeof(MenuItem),false).Cast<MenuItem>().Any(a=>a.menuItem==
                        "Tools/ProBuilder Extensions/Advanced Connect Edges")),
                    "Advanced Connect Edges: tipo original y menú disponibles");

                if(saveGallery)
                {
                    var sun=new GameObject("Luz provisional").AddComponent<Light>();
                    sun.type=LightType.Directional;sun.intensity=1.15f;sun.transform.rotation=Quaternion.Euler(48,-28,0);
                    var camera=new GameObject("Camera de revisión").AddComponent<Camera>();
                    camera.transform.position=new Vector3(18,15,20);
                    camera.transform.LookAt(new Vector3(8,.3f,3));
                    camera.orthographic=true;camera.orthographicSize=8.6f;
                    camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.20f,.25f);
                    RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
                    RenderSettings.ambientLight=new Color(.65f,.66f,.70f);
                    saved=EditorSceneManager.SaveScene(scene,TestPath);
                    Check(saved,"Escena de pruebas guardada");
                }
                return checks.ToArray();
            }
            finally
            {
                SceneManager.SetActiveScene(old);
                if(!saved)EditorSceneManager.CloseScene(scene,true);
                Selection.objects=selection;
            }

            void Wall(bool window,Vector3 place)
            {
                var wall=Cube(window?"Through Opening · Window":"Through Opening · Door",new Vector3(3,3,.30f),place);
                var box=wall.gameObject.AddComponent<BoxCollider>();
                box.size=new Vector3(3,3,.3f);
                wall.SetSelectedFaces(new[]{wall.faces.OrderByDescending(f=>Vector3.Dot(Normal(wall,f),Vector3.forward)).First()});
                bool rejected=false;
                try {using var insufficient=Build(wall,m=>ThroughOpening.Cut(m,1,1,.5f,0,.12f));}
                catch(InvalidOperationException){rejected=true;}
                Check(rejected&&wall.faceCount==6,"Through Opening: rechaza una extrusión que termina dentro de la pared");
                using(var d=Build(wall,m=>ThroughOpening.Cut(m,1,window?1.1f:2.4f,window?1.0f:0,0,.4f)))Apply(d,"Test Through Opening");
                Physics.SyncTransforms();
                var collider=wall.GetComponent<MeshCollider>();
                Require(collider!=null&&!wall.GetComponent<BoxCollider>(),"La pared necesita un collider cóncavo actualizado.");
                Vector3 y=window?Vector3.up*.06f:Vector3.down*.65f;
                var ray=new Ray(place+y+Vector3.forward,Vector3.back);
                var flank=new Ray(ray.origin+Vector3.right*.95f,ray.direction);
                Check(!collider.Raycast(ray,out _,2)&&collider.Raycast(flank,out _,2)&&Incidence(wall).Values.All(x=>x.Count==2),
                    window?"Ventana: vano pasante con marco estructural y collider":"Puerta: vano pasante desde el suelo y collider");
            }
        }

        private static bool OpeningFromSelectedFace()
        {
            var wall=Cube("Selected face opening regression",new Vector3(3,3,.30f),new Vector3(20,0,0));
            try
            {
                wall.gameObject.AddComponent<BoxCollider>().size=new Vector3(3,3,.30f);
                wall.SetSelectedFaces(new[]{wall.faces.OrderByDescending(f=>Vector3.Dot(Normal(wall,f),Vector3.forward)).First()});
                using(var inset=Build(wall,d=>ExtrudeInset.Inset(d,.6f,true,true)))
                    Apply(inset,"Test Opening Profile");
                int count=wall.faceCount;
                bool blockedAtShortTravel=false;
                using(var opening=Build(wall,d=>
                {
                    var cutter=new FaceOpening(d);
                    blockedAtShortTravel=!cutter.TryCut(Vector3.back*.15f,0,false);
                    Require(cutter.TryCut(Vector3.back*.31f,0,true),"La apertura no llegó a la cara opuesta.");
                }))
                {
                    Require(wall.faceCount==count,"La vista previa modificó el original.");
                    Apply(opening,"Test Open Selected Face");
                }
                Physics.SyncTransforms();
                var collider=wall.GetComponent<MeshCollider>();
                var ray=new Ray(wall.transform.position+Vector3.forward,Vector3.back);
                var flank=new Ray(ray.origin+Vector3.right*1.2f,ray.direction);
                return blockedAtShortTravel&&collider&&!collider.Raycast(ray,out _,2)&&collider.Raycast(flank,out _,2)&&
                    Incidence(wall).Values.All(edges=>edges.Count==2);
            }
            finally{UnityEngine.Object.DestroyImmediate(wall.gameObject);}
        }

        private static bool ChamferPreservesSeparateSeams()
        {
            var mesh=Cube("Chamfer seam regression",Vector3.one*2,Vector3.zero);
            try
            {
                var vertices=mesh.GetVertices().ToList();
                var faces=mesh.faces.ToList();
                var groups=mesh.sharedVertices.ToList();
                var a=new Vector3(6,0,0);
                var b=new Vector3(6,2,0);
                foreach(bool first in new[]{true,false})
                {
                    int start=vertices.Count;
                    Vector3 tangent=first?Vector3.right:Vector3.forward;
                    vertices.AddRange(new[]{a,b,a+tangent,a,b,b-tangent}.Select(p=>
                        new Vertex(vertices[0]){position=p}));
                    faces.Add(new Face(new[]{start,start+1,start+2}));
                    faces.Add(new Face(new[]{start+4,start+3,start+5}));
                    groups.Add(new SharedVertex(new[]{start,start+3}));
                    groups.Add(new SharedVertex(new[]{start+1,start+4}));
                    groups.Add(new SharedVertex(new[]{start+2}));
                    groups.Add(new SharedVertex(new[]{start+5}));
                }
                mesh.SetVertices(vertices);
                mesh.faces=faces;
                mesh.sharedVertices=groups;
                mesh.ToMesh();mesh.Refresh();
                mesh.SetSelectedEdges(new[]{mesh.faces[0].edges[0]});
                using var draft=Build(mesh,d=>Chamfer.Apply(d,.15f,1,.75f,Chamfer.Profile.Round,true,Chamfer.Miter.Planar));
                var coincident=Incidence(draft.mesh).Values.Where(f=>
                {
                    var e=f[0].edge;
                    var p=draft.mesh.positions[e.a];var q=draft.mesh.positions[e.b];
                    return p==a&&q==b||p==b&&q==a;
                }).ToArray();
                return coincident.Length==2&&coincident.All(f=>f.Count==2)&&
                    Incidence(mesh).Values.Count(f=>f.Count==1)==Incidence(draft.mesh).Values.Count(f=>f.Count==1);
            }
            finally{UnityEngine.Object.DestroyImmediate(mesh.gameObject);}
        }

        private static ProBuilderMesh Cube(string name,Vector3 size,Vector3 place)
        {
            var mesh=ShapeGenerator.GenerateCube(PivotLocation.Center,size);
            mesh.name=name;mesh.transform.position=place;
            AssignTestMaterial(mesh);
            mesh.ToMesh();mesh.Refresh();
            return mesh;
        }
        private static void SelectSeam(ProBuilderMesh mesh)
        {
            mesh.SetSelectedEdges(new[]{mesh.faces[0].edges.First(e=>mesh.positions[e.a].x>1.99f&&mesh.positions[e.b].x>1.99f)});
        }
        private static ProBuilderMesh Flat(string name,float[] origins,Vector3 place)
        {
            var points=new List<Vector3>();var faces=new List<Face>();
            foreach(float x in origins)
            {
                int i=points.Count;
                points.AddRange(new[]{new Vector3(x,0,0),new Vector3(x,0,2),new Vector3(x+2,0,2),new Vector3(x+2,0,0)});
                faces.Add(new Face(new[]{i,i+1,i+2,i,i+2,i+3}));
            }
            var m=ProBuilderMesh.Create(points,faces);
            m.name=name;m.transform.position=place;
            AssignTestMaterial(m);
            foreach(var f in m.faces)f.manualUV=true;
            m.SetUVs(0,points.Select(p=>new Vector4(p.x,p.z,0,0)).ToList());
            m.ToMesh();m.Refresh();
            return m;
        }

        private static void AssignTestMaterial(ProBuilderMesh mesh)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Sweet-Dream/LevelDesign/GreyboxMaterials/02 Interior.mat");
            if(material)mesh.GetComponent<MeshRenderer>().sharedMaterial=material;
        }
    }
}
