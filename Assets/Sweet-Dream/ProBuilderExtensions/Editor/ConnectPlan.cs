using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;

namespace SweetDream.ProBuilderExtensions
{
    [Serializable]
    internal sealed class ConnectSettings
    {
        public int segments = 1;
        public float pinch, slide;
        public bool exactDistance, exactSeparation, snap, reverse;
        public float distance = .5f, separation = .5f;
    }

    internal sealed class ConnectPlan
    {
        private const float MinimumGap = .0001f;
        private readonly ProBuilderMesh mesh;
        private readonly List<Vertex> vertices;
        private readonly List<Face> faces = new();
        private readonly List<List<int>> groups;
        private readonly List<int> shared = new();
        private readonly Dictionary<Edge, Rail> rails = new();
        private readonly Dictionary<Edge, Edge> newEdges = new();
        private readonly List<FaceWork> work = new();
        private readonly List<Vector3> origins = new();
        private readonly List<(Vector3 from, Vector3 to)> guides = new();
        internal ProBuilderMesh Mesh => mesh;
        internal IReadOnlyList<(Vector3 from, Vector3 to)> Guides => guides;
        internal IReadOnlyList<Vector3> Origins => origins;

        private sealed class Rail
        {
            public Edge directed;
            public float[] offsets;
            public int[] groups;
        }

        private sealed class FaceWork
        {
            public Face face;
            public Edge[] rails;
        }

        private readonly struct Cut
        {
            public readonly Vector3 from, to, normal;
            public Cut(Vector3 from, Vector3 to, Vector3 surfaceNormal)
            {
                this.from = from;
                this.to = to;
                normal = Vector3.Cross(surfaceNormal, to - from).normalized;
            }
            public float Side(Vector3 point) => Vector3.Dot(normal, point - from);
        }

        private sealed class Sample
        {
            public Vertex value;
            public int original = -1;
            public int group = -1;
            public Vector3 Point => value.position;
        }

        internal ConnectPlan(ProBuilderMesh mesh, ConnectSettings settings)
        {
            this.mesh = mesh;
            vertices = mesh.GetVertices().ToList();
            groups = mesh.sharedVertices.Select(g => g.ToList()).ToList();
            shared.AddRange(Enumerable.Repeat(-1, vertices.Count));
            for (int i = 0; i < groups.Count; i++)
                foreach (int index in groups[i])
                    shared[index] = i;
            for (int i = 0; i < shared.Count; i++)
                if (shared[i] == -1)
                {
                    shared[i] = groups.Count;
                    groups.Add(new List<int> { i });
                }

            var selected = mesh.selectedEdges.Select(Common).Distinct().ToArray();
            if (selected.Length < 2)
                Fail("Selecciona al menos dos aristas que bordeen una cara.");
            var selection = new HashSet<Edge>(selected);
            var usage = selected.ToDictionary(e => e, _ => 0);
            foreach (var face in mesh.faces)
            {
                var edges = face.edges.Where(e => selection.Contains(Common(e))).ToArray();
                if (edges.Length > 2)
                    Fail("Una cara tiene más de dos aristas seleccionadas. Divide la selección en tiras de dos.");
                foreach (var edge in edges)
                    usage[Common(edge)]++;
                work.Add(new FaceWork { face = face, rails = edges });
            }
            if (usage.Values.Any(n => n == 0 || n > 2) || selected.Any(e => e.a == e.b))
                Fail("La selección contiene aristas degeneradas, no manifold o sin cara.");

            Orient(selected, settings.reverse);
            foreach (var rail in rails.Values)
                SetOffsets(rail, settings);
            foreach (var entry in work)
            {
                if (entry.rails.Length == 0)
                    faces.Add(new Face(entry.face));
                else
                    BuildFace(entry);
            }
        }

