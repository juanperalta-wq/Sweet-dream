using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;

namespace SweetDream.ProBuilderExtensions
{
    public sealed class AdvancedConnectEdges : EditorWindow
    {
        private const string Title = "Advanced Connect Edges";
        [SerializeField] private ConnectSettings settings = new();
        [SerializeField] private bool preview = true;
        private List<ConnectPlan> plans = new();
        private Matrix4x4[] matrices = Array.Empty<Matrix4x4>();
        private Vector3 snapIncrement;
        private string feedback;
        private bool pending = true;

        [MenuItem("Tools/ProBuilder Extensions/Advanced Connect Edges")]
        private static void Open() => GetWindow<AdvancedConnectEdges>(Title);

        private void OnEnable()
        {
            minSize = new Vector2(370, 335);
            ProBuilderEditor.selectionUpdated += OnEdgesChanged;
            ProBuilderEditor.selectModeChanged += OnModeChanged;
            Selection.selectionChanged += Invalidate;
            Undo.undoRedoPerformed += Invalidate;
            Undo.postprocessModifications += OnModification;
            SceneView.duringSceneGui += DrawPreview;
            Invalidate();
        }

        private void OnDisable()
        {
            ProBuilderEditor.selectionUpdated -= OnEdgesChanged;
            ProBuilderEditor.selectModeChanged -= OnModeChanged;
            Selection.selectionChanged -= Invalidate;
            Undo.undoRedoPerformed -= Invalidate;
            Undo.postprocessModifications -= OnModification;
            SceneView.duringSceneGui -= DrawPreview;
            SceneView.RepaintAll();
        }

        private void OnEdgesChanged(IEnumerable<ProBuilderMesh> _) => Invalidate();
        private void OnModeChanged(SelectMode _) => Invalidate();

        private UndoPropertyModification[] OnModification(UndoPropertyModification[] changes)
        {
            if (plans.Count > 0 && changes.Any(c => c.currentValue.target is ProBuilderMesh ||
                c.currentValue.target is Transform))
                Invalidate();
            return changes;
        }

