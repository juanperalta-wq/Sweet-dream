using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.ProBuilder;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;

namespace SweetDream.AdvancedProBuilder
{
    public sealed class AdvancedProBuilderTools : EditorWindow
    {
        private enum Category { Modeling, Architecture, Precision, Selection, Utilities, Shortcuts, Settings }
        private enum Operation { Chamfer, Extrude, Inset, RemoveEdge, RemoveEdgeAndVertices, Bridge, ThroughOpening }

        [SerializeField] private Category category;
        [SerializeField] private Operation operation;
        [SerializeField] private bool preview=true, settingsOpen=true, shiftDrag, gridSnap=true;
        [SerializeField] private int segments=1,twist;
        [SerializeField] private float amount=.15f,distance=1,tension=.75f,taper=1,width=1,height=2.4f,sill,offset;
        [SerializeField] private Chamfer.Profile profile=Chamfer.Profile.Round;
        [SerializeField] private Chamfer.Miter miter;
        [SerializeField] private ExtrudeInset.Direction direction;
        [SerializeField] private ExtrudeInset.Axis axis;
        [SerializeField] private bool uniform=true,group=true,reverse,negative;

        private Vector2 scroll;
        private string status;
        private bool dirty=true,isError,previewCancelled;
        private (Vector3 a,Vector3 b)[] add=Array.Empty<(Vector3,Vector3)>(),remove=Array.Empty<(Vector3,Vector3)>();
        private bool dragging;
        private Vector3 dragOrigin,dragAxis;
        private Vector2 dragMouse;
        private int dragControl;
        private float dragIncrement;
        private float dragDistance;
        private string typed="";
        private const string MenuPath="Tools/ProBuilder Extensions/Advanced ProBuilder Tools";
        private const string ConnectPath="Tools/ProBuilder Extensions/Advanced Connect Edges";

        [MenuItem(MenuPath)]
        private static void Open() => GetWindow<AdvancedProBuilderTools>("Advanced ProBuilder Tools");

        private void OnEnable()
        {
            minSize=new Vector2(355,350);
            SceneView.duringSceneGui+=SceneGUI;
            Selection.selectionChanged+=Changed;
            Undo.undoRedoPerformed+=Changed;
            Undo.postprocessModifications+=Modified;
            ProBuilderEditor.selectionUpdated+=ElementChanged;
            ProBuilderEditor.selectModeChanged+=ModeChanged;
        }
        private void OnDisable()
        {
            SceneView.duringSceneGui-=SceneGUI;
            Selection.selectionChanged-=Changed;
            Undo.undoRedoPerformed-=Changed;
            Undo.postprocessModifications-=Modified;
            ProBuilderEditor.selectionUpdated-=ElementChanged;
            ProBuilderEditor.selectModeChanged-=ModeChanged;
            SceneView.RepaintAll();
        }
        private UndoPropertyModification[] Modified(UndoPropertyModification[] modifications)
        {
            if(modifications.Any(m=>m.currentValue!=null &&
                (m.currentValue.target is ProBuilderMesh||m.currentValue.target is Transform))) Changed();
            return modifications;
        }
        private void ElementChanged(IEnumerable<ProBuilderMesh> _) => Changed();
        private void ModeChanged(SelectMode _) => Changed();
        private void Changed()
        {
            previewCancelled=false;dirty=true;
            Repaint();SceneView.RepaintAll();
        }

        private static bool EdgeMode => (ProBuilderEditor.selectMode & SelectMode.Edge)!=0;
        private static bool FaceMode => (ProBuilderEditor.selectMode & (SelectMode.Face|SelectMode.TextureFace))!=0;
        private bool ActiveCategory => category==Category.Modeling||category==Category.Architecture;
        private Operation Current => category==Category.Architecture?Operation.ThroughOpening:operation;
        private bool Compatible()
        {
            switch(Current)
            {
                case Operation.Extrude:return EdgeMode||FaceMode;
                case Operation.Inset:
                case Operation.ThroughOpening:return FaceMode;
                default:return EdgeMode;
            }
        }

