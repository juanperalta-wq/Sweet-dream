using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class DissolveBridge
    {
        internal static void Dissolve(Draft draft,bool vertices,bool autoAlignUV=false)
        {
            var mesh=draft.mesh;
            var selected=SelectedEdges(mesh);
            Require(selected.Length>0,"Selecciona aristas internas.");
            var lookup=Lookup(mesh);var incident=Incidence(mesh);
            var selectedKeys=selected.Select(e=>Common(e,lookup)).ToHashSet();
            Require(selectedKeys.All(k=>incident.TryGetValue(k,out var sides)&&sides.Count==2),
                "Remove requiere aristas internas compartidas por dos caras.");
            var candidates=selected.SelectMany(e=>new[]{mesh.positions[e.a],mesh.positions[e.b]}).ToArray();
            var localPositions=mesh.positions.Select((position,index)=>(position,index))
                .GroupBy(v=>v.position).ToDictionary(g=>g.Key,g=>draft.target.positions[g.First().index]);
            var graph=new Dictionary<Face,List<Face>>();
            foreach(var key in selectedKeys)
            {
                Face a=incident[key][0].face,b=incident[key][1].face;
                if(!graph.ContainsKey(a))graph[a]=new();
                if(!graph.ContainsKey(b))graph[b]=new();
                graph[a].Add(b);graph[b].Add(a);
            }
            var sets=new List<Face[]>();var visited=new HashSet<Face>();
            foreach(var root in graph.Keys)
            {
                if(!visited.Add(root))continue;
                var pending=new Queue<Face>();pending.Enqueue(root);
                var component=new List<Face>();
                while(pending.Count>0)
                {
                    var f=pending.Dequeue();component.Add(f);
                    foreach(var g in graph[f])if(visited.Add(g))pending.Enqueue(g);
                }
                sets.Add(component.ToArray());
            }
            int adjusted=0;
            foreach(var set in sets)
            {
                var patch=new PolygonPatch(mesh);patch.Boundary(set);
                var normal=Normal(mesh,set[0]);var p=mesh.positions[set[0].indexes[0]];
                Require(set.All(f=>f.submeshIndex==set[0].submeshIndex&&f.smoothingGroup==set[0].smoothingGroup&&
                    Vector3.Dot(normal,Normal(mesh,f))>.999f&&f.distinctIndexes.All(i=>Mathf.Abs(Vector3.Dot(mesh.positions[i]-p,normal))<Epsilon)),
                    "Remove requiere caras coplanares con el mismo material y suavizado.");
                adjusted+=DissolveUvAlignment.Align(mesh,set,Lookup(mesh),autoAlignUV);
                MergeElements.Merge(mesh,set);
            }
            if(vertices)
                RemoveCollinear(mesh,candidates);
            draft.exactLocalPositions=mesh.positions.Select(p=>(Vector3?)localPositions[p]).ToArray();
            if(adjusted>0)draft.notice=$"Alineación automática de UV en {adjusted} {(adjusted==1?"cara":"caras")}.";
            mesh.SetSelectedEdges(System.Array.Empty<Edge>());
        }

        private static void RemoveCollinear(ProBuilderMesh mesh,Vector3[] candidates)
        {
            var patch=new PolygonPatch(mesh);
            var source=mesh.GetVertices();var lookup=Lookup(mesh);
            var pieces=mesh.faces.Select(f=>(face:f,loop:patch.Boundary(f))).ToArray();
            var possible=pieces.SelectMany(s=>s.loop).Where(i=>candidates.Any(p=>(p-source[i].position).sqrMagnitude<Epsilon*Epsilon))
                .Select(i=>lookup[i]).Distinct().ToArray();
            var removals=new HashSet<int>();
            foreach(int id in possible)
            {
                bool valid=true;
                foreach(var piece in pieces)
                {
                    int[] loop=piece.loop;
                    int i=System.Array.FindIndex(loop,v=>lookup[v]==id);
                    if(i<0)continue;
                    var a=source[loop[(i+loop.Length-1)%loop.Length]];
                    var b=source[loop[i]];
                    var c=source[loop[(i+1)%loop.Length]];
                    var dir=c.position-a.position;
                    if(dir.sqrMagnitude<Epsilon*Epsilon){valid=false;break;}
                    float t=Vector3.Dot(b.position-a.position,dir)/dir.sqrMagnitude;
                    if(loop.Length<=3||t<=0||t>=1||Vector3.Distance(b.position,Vector3.Lerp(a.position,c.position,t))>Epsilon||
                        Vector2.Distance(b.uv0,Vector2.Lerp(a.uv0,c.uv0,t))>Epsilon) {valid=false;break;}
                }
                if(valid)removals.Add(id);
            }
            foreach(var piece in pieces)
            {
                if(!piece.loop.Any(i=>removals.Contains(lookup[i])))continue;
                var loop=piece.loop.Where(i=>!removals.Contains(lookup[i])).Select(patch.Old).ToArray();
                Require(loop.Length>=3,"La línea dejaría una cara con menos de tres vértices.");
                patch.Remove(piece.face);
                patch.Add(loop,piece.face,true);
            }
            patch.Finish();
        }

        internal static void Bridge(Draft draft,int segments,int twist,float taper,bool reverse)
        {
            var mesh=draft.mesh;
            Require(segments>=1&&segments<=32&&float.IsFinite(taper)&&taper>.05f&&taper<=4,
                "Bridge requiere 1–32 segmentos y un Taper mayor que 0.05.");
            var lookup=Lookup(mesh);
            var all=Incidence(mesh);
            var selected=SelectedEdges(mesh).Select(e=>Common(e,lookup)).ToArray();
            Require(selected.Length>=2 && selected.All(e=>all.TryGetValue(e,out var f)&&f.Count==1),
                "Selecciona dos bordes compatibles y abiertos.");
            var edges=selected.Select(e=>all[e][0]).ToList();
            var chains=new List<(int[] ids,bool closed,Face style)>();
            while(edges.Count>0)
            {
                var start=edges.FindIndex(e=>!edges.Any(other=>lookup[other.edge.b]==lookup[e.edge.a]));
                if(start<0)start=0;
                var first=edges[start];var list=new List<int>{first.edge.a};
                var next=first;bool closed=false;
                while(true)
                {
                    edges.Remove(next);
                    int end=lookup[next.edge.b];
                    if(end==lookup[first.edge.a]){closed=true;break;}
                    list.Add(next.edge.b);
                    int index=edges.FindIndex(e=>lookup[e.edge.a]==end);
                    if(index<0)break;
                    next=edges[index];
                }
                chains.Add((list.ToArray(),closed,first.face));
            }
            Require(chains.Count==2&&chains[0].closed==chains[1].closed&&chains[0].ids.Length==chains[1].ids.Length,
                "Bridge requiere dos cadenas o dos bucles con el mismo número de vértices.");
            if(reverse)chains.Reverse();
            var a=chains[0];var b=chains[1];
            var bIds=b.ids.Reverse().ToArray();
            int count=bIds.Length;
            Require(a.closed||twist==0,"Twist requiere dos bucles cerrados.");
            Require(!a.ids.Select(i=>lookup[i]).Intersect(bIds.Select(i=>lookup[i])).Any(),
                "Los bordes del puente deben quedar separados.");
            if(a.closed)
            {
                int best=Enumerable.Range(0,count).OrderBy(shift=>Enumerable.Range(0,count)
                    .Sum(i=>(mesh.positions[a.ids[i]]-mesh.positions[bIds[(i+shift)%count]]).sqrMagnitude)).First();
                bIds=Enumerable.Range(0,count).Select(i=>bIds[((i+best+twist)%count+count)%count]).ToArray();
            }
            var patch=new PolygonPatch(mesh);
            var startLoop=a.ids.Select(patch.Old).ToArray();
            var endLoop=bIds.Select(patch.Old).ToArray();
            var from=startLoop;
            var c0=startLoop.Aggregate(Vector3.zero,(sum,p)=>sum+p.P)/count;
            var c1=endLoop.Aggregate(Vector3.zero,(sum,p)=>sum+p.P)/count;
            for(int row=1;row<=segments;row++)
            {
                float t=(float)row/segments;
                float scale=Mathf.Lerp(1,taper,Mathf.Sin(t*Mathf.PI));
                var center=Vector3.Lerp(c0,c1,t);
                var to=row==segments?endLoop:Enumerable.Range(0,count).Select(i=>patch.New(
                    center+(Vector3.Lerp(startLoop[i].P,endLoop[i].P,t)-center)*scale)).ToArray();
                for(int i=0;i<(a.closed?count:count-1);i++)
                {
                    int j=(i+1)%count;
                    var corners=new[]{from[j],from[i],to[i],to[j]};
                    var n0=Vector3.Cross(corners[1].P-corners[0].P,corners[2].P-corners[0].P);
                    var n1=Vector3.Cross(corners[2].P-corners[0].P,corners[3].P-corners[0].P);
                    Require(n0.sqrMagnitude>1e-14f&&n1.sqrMagnitude>1e-14f&&Vector3.Dot(n0,n1)>0,
                        "El puente se pliega. Ajusta Twist, Taper o la selección.");
                    if(Vector3.Dot(n0.normalized,n1.normalized)>.99999f)
                        patch.Add(corners,a.style,false);
                    else
                    {
                        patch.Add(new[]{corners[0],corners[1],corners[2]},a.style,false);
                        patch.Add(new[]{corners[0],corners[2],corners[3]},a.style,false);
                    }
                }
                from=to;
            }
            patch.Finish();
            mesh.SetSelectedEdges(System.Array.Empty<Edge>());
        }
    }
}