        private void Orient(Edge[] selected, bool reverse)
        {
            var links = selected.ToDictionary(e => e, _ => new List<(Edge edge, bool opposite)>());
            foreach (var entry in work.Where(w => w.rails.Length == 2))
            {
                var ab = entry.rails[0];
                var cd = entry.rails[1];
                var a = Common(ab);
                var b = Common(cd);
                if (a.Equals(b))
                    Fail("Una cara contiene una arista seleccionada repetida.");
                bool opposite = (shared[ab.a] == a.a) == (shared[cd.a] == b.a);
                links[a].Add((b, opposite));
                links[b].Add((a, opposite));
            }
            if (links.Values.Any(x => x.Count == 0))
                Fail("Hay aristas seleccionadas aisladas. Cada una debe compartir una cara con otra arista seleccionada.");

            var directions = new Dictionary<Edge, bool>();
            foreach (var start in selected.Reverse())
            {
                if (directions.ContainsKey(start))
                    continue;
                Vector3 a = World(groups[start.a][0]), b = World(groups[start.b][0]);
                int axis = Dominant(b - a);
                directions[start] = (b[axis] < a[axis]) ^ reverse;
                var queue = new Queue<Edge>();
                queue.Enqueue(start);
                while (queue.Count > 0)
                {
                    var edge = queue.Dequeue();
                    bool flip = directions[edge];
                    rails.Add(edge, new Rail { directed = flip ? new Edge(edge.b, edge.a) : edge });
                    foreach (var (other, opposite) in links[edge])
                    {
                        bool next = flip ^ opposite;
                        if (directions.TryGetValue(other, out bool prior))
                        {
                            if (prior != next)
                                Fail("La tira no permite orientar todos los cortes de forma coherente.");
                        }
                        else
                        {
                            directions.Add(other, next);
                            queue.Enqueue(other);
                        }
                    }
                }
            }
        }

        private void SetOffsets(Rail rail, ConnectSettings settings)
        {
            Vector3 start = World(groups[rail.directed.a][0]);
            Vector3 delta = World(groups[rail.directed.b][0]) - start;
            float length = delta.magnitude;
            if (!float.IsFinite(length) || length < MinimumGap)
                Fail("Hay una arista demasiado corta para cortar.");

            int count = settings.segments;
            if (count < 1 || count > 32)
                Fail("Segments debe estar entre 1 y 32.");
            float margin = Mathf.Max(MinimumGap, length * .00002f) / length;
            float natural = 1f / (count + 1);
            float maxStep = (1 - 4 * margin) / Mathf.Max(count - 1, 1);
            float pitch = Mathf.Lerp(natural, settings.pinch >= 0 ? natural * .05f : maxStep, Mathf.Abs(settings.pinch));
            if (count > 1 && settings.exactSeparation)
                pitch = settings.separation / length;

            float span = pitch * (count - 1);
            float center = (1 - span) / 2;
            float first = settings.exactDistance ? settings.distance / length :
                center + Mathf.Max(center - 2 * margin, 0) * settings.slide;
            rail.offsets = new float[count];
            rail.groups = new int[count];
            float previous = 0;
            int axis = Dominant(delta);
            float step = EditorSnapSettings.move[axis];
            for (int i = 0; i < count; i++)
            {
                float t = first + pitch * i;
                if (settings.snap && !settings.exactDistance && !(count > 1 && settings.exactSeparation) && step > 0)
                {
                    float coordinate = start[axis] + t * delta[axis];
                    t = (Mathf.Round(coordinate / step) * step - start[axis]) / delta[axis];
                }
                if (!float.IsFinite(t) || t - previous <= margin || 1 - t <= margin)
                    Fail("Los cortes coinciden, quedan en un extremo o no caben. Ajusta las distancias, el desplazamiento o Snap.");
                rail.offsets[i] = previous = t;
                rail.groups[i] = NewGroup();
            }
            origins.Add(mesh.transform.InverseTransformPoint(start));
        }