        private void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            var title=EditorGUIUtility.IconContent("d_ToolHandleCenter");
            EditorGUILayout.LabelField(new GUIContent(" Advanced ProBuilder Tools",title.image),EditorStyles.boldLabel);
            EditorGUILayout.LabelField("ProBuilder",ProBuilderEditor.selectMode.ToString());
            EditorGUI.BeginChangeCheck();
            category=(Category)EditorGUILayout.EnumPopup("Category",category);
            if(category==Category.Modeling)
            {
                if(GUILayout.Button(new GUIContent("Open Advanced Connect Edges","Abre la herramienta original en su ventana.")))
                    EditorApplication.ExecuteMenuItem(ConnectPath);
                operation=(Operation)EditorGUILayout.Popup("Operation",(int)operation,
                    new[]{"Advanced Chamfer","Advanced Extrude","Advanced Inset","Remove Edge",
                        "Remove Edge and Vertices","Advanced Bridge","Through Opening"});
            }
            if(ActiveCategory)
            {
                settingsOpen=EditorGUILayout.Foldout(settingsOpen,Current==Operation.ThroughOpening?"Through Opening":"Parameters",true);
                using(new EditorGUI.DisabledScope(!Compatible()))
                    if(settingsOpen) Parameters();
                if(!Compatible())
                    EditorGUILayout.HelpBox("Activa Edge o Face Selection según la operación.",MessageType.Info);
            }
            else if(category==Category.Settings)
            {
                preview=EditorGUILayout.Toggle("Live Preview",preview);
                gridSnap=EditorGUILayout.Toggle("Shift Drag Grid Snap",gridSnap);
                EditorGUILayout.HelpBox("Los incrementos de Shift Drag se leen de Grid and Snap de Unity.",MessageType.Info);
            }
            else
                EditorGUILayout.HelpBox("Categoría reservada para las fases posteriores.",MessageType.Info);
            if(EditorGUI.EndChangeCheck()) Changed();

            if(ActiveCategory&&Compatible())
            {
                if(!previewCancelled&&preview&&dirty&&!dragging) RefreshPreview(null);
                if(!string.IsNullOrEmpty(status))
                    EditorGUILayout.HelpBox(status,isError?MessageType.Warning:MessageType.Info);
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("Apply")) Apply(null);
                    if(GUILayout.Button("Cancel")) Cancel();
                    if(GUILayout.Button("Reset")) ResetParameters();
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private void Parameters()
        {
            switch(Current)
            {
                case Operation.Chamfer:
                    uniform=EditorGUILayout.Toggle(new GUIContent("Uniform (metres)","Desactivado: Amount es una fracción de la arista adyacente más corta."),uniform);
                    amount=EditorGUILayout.FloatField("Amount",amount);
                    segments=EditorGUILayout.IntSlider("Segments",segments,1,16);
                    profile=(Chamfer.Profile)EditorGUILayout.EnumPopup("Profile",profile);
                    using(new EditorGUI.DisabledScope(segments==1||profile==Chamfer.Profile.Linear))
                        tension=EditorGUILayout.Slider("Tension",tension,0,1);
                    using(new EditorGUI.DisabledScope(segments==1||profile==Chamfer.Profile.Linear))
                        miter=(Chamfer.Miter)EditorGUILayout.EnumPopup("Miter Type",miter);
                    break;
                case Operation.Extrude:
                    direction=(ExtrudeInset.Direction)EditorGUILayout.EnumPopup("Direction",direction);
                    if(direction==ExtrudeInset.Direction.LocalAxis||direction==ExtrudeInset.Direction.WorldAxis)
                        axis=(ExtrudeInset.Axis)EditorGUILayout.EnumPopup("Axis",axis);
                    distance=EditorGUILayout.FloatField("Distance (m)",distance);
                    negative=EditorGUILayout.Toggle("Negative Extrude",negative);
                    segments=EditorGUILayout.IntSlider("Segments",segments,1,32);
                    ShiftOptions();
                    break;
                case Operation.Inset:
                    group=EditorGUILayout.Popup("Mode",group?0:1,new[]{"Group","Individual Faces"})==0;
                    uniform=EditorGUILayout.Toggle("Uniform Offset",uniform);
                    amount=EditorGUILayout.FloatField("Exact Distance (m)",amount);
                    break;
                case Operation.Bridge:
                    segments=EditorGUILayout.IntSlider("Segments",segments,1,32);
                    twist=EditorGUILayout.IntSlider("Twist (vertices)",twist,-24,24);
                    using(new EditorGUI.DisabledScope(segments==1))
                        taper=EditorGUILayout.Slider("Taper",taper,.1f,3);
                    reverse=EditorGUILayout.Toggle("Reverse Direction",reverse);
                    break;
                case Operation.ThroughOpening:
                    width=EditorGUILayout.FloatField("Width (m)",width);
                    height=EditorGUILayout.FloatField("Height (m)",height);
                    sill=EditorGUILayout.FloatField("Floor Offset (m)",sill);
                    offset=EditorGUILayout.FloatField("Horizontal Offset (m)",offset);
                    distance=EditorGUILayout.FloatField("Travel Through Wall (m)",distance);
                    ShiftOptions();
                    break;
            }
            preview=EditorGUILayout.Toggle("Live Preview",preview);
        }

