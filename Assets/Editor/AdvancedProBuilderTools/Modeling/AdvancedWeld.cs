using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using static SweetDream.AdvancedProBuilder.MeshEdit;

namespace SweetDream.AdvancedProBuilder
{
    internal static class AdvancedWeld
    {
        internal enum Mode { TargetWeld, WeldToFirst, WeldToLast, WeldToCenter, WeldByDistance }

        internal static void Apply(Draft draft, Mode mode, float threshold, int[] picked = null)
        {
            var mesh = draft.mesh;
            var lookup = Lookup(mesh);
            var selected = (picked ?? mesh.selectedVertices.ToArray()).Select(i => lookup[i]).Distinct().ToArray();
            Require(selected.Length >= 2, "Selecciona dos o más vértices distintos de la misma malla.");
            if (mode == Mode.TargetWeld)
                Require(selected.Length == 2, "Target Weld requiere un vértice de origen y otro de destino.");

            var shared = mesh.sharedVertices;
            var vertices = mesh.GetVertices();
            Vector3 Position(int group) => vertices[shared[group][0]].position;
            var sets = mode == Mode.WeldByDistance
                ? FindNearby(selected, Position, threshold)
                : new[] { selected };
            Require(sets.Length > 0, "Ningún vértice seleccionado está dentro de Weld Threshold.");

            var groupMap = Enumerable.Range(0, shared.Count).ToArray();
            var nextPositions = vertices.Select(v => v.position).ToArray();
            var fixedLocal = draft.target.positions.Select(p => (Vector3?)p).ToArray();
            var finalGroups = new HashSet<int>();
            var sources = new HashSet<int>();
            foreach (var set in sets)
            {
                int anchor = mode == Mode.TargetWeld || mode == Mode.WeldToLast ? set[^1] : set[0];
                bool average=mode == Mode.WeldToCenter || mode == Mode.WeldByDistance;
                Vector3 position = average
                    ? set.Aggregate(Vector3.zero, (sum, i) => sum + Position(i)) / set.Length
                    : Position(anchor);
                Vector3? fixedPosition=average ? (Vector3?)null : draft.target.positions[shared[anchor][0]];
                foreach (int id in set)
                {
                    groupMap[id] = anchor;
                    if (id != anchor) sources.Add(id);
                    foreach (int index in shared[id])
                    {
                        nextPositions[index] = position;
                        fixedLocal[index]=fixedPosition;
                    }
                }
                finalGroups.Add(anchor);
            }

            var faces = new List<Face>();
            var keptVertices = new HashSet<int>();
            foreach (var face in mesh.faces)
            {
                if (!face.distinctIndexes.Any(i => sources.Contains(lookup[i]) ||
                    nextPositions[i] != vertices[i].position))
                {
                    faces.Add(face);
                    keptVertices.UnionWith(face.distinctIndexes);
                    continue;
                }

                // Preserve per-face UVs. If the same face has both endpoints,
                // keep its destination corner and its original attributes.
                var corners = new Dictionary<int, int>();
                foreach (int i in face.distinctIndexes)
                {
                    int id = groupMap[lookup[i]];
                    if (!corners.ContainsKey(id) || lookup[i] == id)
                        corners[id] = i;
                }
                var result = new List<int>(face.indexes.Count);
                for (int i = 0; i < face.indexes.Count; i += 3)
                {
                    int a = face.indexes[i], b = face.indexes[i + 1], c = face.indexes[i + 2];
                    int x = groupMap[lookup[a]], y = groupMap[lookup[b]], z = groupMap[lookup[c]];
                    if (x == y || y == z || x == z)
                        continue;

                    Vector3 oldNormal = Vector3.Cross(vertices[b].position - vertices[a].position,
                        vertices[c].position - vertices[a].position);
                    Vector3 newNormal = Vector3.Cross(nextPositions[b] - nextPositions[a],
                        nextPositions[c] - nextPositions[a]);
                    Require(newNormal.sqrMagnitude > 1e-14f && Vector3.Dot(oldNormal, newNormal) > 0,
                        "La soldadura aplastaría o invertiría una cara. Elige otro destino.");
                    result.Add(corners[x]);
                    result.Add(corners[y]);
                    result.Add(corners[z]);
                }
                if (result.Count == 0)
                    continue;
                face.SetIndexes(result);
                faces.Add(face);
                keptVertices.UnionWith(result);
            }
            var remapped = keptVertices.OrderBy(i => i).ToArray();
            Require(faces.Count > 0 && finalGroups.All(id => remapped.Any(i => groupMap[lookup[i]] == id)),
                "La soldadura eliminaría la superficie alrededor del destino.");

            // Compact just the indices made redundant by this edit and carry all
            // surviving vertex channels forward with their original face corner.
            var indexMap = new int[vertices.Length];
            var newVertices = new Vertex[remapped.Length];
            var newGroups = new Dictionary<int, List<int>>();
            for (int i = 0; i < remapped.Length; i++)
            {
                int original = remapped[i];
                indexMap[original] = i;
                newVertices[i] = new Vertex(vertices[original]) { position = nextPositions[original] };
                int id = groupMap[lookup[original]];
                if (!newGroups.TryGetValue(id, out var group))
                    newGroups[id] = group = new List<int>();
                group.Add(i);
            }
            foreach (var face in faces)
                face.SetIndexes(face.indexes.Select(i => indexMap[i]).ToArray());

            mesh.SetVertices(newVertices);
            mesh.faces = faces;
            mesh.sharedVertices = newGroups.Values.Select(g => new SharedVertex(g)).ToArray();
            draft.exactLocalPositions=remapped.Select(i=>fixedLocal[i]).ToArray();
            if(vertices[0].HasArrays(MeshArrays.Texture1))
                draft.secondaryUV=newVertices.Select(v=>(Vector4)v.uv2).ToList();
            mesh.ClearSelection();
            mesh.SetSelectedVertices(finalGroups.Select(g => newGroups[g][0]));
        }

        private static int[][] FindNearby(int[] selected, Func<int, Vector3> position, float threshold)
        {
            Require(float.IsFinite(threshold) && threshold >= Epsilon, "Introduce un Weld Threshold positivo en metros.");
            var parents = Enumerable.Range(0, selected.Length).ToArray();
            var cells = new Dictionary<Vector3Int, List<int>>();
            int Find(int i)
            {
                while (parents[i] != i)
                {
                    parents[i] = parents[parents[i]];
                    i = parents[i];
                }
                return i;
            }

            float radiusSquared = threshold * threshold;
            for (int i = 0; i < selected.Length; i++)
            {
                var p = position(selected[i]);
                var cell = Vector3Int.FloorToInt(p / threshold);
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                for (int z = -1; z <= 1; z++)
                {
                    if (!cells.TryGetValue(cell + new Vector3Int(x, y, z), out var nearby))
                        continue;
                    foreach (int j in nearby)
                        if ((p - position(selected[j])).sqrMagnitude <= radiusSquared)
                            parents[Find(i)] = Find(j);
                }
                if (!cells.TryGetValue(cell, out var members))
                    cells[cell] = members = new List<int>();
                members.Add(i);
            }
            return Enumerable.Range(0, selected.Length).GroupBy(Find)
                .Where(g => g.Count() > 1).Select(g => g.Select(i => selected[i]).ToArray()).ToArray();
        }
    }
}
