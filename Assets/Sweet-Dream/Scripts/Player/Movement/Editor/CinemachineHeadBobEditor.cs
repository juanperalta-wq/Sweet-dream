using Sirenix.OdinInspector.Editor;
using UnityEditor;

/// <summary>
/// Cinemachine registra un editor propio para todas sus extensiones, que tiene
/// prioridad sobre Odin. Este editor hace que el head bob se dibuje con Odin.
/// </summary>
[CustomEditor(typeof(CinemachineHeadBob))]
public class CinemachineHeadBobEditor : OdinEditor
{
}
