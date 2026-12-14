using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal sealed class PolygonPatch
    {
        internal readonly struct Corner
        {
            internal readonly Vertex vertex;
            internal readonly int id;
            internal Vector3 P => vertex.position;
            internal Corner(Vertex vertex,int id) { this.vertex=vertex;this.id=id; }
        }

        private readonly ProBuilderMesh mesh;
        private readonly List<Vertex> vertices;
        private readonly List<List<int>> shared;
        private readonly List<Face> faces;
        private readonly Dictionary<int,int> lookup;

        internal PolygonPatch(ProBuilderMesh mesh)
        {
            this.mesh=mesh;
            vertices=mesh.GetVertices().ToList();
            shared=mesh.sharedVertices.Select(v=>v.ToList()).ToList();
            faces=mesh.faces.ToList();
            lookup=Lookup(mesh);
        }

        internal Corner Old(int i)=>new(vertices[i],lookup[i]);
        internal Corner New(Vertex vertex)
        {
            shared.Add(new());
            return new Corner(vertex,shared.Count-1);
        }
        internal Corner New(Vector3 p)=>New(new Vertex { position=p });
        internal Corner CopyAt(Corner a,Vector3 p)=>new(new Vertex(a.vertex){position=p},a.id);
        internal void Remove(Face face)=>faces.Remove(face);

        internal Face Add(IReadOnlyList<Corner> contour,Face style,bool manualUv)
        {
            var positions=contour.Select(c=>c.P).ToArray();
            var triangles=Triangulate(positions);
            int start=vertices.Count;
            var face=new Face(style){manualUV=manualUv,textureGroup=-1};
            face.SetIndexes(triangles.Select(i=>i+start));
            faces.Add(face);
            foreach(var c in contour)
            {
                shared[c.id].Add(vertices.Count);
                vertices.Add(c.vertex);
            }
            return face;
        }

        internal void Finish()
        {
            mesh.SetVertices(vertices);
            mesh.faces=faces;
            mesh.sharedVertices=shared.Select(v=>new SharedVertex(v)).ToArray();
            MeshValidation.RemoveUnusedVertices(mesh);
        }

        internal int[] Boundary(params Face[] selected)
        {
            var edges=selected.SelectMany(f=>f.edges).GroupBy(e=>Common(e,lookup))
                .Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();
            Require(edges.Length>=3,"La selección necesita un perímetro cerrado y simple.");
            var next=new Dictionary<int,Edge>();
            foreach(var edge in edges)
                Require(next.TryAdd(lookup[edge.a],edge),"La selección contiene una bifurcación.");
            var result=new List<int>();
            var key=lookup[edges[0].a];
            while (next.TryGetValue(key,out var edge))
            {
                next.Remove(key);
                result.Add(edge.a);
                key=lookup[edge.b];
            }
            Require(key==lookup[edges[0].a]&&next.Count==0,"La selección contiene varios perímetros o un hueco.");
            return result.ToArray();
        }

        internal static Vector3 Normal(IReadOnlyList<Vector3> p)
        {
            var n=Vector3.zero;
            for(int i=0;i<p.Count;i++) n+=Vector3.Cross(p[i]-p[0],p[(i+1)%p.Count]-p[0]);
            return n.normalized;
        }

        private static int[] Triangulate(Vector3[] p)
        {
            Require(p.Length>=3,"Un polígono necesita tres vértices.");
            var normal=Normal(p);
            Require(normal!=Vector3.zero && p.All(v=>Mathf.Abs(Vector3.Dot(v-p[0],normal))<Epsilon*4),
                "La cara resultante debe ser plana.");
            var remaining=Enumerable.Range(0,p.Length).ToList();
            var result=new List<int>((p.Length-2)*3);
            float Cross(Vector3 a,Vector3 b)=>Vector3.Dot(Vector3.Cross(a,b),normal);
            while(remaining.Count>3)
            {
                bool found=false;
                for(int i=0;i<remaining.Count;i++)
                {
                    int a=remaining[(i+remaining.Count-1)%remaining.Count],b=remaining[i],c=remaining[(i+1)%remaining.Count];
                    if(Cross(p[b]-p[a],p[c]-p[b])<=1e-8f)continue;
                    if(remaining.Any(j=>j!=a&&j!=b&&j!=c&&
                        Cross(p[b]-p[a],p[j]-p[a])>=-1e-8f&&Cross(p[c]-p[b],p[j]-p[b])>=-1e-8f&&Cross(p[a]-p[c],p[j]-p[c])>=-1e-8f))
                        continue;
                    result.Add(a);result.Add(b);result.Add(c);
                    remaining.RemoveAt(i);
                    found=true;
                    break;
                }
                Require(found,"El contorno se cruza o no puede triangularse.");
            }
            result.AddRange(remaining);
            return result.ToArray();
        }
    }
}
