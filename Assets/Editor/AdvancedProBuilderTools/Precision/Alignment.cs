using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class Alignment
    {
        internal enum Mode { Flatten, Straighten, EvenSpacing, MakePlanar, AlignToFace }
        [Flags] internal enum Axes { None=0, X=1, Y=2, Z=4 }
        internal enum Space { World, Local }
        internal enum Anchor { Minimum, Maximum, Center, FirstSelected, LastSelected, ExactCoordinate }

        internal static void Apply(Draft draft, Mode mode, Axes axes, Space space, Anchor anchor,
            Vector3 exact, Face reference = null, bool useSelectedEdges = false)
        {
            var mesh = draft.mesh;
            var groupFor = Lookup(mesh);
            var selected = mesh.selectedVertices.Select(i => groupFor[i]).Distinct().ToArray();
            Require(selected.Length >= 2, "Selecciona al menos dos vértices o elementos de una misma malla.");
            var groups = mesh.sharedVertices;
            var prior = mesh.positions.ToArray();
            var positions = (Vector3[])prior.Clone();
            var points = selected.ToDictionary(id => id, id => prior[groups[id][0]]);
            var local = draft.target.positions;
            var exactLocal = local.Select(p => (Vector3?)p).ToArray();

            switch (mode)
            {
                case Mode.Flatten:
                    Require(axes!=(Axes.X|Axes.Y|Axes.Z),"Elige uno o dos ejes. Usa Advanced Weld para fundir vértices en un punto.");
                    var inputs = selected.Select(id => space == Space.Local ? local[groups[id][0]] : draft.World(points[id])).ToArray();
                    Vector3 value = Coordinate(inputs, axes, anchor, exact);
                    for (int i = 0; i < selected.Length; i++)
                    {
                        Vector3 aligned = SetAxes(inputs[i], value, axes);
                        if(aligned.Equals(inputs[i]))continue;
                        Vector3 point = space == Space.Local ? draft.basis.MultiplyVector(aligned) : aligned - draft.origin;
                        Move(selected[i], point, space == Space.Local ? aligned : null);
                    }
                    break;
                case Mode.Straighten:
                case Mode.EvenSpacing:
                    var chain = Chain(mesh, groupFor, selected, useSelectedEdges);
                    var distances = new float[chain.Length];
                    for (int i = 1; i < chain.Length; i++)
                        distances[i] = distances[i - 1] + Vector3.Distance(points[chain[i - 1]], points[chain[i]]);
                    Vector3 start = points[chain[0]];
                    Vector3 end = points[chain[^1]];
                    Require(distances[^1] > Epsilon && Vector3.Distance(start, end) > Epsilon,
                        "Los extremos de la fila coinciden.");
                    for (int i = 1; i < chain.Length - 1; i++)
                    {
                        float t = mode == Mode.EvenSpacing ? i / (float)(chain.Length - 1) : distances[i] / distances[^1];
                        Move(chain[i], Vector3.Lerp(start, end, t), null);
                    }
                    break;
                default:
                    var plane = mode == Mode.MakePlanar ? FitPlane(points.Values.ToArray()) : FacePlane(draft, reference);
                    foreach (int id in selected)
                        Move(id, plane.ClosestPointOnPlane(points[id]), null);
                    break;
            }

            ValidateWinding(mesh, prior, positions);
            mesh.positions = positions;
            draft.exactLocalPositions = exactLocal;

            void Move(int id, Vector3 point, Vector3? localPoint)
            {
                Require(float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z),
                    "La coordenada está fuera del intervalo válido.");
                foreach (int i in groups[id])
                {
                    if (prior[i].Equals(point)) continue;
                    positions[i] = point;
                    exactLocal[i] = localPoint;
                }
            }
        }

        private static void ValidateWinding(ProBuilderMesh mesh, Vector3[] before, Vector3[] after)
        {
            foreach (var face in mesh.faces)
            for (int i = 0; i < face.indexes.Count; i += 3)
            {
                int a = face.indexes[i], b = face.indexes[i+1], c = face.indexes[i+2];
                if (before[a].Equals(after[a]) && before[b].Equals(after[b]) && before[c].Equals(after[c]))
                    continue;
                Vector3 original = Vector3.Cross(before[b]-before[a], before[c]-before[a]);
                Vector3 projected = Vector3.Cross(after[b]-after[a], after[c]-after[a]);
                Require(projected.sqrMagnitude > 1e-14f && Vector3.Dot(original, projected) > 0,
                    "La alineación aplastaría o invertiría una cara. Selecciona solo la fila que quieres corregir.");
            }
        }

        private static Plane FacePlane(Draft draft, Face reference)
        {
            int index = reference == null ? -1 : draft.target.faces.IndexOf(reference);
            Require(index >= 0, "Captura una cara de referencia de esta malla en Face Selection.");
            var face = draft.mesh.faces[index];
            var point = draft.mesh.positions[face.indexes[0]];
            var normal = Normal(draft.mesh, face);
            Require(normal != Vector3.zero &&
                face.distinctIndexes.All(i => Mathf.Abs(Vector3.Dot(draft.mesh.positions[i]-point,normal))<Epsilon),
                "La cara de referencia debe ser plana.");
            return new Plane(normal, point);
        }

        private static Plane FitPlane(Vector3[] points)
        {
            Require(points.Length >= 3, "Make Planar requiere tres o más vértices.");
            // Fix the orientation with three well-separated points, then center
            // the plane on the selection so the projection distributes the move.
            var a = points[0];
            var b = points.OrderByDescending(p => (p-a).sqrMagnitude).First();
            var edge = b-a;
            var normal = points.Select(p => Vector3.Cross(edge,p-a)).OrderByDescending(n => n.sqrMagnitude).First();
            Require(normal.sqrMagnitude > 1e-14f, "La selección ya es una línea o sus vértices coinciden.");
            return new Plane(normal, points.Aggregate(Vector3.zero,(sum,p)=>sum+p)/points.Length);
        }

        private static int[] Chain(ProBuilderMesh mesh, Dictionary<int,int> groupFor, int[] selected, bool useSelectedEdges)
        {
            Require(selected.Length >= 3, "Selecciona una fila de al menos tres vértices.");
            var links = selected.ToDictionary(id => id, _ => new List<int>());
            var edges = useSelectedEdges ? mesh.selectedEdges.AsEnumerable() : mesh.faces.SelectMany(f => f.edges);
            foreach (var edge in edges.Select(e=>Common(e,groupFor)).Distinct())
            {
                if (!links.TryGetValue(edge.a,out var a) || !links.TryGetValue(edge.b,out var b) || edge.a==edge.b)
                    continue;
                a.Add(edge.b); b.Add(edge.a);
            }
            var tips = selected.Where(id => links[id].Count==1).ToArray();
            Require(tips.Length==2 && links.Values.All(list=>list.Count==1 || list.Count==2),
                "Selecciona una fila abierta y continua, sin bifurcaciones ni bucles.");
            var ordered=new List<int>();
            int previous=-1,current=tips[0];
            while(current>=0 && ordered.Count<selected.Length)
            {
                ordered.Add(current);
                int next=links[current].Where(id=>id!=previous).DefaultIfEmpty(-1).First();
                previous=current;current=next;
            }
            Require(ordered.Count==selected.Length && current<0, "La selección contiene más de una fila.");
            return ordered.ToArray();
        }

        internal static (Transform transform, Vector3 from, Vector3 to)[] ObjectPositions(
            Axes axes, Space space, Anchor anchor, Vector3 exact)
        {
            var objects = Selection.GetTransforms(SelectionMode.TopLevel|SelectionMode.Editable|SelectionMode.ExcludePrefab);
            Require(objects.Length >= 2, "Selecciona al menos dos objetos para alinear sus pivotes.");
            var active = Selection.activeTransform;
            Vector3 origin = space==Space.Local && active ? active.position : Vector3.zero;
            Quaternion rotation = space==Space.Local && active ? active.rotation : Quaternion.identity;
            var inverse = Quaternion.Inverse(rotation);
            var inputs = objects.Select(obj=>inverse*(obj.position-origin)).ToArray();
            var value = Coordinate(inputs,axes,anchor,exact);
            return objects.Select((obj,i)=>(obj,obj.position,origin+rotation*SetAxes(inputs[i],value,axes))).ToArray();
        }

        internal static void ApplyObjects((Transform transform, Vector3 from, Vector3 to)[] moves)
        {
            Undo.RecordObjects(moves.Select(m=>(UnityEngine.Object)m.transform).ToArray(), "Flatten / Align");
            foreach(var move in moves)
            {
                move.transform.position=move.to;
                PrefabUtility.RecordPrefabInstancePropertyModifications(move.transform);
            }
        }

        private static Vector3 Coordinate(Vector3[] positions, Axes axes, Anchor anchor, Vector3 exact)
        {
            Require(axes!=Axes.None, "Elige al menos un eje para alinear.");
            Vector3 min=positions.Aggregate(Vector3.Min), max=positions.Aggregate(Vector3.Max);
            Vector3 value=anchor switch
            {
                Anchor.Minimum=>min,
                Anchor.Maximum=>max,
                Anchor.FirstSelected=>positions[0],
                Anchor.LastSelected=>positions[^1],
                Anchor.ExactCoordinate=>exact,
                _=>(min+max)*.5f
            };
            Require(float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z), "La coordenada debe ser finita.");
            return value;
        }

        private static Vector3 SetAxes(Vector3 point, Vector3 value, Axes axes)
        {
            if ((axes & Axes.X) != 0) point.x=value.x;
            if ((axes & Axes.Y) != 0) point.y=value.y;
            if ((axes & Axes.Z) != 0) point.z=value.z;
            return point;
        }
    }
}
