using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using Solid = SweetDream.LevelDesign.FactoryPlan.Solid;

namespace SweetDream.LevelDesign
{
    // Coordinate compression divides intersecting prisms only where an edge, sill or lintel exists.
    internal sealed class FactoryCells
    {
        private readonly List<Solid> modules;
        private readonly float[][] edges;
        private readonly int[,,] owner;
        private readonly int[] size;

        internal FactoryCells(IEnumerable<Solid> solids, IEnumerable<Solid> cuts, bool shared)
        {
            modules = solids.ToList();
            var slots = cuts.ToArray();
            var all = modules.Concat(slots).ToArray();
            edges = Enumerable.Range(0,3).Select(axis => all.SelectMany(s => new[] { s.min[axis],s.max[axis] })
                .Select(FactoryPlan.Snap).Distinct().OrderBy(v=>v).ToArray()).ToArray();
            size = edges.Select(e=>Mathf.Max(0,e.Length-1)).ToArray();
            owner = new int[size[0],size[1],size[2]];
            var pairs = new Dictionary<(int,int),int>();
            int count = modules.Count;
            foreach (int id in Enumerable.Range(0,count))
            {
                foreach (var c in CellsIn(modules[id]))
                {
                    int prior=owner[c.x,c.y,c.z];
                    if (prior==0)
                        owner[c.x,c.y,c.z]=id+1;
                    else if (shared && prior<=count)
                    {
                        var a=modules[prior-1];
                        var b=modules[id];
                        if (a.room<0 || b.room<0 || a.room==b.room || a.direction<0 || a.direction!=b.direction)
                            continue;
                        var key=(prior,id+1);
                        if (!pairs.TryGetValue(key,out int join))
                        {
                            modules.Add(new Solid(a.min,a.max,FactoryPlan.Shared,
                                $"Tabique {a.room+1:00}–{b.room+1:00}","Walls",a.direction));
                            join=modules.Count;
                            pairs.Add(key,join);
                        }
                        owner[c.x,c.y,c.z]=join;
                    }
                }
            }
            foreach (var cut in slots)
                foreach (var c in CellsIn(cut))
                    owner[c.x,c.y,c.z]=0;
        }

        private IEnumerable<Vector3Int> CellsIn(Solid s)
        {
            int Start(int axis,Vector3 p) => Array.BinarySearch(edges[axis],FactoryPlan.Snap(p[axis]));
            int x1=Start(0,s.max), y1=Start(1,s.max), z1=Start(2,s.max);
            for (int x=Start(0,s.min);x<x1;x++)
            for (int y=Start(1,s.min);y<y1;y++)
            for (int z=Start(2,s.min);z<z1;z++)
                yield return new(x,y,z);
        }

        private int Interval(int axis,float value)
        {
            int i=Array.BinarySearch(edges[axis],FactoryPlan.Snap(value));
            return i>=0 ? i : ~i-1;
        }

        private int Owner(Vector3Int cell) =>
            cell.x<0 || cell.y<0 || cell.z<0 || cell.x>=size[0] || cell.y>=size[1] || cell.z>=size[2]
                ? 0 : owner[cell.x,cell.y,cell.z];

        internal bool ColumnIsClear(Vector3 p,float height)
        {
            int x=Interval(0,p.x),z=Interval(2,p.z);
            for (int y=0;y<size[1] && edges[1][y]<height;y++)
                if (edges[1][y+1]>.001f && Owner(new(x,y,z))!=0)
                    return false;
            return true;
        }

        internal IEnumerable<(Rect rect,Solid solid)> AreasAt(float elevation)
        {
            int iy=Interval(1,elevation);
            for (int x=0;x<size[0];x++)
            for (int z=0;z<size[2];z++)
            {
                int id=Owner(new(x,iy,z));
                if (id>0)
                    yield return (Rect.MinMaxRect(edges[0][x],edges[2][z],edges[0][x+1],edges[2][z+1]),modules[id-1]);
            }
        }

        private sealed class MeshData
        {
            public readonly List<Vector3> positions = new();
            public readonly List<Face> faces = new();
            public readonly List<Vector4> uv = new();
            public readonly List<Bounds> boxes = new();
        }

