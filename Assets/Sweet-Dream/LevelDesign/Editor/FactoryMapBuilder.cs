using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Solid = SweetDream.LevelDesign.FactoryPlan.Solid;

namespace SweetDream.LevelDesign
{
    public sealed class FactoryMapBuilder : EditorWindow
    {
        public const string ScenePath = "Assets/Scenes/SweetDream_Greybox.unity";
        private const string Folder = "Assets/Sweet-Dream/LevelDesign";
        private const string LayoutPath = Folder + "/FactoryMapLayout.asset";
        private const string RootName = "Sweet_Dream_Map";
        private const string Anchor = "Sweet Dream Map Builder";
        private const string SessionKey = "SweetDream.FactoryMap.CreatedObjects";
        private static readonly string[] RoomGroups =
            { "Walls","Floor","Ceiling","Columns","Doorways","Windows","Props","Lighting","VFX" };
        private static readonly string[] PointGroups =
            { "Room_Entry_Points","Enemy_Spawn_Points","Interaction_Points","Door_Reference_Points",
              "Lighting_Reference_Points","VFX_Reference_Points" };

        [SerializeField] private bool labels, grid, showSettings;
        [SerializeField] private int room;
        private Vector2 scroll;
        private Editor layoutInspector;
        private string result;

        [Serializable]
        private sealed class Ownership
        {
            public int root;
            public int[] objects;
        }

        private const string OwnershipPath = Folder + "/FactoryMapOwnership.json";
        private static FactoryMapLayout Layout => AssetDatabase.LoadAssetAtPath<FactoryMapLayout>(LayoutPath);

        [MenuItem("Tools/Sweet Dream/Map Builder")]
        private static void OpenWindow() => GetWindow<FactoryMapBuilder>("Map Builder");

        [InitializeOnLoadMethod]
        private static void RegisterSave() => EditorSceneManager.sceneSaved += RecordOwnership;

        private void OnEnable() => SceneView.duringSceneGui += DrawScene;
        private void OnDisable()
        {
            SceneView.duringSceneGui -= DrawScene;
            if (layoutInspector)
                DestroyImmediate(layoutInspector);
        }

