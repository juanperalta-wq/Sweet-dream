using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.SceneManagement;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    public static class AlignmentChecks
    {
        public static string[] Run()
        {
            var previous=SceneManager.GetActiveScene();
            var selection=Selection.objects;
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var report=new List<string>();
            void Check(bool valid,string key){Require(valid,key);report.Add(key);}
            MeshEdit.Draft Plan(ProBuilderMesh m,Alignment.Mode mode,Alignment.Axes axes=Alignment.Axes.Y,
                Alignment.Space space=Alignment.Space.Local,Alignment.Anchor anchor=Alignment.Anchor.LastSelected,
                Vector3 exact=default, Face reference=null) =>
                Build(m,d=>Alignment.Apply(d,mode,axes,space,anchor,exact,reference));
            try
            {
                var m=Strip();
                var before=m.GetVertices();
                m.transform.SetPositionAndRotation(new Vector3(2,3,4),Quaternion.Euler(0,43,0));
                m.transform.localScale=new Vector3(1.5f,2,.7f);
                using(var d=Plan(m,Alignment.Mode.Flatten,Alignment.Axes.Y|Alignment.Axes.Z))
                {
                    Check(m.positions.SequenceEqual(before.Select(v=>v.position)),"Live Preview leaves the original untouched");
                    Apply(d,"Test Flatten");
                }
                Check(new[]{1,2,5,6}.All(i=>m.positions[i].y.Equals(.25f)&&m.positions[i].z.Equals(1.1f)),
                    "Two-axis local alignment retains the exact coordinates of the last vertex");
                Check(m.GetVertices().Select(v=>v.uv0).SequenceEqual(before.Select(v=>v.uv0))&&
                    m.GetVertices().Select(v=>v.uv2).SequenceEqual(before.Select(v=>v.uv2))&&
                    m.faces.Count==2&&m.sharedVertices.Count==6,"UVs and topology preserved");
                Check(new[]{0,3,4,7}.All(i=>m.positions[i].Equals(before[i].position)),
                    "Unaffected vertices keep their exact coordinates");
                Undo.FlushUndoRecordObjects();Undo.PerformUndo();
                Check(m.positions.SequenceEqual(before.Select(v=>v.position)),"Undo restores the row");
                Undo.PerformRedo();
                Check(m.positions[2].y.Equals(.25f),"Redo reapplies the row");

                using(var d=Plan(m,Alignment.Mode.Flatten,Alignment.Axes.Y,Alignment.Space.World,
                    Alignment.Anchor.ExactCoordinate,new Vector3(0,3.8f,0)))
                {
                    Apply(d,"Test exact world coordinates");
                    Check(new[]{1,2,6}.All(i=>Mathf.Abs(m.transform.TransformPoint(m.positions[i]).y-3.8f)<Epsilon),
                        "Exact world coordinates on a rotated and scaled object");
                }
                foreach(var anchor in new[]{Alignment.Anchor.Minimum,Alignment.Anchor.Maximum,Alignment.Anchor.Center})
                {
                    var row=Strip();
                    using var d=Plan(row,Alignment.Mode.Flatten,anchor:anchor);
                    float expected=anchor==Alignment.Anchor.Minimum?.1f:anchor==Alignment.Anchor.Maximum?.3f:.2f;
                    Check(new[]{1,2,6}.All(i=>Mathf.Abs(d.mesh.positions[i].y-expected)<Epsilon),anchor+" computes the expected plane");
                }

                foreach(var op in new[]{Alignment.Mode.Straighten,Alignment.Mode.EvenSpacing})
                {
                    var row=Strip();
                    using var d=Plan(row,op);
                    Vector3 a=d.mesh.positions[1],b=d.mesh.positions[6],mid=d.mesh.positions[2];
                    Check(Vector3.Cross(mid-a,b-a).magnitude<Epsilon && (op!=Alignment.Mode.EvenSpacing||
                        Vector3.Distance(mid,(a+b)*.5f)<Epsilon),op+" aligns an open, connected row");
                }

                var planar=Strip();
                planar.SetSelectedVertices(planar.faces.SelectMany(f=>f.distinctIndexes));
                using(var d=Plan(planar,Alignment.Mode.MakePlanar))
                {
                    var n=Normal(d.mesh,d.mesh.faces[0]);var point=d.mesh.positions[0];
                    Check(d.mesh.positions.All(p=>Mathf.Abs(Vector3.Dot(p-point,n))<Epsilon),"Make Planar produces coplanar vertices");
                }

                var separate=ProBuilderMesh.Create(new[]{Vector3.zero,Vector3.forward,Vector3.right,
                    new Vector3(3,1,0),new Vector3(3,1,1),new Vector3(4,1,0)},
                    new[]{new Face(new[]{0,1,2}),new Face(new[]{3,4,5})});
                separate.SetSelectedFaces(new[]{separate.faces[1]});
                using(var d=Plan(separate,Alignment.Mode.AlignToFace,reference:separate.faces[0]))
                    Check(d.mesh.positions.All(p=>Mathf.Abs(p.y)<Epsilon),"Align to Face uses the captured face plane");

                var aObject=new GameObject("Align Object A").transform;
                var bObject=new GameObject("Align Object B").transform;
                aObject.position=new Vector3(1,2,3);bObject.position=new Vector3(4,7,6);
                Selection.objects=new UnityEngine.Object[]{aObject.gameObject,bObject.gameObject};
                Alignment.ApplyObjects(Alignment.ObjectPositions(Alignment.Axes.Y,Alignment.Space.World,Alignment.Anchor.Maximum,Vector3.zero));
                Check(aObject.position==new Vector3(1,7,3)&&bObject.position==new Vector3(4,7,6),"Object alignment moves just the requested pivot axis");
                return report.ToArray();
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene,true);
                Selection.objects=selection;
            }
        }

        private static ProBuilderMesh Strip()
        {
            var p=new[]{new Vector3(0,0,0),new Vector3(0,.1f,1),new Vector3(.75f,.3f,1.2f),new Vector3(.75f,0,0),
                new Vector3(.75f,0,0),new Vector3(.75f,.3f,1.2f),new Vector3(2,.25f,1.1f),new Vector3(2,0,0)};
            var mesh=ProBuilderMesh.Create(p,new[]{new Face(new[]{0,1,2,0,2,3}),new Face(new[]{4,5,6,4,6,7})});
            foreach(var f in mesh.faces)f.manualUV=true;
            mesh.SetUVs(0,p.Select(v=>new Vector4(v.x,v.z,0,0)).ToList());
            mesh.ToMesh();mesh.Refresh();
            mesh.SetUVs(1,p.Select(v=>new Vector4(v.x*.1f,v.z*.1f,0,0)).ToList());
            mesh.SetSelectedVertices(new[]{1,2,6});
            return mesh;
        }
    }
}