        private void BuildFace(FaceWork entry)
        {
            var face = entry.face;
            var pool = new List<Sample>();
            var source = face.distinctIndexes.ToDictionary(i => i, i => new Sample { value = vertices[i], original = i, group = shared[i] });
            Sample[] Samples(Edge edge)
            {
                var rail = rails[Common(edge)];
                if (shared[edge.a] != rail.directed.a)
                    edge = new Edge(edge.b, edge.a);
                var samples = rail.offsets.Select((u, i) => new Sample
                    {
                        value = Interpolate(vertices[edge.a], vertices[edge.b], u),
                        group = rail.groups[i]
                    }).ToArray();
                pool.AddRange(samples);
                return samples;
            }
            var first = Samples(entry.rails[0]);
            if (entry.rails.Length == 1)
            {
                SplitBoundary(face, source, entry.rails[0], first);
                return;
            }

            var second = Samples(entry.rails[1]);
            var ids = face.indexes;
            Vector3 basePoint = source[ids[0]].Point;
            float extent = source.Values.Max(v => (v.Point - basePoint).magnitude);
            float tolerance = Mathf.Max(extent * .000002f, .0000001f);
            Vector3 normal = Vector3.zero;
            for (int i = 0; i < ids.Count; i += 3)
                normal += Vector3.Cross(source[ids[i+1]].Point-source[ids[i]].Point, source[ids[i+2]].Point-source[ids[i]].Point);
            normal.Normalize();
            if (normal == Vector3.zero || source.Values.Any(s => Mathf.Abs(Vector3.Dot(normal, s.Point - basePoint)) > 4 * tolerance))
                Fail("Una cara que cruza el corte no es plana. Divide esa cara antes de conectar.");
            var cuts = first.Select((a, i) => new Cut(a.Point, second[i].Point, normal)).ToArray();
            CheckChords(entry, cuts, tolerance);

            if (TryQuad(entry, source, first, second, normal, tolerance))
            {
                foreach (var cut in cuts)
                    guides.Add((cut.from, cut.to));
                return;
            }

            var bands = Enumerable.Range(0, cuts.Length + 1).Select(_ => new List<Sample>()).ToArray();
            var before = cuts.Select(c => Mathf.Sign(c.Side(FirstEnd(entry.rails[0])))).ToArray();
            for (int i = 0; i < ids.Count; i += 3)
            {
                var remaining = new List<Sample> { source[ids[i]], source[ids[i+1]], source[ids[i+2]] };
                for (int j = 0; j < cuts.Length && remaining.Count >= 3; j++)
                {
                    var cut = cuts[j];
                    Sample Crossing(Sample a, Sample b, float t)
                    {
                        if (t <= 0) return a;
                        if (t >= 1) return b;
                        var p = Vector3.LerpUnclamped(a.Point, b.Point, t);
                        foreach (var existing in pool)
                            if ((existing.Point - p).sqrMagnitude <= tolerance * tolerance)
                                return existing;
                        var sample = new Sample { value = Interpolate(a.value,b.value,t), group = NewGroup() };
                        pool.Add(sample);
                        return sample;
                    }

                    AddFan(Clip(remaining, cut, before[j], tolerance, Crossing), bands[j], tolerance);
                    remaining = Clip(remaining, cut, -before[j], tolerance, Crossing);
                }
                AddFan(remaining, bands[^1], tolerance);
            }

            var originals = new HashSet<Sample>();
            var cutGroups = first.Concat(second).Select(s => s.group).ToHashSet();
            for (int i = 0; i < bands.Length; i++)
            {
                // An empty band indicates a tangency, a crossed cut or an invalid source face.
                if (bands[i].Count == 0)
                    Fail("Un corte genera una franja vacía.");
                CheckBand(bands[i], tolerance);
                var next = AddFace(face, bands[i], originals);
                foreach (var edge in next.edges)
                {
                    Vector3 a = vertices[edge.a].position, b = vertices[edge.b].position;
                    if (cuts.Any(c => OnCut(c, a, tolerance) && OnCut(c, b, tolerance)))
                        newEdges[Common(edge)] = edge;
                }
            }
            if (cutGroups.Any(id => groups[id].Count == 0))
                Fail("Un extremo del corte no pudo incorporarse a la cara.");
            foreach (var cut in cuts)
                guides.Add((cut.from,cut.to));
        }

        private Vector3 FirstEnd(Edge edge)
        {
            var rail = rails[Common(edge)];
            return vertices[shared[edge.a] == rail.directed.a ? edge.a : edge.b].position;
        }