        private void ShiftOptions()
        {
            shiftDrag=EditorGUILayout.Toggle("Shift Drag Modeling",shiftDrag);
            if(!shiftDrag)return;
            gridSnap=EditorGUILayout.Toggle("Grid Snap",gridSnap);
            EditorGUILayout.HelpBox("Mantén Shift y usa las flechas de esta ventana en Scene View. Puedes teclear metros durante el arrastre. Esc cancela.",MessageType.Info);
        }

        private MeshEdit.Draft Build(Vector3? drag)
        {
            var mesh=MeshEdit.Selected();
            switch(Current)
            {
                case Operation.Chamfer:return MeshEdit.Build(mesh,d=>Chamfer.Apply(d,amount,segments,tension,profile,uniform,miter));
                case Operation.Extrude:return MeshEdit.Build(mesh,d=>ExtrudeInset.Extrude(d,direction,axis,
                    drag?.magnitude??((negative?-1:1)*Mathf.Abs(distance)),segments,EdgeMode,drag));
                case Operation.Inset:return MeshEdit.Build(mesh,d=>ExtrudeInset.Inset(d,amount,group,uniform));
                case Operation.RemoveEdge:return MeshEdit.Build(mesh,d=>DissolveBridge.Dissolve(d,false));
                case Operation.RemoveEdgeAndVertices:return MeshEdit.Build(mesh,d=>DissolveBridge.Dissolve(d,true));
                case Operation.Bridge:return MeshEdit.Build(mesh,d=>DissolveBridge.Bridge(d,segments,twist,taper,reverse));
                default:return MeshEdit.Build(mesh,d=>
                {
                    UnityEngine.ProBuilder.Face front=d.mesh.GetSelectedFaces().FirstOrDefault();
                    float travel=drag.HasValue && front!=null?Vector3.Dot(drag.Value,-MeshEdit.Normal(d.mesh,front)):distance;
                    ThroughOpening.Cut(d,width,height,sill,offset,travel);
                });
            }
        }

        private void RefreshPreview(Vector3? drag)
        {
            dirty=false;status=null;isError=false;
            add=remove=Array.Empty<(Vector3,Vector3)>();
            try
            {
                using var draft=Build(drag);
                var after=MeshEdit.Lines(draft.mesh).Distinct().ToArray();
                var keys=after.Select(l=>MeshEdit.LineKey(l.a,l.b)).ToHashSet();
                add=after.Where(l=>!draft.beforeKeys.Contains(MeshEdit.LineKey(l.a,l.b)))
                    .Select(l=>(draft.World(l.a),draft.World(l.b))).ToArray();
                remove=draft.before.Where(l=>!keys.Contains(MeshEdit.LineKey(l.a,l.b)))
                    .Select(l=>(draft.World(l.a),draft.World(l.b))).ToArray();
                status=$"{draft.target.faceCount} → {draft.mesh.faceCount} caras";
            }
            catch(Exception e) {status=e.Message;isError=true;}
            finally {dirty=false;}
        }

        private void Apply(Vector3? drag)
        {
            try
            {
                using var draft=Build(drag);
                MeshEdit.Apply(draft,Current.ToString());
                Cancel();
                status="Operación aplicada.";
            }
            catch(Exception e)
            {
                Cancel();
                status=e.Message;isError=true;
            }
        }

        private void Cancel()
        {
            if(dragging&&GUIUtility.hotControl==dragControl)GUIUtility.hotControl=0;
            dragging=false;previewCancelled=true;status=null;isError=false;
            add=remove=Array.Empty<(Vector3,Vector3)>();
            Repaint();SceneView.RepaintAll();
        }

        private void ResetParameters()
        {
            amount=.15f;distance=1;tension=.75f;taper=1;width=1;height=2.4f;sill=offset=0;
            segments=1;twist=0;reverse=negative=false;group=uniform=preview=gridSnap=true;
            profile=Chamfer.Profile.Round;miter=Chamfer.Miter.Planar;direction=ExtrudeInset.Direction.Group;
            axis=ExtrudeInset.Axis.X;Changed();
        }

        private void SceneGUI(SceneView view)
        {
            if(!ActiveCategory||!Compatible())return;
            var e=Event.current;
            if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.Escape&&(dragging||!previewCancelled))
            {Cancel();e.Use();return;}
            if(shiftDrag&&(Current==Operation.Extrude||Current==Operation.ThroughOpening)) ShiftHandle(e);
            if(e.type!=EventType.Repaint||!preview||previewCancelled)return;
            if(dirty&&!dragging) RefreshPreview(null);
            var depth=Handles.zTest;
            try
            {
                Handles.zTest=CompareFunction.LessEqual;
                using var scope=new Handles.DrawingScope(new Color(.24f,.9f,1));
                foreach(var (a,b) in add) Handles.DrawAAPolyLine(2.5f,a,b);
                Handles.color=new Color(1,.50f,.27f,.8f);
                foreach(var (a,b) in remove) Handles.DrawDottedLine(a,b,4);
            }
            finally{Handles.zTest=depth;}
        }

