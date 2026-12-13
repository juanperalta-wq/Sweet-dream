using UnityEngine;

/// <summary>
/// Coloca este script en cualquier GameObject que quieras que muestre una descripción cuando el
/// raycast de la cámara lo detecte. El objeto debe estar en el Layer configurado en
/// CameraRaycastDescription -> interactableLayer.
///
/// El brillo al acercarse ya no lo controla este script: lo hace el shader
/// Item_Interactable_Proximity. Los métodos de flash se mantienen vacíos para no romper
/// a los scripts que todavía los llaman.
/// </summary>
public class ObjectDescription : MonoBehaviour
{
    [Header("Descripción")]
    [TextArea(2, 5)]
    [SerializeField] private string description;

    public string GetDescription()
    {
        return description;
    }

    public void ActivarFlash() { }
    public void DesactivarFlash() { }
    public void Agarrar() { }
    public void Soltar() { }
}
