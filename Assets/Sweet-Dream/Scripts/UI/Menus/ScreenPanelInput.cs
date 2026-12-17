using UnityEngine;
using UnityEngine.UIElements;

// Lleva el mouse sobre la pantalla 3D del monitor hacia el panel de UI Toolkit dibujado en la textura.
[RequireComponent(typeof(UIDocument))]
public class ScreenPanelInput : MonoBehaviour
{
    [SerializeField] private MainMenu menu;
    [SerializeField] private ScreenPointer pointer;

    private PanelSettings settings;
    public Vector2 LastInput;
    public int CallCount;

    private void OnEnable()
    {
        var doc = GetComponent<UIDocument>();
        settings = doc.panelSettings;
        if (settings != null) settings.SetScreenToPanelSpaceFunction(Convert);
    }

    private void OnDisable()
    {
        if (settings != null) settings.SetScreenToPanelSpaceFunction(null);
    }

    private Vector2 Convert(Vector2 screenPosition)
    {
        var invalid = new Vector2(float.NaN, float.NaN);
        LastInput = screenPosition; CallCount++;
        if (menu == null || pointer == null || menu.State != MainMenu.MenuState.Screen) return invalid;
        Camera cam = Camera.main;
        if (cam == null || settings == null || settings.targetTexture == null) return invalid;
        Vector2 uv;
        screenPosition.y = Screen.height - screenPosition.y; // UI Toolkit entrega Y con origen arriba
        if (!pointer.TryGetUV(cam.ScreenPointToRay(screenPosition), out uv)) return invalid;
        var rt = settings.targetTexture;
        return new Vector2(uv.x * rt.width, (1f - uv.y) * rt.height);
    }
}