        private void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("Sweet Dream · Factory",EditorStyles.boldLabel);
            if (GUILayout.Button("Open Greybox"))
                Run(() => OpenOrCreateScene());
            var l=Layout;
            if (!l)
            {
                EditorGUILayout.HelpBox("Open Greybox creates the scene and its layout asset.",MessageType.Info);
                EditorGUILayout.EndScrollView();
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate Map")) Run(() => Build(l,false));
                if (GUILayout.Button("Regenerate Map") && Confirm("Rebuild the generated architecture? Manual changes to generated pieces will be replaced. Added objects will be moved out of the map."))
                    Run(() => Build(l,true));
                if (GUILayout.Button("Clear Map") && Confirm("Remove the generated architecture? Added objects will be moved out of the map."))
                    Run(Clear);
            }
            if (GUILayout.Button("Validate Dimensions")) Validate(l,p=>p.dimensions);
            if (GUILayout.Button("Validate Room Overlaps")) Validate(l,p=>p.overlaps);
            if (GUILayout.Button("Validate Connectivity")) Validate(l,p=>p.dimensions.Concat(p.overlaps).Concat(p.connectivity));
            if (GUILayout.Button("Generate Validation Report"))
                Run(() =>
                {
                    var path=EditorUtility.SaveFilePanel("Validation report","","SweetDream_Validacion","md");
                    if (path.Length>0)
                        File.WriteAllText(path,new FactoryPlan(l).Report());
                });

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show Ceilings")) Run(()=>SetCeilings(true));
                if (GUILayout.Button("Hide Ceilings")) Run(()=>SetCeilings(false));
            }
            labels=SceneToggle(labels,"Room Labels");
            grid=SceneToggle(grid,"Grid");
            room=EditorGUILayout.Popup("Room",Mathf.Clamp(room,0,l.rooms.Length-1),l.rooms.Select(r=>r.name).ToArray());
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Select Room"))
                    Run(() =>
                    {
                        var root=FindRoot();
                        if (root)
                            Selection.activeGameObject=root.transform.Find(l.rooms[room].name)?.gameObject;
                    });
                if (GUILayout.Button("Frame Map")) Run(Frame);
            }
            if (!string.IsNullOrEmpty(result))
                EditorGUILayout.HelpBox(result,MessageType.Info);
            showSettings=EditorGUILayout.Foldout(showSettings,"Layout and generation settings",true);
            if (showSettings)
            {
                Editor.CreateCachedEditor(l,null,ref layoutInspector);
                layoutInspector.OnInspectorGUI();
            }
            EditorGUILayout.EndScrollView();
        }

        private static bool Confirm(string message) => EditorUtility.DisplayDialog("Sweet Dream Map Builder",message,"Continue","Cancel");

        private void Run(Action action)
        {
            try { result=null; action(); }
            catch (Exception error) { result=error.Message; }
        }

        private void Validate(FactoryMapLayout l,Func<FactoryPlan,IEnumerable<string>> issues)
        {
            var p=new FactoryPlan(l);
            var messages=issues(p).ToArray();
            result=messages.Length==0 ? "Verification passed." : string.Join("\n",messages);
        }

        private static bool SceneToggle(bool value,string name)
        {
            if (!GUILayout.Button((value?"Hide ":"Show ")+name))
                return value;
            SceneView.RepaintAll();
            return !value;
        }

        private void DrawScene(SceneView view)
        {
            if ((!labels && !grid) || !Layout || !FindRoot())
                return;
            var root=FindRoot().transform;
            var l=Layout;
            using var scope=new Handles.DrawingScope(root.localToWorldMatrix);
            if (grid)
            {
                for (int x=0;x<=l.footprint.x;x++)
                {
                    Handles.color=new Color(.45f,.7f,.85f,x%5==0?.65f:.27f);
                    Handles.DrawLine(new(x,.015f,0),new(x,.015f,l.footprint.y));
                }
                for (int z=0;z<=l.footprint.y;z++)
                {
                    Handles.color=new Color(.45f,.7f,.85f,z%5==0?.65f:.27f);
                    Handles.DrawLine(new(0,.015f,z),new(l.footprint.x,.015f,z));
                }
            }
            if (!labels)
                return;
            foreach (var r in l.rooms)
                Handles.Label(FactoryPlan.At(r.Area.center)+Vector3.up*.65f,r.name.Replace('_',' '));
            var points=root.Find("16_Gameplay_Points");
            if (!points)
                return;
            Paint(points.Find("Player_Spawn"),l.spawnMarker);
            Paint(points.Find("Level_Exit"),l.exitMarker);
            foreach (Transform point in points.Find("Door_Reference_Points"))
                Paint(point,l.doorMarker);
            foreach (Transform group in root)
            {
                var windows=group.Find("Windows");
                if (!windows)
                    continue;
                foreach (Transform point in windows)
                    Paint(point,l.windowMarker);
            }

            void Paint(Transform point,Material material)
            {
                if (!point || !material)
                    return;
                Handles.color=material.color;
                var center=root.InverseTransformPoint(point.position);
                Handles.DrawWireDisc(center,Vector3.up,.29f);
                Handles.DrawLine(center,center+Vector3.up*.35f);
            }
        }

        public static string ValidateDefault()
        {
            var existing=Layout;
            if (existing)
                return new FactoryPlan(existing).Report();
            var l=CreateInstance<FactoryMapLayout>();
            try { return new FactoryPlan(l).Report(); }
            finally { DestroyImmediate(l); }
        }

        public static string CreateInitialGreybox()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) || File.Exists(ScenePath))
                throw new InvalidOperationException("SweetDream_Greybox already exists. Open it from Map Builder.");
            var transient=CreateInstance<FactoryMapLayout>();
            try { RequireValid(new FactoryPlan(Layout ? Layout : transient)); }
            finally { DestroyImmediate(transient); }
            OpenOrCreateScene();
            var l=Layout;
            Build(l,false);
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Could not save the greybox.");
            Frame();
            return new FactoryPlan(l).Report();
        }

        private static void OpenOrCreateScene()
        {
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
            {
                if (File.Exists(ScenePath))
                    scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Additive);
                else
                {
                    GetOrCreateLayout();
                    scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
                    SceneManager.SetActiveScene(scene);
                    var camera=new GameObject("Camera de revisión").AddComponent<Camera>();
                    camera.tag="MainCamera";
                    camera.transform.SetPositionAndRotation(new Vector3(5.3f,1.65f,2.1f),Quaternion.Euler(0,32,0));
                    camera.nearClipPlane=.08f;
                    camera.farClipPlane=160;
                    camera.clearFlags=CameraClearFlags.SolidColor;
                    camera.backgroundColor=new Color(.20f,.24f,.30f);
                    var sun=new GameObject("Luz provisional").AddComponent<Light>();
                    sun.type=LightType.Directional;
                    sun.intensity=1.15f;
                    sun.transform.rotation=Quaternion.Euler(50,-32,0);
                    RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
                    RenderSettings.ambientLight=new Color(.70f,.72f,.75f);
                    if (!EditorSceneManager.SaveScene(scene,ScenePath))
                        throw new InvalidOperationException("Could not create the greybox scene.");
                }
            }
            SceneManager.SetActiveScene(scene);
        }

        private static FactoryMapLayout GetOrCreateLayout()
        {
            if (Layout)
                return Layout;
            var l=CreateInstance<FactoryMapLayout>();
            AssetDatabase.CreateAsset(l,LayoutPath);
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if (!shader)
                throw new InvalidOperationException("URP/Lit shader unavailable.");
            var materialFolder=Folder+"/GreyboxMaterials";
            if (!AssetDatabase.IsValidFolder(materialFolder))
                AssetDatabase.CreateFolder(Folder,"GreyboxMaterials");

            Material Make(string name,Color color)
            {
                string path=materialFolder+"/"+name+".mat";
                var existing=AssetDatabase.LoadAssetAtPath<Material>(path);
                if (existing)
                    return existing;
                var m=new Material(shader) { color=color };
                m.SetFloat("_Smoothness",.18f);
                AssetDatabase.CreateAsset(m,path);
                return m;
            }

            l.outsideMaterial=Make("01 Exterior",new(.30f,.33f,.38f));
            l.insideMaterial=Make("02 Interior",new(.68f,.70f,.73f));
            l.floorMaterial=Make("03 Suelo",new(.43f,.46f,.50f));
            l.ceilingMaterial=Make("04 Techo",new(.76f,.78f,.81f));
            l.columnMaterial=Make("05 Columnas",new(.26f,.29f,.33f));
            l.doorMarker=Make("06 Referencia puerta",new(1,.74f,.14f));
            l.windowMarker=Make("07 Referencia ventana",new(.18f,.63f,1));
            l.spawnMarker=Make("08 Referencia inicio",new(.26f,.90f,.40f));
            l.exitMarker=Make("09 Referencia salida",new(.95f,.25f,.24f));
            EditorUtility.SetDirty(l);
            AssetDatabase.SaveAssetIfDirty(l);
            return l;
        }

        private static void RequireValid(FactoryPlan plan)
        {
            if (!plan.Valid)
                throw new InvalidOperationException(string.Join("\n",plan.dimensions.Concat(plan.overlaps).Concat(plan.connectivity)));
        }

        private static void Build(FactoryMapLayout l,bool replace)
        {
            var scene=SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded || SceneManager.GetActiveScene()!=scene)
                throw new InvalidOperationException("Activate SweetDream_Greybox before building.");
            var old=FindRoot();
            if (old && !replace)
                throw new InvalidOperationException("The map already exists. Use Regenerate Map to rebuild it.");
            var plan=new FactoryPlan(l);
            RequireValid(plan);

            Undo.IncrementCurrentGroup();
            int undo=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Build Sweet Dream architecture");
            GameObject root=null;
            try
            {
                root=new GameObject(RootName);
                Generate(root,plan);
                if (old)
                    RemoveGenerated(old);
                var objects=root.GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject.GetInstanceID()).ToArray();
                SessionState.SetString(SessionKey,JsonUtility.ToJson(new Ownership {root=root.GetInstanceID(),objects=objects}));
                Undo.RegisterCreatedObjectUndo(root,"Build Sweet Dream architecture");
                Undo.CollapseUndoOperations(undo);
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject=root;
            }
            catch
            {
                if (root)
                    DestroyImmediate(root);
                Undo.RevertAllDownToGroup(undo);
                throw;
            }
        }

        private static GameObject FindRoot()
        {
            var scene=SceneManager.GetSceneByPath(ScenePath);
            return scene.IsValid() && scene.isLoaded ? scene.GetRootGameObjects().FirstOrDefault(g=>g.name==RootName) : null;
        }

        private static void Clear()
        {
            var root=FindRoot();
            if (!root)
                return;
            Undo.IncrementCurrentGroup();
            int group=Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Clear Sweet Dream architecture");
            RemoveGenerated(root);
            Undo.CollapseUndoOperations(group);
        }

        private static void RecordOwnership(Scene scene)
        {
            if (scene.path!=ScenePath)
                return;
            var root=FindRoot();
            var session=SessionOwnership();
            if (!root || session==null || session.root!=root.GetInstanceID())
                return;
            var generated=new HashSet<int>(session.objects);
            string[] ids=root.GetComponentsInChildren<Transform>(true).Select(t=>t.gameObject)
                .Where(g=>generated.Contains(g.GetInstanceID()))
                .Select(g=>GlobalObjectId.GetGlobalObjectIdSlow(g).ToString()).ToArray();
            string json=JsonUtility.ToJson(new SavedOwnership { ids=ids },true);
            if (!File.Exists(OwnershipPath) || File.ReadAllText(OwnershipPath)!=json)
            {
                File.WriteAllText(OwnershipPath,json);
                AssetDatabase.ImportAsset(OwnershipPath);
            }
        }

        [Serializable]
        private sealed class SavedOwnership { public string[] ids; }

        private static Ownership SessionOwnership() =>
            JsonUtility.FromJson<Ownership>(SessionState.GetString(SessionKey,"{}"));

        private static void RemoveGenerated(GameObject root)
        {
            if (!root.transform.Find(Anchor))
                throw new InvalidOperationException("The named root is not owned by Map Builder.");
            var session=SessionOwnership();
            var saved=File.Exists(OwnershipPath) ? JsonUtility.FromJson<SavedOwnership>(File.ReadAllText(OwnershipPath)) : null;
            // Saved scene IDs identify generated objects after reopening the project.
            var ids=new HashSet<string>(saved?.ids ?? Array.Empty<string>());
            var instances=new HashSet<int>(session!=null && session.root==root.GetInstanceID()
                ? session.objects : Array.Empty<int>());

            bool Owned(Transform t) => instances.Contains(t.gameObject.GetInstanceID()) ||
                ids.Contains(GlobalObjectId.GetGlobalObjectIdSlow(t.gameObject).ToString());
            if (!Owned(root.transform))
                throw new InvalidOperationException("Ownership data is unavailable. The map was left untouched.");
            var additions=root.GetComponentsInChildren<Transform>(true).Where(t=>t!=root.transform &&
                !Owned(t) && Owned(t.parent)).ToArray();
            foreach (var t in additions)
                Undo.SetTransformParent(t,null,"Preserve added objects");
            Undo.DestroyObjectImmediate(root);
        }

        private static Transform Node(Transform parent,string name,Vector3 position=default)
        {
            var node=new GameObject(name).transform;
            node.SetParent(parent,false);
            node.localPosition=position;
            return node;
        }

        private static void Generate(GameObject root,FactoryPlan plan)
        {
            var l=plan.layout;
            Node(root.transform,Anchor).tag="EditorOnly";
            var parent=new Dictionary<int,Transform>
            {
                [FactoryPlan.Outside]=Node(root.transform,"00_Exterior"),
            };
            for(int i=0;i<l.rooms.Length;i++)
                parent[i]=Node(root.transform,l.rooms[i].name);
            parent[FactoryPlan.Corridors]=Node(root.transform,"14_Pasillos");
            parent[FactoryPlan.Shared]=Node(root.transform,"15_Estructuras_Compartidas");
            foreach(var transform in parent.Values)
                foreach(var name in RoomGroups)
                    Node(transform,name);

            Transform Group(Solid s)=>parent[s.room].Find(s.group);
            Material Finish(Solid s)=>s.group switch
            {
                "Columns"=>l.columnMaterial,
                "Floor"=>l.floorMaterial,
                "Ceiling"=>l.ceilingMaterial,
                _=>s.room==FactoryPlan.Outside ? l.outsideMaterial : l.insideMaterial
            };
            foreach (var obj in new FactoryCells(plan.structure,plan.cuts,true).Make(Group,Finish,l.colliders)) { }
            foreach (var obj in new FactoryCells(plan.floors,Array.Empty<Solid>(),false).Make(Group,Finish,l.colliders)) { }
            if (l.ceilings)
            {
                var cuts=plan.ceilings.Where(s=>s.group=="Cut").ToArray();
                foreach (var obj in new FactoryCells(plan.ceilings.Where(s=>s.group!="Cut"),cuts,false).Make(Group,Finish,l.colliders)) { }
            }

            var points=Node(root.transform,"16_Gameplay_Points");
            foreach(var name in PointGroups)
                Node(points,name);
            if(!l.markers)
                return;
            Node(points,"Player_Spawn",plan.Spawn).rotation=Quaternion.Euler(0,30,0);
            Node(points,"Level_Exit",plan.Exit).rotation=Quaternion.Euler(0,180,0);
            foreach(var a in plan.apertures)
            {
                var group=a.opening.window?"Windows":"Doorways";
                var position=a.center+Vector3.up*a.cut.min.y;
                Node(parent[a.opening.room].Find(group),a.opening.name,position).rotation=Quaternion.LookRotation(a.normal);
                if(a.opening.window)
                    continue;
                Node(points.Find("Door_Reference_Points"),a.opening.name,a.center).rotation=Quaternion.LookRotation(a.normal);
                Node(points.Find("Room_Entry_Points"),a.opening.name,a.center-a.normal*.75f).rotation=Quaternion.LookRotation(-a.normal);
            }

            for(int i=0;i<l.rooms.Length;i++)
            {
                string name=l.rooms[i].name;
                var a=l.rooms[i].Area;
                Vector3 center=plan.Center(i);
                float h=l.rooms[i].highCeiling?l.productionHeight:l.wallHeight;
                Node(points.Find("Lighting_Reference_Points"),name,center+Vector3.up*(h-.40f)).rotation=Quaternion.Euler(90,0,0);
                Node(points.Find("VFX_Reference_Points"),name,center+Vector3.up*2.5f);
                if(i!=0 && i!=12)
                    Node(points.Find("Enemy_Spawn_Points"),name,new(a.xMin+a.width*.3f,0,a.yMin+a.height*.65f));
                Node(points.Find("Interaction_Points"),name,new(a.xMax-1,1.10f,a.yMin+a.height*.35f));
            }
        }

        private static void SetCeilings(bool visible)
        {
            var root=FindRoot();
            if(!root)
                return;
            foreach(Transform group in root.transform)
            {
                var ceiling=group.Find("Ceiling");
                if(!ceiling)
                    continue;
                if(visible)
                    SceneVisibilityManager.instance.Show(ceiling.gameObject,true);
                else
                    SceneVisibilityManager.instance.Hide(ceiling.gameObject,true);
            }
            SceneView.RepaintAll();
        }

        private static void Frame()
        {
            var root=FindRoot();
            var l=Layout;
            if(root && l && SceneView.lastActiveSceneView)
                SceneView.lastActiveSceneView.Frame(new Bounds(new Vector3(l.footprint.x/2,2,l.footprint.y/2),
                    new Vector3(l.footprint.x,l.productionHeight,l.footprint.y)),false);
        }
    }
}
