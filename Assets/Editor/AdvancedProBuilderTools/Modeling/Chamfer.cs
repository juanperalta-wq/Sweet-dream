using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class Chamfer
    {
        internal enum Profile { Linear, Round }
        internal enum Miter { Planar, SeparateCap }

        internal static void Apply(Draft draft,float amount,int segments,float tension,Profile profile,bool uniform,Miter miter)
        {
            var mesh=draft.mesh;
            var selected=SelectedEdges(mesh);
            var positions=mesh.positions;
            Require(selected.Length>0&&segments>=1&&segments<=16&&float.IsFinite(amount)&&amount>Epsilon,
                "Selecciona aristas cerradas y usa 1–16 segmentos con Amount positivo.");
            Require(segments==1 || selected.Length==1,"El perfil multisegmento de esta fase admite una sola arista por operación.");
            var lookup=Lookup(mesh);var incidence=Incidence(mesh);
            Require(incidence.Values.All(f=>f.Count<=2),"La malla ya contiene aristas compartidas por más de dos caras.");
            var endpoints=selected.SelectMany(e=>new[]{lookup[e.a],lookup[e.b]}).ToHashSet();
            Require(selected.All(e=>incidence.TryGetValue(Common(e,lookup),out var f)&&f.Count==2&&
                Mathf.Abs(Vector3.Dot(Normal(mesh,f[0].face),Normal(mesh,f[1].face)))<.9999f),
                "Chamfer requiere aristas internas con un cambio de ángulo.");
            var min=incidence.Where(item=>endpoints.Contains(item.Key.a)||endpoints.Contains(item.Key.b))
                .Min(item=>{var e=item.Value[0].edge;return Vector3.Distance(positions[e.a],positions[e.b]);});
            float distance=uniform?amount:amount*min;
            Require(distance<min*.49f,"Amount supera el espacio seguro del bisel.");
            var original=(a:positions[selected[0].a],b:positions[selected[0].b]);
            var separateVertices=RememberSeparateVertices(mesh,lookup);
            var result=Bevel.BevelEdges(mesh,selected,distance);
            Require(result!=null&&result.Count>0,"ProBuilder no pudo biselar la selección.");
            RestoreSeparateVertices(mesh,separateVertices);
            if(segments==1) {mesh.SetSelectedFaces(result);return;}

            Require(result.Count==1&&result[0].edges.Count==4,"El bisel multisegmento requiere una franja cuadrilateral.");
            var band=result[0];var patch=new PolygonPatch(mesh);var loop=patch.Boundary(band);
            var axis=(original.b-original.a).normalized;
            // Rotate the outline to start on a short chord, so opposite ends share a consistent order.
            int chord=Enumerable.Range(0,4).OrderBy(i=>Mathf.Abs(Vector3.Dot(mesh.positions[loop[(i+1)%4]]-mesh.positions[loop[i]],axis))).First();
            var q=Enumerable.Range(0,4).Select(i=>patch.Old(loop[(chord+i)%4])).ToArray();
            var current=Incidence(mesh);
            PolygonPatch.Corner[] Curve(PolygonPatch.Corner a,PolygonPatch.Corner b)
            {
                float t=Vector3.Dot((a.P+b.P)*.5f-original.a,axis);
                Vector3 tip=original.a+axis*t;
                var points=new PolygonPatch.Corner[segments+1];points[0]=a;points[^1]=b;
                for(int i=1;i<segments;i++)
                {
                    float u=(float)i/segments;
                    Vector3 straight=Vector3.Lerp(a.P,b.P,u);
                    float angle=u*Mathf.PI*.5f;
                    Vector3 round=tip+(a.P-tip)*(1-Mathf.Sin(angle))+(b.P-tip)*(1-Mathf.Cos(angle));
                    points[i]=patch.New(Vector3.Lerp(straight,round,profile==Profile.Round?Mathf.Clamp01(tension):0));
                }
                return points;
            }
            var left=Curve(q[0],q[1]);var right=Curve(q[3],q[2]);
            var made=new List<Face>();
            for(int i=0;i<segments;i++)
                made.Add(patch.Add(new[]{left[i],left[i+1],right[i+1],right[i]},band,false));
            patch.Remove(band);
            Face Cap(PolygonPatch.Corner[] curve)=>
                current[new Edge(curve[0].id,curve[^1].id)].Select(x=>x.face).FirstOrDefault(f=>f!=band);
            var aCap=Cap(left);var bCap=Cap(right);
            Require(aCap!=null&&bCap!=null&&aCap!=bCap,"El bisel necesita dos tapas planas independientes.");
            Expand(aCap,left);Expand(bCap,right);
            patch.Finish();
            mesh.SetSelectedFaces(made);

            void Expand(Face cap,PolygonPatch.Corner[] curve)
            {
                var corners=patch.Boundary(cap).Select(patch.Old).ToList();
                var edge=new Edge(curve[0].id,curve[^1].id);
                int i=corners.FindIndex(c=> { int k=corners.IndexOf(c); return new Edge(corners[k].id,corners[(k+1)%corners.Count].id).Equals(edge); });
                Require(i>=0,"No se pudo coser el extremo del bisel.");
                var a=corners[i];var b=corners[(i+1)%corners.Count];
                var ordered=(a.id==curve[0].id?curve:curve.Reverse().ToArray()).Skip(1).Take(segments-1).ToArray();
                var n=PolygonPatch.Normal(corners.Select(c=>c.P).ToArray());
                Require(ordered.All(p=>Mathf.Abs(Vector3.Dot(p.P-a.P,n))<Epsilon*3),"La tapa del bisel no es plana.");
                var newCorners=ordered.Select((p,k)=>new PolygonPatch.Corner(
                    new Vertex(a.vertex){position=p.P,uv0=Vector2.Lerp(a.vertex.uv0,b.vertex.uv0,(k+1f)/segments)},p.id)).ToArray();
                if(profile==Profile.Linear||tension<=Epsilon||miter==Miter.Planar)
                {
                    corners.InsertRange(i+1,newCorners);
                    patch.Remove(cap);
                    patch.Add(corners,cap,true);
                }
                else
                    patch.Add(new[]{a}.Concat(newCorners).Append(b).ToArray(),cap,true);
            }
        }

        private sealed class SeparateVertices
        {
            internal Dictionary<Face,(Vector3 position,int group)[]> faces;
            internal readonly Dictionary<(Vector3Int from,Vector3Int to),HashSet<int>> neighbors=new();
            internal HashSet<Vector3Int> splitPositions;
        }

        private static Vector3Int PositionKey(Vector3 position)=>Vector3Int.RoundToInt(position/Epsilon);

        private static SeparateVertices RememberSeparateVertices(
            ProBuilderMesh mesh, Dictionary<int,int> topology)
        {
            var positions=mesh.positions;
            // Bevel rebuilds shared vertex groups by position for the entire mesh.
            // Coincident vertices on separate surfaces must keep their original topology.
            var separate=SharedVertex.GetSharedVerticesWithPositions(positions)
                .Where(group=>group.Select(i=>topology[i]).Distinct().Skip(1).Any())
                .SelectMany(group=>group).ToHashSet();
            var memory=new SeparateVertices
            {
                faces=mesh.faces.Where(f=>f.distinctIndexes.Any(separate.Contains)).ToDictionary(f=>f,
                    f=>f.distinctIndexes.Select(i=>(positions[i],separate.Contains(i)?topology[i]:-1)).ToArray()),
                splitPositions=separate.Select(i=>PositionKey(positions[i])).ToHashSet()
            };
            foreach(var face in memory.faces.Keys)
            foreach(var edge in face.edges)
            {
                RememberNeighbor(edge.a,edge.b);
                RememberNeighbor(edge.b,edge.a);
            }
            return memory;

            void RememberNeighbor(int from,int to)
            {
                if(!separate.Contains(from))return;
                var key=(PositionKey(positions[from]),PositionKey(positions[to]));
                if(!memory.neighbors.TryGetValue(key,out var groups))
                    memory.neighbors[key]=groups=new HashSet<int>();
                groups.Add(topology[from]);
            }
        }

        private static void RestoreSeparateVertices(ProBuilderMesh mesh,SeparateVertices before)
        {
            if(before.faces.Count==0)return;
            var originalGroup=new Dictionary<int,int>();
            var positions=mesh.positions;
            foreach(var face in mesh.faces)
            {
                if(!before.faces.TryGetValue(face,out var vertices))continue;
                var indexes=face.distinctIndexes;
                if(indexes.Count!=vertices.Length)continue;
                for(int i=0;i<indexes.Count;i++)
                    if(vertices[i].group>=0 && (positions[indexes[i]]-vertices[i].position).sqrMagnitude<1e-12f)
                        originalGroup[indexes[i]]=vertices[i].group;
            }

            // An end cap can be rebuilt by the bevel. One of its untouched
            // boundary edges can still identify which original seam it belongs to.
            var candidates=new Dictionary<int,HashSet<int>>();
            foreach(var face in mesh.faces)
            foreach(var edge in face.edges)
            {
                MatchNeighbor(edge.a,edge.b);
                MatchNeighbor(edge.b,edge.a);
            }
            foreach(var (index,groups) in candidates)
                if(groups.Count==1)originalGroup[index]=groups.First();

            var restored=new List<SharedVertex>();
            foreach(var joined in mesh.sharedVertices)
            {
                if(joined.Count>1 && before.splitPositions.Contains(PositionKey(positions[joined[0]])))
                    Require(joined.All(originalGroup.ContainsKey),
                        "No se pudo conservar una unión de superficies coincidentes en el bisel.");
                var groups=joined.Where(originalGroup.ContainsKey).GroupBy(i=>originalGroup[i]).ToArray();
                if(groups.Length<2)
                {
                    restored.Add(joined);
                    continue;
                }
                Require(groups.Sum(g=>g.Count())==joined.Count,
                    "El bisel toca una unión de superficies coincidentes. Selecciona una arista alejada de esa unión.");
                restored.AddRange(groups.Select(g=>new SharedVertex(g)));
            }
            mesh.sharedVertices=restored;

            void MatchNeighbor(int from,int to)
            {
                if(originalGroup.ContainsKey(from)||
                    !before.neighbors.TryGetValue((PositionKey(positions[from]),PositionKey(positions[to])),out var possible))
                    return;
                if(candidates.TryGetValue(from,out var matches))matches.IntersectWith(possible);
                else candidates.Add(from,new HashSet<int>(possible));
            }
        }
    }
}