        private void Invalidate()
        {
            pending = true;
            Repaint();
            SceneView.RepaintAll();
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField(Title, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Selecciona pares de aristas en modo Edge en ProBuilder.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.Space();

            EditorGUI.BeginChangeCheck();
            settings.segments = EditorGUILayout.IntSlider("Segments", settings.segments, 1, 32);
            using (new EditorGUI.DisabledScope(settings.segments == 1 || settings.exactSeparation))
                settings.pinch = EditorGUILayout.Slider(new GUIContent("Pinch","Positivo junta los cortes; negativo los separa."), settings.pinch, -1, 1);
            using (new EditorGUI.DisabledScope(settings.exactDistance))
                settings.slide = EditorGUILayout.Slider("Slide", settings.slide, -1, 1);
            settings.exactDistance = EditorGUILayout.Toggle("Exact Distance",settings.exactDistance);
            if (settings.exactDistance)
                settings.distance = EditorGUILayout.FloatField("First cut (m)",settings.distance);
            using (new EditorGUI.DisabledScope(settings.segments == 1))
                settings.exactSeparation = EditorGUILayout.Toggle("Exact Separation",settings.exactSeparation);
            if (settings.exactSeparation && settings.segments > 1)
                settings.separation = EditorGUILayout.FloatField("Between cuts (m)",settings.separation);
            settings.reverse = EditorGUILayout.Toggle("Reverse Start",settings.reverse);
            bool useExact = settings.exactDistance || settings.exactSeparation && settings.segments > 1;
            using (new EditorGUI.DisabledScope(useExact))
                settings.snap = EditorGUILayout.Toggle(new GUIContent("Snap","Usa el eje dominante de la arista y el incremento Move de la cuadrícula de Unity."),settings.snap);
            preview = EditorGUILayout.Toggle("Live Preview",preview);
            if (EditorGUI.EndChangeCheck())
                Invalidate();

            EnsurePlans();
            string message = feedback ?? $"{plans.Sum(p => p.Guides.Count)} cortes en {plans.Count} malla(s). El punto amarillo indica el extremo inicial.";
            EditorGUILayout.HelpBox(message, feedback == null ? MessageType.Info : MessageType.Warning);
            using var buttons = new EditorGUILayout.HorizontalScope();
            using (new EditorGUI.DisabledScope(plans.Count == 0))
                if (GUILayout.Button("Apply"))
                    ApplySelection();
            if (GUILayout.Button("Cancel"))
                Close();
            if (GUILayout.Button("Reset"))
            {
                settings = new ConnectSettings();
                preview = true;
                Invalidate();
            }
        }

        private void EnsurePlans()
        {
            if (!pending && settings.snap && EditorSnapSettings.move != snapIncrement)
                pending = true;
            if (!pending)
                for (int i = 0; i < plans.Count; i++)
                    if (!plans[i].Mesh || plans[i].Mesh.transform.localToWorldMatrix != matrices[i])
                    {
                        pending = true;
                        break;
                    }
            if (!pending)
                return;
            pending = false;
            plans.Clear();
            feedback = null;
            snapIncrement = EditorSnapSettings.move;
            bool edgeMode = (ProBuilderEditor.selectMode & SelectMode.Edge) != 0;
            if (!edgeMode)
            {
                feedback = "Activa Edge Selection en ProBuilder.";
                return;
            }
            try
            {
                plans = BuildSelection();
                matrices = plans.Select(p => p.Mesh.transform.localToWorldMatrix).ToArray();
            }
            catch (InvalidOperationException e) { feedback = e.Message; }
        }

        private List<ConnectPlan> BuildSelection()
        {
            var selected = Selection.GetFiltered<ProBuilderMesh>(SelectionMode.TopLevel)
                .Where(m => m && m.selectedEdges.Count > 0).ToArray();
            if (selected.Length == 0)
                throw new InvalidOperationException("Selecciona al menos dos aristas de una misma cara.");
            return selected.Select(mesh => new ConnectPlan(mesh,settings)).ToList();
        }

        private void ApplySelection()
        {
            try
            {
                // Revalidate the current mesh before recording Undo, including external edits.
                Apply(BuildSelection());
                Invalidate();
            }
            catch (Exception e)
            {
                plans.Clear();
                feedback = e.Message;
                pending = false;
                Repaint();
                SceneView.RepaintAll();
            }
        }

        internal static void Apply(IReadOnlyList<ConnectPlan> build)
        {
            var references = Resources.FindObjectsOfTypeAll<MeshFilter>()
                .Where(f => f.sharedMesh)
                .GroupBy(f => f.sharedMesh)
                .ToDictionary(g => g.Key, g => g.Count());
            bool NeedsCopy(Mesh mesh) => mesh && (UnityEditor.EditorUtility.IsPersistent(mesh) ||
                references.TryGetValue(mesh, out int count) && count > 1);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Title);
            try
            {
                var undo = build.SelectMany(p =>
                {
                    var m = p.Mesh;
                    var filter = m.GetComponent<MeshFilter>();
                    var data = new List<UnityEngine.Object> { m, filter, m.GetComponent<MeshRenderer>() };
                    if (!NeedsCopy(filter.sharedMesh))
                        data.Add(filter.sharedMesh);
                    data.AddRange(m.GetComponents<MeshCollider>());
                    return data;
                }).Where(o => o).Distinct().ToArray();
                Undo.RegisterCompleteObjectUndo(undo,Title);
                foreach (var plan in build)
                {
                    var filter = plan.Mesh.GetComponent<MeshFilter>();
                    if (NeedsCopy(filter.sharedMesh))
                    {
                        plan.Mesh.MakeUnique();
                        Undo.RegisterCreatedObjectUndo(filter.sharedMesh,Title);
                    }
                    plan.Commit();
                    UnityEditor.EditorUtility.SetDirty(plan.Mesh);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(plan.Mesh);
                }
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
            finally
            {
                ProBuilderEditor.Refresh();
                SceneView.RepaintAll();
            }
        }

        private void DrawPreview(SceneView view)
        {
            if (Event.current.type != EventType.Repaint || !preview)
                return;
            EnsurePlans();
            var originalDepth = Handles.zTest;
            try
            {
                Handles.zTest = CompareFunction.LessEqual;
                foreach (var plan in plans)
                {
                    var matrix = plan.Mesh.transform.localToWorldMatrix;
                    using var scope = new Handles.DrawingScope(new Color(.18f,.93f,1));
                    foreach (var (a,b) in plan.Guides)
                        Handles.DrawAAPolyLine(3,matrix.MultiplyPoint3x4(a),matrix.MultiplyPoint3x4(b));
                    Handles.color = new Color(1,.77f,.18f);
                    foreach (var origin in plan.Origins)
                    {
                        var point = matrix.MultiplyPoint3x4(origin);
                        Handles.DotHandleCap(0,point,Quaternion.identity,UnityEditor.HandleUtility.GetHandleSize(point)*.046f,EventType.Repaint);
                    }
                }
            }
            finally { Handles.zTest = originalDepth; }
        }
    }
}
