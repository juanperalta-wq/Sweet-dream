using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class DissolveUvAlignment
    {
        private const float ToleranceSquared=1e-8f;

        internal static int Align(ProBuilderMesh mesh,Face[] faces,Dictionary<int,int> topology,bool autoAlign)
        {
            var vertices=mesh.GetVertices();
            var corners=faces.SelectMany(face=>face.distinctIndexes.Select(index=>(face,index)))
                .GroupBy(corner=>topology[corner.index]).Select(group=>group.ToArray()).ToArray();
            if(corners.All(group=>group.All(c=>(vertices[c.index].uv0-vertices[group[0].index].uv0).sqrMagnitude<ToleranceSquared)))
                return 0;

            Require(autoAlign,"La arista es una costura UV. Activa Auto Align UV o unifica sus UV antes de disolverla.");
            var constraints=faces.ToDictionary(face=>face,_=>new List<(Face face,Vector2 offset)>());
            foreach(var group in corners)
            {
                var first=group[0];
                Vector2 uv=vertices[first.index].uv0;
                foreach(var corner in group.Skip(1))
                {
                    Vector2 offset=uv-vertices[corner.index].uv0;
                    constraints[first.face].Add((corner.face,offset));
                    constraints[corner.face].Add((first.face,-offset));
                }
            }

            // Anchor the largest face so the texture on the main surface stays fixed.
            var anchor=faces.OrderByDescending(face=>Area(mesh,face)).First();
            var offsets=new Dictionary<Face,Vector2>{{anchor,Vector2.zero}};
            var next=new Queue<Face>();
            next.Enqueue(anchor);
            while(next.Count>0)
            {
                var face=next.Dequeue();
                foreach(var (neighbor,delta) in constraints[face])
                {
                    Vector2 required=offsets[face]+delta;
                    if(offsets.TryGetValue(neighbor,out var known))
                        Require((known-required).sqrMagnitude<ToleranceSquared,
                            "Esta costura UV no se puede unificar con un desplazamiento. Revisa la escala u orientación en UV Editor.");
                    else
                    {
                        offsets.Add(neighbor,required);
                        next.Enqueue(neighbor);
                    }
                }
            }

            foreach(var face in faces)
                foreach(int index in face.distinctIndexes)
                    vertices[index].uv0+=offsets[face];

            // Give corresponding corners an identical value before ProBuilder
            // collapses duplicate indices. The constraint solver bounds the rounding.
            foreach(var group in corners)
            {
                var anchorCorner=group.FirstOrDefault(c=>c.face==anchor);
                int index=anchorCorner.face!=null?anchorCorner.index:group[0].index;
                Vector2 uv=vertices[index].uv0;
                foreach(var corner in group)
                    vertices[corner.index].uv0=uv;
            }
            mesh.SetVertices(vertices);
            return offsets.Values.Count(offset=>offset.sqrMagnitude>=ToleranceSquared);
        }

        private static float Area(ProBuilderMesh mesh,Face face)
        {
            var points=mesh.positions;
            float area=0;
            for(int i=0;i<face.indexes.Count;i+=3)
            {
                Vector3 a=points[face.indexes[i]],b=points[face.indexes[i+1]],c=points[face.indexes[i+2]];
                area+=Vector3.Cross(b-a,c-a).magnitude;
            }
            return area;
        }
    }
}
