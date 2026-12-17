using System;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(ItemPickUp)), CanEditMultipleObjects]
public sealed class ItemPickUpEditor : Editor
{
    private const string PositionProperty = "equipPosition";
    private const string RotationProperty = "equipRotation";
    private const string GripKeyPrefix = "SweetDream.ItemPickUp.Grip.";

    [Serializable]
    private struct Grip
    {
        public Vector3 position;
        public Vector3 rotation;
    }

    private void OnEnable()
    {
        Undo.undoRedoPerformed += PreviewGrip;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= PreviewGrip;
    }

    public override void OnInspectorGUI()
    {
        if (DrawDefaultInspector())
            PreviewGrip();

        if (targets.Length != 1 || target is not ItemPickUp item)
            return;

        string key = GetGripKey(item);
        if (string.IsNullOrEmpty(key))
            return;

        if (EditorApplication.isPlaying)
        {
            using (new EditorGUI.DisabledScope(!item.IsEquipped))
                if (GUILayout.Button("Copiar agarre de Play"))
                    CopyGrip(key);
        }
        else if (!string.IsNullOrEmpty(SessionState.GetString(key, string.Empty))
                 && GUILayout.Button("Pegar agarre de Play"))
        {
            PasteGrip(key);
        }
    }

    private void PreviewGrip()
    {
        if (!EditorApplication.isPlaying)
            return;

        foreach (var selection in targets)
            if (selection is ItemPickUp item && item != null)
                item.ApplyEquipPose();

        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    private static string GetGripKey(ItemPickUp item)
    {
        string assetPath = AssetDatabase.GetAssetPath(item.ItemData);
        if (string.IsNullOrEmpty(assetPath))
            return null;

        return GripKeyPrefix + AssetDatabase.AssetPathToGUID(assetPath);
    }

    private void CopyGrip(string key)
    {
        serializedObject.Update();
        var grip = new Grip
        {
            position = serializedObject.FindProperty(PositionProperty).vector3Value,
            rotation = serializedObject.FindProperty(RotationProperty).vector3Value
        };

        SessionState.SetString(key, JsonUtility.ToJson(grip));
    }

    private void PasteGrip(string key)
    {
        var grip = JsonUtility.FromJson<Grip>(SessionState.GetString(key, string.Empty));
        serializedObject.Update();
        serializedObject.FindProperty(PositionProperty).vector3Value = grip.position;
        serializedObject.FindProperty(RotationProperty).vector3Value = grip.rotation;
        serializedObject.ApplyModifiedProperties();
    }
}
