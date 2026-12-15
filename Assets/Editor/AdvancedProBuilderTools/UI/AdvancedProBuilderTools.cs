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
        private enum Operation { Chamfer, Extrude, Inset, RemoveEdge, RemoveEdgeAndVertices, Bridge, ThroughOpening, Weld, Align, ConnectVertices }

        [SerializeField] private Category category;
        [SerializeField] private Operation operation;
        [SerializeField] private bool preview=true, settingsOpen=true, shiftDrag, gridSnap=true;
        [SerializeField] private bool openingFromFace=true, autoThroughOpening=true;
        [SerializeField] private bool autoAlignDissolveUV=true;
        [SerializeField] private int segments=1,twist;
        [SerializeField] private float amount=.15f,distance=1,tension=.75f,taper=1,width=1,height=2.4f,sill,offset;
        [SerializeField] private Chamfer.Profile profile=Chamfer.Profile.Round;
        [SerializeField] private Chamfer.Miter miter;
        [SerializeField] private ExtrudeInset.Direction direction;
        [SerializeField] private ExtrudeInset.Axis axis;
        [SerializeField] private bool uniform=true,group=true,reverse,negative;
        [SerializeField] private AdvancedWeld.Mode weldMode;
        [SerializeField] private float weldThreshold=.01f;
        private readonly WeldPicker weldPicker=new();
        [SerializeField] private Alignment.Mode alignMode;
        [SerializeField] private Alignment.Axes alignAxes=Alignment.Axes.Y;
        [SerializeField] private Alignment.Space alignSpace;
        [SerializeField] private Alignment.Anchor alignAnchor=Alignment.Anchor.LastSelected;
        [SerializeField] private Vector3 alignCoordinate;
        private ProBuilderMesh referenceMesh;
        private Face alignmentReference;

        private Vector2 scroll;
        private string status;
        private bool dirty=true,isError,previewCancelled;
        private (Vector3 a,Vector3 b)[] add=Array.Empty<(Vector3,Vector3)>(),remove=Array.Empty<(Vector3,Vector3)>();
        private bool dragging;
        private Vector3 dragOrigin,dragAxis;
        private Vector2 dragMouse;
        private int dragControl;
        private float dragIncrement;
        private float dragDepthPerPoint;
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
            Selection.selectionChanged+=SelectionChanged;
            Undo.undoRedoPerformed+=SelectionChanged;
            Undo.postprocessModifications+=Modified;
            ProBuilderEditor.selectionUpdated+=ElementChanged;
            ProBuilderEditor.selectModeChanged+=ModeChanged;
        }
        private void OnDisable()
        {
            SceneView.duringSceneGui-=SceneGUI;
            Selection.selectionChanged-=SelectionChanged;
            Undo.undoRedoPerformed-=SelectionChanged;
            Undo.postprocessModifications-=Modified;
            ProBuilderEditor.selectionUpdated-=ElementChanged;
            ProBuilderEditor.selectModeChanged-=ModeChanged;
            weldPicker.Stop();
            SceneView.RepaintAll();
        }
        private UndoPropertyModification[] Modified(UndoPropertyModification[] modifications)
        {
            if(modifications.Any(m=>m.currentValue!=null &&
                (m.currentValue.target is ProBuilderMesh||m.currentValue.target is Transform))) Changed();
            return modifications;
        }
        private void ElementChanged(IEnumerable<ProBuilderMesh> _) => Changed();
        private void ModeChanged(SelectMode _) => SelectionChanged();
        private void SelectionChanged()
        {
            weldPicker.Stop();
            Changed();
        }
        private void Changed()
        {
            previewCancelled=false;dirty=true;
            Repaint();SceneView.RepaintAll();
        }

        private static bool EdgeMode => (ProBuilderEditor.selectMode & SelectMode.Edge)!=0;
        private static bool FaceMode => (ProBuilderEditor.selectMode & (SelectMode.Face|SelectMode.TextureFace))!=0;
        private static bool VertexMode => (ProBuilderEditor.selectMode & SelectMode.Vertex)!=0;
        private static bool ObjectMode => ProBuilderEditor.selectMode==SelectMode.None;
        private bool ActiveCategory => category==Category.Modeling||category==Category.Architecture||category==Category.Precision;
        private Operation Current => category switch
        {
            Category.Architecture=>Operation.ThroughOpening,
            Category.Precision=>Operation.Align,
            _=>operation
        };
        private bool Compatible()
        {
            switch(Current)
            {
                case Operation.Extrude:return EdgeMode||FaceMode;
                case Operation.Weld:
                case Operation.ConnectVertices:return VertexMode;
                case Operation.Align:return VertexMode||EdgeMode||FaceMode||(ObjectMode&&alignMode==Alignment.Mode.Flatten);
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
            EditorGUILayout.LabelField("ProBuilder",ObjectMode?"Object":ProBuilderEditor.selectMode.ToString());
            var previousOperation=Current;
            var previousWeldMode=weldMode;
            EditorGUI.BeginChangeCheck();
            category=(Category)EditorGUILayout.EnumPopup("Category",category);
            if(category==Category.Modeling)
            {
                if(GUILayout.Button(new GUIContent("Open Advanced Connect Edges","Abre la herramienta original en su ventana.")))
                    EditorApplication.ExecuteMenuItem(ConnectPath);
                int connectIndex=(int)Operation.Align; // Precision has its own category.
                int index=EditorGUILayout.Popup("Operation",operation==Operation.ConnectVertices?connectIndex:(int)operation,
                    new[]{"Advanced Chamfer","Advanced Extrude","Advanced Inset","Remove Edge",
                        "Remove Edge and Vertices","Advanced Bridge","Through Opening","Advanced Weld","Connect Vertices"});
                operation=index==connectIndex?Operation.ConnectVertices:(Operation)index;
            }
            if(ActiveCategory)
            {
                string heading=Current==Operation.ThroughOpening?"Through Opening":
                    Current==Operation.Align?"Flatten / Align":"Parameters";
                settingsOpen=EditorGUILayout.Foldout(settingsOpen,heading,true);
                using(new EditorGUI.DisabledScope(Current!=Operation.Align&&!Compatible()))
                    if(settingsOpen) Parameters();
                if(!Compatible())
                    EditorGUILayout.HelpBox(Current==Operation.Weld||Current==Operation.ConnectVertices?"Activa Vertex Selection en ProBuilder.":
                        Current==Operation.Align?"Elige Flatten para objetos o activa un modo de edición de la malla.":
                            "Activa Edge o Face Selection según la operación.",MessageType.Info);
            }
            else if(category==Category.Settings)
            {
                preview=EditorGUILayout.Toggle("Live Preview",preview);
                gridSnap=EditorGUILayout.Toggle("Shift Drag Grid Snap",gridSnap);
                EditorGUILayout.HelpBox("Los incrementos de Shift Drag se leen de Grid and Snap de Unity.",MessageType.Info);
            }
            else
                EditorGUILayout.HelpBox("Categoría reservada para las fases posteriores.",MessageType.Info);
            if(EditorGUI.EndChangeCheck())
            {
                if(previousOperation!=Current||previousWeldMode!=weldMode||!ActiveCategory)weldPicker.Stop();
                Changed();
            }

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
                    if(shiftDrag&&FaceMode)
                        autoThroughOpening=EditorGUILayout.Toggle(new GUIContent("Auto Through Opening",
                            "Abre el contorno seleccionado cuando el arrastre perpendicular alcanza la cara opuesta."),autoThroughOpening);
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
                    openingFromFace=EditorGUILayout.Toggle("Use Selected Face",openingFromFace);
                    if(openingFromFace)
                        EditorGUILayout.HelpBox("El contorno de la cara seleccionada define el hueco. Empuja hacia dentro hasta la cara opuesta.",MessageType.Info);
                    else
                    {
                        width=EditorGUILayout.FloatField("Width (m)",width);
                        height=EditorGUILayout.FloatField("Height (m)",height);
                        sill=EditorGUILayout.FloatField("Floor Offset (m)",sill);
                        offset=EditorGUILayout.FloatField("Horizontal Offset (m)",offset);
                    }
                    distance=EditorGUILayout.FloatField("Travel Through Wall (m)",distance);
                    ShiftOptions();
                    break;
                case Operation.Weld:
                    weldMode=(AdvancedWeld.Mode)EditorGUILayout.EnumPopup("Mode",weldMode);
                    if(weldMode==AdvancedWeld.Mode.WeldByDistance)
                        weldThreshold=EditorGUILayout.FloatField(new GUIContent("Weld Threshold (m)",
                            "Une grupos de vértices seleccionados enlazados por esta distancia."),weldThreshold);
                    if(weldMode==AdvancedWeld.Mode.TargetWeld)
                        DrawTargetWeldControls();
                    break;
                case Operation.Align:
                    DrawAlignmentControls();
                    break;
                case Operation.ConnectVertices:
                    EditorGUILayout.HelpBox("Selecciona dos vértices no adyacentes del borde de una misma cara.",MessageType.Info);
                    break;
                case Operation.RemoveEdge:
                case Operation.RemoveEdgeAndVertices:
                    autoAlignDissolveUV=EditorGUILayout.Toggle(new GUIContent("Auto Align UV",
                        "Desplaza las UV de las caras seleccionadas para cerrar la costura antes de disolver."),autoAlignDissolveUV);
                    break;
            }
            preview=EditorGUILayout.Toggle("Live Preview",preview);
        }

        private void DrawAlignmentControls()
        {
            alignMode=(Alignment.Mode)EditorGUILayout.EnumPopup("Operation",alignMode);
            if(alignMode==Alignment.Mode.Flatten)
            {
                alignAxes=(Alignment.Axes)EditorGUILayout.EnumFlagsField("Axes",alignAxes);
                alignSpace=(Alignment.Space)EditorGUILayout.EnumPopup("Space",alignSpace);
                alignAnchor=(Alignment.Anchor)EditorGUILayout.EnumPopup("Reference",alignAnchor);
                if(alignAnchor==Alignment.Anchor.ExactCoordinate)
                {
                    if((alignAxes&Alignment.Axes.X)!=0)alignCoordinate.x=EditorGUILayout.FloatField("X",alignCoordinate.x);
                    if((alignAxes&Alignment.Axes.Y)!=0)alignCoordinate.y=EditorGUILayout.FloatField("Y",alignCoordinate.y);
                    if((alignAxes&Alignment.Axes.Z)!=0)alignCoordinate.z=EditorGUILayout.FloatField("Z",alignCoordinate.z);
                }
                EditorGUILayout.HelpBox(ObjectMode?
                    "Iguala las coordenadas de los pivotes. Local usa el objeto activo como referencia.":
                    "Iguala los ejes marcados. Usa un eje para aplanar o dos para alinear una fila.",MessageType.Info);
                return;
            }
            if(alignMode==Alignment.Mode.AlignToFace)
            {
                using(new EditorGUI.DisabledScope(!FaceMode))
                    if(GUILayout.Button("Capture Reference Face"))
                        CaptureAlignmentFace();
                string hint=referenceMesh&&alignmentReference!=null?
                    $"Cara capturada en {referenceMesh.name}.":
                    "Captura una cara plana o usa la última cara seleccionada como referencia.";
                EditorGUILayout.HelpBox(hint,MessageType.Info);
                if(alignmentReference!=null&&GUILayout.Button("Clear Reference Face"))
                {
                    alignmentReference=null;referenceMesh=null;Changed();
                }
            }
        }

        private void CaptureAlignmentFace()
        {
            try
            {
                var mesh=MeshEdit.Selected();
                var selected=mesh.GetSelectedFaces();
                MeshEdit.Require(selected.Length==1,"Selecciona una cara plana para capturarla.");
                referenceMesh=mesh;alignmentReference=selected[0];Changed();
            }
            catch(InvalidOperationException e){status=e.Message;isError=true;dirty=false;}
        }

        private void DrawTargetWeldControls()
        {
            if(GUILayout.Button(weldPicker.Enabled?"Stop Picking":"Pick in Scene View"))
            {
                if(weldPicker.Enabled)weldPicker.Stop();else weldPicker.Start();
                Changed();
            }
            string hint="Selecciona primero el origen y luego el destino, o usa Pick in Scene View.";
            if(weldPicker.Enabled)
            {
                hint="Arrastra del origen al destino o haz clic en cada uno.";
                if(weldPicker.HasTarget)hint="Destino seleccionado. Confirma con Apply o Enter.";
                else if(weldPicker.HasSource)hint="Elige el vértice de destino.";
            }
            EditorGUILayout.HelpBox(hint,MessageType.Info);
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
                case Operation.Extrude:return MeshEdit.Build(mesh,d=>
                {
                    if(autoThroughOpening&&drag.HasValue&&FaceMode&&TryDraggingThrough(d,drag.Value))return;
                    ExtrudeInset.Extrude(d,direction,axis,drag?.magnitude??((negative?-1:1)*Mathf.Abs(distance)),
                        segments,EdgeMode,drag);
                });
                case Operation.Inset:return MeshEdit.Build(mesh,d=>ExtrudeInset.Inset(d,amount,group,uniform));
                case Operation.RemoveEdge:return MeshEdit.Build(mesh,d=>DissolveBridge.Dissolve(d,false,autoAlignDissolveUV));
                case Operation.RemoveEdgeAndVertices:return MeshEdit.Build(mesh,d=>DissolveBridge.Dissolve(d,true,autoAlignDissolveUV));
                case Operation.Bridge:return MeshEdit.Build(mesh,d=>DissolveBridge.Bridge(d,segments,twist,taper,reverse));
                case Operation.ConnectVertices:return MeshEdit.Build(mesh,ConnectVertices.Apply);
                case Operation.Weld:
                    var pair=weldPicker.Pair(mesh);
                    MeshEdit.Require(!weldPicker.Enabled||pair!=null,"Elige el origen y el destino en Scene View.");
                    return MeshEdit.Build(mesh,d=>AdvancedWeld.Apply(d,weldMode,weldThreshold,pair));
                case Operation.Align:
                    var reference=referenceMesh==mesh&&mesh.faces.Contains(alignmentReference)?
                        alignmentReference:(FaceMode?mesh.GetSelectedFaces().LastOrDefault():null);
                    return MeshEdit.Build(mesh,d=>Alignment.Apply(d,alignMode,alignAxes,alignSpace,alignAnchor,
                        alignCoordinate,reference,EdgeMode));
                default:return MeshEdit.Build(mesh,d=>
                {
                    if(openingFromFace)
                    {
                        var opening=new FaceOpening(d);
                        bool inward=drag.HasValue&&Vector3.Dot(drag.Value,-MeshEdit.Normal(d.mesh,d.mesh.GetSelectedFaces()[0]))>0;
                        if(opening.TryCut(drag,distance,!inward))return;
                        ExtrudeInset.Extrude(d,ExtrudeInset.Direction.Group,axis,drag.Value.magnitude,1,false,drag);
                        return;
                    }
                    UnityEngine.ProBuilder.Face front=d.mesh.GetSelectedFaces().FirstOrDefault();
                    float travel=drag.HasValue && front!=null?Vector3.Dot(drag.Value,-MeshEdit.Normal(d.mesh,front)):distance;
                    ThroughOpening.Cut(d,width,height,sill,offset,travel);
                });
            }
        }

        private static bool TryDraggingThrough(MeshEdit.Draft draft,Vector3 motion)
        {
            var faces=draft.mesh.GetSelectedFaces();
            if(faces.Length!=1)return false;
            var normal=MeshEdit.Normal(draft.mesh,faces[0]);
            float depth=Vector3.Dot(motion,-normal);
            if(depth<=MeshEdit.Epsilon||(motion+depth*normal).magnitude>Mathf.Max(MeshEdit.Epsilon,depth*.001f))
                return false;
            FaceOpening opening;
            try { opening=new FaceOpening(draft); }
            catch(InvalidOperationException) { return false; }
            return opening.TryCut(motion,0,false);
        }

        private void RefreshPreview(Vector3? drag)
        {
            dirty=false;status=null;isError=false;
            add=remove=Array.Empty<(Vector3,Vector3)>();
            try
            {
                if(Current==Operation.Align&&ObjectMode)
                {
                    var moves=Alignment.ObjectPositions(alignAxes,alignSpace,alignAnchor,alignCoordinate);
                    add=moves.Where(m=>m.from!=m.to).Select(m=>(m.from,m.to)).ToArray();
                    status=$"{add.Length} pivotes para alinear";
                    return;
                }
                using var draft=Build(drag);
                var after=MeshEdit.Lines(draft.mesh).Distinct().ToArray();
                var keys=after.Select(l=>MeshEdit.LineKey(l.a,l.b)).ToHashSet();
                add=after.Where(l=>!draft.beforeKeys.Contains(MeshEdit.LineKey(l.a,l.b)))
                    .Select(l=>(draft.World(l.a),draft.World(l.b))).ToArray();
                remove=draft.before.Where(l=>!keys.Contains(MeshEdit.LineKey(l.a,l.b)))
                    .Select(l=>(draft.World(l.a),draft.World(l.b))).ToArray();
                status=$"{draft.target.faceCount} → {draft.mesh.faceCount} caras";
                if(draft.notice!=null)status+="\n"+draft.notice;
            }
            catch(Exception e) {status=e.Message;isError=true;}
            finally {dirty=false;}
        }

        private void Apply(Vector3? drag)
        {
            try
            {
                string notice=null;
                if(Current==Operation.Align&&ObjectMode)
                    Alignment.ApplyObjects(Alignment.ObjectPositions(alignAxes,alignSpace,alignAnchor,alignCoordinate));
                else
                {
                    using var draft=Build(drag);
                    string name=Current==Operation.ConnectVertices?"Connect Vertices":
                        Current==Operation.Align?"Flatten / Align":Current.ToString();
                    MeshEdit.Apply(draft,name);
                    notice=draft.notice;
                }
                Cancel();
                status=notice==null?"Operación aplicada.":"Operación aplicada. "+notice;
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
            weldPicker.Stop();
            dragging=false;previewCancelled=true;status=null;isError=false;
            add=remove=Array.Empty<(Vector3,Vector3)>();
            Repaint();SceneView.RepaintAll();
        }

        private void ResetParameters()
        {
            amount=.15f;distance=1;tension=.75f;taper=1;width=1;height=2.4f;sill=offset=0;
            segments=1;twist=0;reverse=negative=false;group=uniform=preview=gridSnap=true;
            profile=Chamfer.Profile.Round;miter=Chamfer.Miter.Planar;direction=ExtrudeInset.Direction.Group;
            weldMode=AdvancedWeld.Mode.TargetWeld;weldThreshold=.01f;weldPicker.Stop();
            alignMode=Alignment.Mode.Flatten;alignAxes=Alignment.Axes.Y;alignSpace=Alignment.Space.World;
            alignAnchor=Alignment.Anchor.LastSelected;alignCoordinate=Vector3.zero;referenceMesh=null;alignmentReference=null;
            autoAlignDissolveUV=true;
            openingFromFace=autoThroughOpening=true;
            axis=ExtrudeInset.Axis.X;Changed();
        }

        private void SceneGUI(SceneView view)
        {
            if(!ActiveCategory||!Compatible())return;
            var e=Event.current;
            if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.Escape&&(dragging||weldPicker.Enabled||!previewCancelled))
            {Cancel();e.Use();return;}
            if(Current==Operation.Weld&&weldPicker.Enabled)
            {
                var meshes=Selection.GetFiltered<ProBuilderMesh>(SelectionMode.TopLevel);
                if(meshes.Length==1)
                {
                    if(e.type==EventType.KeyDown&&e.keyCode==KeyCode.Return&&weldPicker.Pair(meshes[0])!=null)
                    {
                        Apply(null);e.Use();return;
                    }
                    if(weldPicker.Draw(view,meshes[0]))Changed();
                }
            }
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
            var face=Current==Operation.ThroughOpening&&openingFromFace?mesh.GetSelectedFaces().FirstOrDefault():null;
            Vector3 inward=face==null?Vector3.zero:
                -mesh.transform.worldToLocalMatrix.transpose.MultiplyVector(MeshEdit.Normal(mesh,face)).normalized;
            if(face!=null&&inward==Vector3.zero)return;
            float depthPerPoint=0;
            for(int i=0;i<(face==null?3:1);i++)
            {
                var orientation=(ExtrudeInset.Axis)i;
                var axis=face==null?ExtrudeInset.AxisVector(orientation):inward;
                if(face==null&&direction==ExtrudeInset.Direction.LocalAxis)axis=mesh.transform.TransformDirection(axis);
                using var scope=new Handles.DrawingScope(face!=null?Color.cyan:i==0?Color.red:i==1?Color.green:Color.cyan);
                var location=pivot+(dragging&&dragAxis==axis?dragDistance*axis:Vector3.zero);
                var basePoint=UnityEditor.HandleUtility.WorldToGUIPoint(location);
                var to=UnityEditor.HandleUtility.WorldToGUIPoint(location+axis*size*.94f);
                bool faceOn=face!=null&&((to-basePoint).sqrMagnitude<196f||dragging&&dragDepthPerPoint>0);
                if(e.type==EventType.Repaint)
                {
                    if(faceOn)
                    {
                        Handles.DotHandleCap(control,location,Quaternion.identity,size*.085f,EventType.Repaint);
                        if(!dragging)Handles.Label(location,"Arrastra hacia arriba para profundizar");
                    }
                    else Handles.ArrowHandleCap(control,location,Quaternion.LookRotation(axis),size*.90f,EventType.Repaint);
                }
                if(!dragging)
                {
                    var from=UnityEditor.HandleUtility.WorldToGUIPoint(location+axis*size*.20f);
                    float hit=faceOn?Vector2.Distance(e.mousePosition,basePoint):
                        UnityEditor.HandleUtility.DistancePointToLineSegment(e.mousePosition,from,to);
                    if(hit>=nearest)continue;
                    nearest=hit;chosen=axis;
                    chosenAxis=face==null?i:Enumerable.Range(0,3).OrderByDescending(k=>Mathf.Abs(axis[k])).First();
                    depthPerPoint=faceOn?size/80f:0;
                }
            }
            if(!dragging&&e.type==EventType.Layout&&chosen!=Vector3.zero)
                UnityEditor.HandleUtility.AddControl(control,0);
            if(!dragging&&e.type==EventType.MouseDown&&e.button==0&&chosen!=Vector3.zero&&GUIUtility.hotControl==0)
            {
                GUIUtility.hotControl=dragControl=control;
                dragging=true;typed="";dragOrigin=pivot;dragAxis=chosen;dragDistance=0;
                dragMouse=e.mousePosition;dragIncrement=EditorSnapSettings.move[chosenAxis];previewCancelled=false;
                dragDepthPerPoint=depthPerPoint;
                e.Use();
            }
            if(dragging&&e.type==EventType.MouseDrag)
            {
                if(typed.Length==0)
                {
                    dragDistance=dragDepthPerPoint>0?(dragMouse.y-e.mousePosition.y)*dragDepthPerPoint:
                        UnityEditor.HandleUtility.CalcLineTranslation(dragMouse,e.mousePosition,dragOrigin,dragAxis);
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
