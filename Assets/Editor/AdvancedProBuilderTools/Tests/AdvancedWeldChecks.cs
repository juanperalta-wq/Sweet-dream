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
    public static class AdvancedWeldChecks
    {
        public static string[] Run()
        {
            var old = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var verified = new List<string>();
            var materials = new List<Material>();
            void Check(bool passed,string message)
            {
                Require(passed,message);
                verified.Add(message);
            }

            try
            {
                var panels = Panels();
                panels.transform.SetPositionAndRotation(new Vector3(3,4,5),Quaternion.Euler(17,53,4));
                panels.transform.localScale = new Vector3(1.3f,.75f,2);
                var before = panels.GetVertices();
                Vector3 destination = before[4].position;
                panels.SetSelectedVertices(new[]{3,4});
                using (var draft=Build(panels,d=>AdvancedWeld.Apply(d,AdvancedWeld.Mode.TargetWeld,0)))
                {
                    Check(panels.positions.SequenceEqual(before.Select(v=>v.position))&&draft.mesh.sharedVertices.Count==7,
                        "Target Weld preview preserves the source mesh");
                    Apply(draft,"Test Target Weld");
                }
                var seam = panels.sharedVertices.Single(g=>g.Count==2);
                var after = panels.GetVertices();
                Check(seam.All(i=>panels.positions[i].Equals(destination))&&panels.selectedVertices.Count==1,
                    "Target Weld keeps the destination exactly under rotation and nonuniform scale");
                Check(after.Where((v,i)=>i!=3).Select(v=>v.position)
                    .SequenceEqual(before.Where((v,i)=>i!=3).Select(v=>v.position)),
                    "Unmoved vertices keep exact local coordinates");
                Check(after.Select(v=>v.uv0).SequenceEqual(before.Select(v=>v.uv0))&&
                    after.Select(v=>v.uv2).SequenceEqual(before.Select(v=>v.uv2)),
                    "UV0 and UV2 retain their separate face corners");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Check(panels.positions.SequenceEqual(before.Select(v=>v.position))&&panels.sharedVertices.Count==8,
                    "Undo restores the positions and topology");
                Undo.PerformRedo();
                Check(panels.positions[3].Equals(destination)&&panels.sharedVertices.Count==7,
                    "Redo restores the weld");

                var close = Panels();
                close.SetSelectedVertices(new[]{2,3,4,5});
                Reject(close,d=>AdvancedWeld.Apply(d,AdvancedWeld.Mode.WeldByDistance,.005f));
                using(var draft=Build(close,d=>AdvancedWeld.Apply(d,AdvancedWeld.Mode.WeldByDistance,.025f)))
                    Check(draft.mesh.sharedVertices.Count==6&&draft.mesh.selectedVertices.Count==2,
                        "Weld by Distance respects its threshold in metres");

                foreach(var mode in new[]{AdvancedWeld.Mode.WeldToFirst,AdvancedWeld.Mode.WeldToLast,AdvancedWeld.Mode.WeldToCenter})
                {
                    var plane=Panels();
                    plane.SetSelectedVertices(new[]{3,4});
                    var a=plane.positions[3];var b=plane.positions[4];
                    var expected=mode==AdvancedWeld.Mode.WeldToFirst?a:mode==AdvancedWeld.Mode.WeldToLast?b:(a+b)*.5f;
                    using var draft=Build(plane,d=>AdvancedWeld.Apply(d,mode,0));
                    Check(draft.mesh.positions[draft.mesh.selectedVertices[0]]==expected,mode+" chooses the correct position");
                }

                var mesh=ProBuilderMesh.Create(new[]{Vector3.zero,Vector3.forward,Vector3.right,
                    Vector3.right,Vector3.forward,Vector3.right+Vector3.forward},
                    new[]{new Face(new[]{0,1,2}),new Face(new[]{3,4,5}){submeshIndex=1}});
                var shader=Shader.Find("Universal Render Pipeline/Lit");
                foreach(var color in new[]{Color.white,Color.red})materials.Add(new Material(shader){color=color});
                mesh.GetComponent<MeshRenderer>().sharedMaterials=materials.ToArray();
                mesh.faces[1].submeshIndex=1;
                mesh.ToMesh();mesh.Refresh();
                mesh.SetSelectedVertices(new[]{0,2});
                using(var draft=Build(mesh,d=>AdvancedWeld.Apply(d,AdvancedWeld.Mode.TargetWeld,0)))
                    Apply(draft,"Test Material Slots");
                Check(mesh.faceCount==1&&mesh.faces[0].submeshIndex==1&&
                    mesh.GetComponent<MeshRenderer>().sharedMaterials.SequenceEqual(materials),
                    "Collapsed faces are removed and surviving faces keep their material slot");

                var invalid=Panels();
                int oldFaces=invalid.faceCount;
                invalid.SetSelectedVertices(new[]{0,7});
                Reject(invalid,d=>AdvancedWeld.Apply(d,AdvancedWeld.Mode.TargetWeld,0));
                Check(invalid.faceCount==oldFaces&&invalid.sharedVertices.Count==8,
                    "An invalid weld leaves the mesh untouched");
                return verified.ToArray();
            }
            finally
            {
                SceneManager.SetActiveScene(old);
                EditorSceneManager.CloseScene(scene,true);
                foreach(var material in materials)UnityEngine.Object.DestroyImmediate(material);
            }
        }

        private static void Reject(ProBuilderMesh mesh,Action<Draft> attempt)
        {
            try { using var draft=Build(mesh,attempt); }
            catch(InvalidOperationException) { return; }
            throw new InvalidOperationException("The weld should have been rejected.");
        }

        private static ProBuilderMesh Panels()
        {
            var p=new[]{new Vector3(0,0,0),new Vector3(0,0,1),new Vector3(1,0,1),new Vector3(1,0,0),
                new Vector3(1.02f,0,0),new Vector3(1.02f,0,1),new Vector3(2,0,1),new Vector3(2,0,0)};
            var mesh=ProBuilderMesh.Create(p,new[]{new Face(new[]{0,1,2,0,2,3}),new Face(new[]{4,5,6,4,6,7})});
            foreach(var face in mesh.faces)face.manualUV=true;
            mesh.SetUVs(0,Enumerable.Range(0,8).Select(i=>new Vector4(i*.1f,i*.2f,0,0)).ToList());
            mesh.ToMesh();mesh.Refresh();
            mesh.SetUVs(1,Enumerable.Range(0,8).Select(i=>new Vector4(i*.03f,i*.05f,0,0)).ToList());
            return mesh;
        }
    }
}