        internal IEnumerable<GameObject> Make(Func<Solid,Transform> parent,Func<Solid,Material> material,bool colliders)
        {
            var data=modules.Select(_=>new MeshData()).ToArray();
            MakeFaces(data);
            if (colliders)
                MakeBoxes(data);
            for (int i=0;i<modules.Count;i++)
            {
                var module=modules[i];
                var m=data[i];
                if (m.positions.Count==0 && m.boxes.Count==0)
                    continue;
                var bounds=new Bounds(
                    m.positions.Count>0 ? m.positions[0] : m.boxes[0].center,Vector3.zero);
                foreach (var point in m.positions)
                    bounds.Encapsulate(point);
                foreach (var box in m.boxes)
                    bounds.Encapsulate(box);
                Vector3 pivot=bounds.center;
                pivot.y=bounds.min.y;
                GameObject go;
                if (m.positions.Count>0)
                {
                    var mesh=ProBuilderMesh.Create(m.positions.Select(p=>p-pivot),m.faces);
                    mesh.SetUVs(0,m.uv);
                    mesh.ToMesh();
                    mesh.Refresh();
                    if (mesh.TryGetComponent(out MeshRenderer renderer))
                        renderer.sharedMaterial=material(module);
                    go=mesh.gameObject;
                }
                else
                    go=new GameObject();
                go.name=module.name;
                go.transform.SetParent(parent(module),false);
                go.transform.localPosition=pivot;
                GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
                foreach (var box in m.boxes)
                {
                    var collider=go.AddComponent<BoxCollider>();
                    collider.center=box.center-pivot;
                    collider.size=box.size;
                }
                yield return go;
            }
        }

        private void MakeFaces(MeshData[] data)
        {
            for (int axis=0;axis<3;axis++)
            {
                int u=(axis+1)%3,v=(axis+2)%3;
                for (int sign=-1;sign<=1;sign+=2)
                for (int slice=0;slice<size[axis];slice++)
                {
                    var mask=new int[size[u],size[v]];
                    var c=new Vector3Int();
                    c[axis]=slice;
                    for (int i=0;i<size[u];i++)
                    for (int j=0;j<size[v];j++)
                    {
                        c[u]=i;c[v]=j;
                        int id=Owner(c);
                        var next=c;
                        next[axis]+=sign;
                        if (id>0 && Owner(next)==0)
                            mask[i,j]=id;
                    }

                    for (int i=0;i<size[u];i++)
                    for (int j=0;j<size[v];j++)
                    {
                        int id=mask[i,j];
                        if (id==0)
                            continue;
                        int endU=i+1,endV=j+1;
                        while(endU<size[u] && mask[endU,j]==id)
                            endU++;
                        bool RowMatches(int row)
                        {
                            for(int k=i;k<endU;k++)
                                if(mask[k,row]!=id)
                                    return false;
                            return true;
                        }
                        while(endV<size[v] && RowMatches(endV))
                            endV++;
                        for(int x=i;x<endU;x++)
                        for(int z=j;z<endV;z++)
                            mask[x,z]=0;

                        var a=new Vector3();a[axis]=edges[axis][slice+(sign>0?1:0)];
                        a[u]=edges[u][i];a[v]=edges[v][j];
                        var b=a;b[u]=edges[u][endU];
                        var d=a;d[v]=edges[v][endV];
                        var e=b;e[v]=d[v];
                        var mesh=data[id-1];
                        int n=mesh.positions.Count;
                        Vector3[] corners={a,b,e,d};
                        foreach (var p in corners)
                        {
                            mesh.positions.Add(p);
                            // Planar UVs preserve one texture repeat per metre across adjacent modules.
                            int horizontal=axis==0 ? 2 : 0;
                            int vertical=axis==1 ? 2 : 1;
                            float handedness=axis==2 ? sign : -sign;
                            mesh.uv.Add(new Vector4(p[horizontal]*handedness,p[vertical],0,0));
                        }
                        var face=new Face(sign>0 ? new[]{n,n+1,n+2,n,n+2,n+3} :
                            new[]{n,n+2,n+1,n,n+3,n+2}) { manualUV=true };
                        mesh.faces.Add(face);
                    }
                }
            }
        }

        private void MakeBoxes(MeshData[] data)
        {
            var remaining=(int[,,])owner.Clone();
            for (int x=0;x<size[0];x++)
            for (int y=0;y<size[1];y++)
            for (int z=0;z<size[2];z++)
            {
                int id=remaining[x,y,z];
                if (id==0)
                    continue;
                int x1=x+1,y1=y+1,z1=z+1;
                while (x1<size[0] && remaining[x1,y,z]==id)
                    x1++;
                bool Matches(int y0,int z0,int endY,int endZ)
                {
                    for (int i=x;i<x1;i++)
                    for (int j=y0;j<endY;j++)
                    for (int k=z0;k<endZ;k++)
                        if (remaining[i,j,k]!=id)
                            return false;
                    return true;
                }
                while (z1<size[2] && Matches(y,z1,y1,z1+1))
                    z1++;
                while (y1<size[1] && Matches(y1,z,y1+1,z1))
                    y1++;
                for(int i=x;i<x1;i++)
                for(int j=y;j<y1;j++)
                for(int k=z;k<z1;k++)
                    remaining[i,j,k]=0;
                var box=new Bounds();
                box.SetMinMax(new(edges[0][x],edges[1][y],edges[2][z]),new(edges[0][x1],edges[1][y1],edges[2][z1]));
                data[id-1].boxes.Add(box);
            }
        }
    }
}
