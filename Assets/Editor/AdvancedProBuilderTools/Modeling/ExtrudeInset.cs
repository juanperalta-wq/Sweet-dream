using System;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class ExtrudeInset
    {
        internal enum Direction { Group, LocalNormal, IndividualFaces, WorldAxis, LocalAxis }
        internal enum Axis { X,Y,Z }
        internal static Vector3 AxisVector(Axis a)=>a==Axis.X?Vector3.right:a==Axis.Y?Vector3.up:Vector3.forward;

        internal static void Extrude(Draft draft,Direction mode,Axis axis,float distance,int segments,bool edges,Vector3? drag=null)
        {
            var m=draft.mesh;
            Require(float.IsFinite(distance)&&Mathf.Abs(distance)>Epsilon&&segments>=1&&segments<=32,
                "Introduce una distancia distinta de cero y entre 1 y 32 segmentos.");
            Vector3? motion=drag;
            if(!motion.HasValue && (mode==Direction.WorldAxis||mode==Direction.LocalAxis))
            {
                Vector3 dir = AxisVector(axis);
                motion=(mode==Direction.LocalAxis?draft.basis.MultiplyVector(dir).normalized:dir)*distance;
            }
            if(edges)
            {
                var selected=SelectedEdges(m);
                Require(selected.Length>0,"Selecciona bordes abiertos.");
                for(int i=0;i<segments;i++)
                {
                    var lookup=Lookup(m);var incident=Incidence(m);
                    Require(selected.All(e=>incident.TryGetValue(Common(e,lookup),out var f)&&f.Count==1),
                        "La extrusión de aristas requiere bordes abiertos.");
                    // Use the face's directed edge so the new strips have consistent winding.
                    selected=selected.Select(e=>incident[Common(e,lookup)][0].edge).ToArray();
                    var before=m.positions.ToArray();
                    var cap=m.Extrude(selected,motion.HasValue?0:distance/segments,true,false);
                    Require(cap!=null&&cap.Length==selected.Length,"ProBuilder no pudo extender todos los bordes.");
                    if(motion.HasValue)
                    {
                        var pos=m.positions.ToArray();
                        for(int e=0;e<selected.Length;e++)
                        {
                            pos[cap[e].a]=before[selected[e].a]+motion.Value/segments;
                            pos[cap[e].b]=before[selected[e].b]+motion.Value/segments;
                        }
                        m.positions=pos;
                    }
                    selected=cap;
                    // Refresh geometric normals for an additional normal-driven segment.
                    m.ToMesh();m.Refresh(RefreshMask.Normals);
                }
                m.SetSelectedEdges(selected);
                return;
            }
            var faces=m.GetSelectedFaces().ToArray();
            Require(faces.Length>0,"Selecciona caras para extruir.");
            var method=mode==Direction.IndividualFaces?ExtrudeMethod.IndividualFaces:
                mode==Direction.LocalNormal?ExtrudeMethod.FaceNormal:ExtrudeMethod.VertexNormal;
            for(int i=0;i<segments;i++)
            {
                var old=m.positions.ToArray();
                var selected=faces.ToHashSet();
                var other=m.faces.Where(f=>!selected.Contains(f)).SelectMany(f=>
                    Enumerable.Range(0,f.indexes.Count/3).Select(t=>
                        (a:old[f.indexes[t*3]],b:old[f.indexes[t*3+1]],c:old[f.indexes[t*3+2]]))).ToArray();
                var sides=m.Extrude(faces,method,motion.HasValue?0:distance/segments);
                Require(sides!=null&&sides.Length>0,"La selección no tiene un contorno para extruir.");
                if(motion.HasValue)
                {
                    var lookup=Lookup(m);
                    var cap=faces.SelectMany(f=>f.distinctIndexes).Select(v=>lookup[v]).ToHashSet();
                    var pos=m.positions.ToArray();
                    foreach(var id in cap)
                        foreach(int v in m.sharedVertices[id])
                            pos[v]+=motion.Value/segments;
                    m.positions=pos;
                }
                var current=m.positions;
                foreach(var f in faces)
                {
                    foreach(int index in f.distinctIndexes)
                        CheckTravel(old[index],current[index],other);
                    for(int t=0;t<f.indexes.Count;t+=3)
                    {
                        int a=f.indexes[t],b=f.indexes[t+1],c=f.indexes[t+2];
                        CheckTravel((old[a]+old[b]+old[c])/3,(current[a]+current[b]+current[c])/3,other);
                    }
                }
                foreach(var f in sides)
                {
                    var points=f.distinctIndexes.Select(i=>current[i]).ToArray();
                    var middle=points.Aggregate(Vector3.zero,(a,b)=>a+b)/points.Length;
                    Require(!other.Any(t=>Inside(middle,t.a,t.b,t.c,true)),
                        "La extrusión superpondría una cara existente. Haz un inset o reduce la distancia.");
                }
            }
            m.SetSelectedFaces(faces);
        }

        private static void CheckTravel(Vector3 from,Vector3 to,(Vector3 a,Vector3 b,Vector3 c)[] triangles)
        {
            Vector3 motion=to-from;
            foreach(var (a,b,c) in triangles)
            {
                Vector3 normal=Vector3.Cross(b-a,c-a).normalized;
                float projection=Vector3.Dot(motion,normal);
                if(Mathf.Abs(projection)<=Epsilon)continue;
                float t=Vector3.Dot(a-from,normal)/projection;
                Require(t<=Epsilon||t>1+Epsilon||!Inside(from+motion*t,a,b,c,false),
                    "La extrusión alcanzaría otra cara. Reduce la distancia o usa Through Opening en una pared compatible.");
            }
        }

        private static bool Inside(Vector3 point,Vector3 a,Vector3 b,Vector3 c,bool strict)
        {
            Vector3 n=Vector3.Cross(b-a,c-a).normalized;
            if(n==Vector3.zero||Mathf.Abs(Vector3.Dot(point-a,n))>Epsilon)return false;
            float margin=strict?Epsilon:-Epsilon;
            return Vector3.Dot(Vector3.Cross(b-a,point-a),n)>=margin&&
                Vector3.Dot(Vector3.Cross(c-b,point-b),n)>=margin&&
                Vector3.Dot(Vector3.Cross(a-c,point-c),n)>=margin;
        }

        internal static void Inset(Draft draft,float amount,bool group,bool uniform)
        {
            Require(float.IsFinite(amount)&&amount>Epsilon,"Introduce un espesor de inset positivo.");
            var m=draft.mesh;
            var faces=m.GetSelectedFaces().ToArray();
            Require(faces.Length>0,"Selecciona caras para inset.");
            var regions=group ? new[]{faces} : faces.Select(f=>new[]{f}).ToArray();
            foreach(var region in regions)
            {
                var patch=new PolygonPatch(m);
                var edge=patch.Boundary(region);
                var points=edge.Select(i=>m.positions[i]).ToArray();
                var n=PolygonPatch.Normal(points);
                var indices=region.SelectMany(f=>f.distinctIndexes).Distinct().ToArray();
                Require(n!=Vector3.zero && indices.All(i=>Mathf.Abs(Vector3.Dot(m.positions[i]-points[0],n))<4*Epsilon),
                    "Inset Group necesita caras coplanares.");
                var center=points.Aggregate(Vector3.zero,(a,b)=>a+b)/points.Length;
                var target=new Vector3[points.Length];
                float smallest=float.MaxValue;
                Vector3[] inward=new Vector3[points.Length];
                for(int i=0;i<points.Length;i++)
                {
                    var d=points[(i+1)%points.Length]-points[i];
                    inward[i]=Vector3.Cross(n,d.normalized);
                    float radius=Vector3.Dot(center-points[i],inward[i]);
                    Require(radius>Epsilon&&points.All(p=>Vector3.Dot(p-points[i],inward[i])>=-Epsilon),
                        "Inset requiere un perímetro convexo sin agujeros.");
                    smallest=Mathf.Min(radius,smallest);
                }
                Require(amount<smallest-Epsilon,"El espesor consumiría la cara.");
                for(int i=0;i<points.Length;i++)
                {
                    var a=inward[(i+points.Length-1)%points.Length];
                    var b=inward[i];
                    float sum=1+Vector3.Dot(a,b);
                    Require(sum>.0001f,"Hay un ángulo demasiado estrecho.");
                    target[i]=uniform ? points[i]+(a+b)*(amount/sum) : Vector3.Lerp(points[i],center,amount/smallest);
                    Require(inward.Select((v,j)=>Vector3.Dot(target[i]-points[j],v)).All(d=>d>=-Epsilon),
                        "El inset excede el contorno disponible.");
                }
                var prior=Lookup(m);
                var changes=edge.Select((id,i)=>(id:prior[id],point:target[i])).ToDictionary(x=>x.id,x=>x.point);
                var newPositions=indices.ToDictionary(i=>i,i=>changes.TryGetValue(prior[i],out var p)
                    ? p : Vector3.Lerp(m.positions[i],center,amount/smallest));
                m.Extrude(region,group?ExtrudeMethod.VertexNormal:ExtrudeMethod.IndividualFaces,0);
                var after=Lookup(m);
                var pos=m.positions.ToArray();
                foreach(var item in newPositions)
                    foreach(int i in m.sharedVertices[after[item.Key]]) pos[i]=item.Value;
                m.positions=pos;
                Require(region.All(f=>Vector3.Dot(Normal(m,f),n)>.99f),"El inset invertiría una cara.");
            }
            m.SetSelectedFaces(faces);
        }
    }
}