        private void CheckChords(FaceWork entry, Cut[] cuts, float tolerance)
        {
            foreach (var cut in cuts)
            {
                if ((cut.to-cut.from).magnitude <= tolerance)
                    Fail("Dos extremos del corte coinciden.");
                foreach (var edge in entry.face.edges)
                {
                    if (entry.rails.Contains(edge))
                        continue;
                    float a = cut.Side(vertices[edge.a].position), b = cut.Side(vertices[edge.b].position);
                    if (Mathf.Abs(a) <= tolerance || Mathf.Abs(b) <= tolerance || Mathf.Sign(a) != Mathf.Sign(b))
                        Fail("El corte atraviesa otro borde o vértice de la cara. Ajusta la posición o divide la cara.");
                }
            }
            for (int i = 0; i < cuts.Length; i++)
            for (int j = i + 1; j < cuts.Length; j++)
                if (cuts[i].Side(cuts[j].from) * cuts[i].Side(cuts[j].to) <= 0)
                    Fail("Los cortes se cruzan dentro de una cara.");
        }

        // Affine quads can remain quads. Keep the source triangulation as constraints on
        // complex faces or faces with a non-affine UV/vertex-color mapping.
        private bool TryQuad(FaceWork entry, Dictionary<int,Sample> source, Sample[] first, Sample[] second,
            Vector3 normal, float tolerance)
        {
            var a = entry.rails[0];
            var b = entry.rails[1];
            if (source.Count != 4 || entry.face.edges.Count != 4 || a.a == b.a || a.a == b.b || a.b == b.a || a.b == b.b)
                return false;
            Sample[] Side(Edge edge, Sample[] samples)
            {
                bool forward = shared[edge.a] == rails[Common(edge)].directed.a;
                return new[] { source[forward ? edge.a : edge.b] }.Concat(samples)
                    .Append(source[forward ? edge.b : edge.a]).ToArray();
            }
            var left = Side(a, first);
            var right = Side(b, second);
            var q0 = left[0]; var q1 = right[0]; var q2 = right[^1]; var q3 = left[^1];
            var corners = new[] {q0.Point,q1.Point,q2.Point,q3.Point};
            float winding = 0;
            for (int i = 0; i < corners.Length; i++)
            {
                Vector3 from = corners[(i+1)%4]-corners[i], to = corners[(i+2)%4]-corners[(i+1)%4];
                float turn = Vector3.Dot(normal,Vector3.Cross(from,to));
                if (Mathf.Abs(turn) <= tolerance*tolerance || i > 0 && Mathf.Sign(turn) != winding)
                    return false;
                winding = Mathf.Sign(turn);
            }
            Vector3 u = q1.Point - q0.Point, v = q2.Point - q0.Point;
            Vector3 n = Vector3.Cross(u, v);
            float nn = n.sqrMagnitude;
            if (nn <= tolerance * tolerance)
                return false;
            Vector3 p = q3.Point - q0.Point;
            float x = Vector3.Dot(Vector3.Cross(p,v),n)/nn;
            float y = Vector3.Dot(Vector3.Cross(u,p),n)/nn;
            if (!Affine(q0.value,q1.value,q2.value,q3.value,x,y))
                return false;
            var originals = new HashSet<Sample>();
            bool flip = Vector3.Dot(n, normal) < 0;
            for (int i = 0; i <= first.Length; i++)
            {
                var quad = new List<Sample> { left[i],right[i],right[i+1],left[i],right[i+1],left[i+1] };
                if (flip)
                {
                    (quad[1],quad[2]) = (quad[2],quad[1]);
                    (quad[4],quad[5]) = (quad[5],quad[4]);
                }
                CheckBand(quad, tolerance);
                var face = AddFace(entry.face, quad, originals);
                if (i < first.Length)
                {
                    int groupA = left[i+1].group, groupB = right[i+1].group;
                    var edge = face.edges.First(e => Common(e).Equals(Key(groupA,groupB)));
                    newEdges[Common(edge)] = edge;
                }
            }
            return true;
        }

