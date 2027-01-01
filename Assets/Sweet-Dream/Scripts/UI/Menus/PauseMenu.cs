using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// Menú de pausa (Esc / Start). Lo añade HUDController sobre el mismo UIDocument.
[DisallowMultipleComponent]
public class PauseMenu : MonoBehaviour
{
    private const string MenuScene = "UI_Inicio";

    private class Item
    {
        public VisualElement view;
        public Action submit;
        public Action<int> adjust;
    }

    // Lo entrega OptionsUI desde el menú principal, porque el nivel puede no tener el mixer cargado.
    public static AudioMixer SharedMixer;

    public bool IsPaused { get; private set; }

    private readonly List<Item> items = new();
    private readonly List<Behaviour> disabled = new();
    private VisualElement overlay;
    private int current;
    private float previousTimeScale = 1f;
    private CursorLockMode previousLock;
    private bool previousCursor;

    private void OnEnable()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        overlay = new VisualElement();
        overlay.AddToClassList("pause");
        overlay.style.display = DisplayStyle.None;
        root.Add(overlay);
    }

    private void OnDisable()
    {
        // Si la escena cambia estando en pausa, no dejar el juego congelado.
        if (IsPaused) Resume();
        overlay?.RemoveFromHierarchy();
    }

    private void Update()
    {
        var kb = Keyboard.current;
        var pad = Gamepad.current;

        if ((kb != null && kb.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame))
        {
            if (IsPaused) Resume();
            else Pause();
            return;
        }

        if (!IsPaused) return;

        bool up = (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)) || (pad != null && pad.dpad.up.wasPressedThisFrame);
        bool down = (kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) || (pad != null && pad.dpad.down.wasPressedThisFrame);
        bool left = (kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)) || (pad != null && pad.dpad.left.wasPressedThisFrame);
        bool right = (kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)) || (pad != null && pad.dpad.right.wasPressedThisFrame);
        bool submit = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) || (pad != null && pad.buttonSouth.wasPressedThisFrame);

        if (up) Select((current + items.Count - 1) % items.Count);
        else if (down) Select((current + 1) % items.Count);
        else if (left) items[current].adjust?.Invoke(-1);
        else if (right) items[current].adjust?.Invoke(1);
        else if (submit) items[current].submit?.Invoke();
    }

    public void Pause()
    {
        if (IsPaused || overlay == null) return;
        // Sin pausa mientras corre la muerte.
        if (PlayerStats.Instance != null && PlayerStats.Instance.Sanity <= 0f) return;

        IsPaused = true;
        previousTimeScale = Time.timeScale;
        previousLock = UnityEngine.Cursor.lockState;
        previousCursor = UnityEngine.Cursor.visible;

        Time.timeScale = 0f;
        AudioListener.pause = true;
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;

        disabled.Clear();
        DisableAll<PlayerInputs>();
        DisableAll<CinemachineInputAxisController>();

        Build();
        overlay.style.display = DisplayStyle.Flex;
    }

    public void Resume()
    {
        if (!IsPaused) return;

        IsPaused = false;
        Time.timeScale = previousTimeScale;
        AudioListener.pause = false;
        UnityEngine.Cursor.lockState = previousLock;
        UnityEngine.Cursor.visible = previousCursor;

        foreach (var behaviour in disabled)
            if (behaviour != null) behaviour.enabled = true;
        disabled.Clear();

        if (overlay != null) overlay.style.display = DisplayStyle.None;
        PlayerPrefs.Save();
    }

    private void DisableAll<T>() where T : Behaviour
    {
        foreach (var behaviour in FindObjectsByType<T>(FindObjectsSortMode.None))
        {
            if (!behaviour.enabled) continue;
            behaviour.enabled = false;
            disabled.Add(behaviour);
        }
    }

    private static string L(string es, string en, string fr)
    {
        int language = PlayerPrefs.GetInt("Language", 0);
        return language == 1 ? en : language == 2 ? fr : es;
    }

    private void Build()
    {
        overlay.Clear();
        items.Clear();

        var title = new Label(L("PAUSA", "PAUSED", "PAUSE"));
        title.AddToClassList("pause-title");
        overlay.Add(title);

        AddItem(() => L("Continuar", "Resume", "Reprendre"), Resume, null);

        var mixer = FindMixer();
        if (mixer != null)
        {
            AddItem(() => L("Volumen", "Volume", "Volume") + "  < " + Mathf.RoundToInt(PlayerPrefs.GetFloat("MasterVolume", 1f) * 100f) + "% >", null, step =>
            {
                float value = Mathf.Clamp01(Mathf.Round(PlayerPrefs.GetFloat("MasterVolume", 1f) * 10f + step) / 10f);
                PlayerPrefs.SetFloat("MasterVolume", value);
                mixer.SetFloat("MasterVolume", value > 0.0001f ? Mathf.Log10(value) * 20f : -80f);
            });
        }

        AddItem(() => L("Sensibilidad", "Sensitivity", "Sensibilité") + "  < x" + PlayerPrefs.GetFloat("MouseSensitivity", 1.5f).ToString("F1") + " >", null, step =>
        {
            float value = Mathf.Clamp(PlayerPrefs.GetFloat("MouseSensitivity", 1.5f) + step * 0.1f, 0.5f, 5f);
            PlayerPrefs.SetFloat("MouseSensitivity", value);
            var manager = FindFirstObjectByType<MouseSensitivityManager>();
            if (manager != null) manager.ApplySensitivity();
        });

        AddItem(() => L("Mostrar HUD", "Show HUD", "Afficher le HUD") + "  < " + (PlayerPrefs.GetInt("Opt_HUD", 1) == 1 ? L("Sí", "On", "Oui") : "No") + " >",
            ToggleHud, _ => ToggleHud());

        AddItem(() => L("Menú principal", "Main menu", "Menu principal"), GoToMenu, null);
        AddItem(() => L("Salir del juego", "Quit game", "Quitter le jeu"), Quit, null);

        Select(0);
    }

    private static void ToggleHud() => PlayerPrefs.SetInt("Opt_HUD", PlayerPrefs.GetInt("Opt_HUD", 1) == 1 ? 0 : 1);

    private void AddItem(Func<string> text, Action submit, Action<int> adjust)
    {
        int index = items.Count;
        var label = new Label(text());
        label.AddToClassList("pause-item");
        var item = new Item { view = label };

        item.adjust = adjust == null ? null : step => { adjust(step); label.text = text(); };
        item.submit = submit == null ? null : () => { submit(); if (label.panel != null) label.text = text(); };

        label.RegisterCallback<PointerEnterEvent>(_ => Select(index));
        label.RegisterCallback<PointerDownEvent>(e =>
        {
            // En las opciones con valor, la mitad izquierda resta y la derecha suma.
            if (item.adjust != null) item.adjust(e.localPosition.x < label.layout.width * 0.5f ? -1 : 1);
            else item.submit?.Invoke();
        });

        items.Add(item);
        overlay.Add(label);
    }

    private void Select(int index)
    {
        current = index;
        for (int i = 0; i < items.Count; i++)
            items[i].view.EnableInClassList("pause-item--selected", i == index);
    }

    private static AudioMixer FindMixer()
    {
        if (SharedMixer != null) return SharedMixer;

        foreach (var mixer in Resources.FindObjectsOfTypeAll<AudioMixer>())
            if (mixer.GetFloat("MasterVolume", out _)) return mixer;
        return null;
    }

    private void GoToMenu()
    {
        Resume();
        UnityEngine.Cursor.lockState = CursorLockMode.None;
        UnityEngine.Cursor.visible = true;
        SceneManager.LoadScene(MenuScene);
    }

    private void Quit()
    {
        Resume();
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}
