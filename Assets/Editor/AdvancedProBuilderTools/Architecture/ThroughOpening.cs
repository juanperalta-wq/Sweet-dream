using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class ThroughOpening
    {
        internal static void Cut(Draft draft,float width,float height,float sill,float horizontal,float travel)
        {
            var mesh=draft.mesh;
            Require(mesh.faces.Count==6&&mesh.GetSelectedFaces().Length==1&&mesh.faces.All(f=>f.edges.Count==4),
                "Through Opening requiere un bloque rectangular de seis caras. Selecciona su cara frontal.");
            var front=mesh.GetSelectedFaces()[0];var normal=Normal(mesh,front);
            Require(Mathf.Abs(Vector3.Dot(normal,Vector3.up))<.001f,"Selecciona la cara vertical de una pared.");
            Vector3 right=Vector3.Cross(Vector3.up,normal).normalized,up=Vector3.Cross(normal,right);
            Vector3 Local(Vector3 p)=>new(Vector3.Dot(p,right),Vector3.Dot(p,up),Vector3.Dot(p,normal));
            Vector3 World(Vector3 p)=>right*p.x+up*p.y+normal*p.z;
            var points=mesh.positions.Select(Local).ToArray();
            var lo=points.Aggregate(Vector3.Min);var hi=points.Aggregate(Vector3.Max);
            Require(points.All(p=>Enumerable.Range(0,3).All(i=>Mathf.Abs(p[i]-lo[i])<Epsilon||Mathf.Abs(p[i]-hi[i])<Epsilon)),
                "La pared no es un prisma rectangular vertical.");
            float depth=hi.z-lo.z;
            Require(float.IsFinite(width+height+sill+horizontal+travel)&&travel>=depth-Epsilon,
                $"La extrusión debe atravesar todo el espesor de la pared ({depth:0.###} m).");
            float x=(lo.x+hi.x-width)*.5f+horizontal,y=lo.y+sill;
            Require(width>Epsilon&&height>Epsilon&&sill>=0&&x>lo.x+Epsilon&&x+width<hi.x-Epsilon&&y+height<hi.y-Epsilon,
                "El hueco debe caber dentro de la pared y dejar los laterales y el dintel.");
            float[][] axes={new[]{lo.x,x,x+width,hi.x},new[]{lo.y,y,y+height,hi.y}.Distinct().ToArray(),new[]{lo.z,hi.z}};
            int[] count=axes.Select(a=>a.Length-1).ToArray();
            var patch=new PolygonPatch(mesh);
            var verts=mesh.GetVertices();
            var faceByDirection=new Dictionary<(int,int),Face>();
            foreach(var face in mesh.faces)
            {
                var n=Local(Normal(mesh,face));
                int dir=Enumerable.Range(0,3).OrderByDescending(i=>Mathf.Abs(n[i])).First();
                Require(Mathf.Abs(n[dir])>.999f&&faceByDirection.TryAdd((dir,n[dir]>0?1:-1),face),
                    "Las seis caras deben corresponder a lados distintos del bloque.");
                patch.Remove(face);
            }
            var group=new Dictionary<Vector3,PolygonPatch.Corner>();
            bool Solid(Vector3Int p)
            {
                for(int i=0;i<3;i++)if(p[i]<0||p[i]>=count[i])return false;
                float cy=(axes[1][p.y]+axes[1][p.y+1])*.5f;
                return p.x!=1||cy<=y||cy>=y+height;
            }
            var selected=new List<Face>();
            for(int i=0;i<count[0];i++)
            for(int j=0;j<count[1];j++)
            {
                var cell=new Vector3Int(i,j,0);
                if(!Solid(cell))continue;
                for(int dir=0;dir<3;dir++)
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var neighbor=cell;neighbor[dir]+=sign;
                    if(Solid(neighbor))continue;
                    bool outside=neighbor[dir]<0||neighbor[dir]>=count[dir];
                    Face style=outside?faceByDirection[(dir,sign)]:front;
                    int u=(dir+1)%3,v=(dir+2)%3;
                    var a=new Vector3();
                    a[dir]=axes[dir][cell[dir]+(sign>0?1:0)];
                    a[u]=axes[u][cell[u]];a[v]=axes[v][cell[v]];
                    var b=a;b[u]=axes[u][cell[u]+1];
                    var d=a;d[v]=axes[v][cell[v]+1];
                    var c=b;c[v]=d[v];
                    var contour=(sign>0?new[]{a,b,c,d}:new[]{a,d,c,b}).Select(k=>
                    {
                        Vector3 p=World(k);
                        if(!group.TryGetValue(k,out var corner))
                            group[k]=corner=patch.New(p);
                        return new PolygonPatch.Corner(outside?UV(style,p):new Vertex{position=p},corner.id);
                    }).ToArray();
                    var piece=patch.Add(contour,style,outside);
                    if(!outside)selected.Add(piece);
                }
            }
            patch.Finish();
            draft.replaceCollider=true;
            mesh.SetSelectedFaces(selected);

            Vertex UV(Face face,Vector3 pos)
            {
                var ids=face.indexes;
                var a=verts[ids[0]];var b=verts[ids[1]];var c=verts[ids[2]];
                var u=b.position-a.position;var v=c.position-a.position;var n=Vector3.Cross(u,v);
                float s=Vector3.Dot(Vector3.Cross(pos-a.position,v),n)/n.sqrMagnitude;
                float t=Vector3.Dot(Vector3.Cross(u,pos-a.position),n)/n.sqrMagnitude;
                return new Vertex(a){position=pos,uv0=a.uv0+(b.uv0-a.uv0)*s+(c.uv0-a.uv0)*t};
            }
        }
    }
}