        private static bool Affine(Vertex a, Vertex b, Vertex c, Vertex d, float x, float y)
        {
            bool Match(Vector4 first, Vector4 second, Vector4 third, Vector4 fourth) =>
                (first + (second-first)*x + (third-first)*y - fourth).sqrMagnitude < .00000001f;
            return (!a.HasArrays(MeshArrays.Texture0) || Match(a.uv0,b.uv0,c.uv0,d.uv0)) &&
                (!a.HasArrays(MeshArrays.Texture1) || Match(a.uv2,b.uv2,c.uv2,d.uv2)) &&
                (!a.HasArrays(MeshArrays.Texture2) || Match(a.uv3,b.uv3,c.uv3,d.uv3)) &&
                (!a.HasArrays(MeshArrays.Texture3) || Match(a.uv4,b.uv4,c.uv4,d.uv4)) &&
                (!a.HasArrays(MeshArrays.Color) || Match(a.color,b.color,c.color,d.color));
        }

        private void SplitBoundary(Face face, Dictionary<int,Sample> source, Edge edge, Sample[] samples)
        {
            var result = new List<Sample>();
            var ids = face.indexes;
            var rail = rails[Common(edge)];
            for (int i = 0; i < ids.Count; i += 3)
            {
                int[] ids3 = { ids[i], ids[i+1], ids[i+2] };
                int side = -1;
                for (int j = 0; j < 3; j++)
                    if (new Edge(ids3[j],ids3[(j+1)%3]).Equals(edge))
                        side = j;
                if (side < 0)
                {
                    result.AddRange(ids3.Select(index => source[index]));
                    continue;
                }
                int a = ids3[side], b = ids3[(side+1)%3], apex = ids3[(side+2)%3];
                IEnumerable<Sample> chain = shared[a] == rail.directed.a ? samples : samples.Reverse();
                var previous = source[a];
                foreach (var next in chain.Append(source[b]))
                {
                    result.Add(previous); result.Add(next); result.Add(source[apex]);
                    previous = next;
                }
            }
            AddFace(face,result,new HashSet<Sample>());
        }

        private static bool OnCut(Cut cut, Vector3 p, float tol)
        {
            Vector3 d = cut.to - cut.from;
            float t = Vector3.Dot(p - cut.from, d)/d.sqrMagnitude;
            return Mathf.Abs(cut.Side(p)) <= tol && t >= -.00001f && t <= 1.00001f;
        }

        private static List<Sample> Clip(List<Sample> input, Cut cut, float sign, float tolerance,
            Func<Sample,Sample,float,Sample> cross)
        {
            var result = new List<Sample>();
            for (int i = 0; i < input.Count; i++)
            {
                var a = input[i]; var b = input[(i+1)%input.Count];
                float da = cut.Side(a.Point)*sign, db = cut.Side(b.Point)*sign;
                if (Mathf.Abs(da) <= tolerance) da = 0;
                if (Mathf.Abs(db) <= tolerance) db = 0;
                if (da >= 0)
                    result.Add(a);
                if (da*db < 0)
                    result.Add(cross(a,b,da/(da-db)));
            }
            return result;
        }

        private static void AddFan(IList<Sample> polygon, List<Sample> output, float tolerance)
        {
            for (int i = 1; i < polygon.Count-1; i++)
            {
                if (Vector3.Cross(polygon[i].Point-polygon[0].Point,polygon[i+1].Point-polygon[0].Point).magnitude
                    <= tolerance * tolerance)
                    continue;
                output.Add(polygon[0]); output.Add(polygon[i]); output.Add(polygon[i+1]);
            }
        }

        private void CheckBand(List<Sample> band, float tolerance)
        {
            var triangles = new HashSet<(int,int,int)>();
            for (int i = 0; i < band.Count; i += 3)
            {
                var a = band[i]; var b = band[i+1]; var c = band[i+2];
                if (Vector3.Cross(b.Point-a.Point, c.Point-a.Point).magnitude <= tolerance * tolerance)
                    Fail("Un corte generaría un triángulo degenerado.");
                var sorted = new[] { a.group,b.group,c.group };
                Array.Sort(sorted);
                if (!triangles.Add((sorted[0],sorted[1],sorted[2])))
                    Fail("Un corte generaría triángulos duplicados.");
            }
        }

