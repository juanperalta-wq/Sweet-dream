using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal sealed class FaceOpening
    {
        private const float AreaTolerance = 1e-7f;
        private readonly Draft draft;
        private readonly ProBuilderMesh mesh;
        private readonly PolygonPatch patch;
        private readonly Face front;
        private readonly int[] outline;
        private readonly Vector3 origin, normal, u, v;
        private readonly Vector3[] contour;
        private readonly Vertex[] vertices;

        internal FaceOpening(Draft draft)
        {
            this.draft=draft;
            mesh=draft.mesh;
            var selection=mesh.GetSelectedFaces();
            Require(selection.Length==1,"Selecciona una sola cara para abrir el hueco.");
            front=selection[0];
            patch=new PolygonPatch(mesh);
            outline=patch.Boundary(front);
            origin=mesh.positions[outline[0]];
            normal=PolygonPatch.Normal(outline.Select(i=>mesh.positions[i]).ToArray());
            u=(mesh.positions[outline[1]]-origin).normalized;
            v=Vector3.Cross(normal,u);
            Require(normal!=Vector3.zero&&u!=Vector3.zero&&front.distinctIndexes.All(i=>Mathf.Abs(Project(mesh.positions[i]).z)<Epsilon),
                "La cara que define el hueco debe ser plana.");
            contour=outline.Select(i=>Project(mesh.positions[i])).ToArray();
            Require(Convex(contour,1),"El contorno seleccionado debe ser convexo.");
            vertices=mesh.GetVertices();
        }

        private Vector3 Project(Vector3 point)
        {
            var delta=point-origin;
            return new Vector3(Vector3.Dot(delta,u),Vector3.Dot(delta,v),-Vector3.Dot(delta,normal));
        }
        private Vector3 World(Vector3 point)=>origin+u*point.x+v*point.y-normal*point.z;

        internal bool TryCut(Vector3? motion,float distance,bool requireOpening)
        {
            float travel=motion.HasValue?Vector3.Dot(motion.Value,-normal):distance;
            bool perpendicular=!motion.HasValue||(motion.Value+normal*travel).magnitude<=Mathf.Max(Epsilon,travel*.001f);
            if(travel<=Epsilon||!perpendicular)
            {
                Require(!requireOpening,"Empuja la cara hacia dentro, en dirección perpendicular a la pared.");
                return false;
            }

            var hits=new List<(Face face,float near,float far)>();
            // Only test the interior of the swept profile. A completed opening
            // can share its floor or ceiling with the edge of this new cut.
            float contactTolerance=Mathf.Min(Epsilon*2,
                Enumerable.Range(0,contour.Length).Min(i=>
                    Vector3.Distance(contour[i],contour[(i+1)%contour.Length]))*.01f);
            foreach(var face in mesh.faces)
            {
                if(face==front)continue;
                float near=float.PositiveInfinity,far=float.NegativeInfinity;
                for(int index=0;index<face.indexes.Count;index+=3)
                {
                    var triangle=new[]{Project(vertices[face.indexes[index]].position),
                        Project(vertices[face.indexes[index+1]].position),Project(vertices[face.indexes[index+2]].position)};
                    var overlap=ClipToOpening(triangle,contactTolerance);
                    if(Area(overlap)<AreaTolerance||overlap.Max(p=>p.z)<=Epsilon)continue;
                    near=Mathf.Min(near,overlap.Min(p=>p.z));
                    far=Mathf.Max(far,overlap.Max(p=>p.z));
                }
                if(float.IsFinite(near))hits.Add((face,near,far));
            }
            if(hits.Count==0)
            {
                Require(!requireOpening,"No hay una cara opuesta de esta malla detrás de la selección.");
                return false;
            }

            var hit=hits.OrderBy(h=>h.near).First();
            if(travel<hit.near-Epsilon)
            {
                Require(!requireOpening,$"Atraviesa {hit.near:0.###} m para abrir el hueco.");
                draft.notice=$"Faltan {hit.near-travel:0.###} m para atravesar la pared.";
                return false;
            }
            Require(hit.near>Epsilon&&hit.far-hit.near<Epsilon&&Vector3.Dot(Normal(mesh,hit.face),normal)<-.9999f,
                "La cara encuentra una superficie inclinada o una obstrucción antes de atravesar la pared.");
            Require(hits.Count(h=>h.near<=hit.near+Epsilon)==1,
                "El hueco alcanza varias caras traseras. Une primero esas caras coplanares.");
            CutBack(hit.face,hit.near);
            return true;
        }

        private void CutBack(Face back,float depth)
        {
            var backOutline=patch.Boundary(back);
            var rear=backOutline.Select(i=>Project(vertices[i].position)).ToArray();
            Require(rear.All(p=>Mathf.Abs(p.z-depth)<Epsilon)&&Convex(rear,-1),
                "La cara trasera debe ser plana y convexa.");
            Require(contour.All(p=>Enumerable.Range(0,rear.Length)
                    .All(i=>SignedDistance(rear[i],rear[(i+1)%rear.Length],p)<=Epsilon)),
                "La cara trasera no cubre todo el contorno del hueco.");
            var opening=contour.Select(p=>new Vector3(p.x,p.y,depth)).ToArray();
            var outside=new List<Vector3[]>();
            var remaining=rear;
            for(int i=0;i<contour.Length;i++)
            {
                Vector3 a=contour[i],b=contour[(i+1)%contour.Length];
                var piece=Clip(remaining,a,b,false);
                if(Area(piece)>AreaTolerance)outside.Add(piece);
                remaining=Clip(remaining,a,b,true);
            }
            Require(outside.Count>0,"El contorno consume toda la cara trasera. Deja espacio alrededor del hueco.");
            var nodes=new List<PolygonPatch.Corner>();
            foreach(int i in backOutline)nodes.Add(patch.Old(i));

            PolygonPatch.Corner Node(Vector3 p)
            {
                Vector3 point=World(new Vector3(p.x,p.y,depth));
                foreach(var node in nodes)
                    if((node.P-point).sqrMagnitude<Epsilon*Epsilon)return node;
                var created=patch.New(Sample(back,point));
                nodes.Add(created);
                return created;
            }

            foreach(var point in outside.SelectMany(p=>p).Concat(opening))Node(point);

            IEnumerable<PolygonPatch.Corner> Along(Vector3 start,Vector3 end)
            {
                var delta=end-start;
                return nodes.Select(node=>(node,t:Vector3.Dot(node.P-start,delta)/delta.sqrMagnitude))
                    .Where(x=>x.t>=-Epsilon&&x.t<=1+Epsilon&&
                        (x.node.P-(start+delta*x.t)).sqrMagnitude<Epsilon*Epsilon)
                    .OrderBy(x=>x.t).Select(x=>x.node);
            }

            var groups=Lookup(mesh);
            var rearEdgeSplits=new Dictionary<Edge,PolygonPatch.Corner[]>();
            for(int i=0;i<backOutline.Length;i++)
            {
                int a=backOutline[i],b=backOutline[(i+1)%backOutline.Length];
                var inside=Along(vertices[a].position,vertices[b].position).Skip(1).SkipLast(1).ToArray();
                if(inside.Length>0)rearEdgeSplits.Add(new Edge(groups[a],groups[b]),inside);
            }

            foreach(var face in mesh.faces.Where(f=>f!=back&&f!=front&&
                f.edges.Any(e=>rearEdgeSplits.ContainsKey(Common(e,groups)))))
            {
                var boundary=patch.Boundary(face);
                Require(boundary.Length==face.distinctIndexes.Count,
                    "Un borde del hueco toca una cara vecina con vértices interiores.");
                var replacement=new List<PolygonPatch.Corner>();
                for(int i=0;i<boundary.Length;i++)
                {
                    int a=boundary[i],b=boundary[(i+1)%boundary.Length];
                    replacement.Add(patch.Old(a));
                    if(!rearEdgeSplits.TryGetValue(new Edge(groups[a],groups[b]),out var splits))continue;
                    var start=vertices[a].position;
                    var direction=vertices[b].position-start;
                    foreach(var split in splits.OrderBy(s=>Vector3.Dot(s.P-start,direction)))
                    {
                        float t=Vector3.Dot(split.P-start,direction)/direction.sqrMagnitude;
                        replacement.Add(new PolygonPatch.Corner(Interpolate(vertices[a],vertices[b],vertices[a],t,0,split.P),split.id));
                    }
                }
                patch.Remove(face);
                patch.Add(replacement,face,true);
            }

            patch.Remove(front);patch.Remove(back);
            foreach(var piece in outside)
            {
                var ring=new List<PolygonPatch.Corner>();
                for(int i=0;i<piece.Length;i++)
                {
                    var a=World(piece[i]);var b=World(piece[(i+1)%piece.Length]);
                    ring.AddRange(Along(a,b).SkipLast(1));
                }
                patch.Add(ring,back,true);
            }

            var tunnel=new List<Face>();
            for(int i=0;i<outline.Length;i++)
            {
                int j=(i+1)%outline.Length;
                var rim=new[]{patch.Old(outline[i]),patch.Old(outline[j])};
                tunnel.Add(patch.Add(rim.Concat(Along(World(opening[j]),World(opening[i]))).ToArray(),front,false));
            }
            var local=vertices.Select((point,index)=>(point.position,index))
                .GroupBy(x=>x.position).ToDictionary(g=>g.Key,g=>draft.target.positions[g.First().index]);
            patch.Finish(channels=>
            {
                draft.exactLocalPositions=channels.Select(c=>local.TryGetValue(c.position,out var position)?
                    (Vector3?)position:null).ToArray();
                if(vertices[0].HasArrays(MeshArrays.Texture1))
                    draft.secondaryUV=channels.Select(c=>(Vector4)c.uv2).ToList();
            });
            var incidence=Incidence(mesh);
            var after=Lookup(mesh);
            Require(tunnel.All(face=>face.edges.All(e=>incidence[Common(e,after)].Count==2)),
                "El perímetro del hueco no se pudo coser a la pared. La malla quedó sin aplicar.");
            mesh.SetSelectedFaces(tunnel);
            draft.replaceCollider=true;
            draft.notice=$"Hueco pasante al cruzar {depth:0.###} m de pared.";
        }

        private Vertex Sample(Face face,Vector3 p)
        {
            for(int i=0;i<face.indexes.Count;i+=3)
            {
                var a=vertices[face.indexes[i]];var b=vertices[face.indexes[i+1]];var c=vertices[face.indexes[i+2]];
                var ab=b.position-a.position;var ac=c.position-a.position;var delta=p-a.position;
                var n=Vector3.Cross(ab,ac);
                if(n.sqrMagnitude<1e-14f)continue;
                float s=Vector3.Dot(Vector3.Cross(delta,ac),n)/n.sqrMagnitude;
                float t=Vector3.Dot(Vector3.Cross(ab,delta),n)/n.sqrMagnitude;
                if(s>=-Epsilon&&t>=-Epsilon&&s+t<=1+Epsilon)return Interpolate(a,b,c,s,t,p);
            }
            throw new InvalidOperationException("No se pudo conservar el mapeado de la cara trasera.");
        }

        private static Vertex Interpolate(Vertex a,Vertex b,Vertex c,float s,float t,Vector3 position)
        {
            var result=new Vertex(a){position=position};
            if(a.HasArrays(MeshArrays.Texture0))result.uv0=a.uv0+(b.uv0-a.uv0)*s+(c.uv0-a.uv0)*t;
            if(a.HasArrays(MeshArrays.Texture1))result.uv2=a.uv2+(b.uv2-a.uv2)*s+(c.uv2-a.uv2)*t;
            if(a.HasArrays(MeshArrays.Texture2))result.uv3=a.uv3+(b.uv3-a.uv3)*s+(c.uv3-a.uv3)*t;
            if(a.HasArrays(MeshArrays.Texture3))result.uv4=a.uv4+(b.uv4-a.uv4)*s+(c.uv4-a.uv4)*t;
            if(a.HasArrays(MeshArrays.Color))result.color=a.color+(b.color-a.color)*s+(c.color-a.color)*t;
            return result;
        }

        private Vector3[] ClipToOpening(Vector3[] polygon,float margin)
        {
            for(int i=0;i<contour.Length&&polygon.Length>=3;i++)
                polygon=Clip(polygon,contour[i],contour[(i+1)%contour.Length],true,margin);
            return polygon;
        }

        private static Vector3[] Clip(Vector3[] polygon,Vector3 start,Vector3 end,bool inside,float margin=0)
        {
            var result=new List<Vector3>();
            void Add(Vector3 p)
            {
                if(result.Count==0||(result[^1]-p).sqrMagnitude>1e-12f)result.Add(p);
            }
            for(int i=0;i<polygon.Length;i++)
            {
                Vector3 a=polygon[i],b=polygon[(i+1)%polygon.Length];
                float da=SignedDistance(start,end,a)-margin,db=SignedDistance(start,end,b)-margin;
                if(Mathf.Abs(da)<1e-6f)da=0;
                if(Mathf.Abs(db)<1e-6f)db=0;
                if(inside?da>=0:da<=0)Add(a);
                if(da*db<0)Add(Vector3.LerpUnclamped(a,b,da/(da-db)));
            }
            if(result.Count>1&&(result[0]-result[^1]).sqrMagnitude<=1e-12f)result.RemoveAt(result.Count-1);
            return result.ToArray();
        }

        private static float SignedDistance(Vector3 a,Vector3 b,Vector3 p)
        {
            var d=new Vector2(b.x-a.x,b.y-a.y);
            float length=d.magnitude;
            return length>Epsilon?(d.x*(p.y-a.y)-d.y*(p.x-a.x))/length:0;
        }

        private static bool Convex(Vector3[] polygon,int winding) =>
            Area(polygon)>AreaTolerance&&Enumerable.Range(0,polygon.Length).All(i=>
                polygon.All(p=>winding*SignedDistance(polygon[i],polygon[(i+1)%polygon.Length],p)>=-Epsilon));

        private static float Area(Vector3[] p)
        {
            double area=0;
            for(int i=1;i<p.Length-1;i++)
            {
                var a=p[i]-p[0];var b=p[i+1]-p[0];
                area+=(double)a.x*b.y-(double)b.x*a.y;
            }
            return (float)(System.Math.Abs(area)*.5);
        }
    }
}
