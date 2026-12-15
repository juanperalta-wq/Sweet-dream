using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class ConnectVertices
    {
        internal static void Apply(Draft draft)
        {
            var mesh=draft.mesh;
            var lookup=Lookup(mesh);
            var selection=mesh.selectedVertices.Select(i=>lookup[i]).Distinct().ToArray();
            Require(selection.Length==2,"Selecciona exactamente dos vértices de una misma cara.");
            var diagonal=new Edge(selection[0],selection[1]);
            Require(!Incidence(mesh).ContainsKey(diagonal),"Esos vértices ya están unidos por una arista.");
            var candidates=mesh.faces.Where(f=>selection.All(id=>f.edges.Any(e=>lookup[e.a]==id||lookup[e.b]==id))).ToArray();
            Require(candidates.Length==1,candidates.Length==0?"Los dos vértices deben pertenecer al borde de una misma cara.":
                "Los vértices coinciden en el borde de varias caras. Elige un par que identifique una sola cara.");
            var face=candidates[0];
            var patch=new PolygonPatch(mesh);
            var boundary=patch.Boundary(face);
            Require(boundary.Length==face.distinctIndexes.Count,
                "La cara tiene vértices interiores. Divide su contorno antes de conectar.");
            int first=Array.FindIndex(boundary,i=>lookup[i]==selection[0]);
            int second=Array.FindIndex(boundary,i=>lookup[i]==selection[1]);
            if(first>second)(first,second)=(second,first);

            var points=boundary.Select(i=>mesh.positions[i]).ToArray();
            CheckDiagonal(points,first,second);
            var a=points[first];
            var b=points[second];

            var local=mesh.positions.Select((p,i)=>(p,i))
                .GroupBy(v=>v.p).ToDictionary(g=>g.Key,g=>draft.target.positions[g.First().i]);
            patch.Remove(face);
            var newFace=patch.Add(boundary.Skip(first).Take(second-first+1).Select(patch.Old).ToArray(),face,true);
            patch.Add(boundary.Skip(second).Concat(boundary.Take(first+1)).Select(patch.Old).ToArray(),face,true);
            patch.Finish(vertices=>
            {
                draft.exactLocalPositions=vertices.Select(v=>(Vector3?)local[v.position]).ToArray();
                if(vertices[0].HasArrays(MeshArrays.Texture1))
                    draft.secondaryUV=vertices.Select(v=>(Vector4)v.uv2).ToList();
            });
            mesh.SetSelectedVertices(newFace.distinctIndexes.Where(i=>mesh.positions[i].Equals(a)||mesh.positions[i].Equals(b)));
        }

        private static void CheckDiagonal(Vector3[] points,int start,int end)
        {
            Vector3 normal=PolygonPatch.Normal(points);
            Vector3 chord=points[end]-points[start];
            Require(chord.magnitude>Epsilon && normal!=Vector3.zero &&
                points.All(p=>Mathf.Abs(Vector3.Dot(normal,p-points[start]))<Epsilon),
                "Connect Vertices requiere una cara plana y dos puntos distintos.");

            Vector3 axis=chord.normalized;
            Vector3 across=Vector3.Cross(normal,axis);
            Vector3 middle=(points[start]+points[end])*.5f;
            float radius=chord.magnitude*.5f;
            var loop=points.Select(p=>new Vector2(Vector3.Dot(p-middle,axis),Vector3.Dot(p-middle,across))).ToArray();
            bool inside=false;
            for(int i=0;i<loop.Length;i++)
            {
                int j=(i+1)%loop.Length;
                var a=loop[i];var b=loop[j];
                bool crosses=(a.y>0)!=(b.y>0);
                float x=crosses?Mathf.LerpUnclamped(a.x,b.x,a.y/(a.y-b.y)):float.MaxValue;
                if(crosses&&x>0)inside=!inside;
                if(i==start||i==end||j==start||j==end)continue;
                bool touches=Mathf.Abs(a.y)<Epsilon&&Mathf.Abs(a.x)<radius-Epsilon||
                    Mathf.Abs(b.y)<Epsilon&&Mathf.Abs(b.x)<radius-Epsilon;
                Require(!touches&&(!crosses||Mathf.Abs(x)>=radius-Epsilon),
                    "La conexión cruza el contorno. Selecciona dos vértices unidos por una línea interior.");
            }
            Require(inside,"La conexión queda fuera de la cara.");
        }
    }
}
