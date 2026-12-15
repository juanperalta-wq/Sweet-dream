using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.SceneManagement;

namespace SweetDream.AdvancedProBuilder
{
    internal static class MeshEdit
    {
        internal const float Epsilon = .0001f;
        internal static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        internal sealed class Draft : IDisposable
        {
            private GameObject scratch;
            private Scene previewScene;
            internal readonly ProBuilderMesh target, mesh;
            internal readonly Matrix4x4 basis, inverse;
            internal readonly Vector3 origin;
            internal readonly Material[] materials;
            internal bool replaceCollider;
            internal string notice;
            internal List<Vector4> secondaryUV;
            internal Vector3?[] exactLocalPositions;
            internal HashSet<(Vector3Int,Vector3Int)> beforeKeys;
            internal (Vector3 a,Vector3 b)[] before;
            internal Vector3 World(Vector3 point) => origin + point;

            internal Draft(ProBuilderMesh source)
            {
                target = source;
                basis = source.transform.localToWorldMatrix;
                origin = source.transform.position;
                inverse = basis.inverse;
                Require(basis.determinant > 1e-10f, "Aplica una escala positiva y no singular antes de editar.");
                Require(source.faceCount > 0, "La malla está vacía.");
                materials = source.GetComponent<MeshRenderer>().sharedMaterials;
                try
                {
                    mesh=ProBuilderMesh.Create();
                    scratch=mesh.gameObject;
                    scratch.name="Advanced ProBuilder preview";
                    scratch.hideFlags=HideFlags.HideAndDontSave;
                    previewScene=EditorSceneManager.NewPreviewScene();
                    SceneManager.MoveGameObjectToScene(scratch,previewScene);
                    mesh.ToMesh();
                    scratch.GetComponent<MeshRenderer>().sharedMaterials = materials;
                    mesh.faces=source.faces.Select(f=>new Face(f)).ToArray();
                    mesh.sharedVertices=source.sharedVertices;
                    mesh.unwrapParameters=source.unwrapParameters==null ? new UnwrapParameters() : new UnwrapParameters(source.unwrapParameters);
                    mesh.selectable=source.selectable;
                    mesh.userCollisions=source.userCollisions;
                    var vertices = source.GetVertices();
                    foreach (var v in vertices) v.position = basis.MultiplyVector(v.position);
                    mesh.SetVertices(vertices);
                    // Keep baked source UVs. Newly created faces use the package's unwrap.
                    foreach(var f in mesh.faces) f.manualUV = true;
                    CompileWithMaterials(mesh);
                    if(vertices[0].HasArrays(MeshArrays.Texture1))
                        mesh.SetUVs(1,vertices.Select(v=>(Vector4)v.uv2).ToList());
                    if (source.GetSelectedFaces().Length > 0)
                        mesh.SetSelectedFaces(source.GetSelectedFaces().Select(f => mesh.faces[source.faces.IndexOf(f)]));
                    else if (source.selectedEdges.Count > 0)
                        mesh.SetSelectedEdges(source.selectedEdges);
                    else
                        mesh.SetSelectedVertices(source.selectedVertices);
                    before = Lines(mesh).ToArray();
                    targetBounds=BoundsBefore();
                    beforeKeys = before.Select(l=>LineKey(l.a,l.b)).ToHashSet();
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            internal void Prepare()
            {
                Validate(mesh);
                Require(mesh.faces.All(f=>f.submeshIndex >= 0 && f.submeshIndex < materials.Length),
                    "La operación produjo una asignación de material inválida.");
                if (replaceCollider)
                {
                    var colliders=target.GetComponents<Collider>();
                    Require(colliders.Length<=1 && colliders.All(c=>!c.isTrigger && (c is BoxCollider || c is MeshCollider)),
                        "La abertura requiere un BoxCollider o MeshCollider único.");
                    var body=target.GetComponentInParent<Rigidbody>();
                    Require(!body || body.isKinematic,"Una abertura requiere un collider cóncavo. Usa una pared estática o cinemática.");
                }
                var retainedUV2 = mesh.GetVertices();
                CompileWithMaterials(mesh);
                mesh.Refresh();
                if (secondaryUV != null)
                    mesh.SetUVs(1,secondaryUV);
                else if (retainedUV2[0].HasArrays(MeshArrays.Texture1))
                    mesh.SetUVs(1,retainedUV2.Select(v=>(Vector4)v.uv2).ToList());
            }

            internal void Publish()
            {
                var vertices = mesh.GetVertices();
                for(int i=0;i<vertices.Length;i++)
                    vertices[i].position=exactLocalPositions?[i] ?? inverse.MultiplyVector(vertices[i].position);
                var filter = target.GetComponent<MeshFilter>();
                var renderer = target.GetComponent<MeshRenderer>();
                // A prefab, duplicated ProBuilder object or other filter may share this compiled mesh.
                var current = filter.sharedMesh;
                if (current && (UnityEditor.EditorUtility.IsPersistent(current) ||
                    Resources.FindObjectsOfTypeAll<MeshFilter>().Any(f=>f!=filter && f.sharedMesh==current)))
                {
                    target.MakeUnique();
                    Undo.RegisterCreatedObjectUndo(filter.sharedMesh,"Advanced ProBuilder Tools");
                }
                var draftMesh=mesh.GetComponent<MeshFilter>().sharedMesh;
                var lightmapUVs=draftMesh.uv2;
                if(lightmapUVs.Length>0 && filter.sharedMesh.vertexCount!=draftMesh.vertexCount)
                {
                    // CopyFrom assigns UV2 before the destination has its new vertex count.
                    // Publish the saved UV2 below, after compiling the new mesh.
                    draftMesh.uv2=null;
                    try { target.CopyFrom(mesh); }
                    finally { draftMesh.uv2=lightmapUVs; }
                }
                else target.CopyFrom(mesh);
                target.SetVertices(vertices);
                var compiled=CompileWithMaterials(target);
                if(vertices[0].HasArrays(MeshArrays.Texture0)) compiled.uv=vertices.Select(v=>v.uv0).ToArray();
                if(vertices[0].HasArrays(MeshArrays.Texture1)) compiled.uv2=vertices.Select(v=>v.uv2).ToArray();
                if(vertices[0].HasArrays(MeshArrays.Texture2)) compiled.SetUVs(2,vertices.Select(v=>v.uv3).ToList());
                if(vertices[0].HasArrays(MeshArrays.Texture3)) compiled.SetUVs(3,vertices.Select(v=>v.uv4).ToList());
                target.Refresh(RefreshMask.All & ~RefreshMask.UV);

                if (mesh.GetSelectedFaces().Length>0)
                    target.SetSelectedFaces(mesh.GetSelectedFaces().Select(f=>target.faces[mesh.faces.IndexOf(f)]));
                else if(mesh.selectedEdges.Count>0) target.SetSelectedEdges(mesh.selectedEdges);
                else target.SetSelectedVertices(mesh.selectedVertices);

                if (replaceCollider)
                {
                    var box=target.GetComponent<BoxCollider>();
                    var previous=target.GetComponent<Collider>();
                    var material=previous ? previous.sharedMaterial : null;
                    bool trigger=previous && previous.isTrigger;
                    Require(!trigger,"Convierte el collider Trigger antes de abrir la pared.");
                    if(box) Undo.DestroyObjectImmediate(box);
                    var collider=target.TryGetComponent(out MeshCollider existing)
                        ? existing : Undo.AddComponent<MeshCollider>(target.gameObject);
                    collider.convex=false;
                    collider.sharedMaterial=material;
                    collider.sharedMesh=compiled;
                }
                else if (target.TryGetComponent(out BoxCollider bounds) && bounds.center==beforeBounds.center &&
                    bounds.size==beforeBounds.size)
                {
                    bounds.center=compiled.bounds.center;
                    bounds.size=compiled.bounds.size;
                }
                UnityEditor.EditorUtility.SetDirty(target);
                PrefabUtility.RecordPrefabInstancePropertyModifications(target);
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }

            private Mesh CompileWithMaterials(ProBuilderMesh source)
            {
                var renderer=source.GetComponent<MeshRenderer>();
                int[] slots=source.faces.Select(f=>f.submeshIndex).ToArray();
                renderer.sharedMaterials=materials;
                source.ToMesh();
                var compiled=source.GetComponent<MeshFilter>().sharedMesh;
                if(renderer.sharedMaterials.SequenceEqual(materials))return compiled;
                renderer.sharedMaterials=materials;
                compiled.subMeshCount=materials.Length;
                for(int i=0;i<slots.Length;i++)source.faces[i].submeshIndex=slots[i];
                for(int i=0;i<materials.Length;i++)
                    compiled.SetTriangles(source.faces.Where(f=>f.submeshIndex==i).SelectMany(f=>f.indexes).ToArray(),i,false);
                return compiled;
            }

            private Bounds beforeBounds => targetBounds ?? BoundsBefore();
            private Bounds? targetBounds;
            private Bounds BoundsBefore()
            {
                var bounds=new Bounds(inverse.MultiplyVector(before[0].a),Vector3.zero);
                foreach(var line in before)
                {
                    bounds.Encapsulate(inverse.MultiplyVector(line.a));
                    bounds.Encapsulate(inverse.MultiplyVector(line.b));
                }
                return bounds;
            }

            public void Dispose()
            {
                if (scratch) UnityEngine.Object.DestroyImmediate(scratch);
                scratch=null;
                if(previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

        internal static ProBuilderMesh Selected()
        {
            var targets=Selection.GetFiltered<ProBuilderMesh>(SelectionMode.TopLevel);
            Require(targets.Length==1,"Selecciona una sola malla ProBuilder para esta operación.");
            Require(!UnityEditor.EditorUtility.IsPersistent(targets[0]),"Abre la malla de prefab en una escena antes de editar.");
            return targets[0];
        }

        internal static Draft Build(ProBuilderMesh source, Action<Draft> operation)
        {
            var draft=new Draft(source);
            try { operation(draft); draft.Prepare(); return draft; }
            catch { draft.Dispose(); throw; }
        }

        internal static void Apply(Draft draft,string name)
        {
            Undo.IncrementCurrentGroup();
            int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(name);
            var target=draft.target;
            var filter=target.GetComponent<MeshFilter>();
            var records=new List<UnityEngine.Object>{target,filter,target.GetComponent<MeshRenderer>()};
            if (filter.sharedMesh && !UnityEditor.EditorUtility.IsPersistent(filter.sharedMesh))
                records.Add(filter.sharedMesh);
            records.AddRange(target.GetComponents<Collider>());
            Undo.RegisterCompleteObjectUndo(records.Where(o=>o).ToArray(),name);
            try { draft.Publish(); Undo.CollapseUndoOperations(group); }
            catch { Undo.RevertAllDownToGroup(group); throw; }
            finally { ProBuilderEditor.Refresh(); SceneView.RepaintAll(); }
        }

        internal static Dictionary<int,int> Lookup(ProBuilderMesh mesh)
        {
            var lookup=new Dictionary<int,int>();
            SharedVertex.GetSharedVertexLookup(mesh.sharedVertices,lookup);
            return lookup;
        }

        internal static Edge Common(Edge e,Dictionary<int,int> lookup) => new(lookup[e.a],lookup[e.b]);

        internal static Dictionary<Edge,List<(Face face,Edge edge)>> Incidence(ProBuilderMesh mesh)
        {
            var lookup=Lookup(mesh);
            var result=new Dictionary<Edge,List<(Face,Edge)>>();
            foreach(var f in mesh.faces)
            foreach(var e in f.edges)
            {
                var key=Common(e,lookup);
                if (!result.TryGetValue(key,out var faces)) result[key]=faces=new();
                faces.Add((f,e));
            }
            return result;
        }

        internal static Edge[] SelectedEdges(ProBuilderMesh mesh)
        {
            var lookup=Lookup(mesh);
            return mesh.selectedEdges.GroupBy(e=>Common(e,lookup)).Select(g=>g.First()).ToArray();
        }

        internal static Vector3 Normal(ProBuilderMesh mesh,Face f)
        {
            var n=Vector3.zero;
            for(int i=0;i<f.indexes.Count;i+=3)
            {
                var p=mesh.positions[f.indexes[i]];
                n+=Vector3.Cross(mesh.positions[f.indexes[i+1]]-p,mesh.positions[f.indexes[i+2]]-p);
            }
            return n.normalized;
        }

        internal static IEnumerable<(Vector3 a,Vector3 b)> Lines(ProBuilderMesh mesh)
        {
            foreach(var incidents in Incidence(mesh).Values)
            {
                var e=incidents[0].edge;
                yield return (mesh.positions[e.a],mesh.positions[e.b]);
            }
        }

        private static Vector3Int PointKey(Vector3 p) => Vector3Int.RoundToInt(p / Epsilon);
        private static int Compare(Vector3Int a,Vector3Int b) =>
            a.x!=b.x ? a.x.CompareTo(b.x) : a.y!=b.y ? a.y.CompareTo(b.y) : a.z.CompareTo(b.z);
        internal static (Vector3Int,Vector3Int) LineKey(Vector3 a,Vector3 b)
        {
            var x=PointKey(a);var y=PointKey(b);
            return Compare(x,y)<=0 ? (x,y) : (y,x);
        }

        internal static void Validate(ProBuilderMesh mesh)
        {
            Require(mesh.faceCount>0,"La operación vaciaría la malla.");
            var points=mesh.positions;
            var unique=new HashSet<(Vector3Int,Vector3Int,Vector3Int)>();
            Require(!Incidence(mesh).Values.Any(f=>f.Count>2),"La operación produciría aristas no manifold.");
            foreach(var f in mesh.faces)
            for(int i=0;i<f.indexes.Count;i+=3)
            {
                var p=points[f.indexes[i]];
                var q=points[f.indexes[i+1]];
                var r=points[f.indexes[i+2]];
                Require(float.IsFinite((p+q+r).sqrMagnitude) && Vector3.Cross(q-p,r-p).sqrMagnitude>1e-14f,
                    "La operación produciría triángulos de área cero.");
                var keys=new[]{PointKey(p),PointKey(q),PointKey(r)};
                Array.Sort(keys,Compare);
                Require(unique.Add((keys[0],keys[1],keys[2])),"La operación produciría caras duplicadas.");
            }
        }
    }
}