        private void ShiftHandle(Event e)
        {
            if(!e.shift&&!dragging)return;
            var candidates=Selection.GetFiltered<ProBuilderMesh>(SelectionMode.TopLevel);
            if(candidates.Length!=1)return;
            var mesh=candidates[0];
            var ids=FaceMode?mesh.GetSelectedFaces().SelectMany(f=>f.distinctIndexes).Distinct().ToArray():
                mesh.selectedEdges.SelectMany(edge=>new[]{edge.a,edge.b}).Distinct().ToArray();
            if(ids.Length==0)return;
            var pivot=dragging?dragOrigin:ids.Aggregate(Vector3.zero,(sum,i)=>sum+mesh.transform.TransformPoint(mesh.positions[i]))/ids.Length;
            if(dragging&&e.type==EventType.KeyDown)
            {
                if(e.keyCode==KeyCode.Backspace&&typed.Length>0)typed=typed.Substring(0,typed.Length-1);
                else if(char.IsDigit(e.character)||e.character=='.'||e.character==','||e.character=='-')
                    typed+=e.character==','?'.':e.character;
                else if(e.keyCode!=KeyCode.Return)return;
                if(float.TryParse(typed,NumberStyles.Float,CultureInfo.InvariantCulture,out float number))dragDistance=number;
                RefreshPreview(dragAxis*dragDistance);e.Use();Repaint();SceneView.RepaintAll();return;
            }
            float size=UnityEditor.HandleUtility.GetHandleSize(pivot);
            int control=GUIUtility.GetControlID("SweetDream.ShiftDrag".GetHashCode(),FocusType.Passive);
            float nearest=12f;
            Vector3 chosen=Vector3.zero;
            int chosenAxis=0;
            for(int i=0;i<3;i++)
            {
                var orientation=(ExtrudeInset.Axis)i;
                var axis=ExtrudeInset.AxisVector(orientation);
                if(direction==ExtrudeInset.Direction.LocalAxis)axis=mesh.transform.TransformDirection(axis);
                using var scope=new Handles.DrawingScope(i==0?Color.red:i==1?Color.green:Color.cyan);
                var location=pivot+(dragging&&dragAxis==axis?dragDistance*axis:Vector3.zero);
                if(e.type==EventType.Repaint)
                    Handles.ArrowHandleCap(control,location,Quaternion.LookRotation(axis),size*.90f,EventType.Repaint);
                if(!dragging)
                {
                    var from=UnityEditor.HandleUtility.WorldToGUIPoint(location+axis*size*.20f);
                    var to=UnityEditor.HandleUtility.WorldToGUIPoint(location+axis*size*.94f);
                    float hit=UnityEditor.HandleUtility.DistancePointToLineSegment(e.mousePosition,from,to);
                    if(hit>=nearest)continue;
                    nearest=hit;chosen=axis;chosenAxis=i;
                }
            }
            if(!dragging&&e.type==EventType.Layout&&chosen!=Vector3.zero)
                UnityEditor.HandleUtility.AddControl(control,0);
            if(!dragging&&e.type==EventType.MouseDown&&e.button==0&&chosen!=Vector3.zero&&GUIUtility.hotControl==0)
            {
                GUIUtility.hotControl=dragControl=control;
                dragging=true;typed="";dragOrigin=pivot;dragAxis=chosen;dragDistance=0;
                dragMouse=e.mousePosition;dragIncrement=EditorSnapSettings.move[chosenAxis];previewCancelled=false;
                e.Use();
            }
            if(dragging&&e.type==EventType.MouseDrag)
            {
                if(typed.Length==0)
                {
                    dragDistance=UnityEditor.HandleUtility.CalcLineTranslation(dragMouse,e.mousePosition,dragOrigin,dragAxis);
                    if(gridSnap&&dragIncrement>0)dragDistance=Mathf.Round(dragDistance/dragIncrement)*dragIncrement;
                    RefreshPreview(dragAxis*dragDistance);
                }
                e.Use();Repaint();SceneView.RepaintAll();
            }
            if(dragging&&e.type==EventType.MouseUp&&e.button==0)
            {
                e.Use();
                GUIUtility.hotControl=0;dragging=false;
                if(Mathf.Abs(dragDistance)>MeshEdit.Epsilon)Apply(dragAxis*dragDistance);else Cancel();
                return;
            }
            if(dragging)Handles.Label(pivot+dragAxis*dragDistance,$"{dragDistance:0.###} m");
        }
    }
}
