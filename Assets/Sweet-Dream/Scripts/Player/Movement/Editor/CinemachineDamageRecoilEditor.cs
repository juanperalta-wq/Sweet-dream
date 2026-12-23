using Sirenix.OdinInspector.Editor;
using UnityEditor;

/// <summary>
/// Cinemachine registra un editor propio para todas sus extensiones, que tiene
/// prioridad sobre Odin. Este editor hace que la reacción de daño de cámara
/// se dibuje con Odin, igual que CinemachineHeadBob.
/// </summary>
[CustomEditor(typeof(CinemachineDamageRecoil))]
public class CinemachineDamageRecoilEditor : OdinEditor
{
}
