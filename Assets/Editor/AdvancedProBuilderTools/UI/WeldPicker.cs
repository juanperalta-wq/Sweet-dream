using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;
using HandleUtility = UnityEditor.HandleUtility;

namespace SweetDream.AdvancedProBuilder
{
    internal sealed class WeldPicker
    {
        private int source = -1, target = -1, pressed = -1, hover = -1, control;
        private ProBuilderMesh mesh;
        internal bool Enabled { get; private set; }
        internal bool HasSource => source >= 0;
        internal bool HasTarget => target >= 0;

        internal void Start()
        {
            Stop();
            Enabled = true;
        }

        internal void Stop()
        {
            if (control != 0 && GUIUtility.hotControl == control)
                GUIUtility.hotControl = 0;
            control = 0;
            pressed = hover = source = target = -1;
            mesh = null;
            Enabled = false;
        }

        internal int[] Pair(ProBuilderMesh expected) =>
            mesh == expected && source >= 0 && target >= 0 && source < mesh.vertexCount && target < mesh.vertexCount
                ? new[] { source, target } : null;

        internal bool Draw(SceneView view, ProBuilderMesh selected)
        {
            if (!Enabled || (Event.current.alt && control == 0))
                return false;

            if (mesh != selected)
            {
                mesh = selected;
                source = target = hover = -1;
            }
            var e = Event.current;
            int id = GUIUtility.GetControlID("SweetDream.TargetWeld".GetHashCode(), FocusType.Passive);
            if (e.type == EventType.Layout)
                HandleUtility.AddDefaultControl(id);

            switch (e.type)
            {
                case EventType.MouseMove:
                    hover = Pick(view.camera, selected, e.mousePosition);
                    view.Repaint();
                    break;
                case EventType.MouseDown when e.button == 0 && GUIUtility.hotControl == 0:
                    pressed = Pick(view.camera, selected, e.mousePosition);
                    if (pressed >= 0)
                    {
                        GUIUtility.hotControl = control = id;
                        e.Use();
                    }
                    break;
                case EventType.MouseDrag when control != 0 && GUIUtility.hotControl == control:
                    hover = Pick(view.camera, selected, e.mousePosition);
                    e.Use();
                    view.Repaint();
                    break;
                case EventType.MouseUp when e.button == 0 && control != 0 && GUIUtility.hotControl == control:
                    int end = Pick(view.camera, selected, e.mousePosition);
                    GUIUtility.hotControl = control = 0;
                    if (end >= 0 && end != pressed)
                    {
                        source = pressed;
                        target = end;
                    }
                    else if (end == pressed)
                    {
                        if (source >= 0 && target < 0 && source != end)
                            target = end;
                        else
                        {
                            source = end;
                            target = -1;
                        }
                    }
                    pressed = -1;
                    e.Use();
                    return true;
                case EventType.Repaint:
                    Paint();
                    break;
            }
            return false;
        }

        private void Paint()
        {
            var depth = Handles.zTest;
            try
            {
                Handles.zTest = CompareFunction.LessEqual;
                int first = pressed >= 0 ? pressed : source;
                int last = pressed >= 0 ? hover : target >= 0 ? target : hover;
                if (first >= 0 && first < mesh.vertexCount && last >= 0 && last < mesh.vertexCount && first != last)
                {
                    using var scope = new Handles.DrawingScope(Color.cyan);
                    Handles.DrawDottedLine(World(first), World(last), 4);
                }
                Dot(first, new Color(1, .65f, .22f), "Origen");
                if (last != first) Dot(last, Color.cyan, "Destino");
            }
            finally { Handles.zTest = depth; }
        }

        private Vector3 World(int index) => mesh.transform.TransformPoint(mesh.positions[index]);

        private void Dot(int index, Color color, string text)
        {
            if (index < 0 || index >= mesh.vertexCount)
                return;
            Vector3 point = World(index);
            using var scope = new Handles.DrawingScope(color);
            float size = HandleUtility.GetHandleSize(point);
            Handles.DotHandleCap(0, point, Quaternion.identity, size * .057f, EventType.Repaint);
            Handles.Label(point + Vector3.up * size * .055f, text);
        }

        private static int Pick(Camera camera, ProBuilderMesh mesh, Vector2 mouse)
        {
            float best = 12 * 12;
            float bestDepth = float.PositiveInfinity;
            int index = -1;
            var positions = mesh.positions;
            var matrix = mesh.transform.localToWorldMatrix;
            foreach (var group in mesh.sharedVertices)
            {
                if (group.Count == 0)
                    continue;
                int i = group[0];
                Vector3 point = matrix.MultiplyPoint3x4(positions[i]);
                float depth = Vector3.Dot(camera.transform.forward, point - camera.transform.position);
                if (depth <= camera.nearClipPlane)
                    continue;
                Vector2 gui = HandleUtility.WorldToGUIPoint(point);
                float distance = (gui - mouse).sqrMagnitude;
                if (distance > best || (distance == best && depth >= bestDepth))
                    continue;
                if (Occluded(mesh, point, HandleUtility.GUIPointToWorldRay(gui)))
                    continue;
                best = distance;
                bestDepth = depth;
                index = i;
            }
            return index;
        }

        private static bool Occluded(ProBuilderMesh mesh, Vector3 point, Ray worldRay)
        {
            float limit = Vector3.Dot(point - worldRay.origin, worldRay.direction) - .0005f;
            var inverse = mesh.transform.worldToLocalMatrix;
            var origin = inverse.MultiplyPoint3x4(worldRay.origin);
            var direction = inverse.MultiplyVector(worldRay.direction);
            var positions = mesh.positions;
            foreach (var face in mesh.faces)
            for (int i = 0; i < face.indexes.Count; i += 3)
            {
                var a = positions[face.indexes[i]];
                var ab = positions[face.indexes[i+1]] - a;
                var ac = positions[face.indexes[i+2]] - a;
                var cross = Vector3.Cross(direction, ac);
                float determinant = Vector3.Dot(ab, cross);
                if (Mathf.Abs(determinant) < 1e-9f)
                    continue;
                Vector3 fromA = origin - a;
                float u = Vector3.Dot(fromA, cross) / determinant;
                if (u < 0 || u > 1)
                    continue;
                var second = Vector3.Cross(fromA, ab);
                float v = Vector3.Dot(direction, second) / determinant;
                if (v < 0 || u + v > 1)
                    continue;
                float time = Vector3.Dot(ac, second) / determinant;
                if (time > 0 && time < limit)
                    return true;
            }
            return false;
        }
    }
}