        private Face AddFace(Face original, List<Sample> tris, HashSet<Sample> originals)
        {
            var indexes = new Dictionary<Sample,int>();
            foreach (var sample in tris)
            {
                if (indexes.ContainsKey(sample))
                    continue;
                if (sample.original >= 0 && originals.Add(sample))
                    indexes.Add(sample,sample.original);
                else
                {
                    indexes.Add(sample,vertices.Count);
                    groups[sample.group].Add(vertices.Count);
                    shared.Add(sample.group);
                    vertices.Add(sample.value);
                }
            }
            var face = new Face(original) { manualUV = true };
            face.SetIndexes(tris.Select(s => indexes[s]));
            faces.Add(face);
            return face;
        }

        internal void Commit()
        {
            var filter = mesh.GetComponent<MeshFilter>();
            var renderer = mesh.GetComponent<MeshRenderer>();
            var materials = renderer.sharedMaterials;
            int[] submeshes = faces.Select(f => f.submeshIndex).ToArray();
            mesh.SetVertices(vertices);
            mesh.sharedVertices = groups.Where(g => g.Count > 0).Select(g => new SharedVertex(g)).ToArray();
            mesh.faces = faces;
            mesh.ToMesh();
            var compiled = filter.sharedMesh;
            if (!renderer.sharedMaterials.SequenceEqual(materials))
            {
                // ToMesh can remove empty material slots. Restore the original palette and IDs.
                renderer.sharedMaterials = materials;
                compiled.subMeshCount = materials.Length;
                for (int i = 0; i < faces.Count; i++)
                    faces[i].submeshIndex = submeshes[i];
                for (int i = 0; i < materials.Length; i++)
                    compiled.SetTriangles(faces.Where(f => f.submeshIndex == i).SelectMany(f => f.indexes).ToArray(), i, false);
            }
            if (vertices[0].HasArrays(MeshArrays.Texture0)) compiled.uv = vertices.Select(v => v.uv0).ToArray();
            if (vertices[0].HasArrays(MeshArrays.Texture1)) compiled.uv2 = vertices.Select(v => v.uv2).ToArray();
            if (vertices[0].HasArrays(MeshArrays.Texture2)) compiled.SetUVs(2, vertices.Select(v => v.uv3).ToList());
            if (vertices[0].HasArrays(MeshArrays.Texture3)) compiled.SetUVs(3, vertices.Select(v => v.uv4).ToList());
            mesh.Refresh(RefreshMask.All & ~RefreshMask.UV);
            mesh.SetSelectedEdges(newEdges.Values);
        }

        private static Vertex Interpolate(Vertex a, Vertex b, float t)
        {
            var v = new Vertex(a) { position = Vector3.LerpUnclamped(a.position,b.position,t) };
            if (a.HasArrays(MeshArrays.Color)) v.color = Color.LerpUnclamped(a.color,b.color,t);
            if (a.HasArrays(MeshArrays.Texture0)) v.uv0 = Vector2.LerpUnclamped(a.uv0,b.uv0,t);
            if (a.HasArrays(MeshArrays.Texture1)) v.uv2 = Vector2.LerpUnclamped(a.uv2,b.uv2,t);
            if (a.HasArrays(MeshArrays.Texture2)) v.uv3 = Vector4.LerpUnclamped(a.uv3,b.uv3,t);
            if (a.HasArrays(MeshArrays.Texture3)) v.uv4 = Vector4.LerpUnclamped(a.uv4,b.uv4,t);
            return v;
        }

        private int NewGroup()
        {
            groups.Add(new List<int>());
            return groups.Count - 1;
        }

        private Edge Common(Edge edge) => Key(shared[edge.a], shared[edge.b]);
        private static Edge Key(int a, int b) => a < b ? new Edge(a,b) : new Edge(b,a);
        private Vector3 World(int i) => mesh.transform.TransformPoint(vertices[i].position);
        private static int Dominant(Vector3 d)
        {
            var a = new Vector3(Mathf.Abs(d.x),Mathf.Abs(d.y),Mathf.Abs(d.z));
            return a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
        }

        private void Fail(string message) => throw new InvalidOperationException($"{mesh.name}   {message}");
    }
}
