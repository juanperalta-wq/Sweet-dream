using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

[RequireComponent(typeof(UIDocument))]
public class OptionsUI : MonoBehaviour
{
    [SerializeField] private MainMenu menu;
    [SerializeField] private bool screenMode;
    [SerializeField] private UnityEngine.Audio.AudioMixer mainMixer;
    
    
    

    private enum Tab { General, Sound, Controls, Credits, Idle }

    private VisualElement root;
    private Tab tab = Tab.General;
    private bool kbMode = true;
    private bool wasOpen;
    private int pendingMode;
    private bool prefsDirty;
    private float saveAfter;
    private MouseSensitivityManager sensitivityManager;

    private void QueueSave()
    {
        prefsDirty = true;
        saveAfter = Time.unscaledTime + 0.4f;
    }

    private void SavePending()
    {
        if (!prefsDirty) return;

        PlayerPrefs.Save();
        prefsDirty = false;
    }

    private void OnDisable() => SavePending();

    private void OnApplicationPause(bool paused)
    {
        if (paused) SavePending();
    }
    private int pendingRes;
    private List<Vector2Int> resolutions = new List<Vector2Int>();

    private int Lang => PlayerPrefs.GetInt("Language", 0);
    private string L(string es, string en, string fr) { int l = Lang; return l == 1 ? en : (l == 2 ? fr : es); }

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement.Q<VisualElement>("options");
        BuildResolutions();
        wasOpen = false;
        root.style.display = DisplayStyle.None; ApplyAllVolumes(); StartCoroutine(InitLanguage());
        if (screenMode) { root.style.display = DisplayStyle.Flex; root.AddToClassList("screen"); tab = Tab.Idle; Build(); }
    }

    // El AudioMixer ignora SetFloat durante Awake/OnEnable, así que se re-aplica aquí.
    private void Start() => ApplyAllVolumes();

    
private void Update()
    {
        if (prefsDirty && Time.unscaledTime >= saveAfter) SavePending();
        if (root == null || menu == null) return;
        if (screenMode)
        {
            Tab want = (menu.State == MainMenu.MenuState.Screen && menu.CurrentTab >= 0) ? (Tab)menu.CurrentTab : Tab.Idle;
            if (want != tab) { tab = want; Build(); }
            if (menu.State == MainMenu.MenuState.Screen && Keyboard.current != null)
            {
                if (Keyboard.current.rKey.wasPressedThisFrame) ResetAll();
                if (Keyboard.current.aKey.wasPressedThisFrame && tab == Tab.General) ApplyScreen();
            }
            return;
        }
        bool open = menu.OptionsOpen;
        root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
        if (open && !wasOpen) { tab = Tab.General; ApplyGrain(); Build(); }
        wasOpen = open;
        if (!open || Keyboard.current == null) return;
        if (Keyboard.current.rKey.wasPressedThisFrame) ResetAll();
        if (Keyboard.current.aKey.wasPressedThisFrame && tab == Tab.General) ApplyScreen();
    }

    // ---------- datos ----------
    private void BuildResolutions()
    {
        resolutions.Clear();
        foreach (var r in Screen.resolutions)
        {
            var v = new Vector2Int(r.width, r.height);
            if (!resolutions.Contains(v)) resolutions.Add(v);
        }
        if (resolutions.Count == 0) resolutions.Add(new Vector2Int(Screen.width, Screen.height));
        pendingRes = 0;
        for (int i = 0; i < resolutions.Count; i++)
            if (resolutions[i].x == Screen.width && resolutions[i].y == Screen.height) pendingRes = i;
        var m = Screen.fullScreenMode;
        pendingMode = m == FullScreenMode.Windowed ? 1 : (m == FullScreenMode.FullScreenWindow ? 2 : 0);
    }

    private string ResText(Vector2Int v)
    {
        int g = Gcd(v.x, v.y);
        return v.x + " × " + v.y + " (" + (v.x / g) + ":" + (v.y / g) + ")";
    }
    private int Gcd(int a, int b) { while (b != 0) { int t = a % b; a = b; b = t; } return Mathf.Max(1, a); }

    private bool GetFlag(string key, bool def) { return PlayerPrefs.GetInt(key, def ? 1 : 0) == 1; }
    private void SetFlag(string key, bool v) { PlayerPrefs.SetInt(key, v ? 1 : 0); QueueSave(); }

    private void ApplyGrain()
    {
        bool enabledGrain = GetFlag("Opt_Grain", true);
        var controller = FindFirstObjectByType<PostProcessingController>(FindObjectsInactive.Include);
        if (controller != null)
        {
            controller.SetFilmGrainEnabled(enabledGrain);
            return;
        }
        // Respaldo si todavía no hay Player en escena (menú principal).
        foreach (var vol in FindObjectsByType<Volume>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (vol.profile != null && vol.profile.TryGet(out FilmGrain g))
                g.active = enabledGrain;
        }
    }

    private void ApplyScreen()
    {
        FullScreenMode mode = pendingMode == 1 ? FullScreenMode.Windowed : (pendingMode == 2 ? FullScreenMode.FullScreenWindow : FullScreenMode.ExclusiveFullScreen);
        var r = resolutions[Mathf.Clamp(pendingRes, 0, resolutions.Count - 1)];
        Screen.SetResolution(r.x, r.y, mode);
    }

    private void ResetAll()
    {
        SetVolume("MasterVolume", 1f); SetVolume("MusicVolume", 1f); SetVolume("SFXVolume", 1f);
        ApplySensitivity(1.5f);
        SetLocale(0);
        SetFlag("Opt_VSync", true); SetFlag("Opt_HUD", true); SetFlag("Opt_Subs", true); SetFlag("Opt_Grain", true);
        QualitySettings.vSyncCount = 1;
        ApplyGrain();
        Build();
    }

    // ---------- audio e idioma (sin Canvas viejo) ----------
    private void SetVolume(string key, float value)
    {
        PlayerPrefs.SetFloat(key, value);
        QueueSave();
        ApplyMixerVolume(key, value);
    }

    private void ApplyMixerVolume(string key, float value)
    {
        if (mainMixer == null) return;
        float dB = value > 0.0001f ? Mathf.Log10(value) * 20f : -80f;
        mainMixer.SetFloat(key, dB);
    }

    private void ApplyAllVolumes()
    {
        foreach (var k in new[] { "MasterVolume", "MusicVolume", "SFXVolume" })
            ApplyMixerVolume(k, PlayerPrefs.GetFloat(k, 1f));
    }

    private System.Collections.IEnumerator InitLanguage()
    {
        yield return UnityEngine.Localization.Settings.LocalizationSettings.InitializationOperation;
        SetLocale(PlayerPrefs.GetInt("Language", 0), persist: false);
        if (root != null && root.style.display == DisplayStyle.Flex) Build();
    }

    private void SetLocale(int index, bool persist = true)
    {
        if (persist)
        {
            PlayerPrefs.SetInt("Language", index);
            QueueSave();
        }
        var locales = UnityEngine.Localization.Settings.LocalizationSettings.AvailableLocales.Locales;
        if (index >= 0 && index < locales.Count) UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale = locales[index];
    }

    private void ApplySensitivity(float v)
    {
        PlayerPrefs.SetFloat("MouseSensitivity", v);
        QueueSave();
        
        if (sensitivityManager == null)
            sensitivityManager = FindFirstObjectByType<MouseSensitivityManager>();
        if (sensitivityManager != null) sensitivityManager.ApplySensitivity();
    }

    // ---------- helpers de UI ----------
    private VisualElement E(string cls, VisualElement parent)
    {
        var e = new VisualElement();
        foreach (var c in cls.Split(' ')) if (c.Length > 0) e.AddToClassList(c);
        if (parent != null) parent.Add(e);
        return e;
    }

    private Label Lb(string text, string cls, VisualElement parent)
    {
        var l = new Label(text);
        l.pickingMode = PickingMode.Ignore;
        foreach (var c in cls.Split(' ')) if (c.Length > 0) l.AddToClassList(c);
        if (parent != null) parent.Add(l);
        return l;
    }

    private VisualElement Row(VisualElement parent, string icon, string label)
    {
        var row = E("o-row", parent);
        if (icon != null) { var ic = E("o-row-icon " + icon, row); ic.pickingMode = PickingMode.Ignore; }
        Lb(label, "o-row-label", row);
        return row;
    }

    private void Stepper(VisualElement parent, string icon, string label, Func<string> text, Action<int> step)
    {
        var row = Row(parent, icon, label);
        var st = E("o-step", row);
        var left = E("o-stepbtn ic-arrow-l", st);
        var box = Lb(text(), "o-valuebox", st);
        var right = E("o-stepbtn ic-arrow-r", st);
        left.RegisterCallback<ClickEvent>(e => { step(-1); box.text = text(); });
        right.RegisterCallback<ClickEvent>(e => { step(1); box.text = text(); });
    }

    private void SliderRow(VisualElement parent, string icon, string label, float min, float max, float value, Action<float> onChange, Func<float, string> fmt)
    {
        var row = Row(parent, icon, label);
        var s = new Slider(min, max);
        s.AddToClassList("o-slider");
        s.SetValueWithoutNotify(value);
        var pct = Lb(fmt(value), "o-pct", null);
        var tracker = s.Q<VisualElement>(null, "unity-base-slider__tracker");
        VisualElement fill = null;
        if (tracker != null) { fill = E("o-fill", tracker); fill.pickingMode = PickingMode.Ignore; }
        Action<float> upd = v => { if (fill != null) fill.style.width = Length.Percent(Mathf.InverseLerp(min, max, v) * 100f); pct.text = fmt(v); };
        upd(value);
        s.RegisterValueChangedCallback(e => { onChange(e.newValue); upd(e.newValue); });
        row.Add(s);
        row.Add(pct);
    }

    private void Check(VisualElement parent, string label, bool value, Action<bool> onChange)
    {
        var row = Row(parent, null, label);
        var box = E("o-check", row);
        E("o-check-mark", box).pickingMode = PickingMode.Ignore;
        if (value) box.AddToClassList("o-check--on");
        bool state = value;
        box.RegisterCallback<ClickEvent>(e => { state = !state; if (state) box.AddToClassList("o-check--on"); else box.RemoveFromClassList("o-check--on"); onChange(state); });
    }

    // ---------- construccion ----------
    private void SetTab(Tab t)
    {
        tab = t;
        if (menu != null)
        {
            if (t == Tab.General) menu.PlayClick();
            else if (t == Tab.Sound) menu.PlayClick();
            else if (t == Tab.Controls) menu.PlayClick();
            else menu.PlayClick();
        }
        Build();
    }

    private void Build()
    {
        root.Clear();
        if (screenMode) { BuildScreen(); return; }
        root.EnableInClassList("theme-cyan", tab == Tab.Sound);
        E("shade", root).pickingMode = PickingMode.Ignore;
        var logo = Lb("Sweet\nDream", "o-logo typewriter", root);
        var tag = E("o-tag", root); tag.pickingMode = PickingMode.Ignore;
        Lb(L("OPCIONES", "OPTIONS", "OPTIONS"), "o-tag-text typewriter", tag);

        var tabs = E("o-tabs", root);
        AddTab(tabs, Tab.General, "ic-gear", L("GENERAL", "GENERAL", "GÉNÉRAL"));
        AddTab(tabs, Tab.Sound, "ic-speaker", L("SONIDOS", "SOUND", "SON"));
        AddTab(tabs, Tab.Controls, "ic-gamepad", L("CONTROLES", "CONTROLS", "COMMANDES"));
        AddTab(tabs, Tab.Credits, "ic-people", L("CRÉDITOS", "CREDITS", "CRÉDITS"));

        var panel = E("o-panel" + (tab == Tab.Sound ? " o-panel--short" : ""), root);
        string title; string icon;
        if (tab == Tab.General) { title = L("GENERAL", "GENERAL", "GÉNÉRAL"); icon = "ic-gear"; }
        else if (tab == Tab.Sound) { title = L("SONIDOS", "SOUND", "SON"); icon = "ic-speaker"; }
        else if (tab == Tab.Controls) { title = L("CONTROLES", "CONTROLS", "COMMANDES"); icon = "ic-gamepad"; }
        else { title = L("CRÉDITOS", "CREDITS", "CRÉDITS"); icon = "ic-people"; }
        var head = E("o-head", panel);
        E("o-head-icon " + icon, head).pickingMode = PickingMode.Ignore;
        Lb(title, "o-head-text", head);
        var body = E("o-body", panel);

        if (tab == Tab.General) BuildGeneral(body);
        else if (tab == Tab.Sound) BuildSound(body);
        else if (tab == Tab.Controls) BuildControls(body);
        else BuildCredits(body);

        BuildFooter();
    }

    private void BuildScreen()
    {
        root.EnableInClassList("theme-cyan", tab == Tab.Sound);
        var panel = E("o-panel", root);
        string title = tab == Tab.General ? L("GENERAL", "GENERAL", "GÉNÉRAL") : tab == Tab.Sound ? L("SONIDOS", "SOUND", "SON") : tab == Tab.Controls ? L("CONTROLES", "CONTROLS", "COMMANDES") : tab == Tab.Credits ? L("CRÉDITOS", "CREDITS", "CRÉDITS") : "SWEET DREAM OS";
        string icon = tab == Tab.General ? "ic-gear" : tab == Tab.Sound ? "ic-speaker" : tab == Tab.Controls ? "ic-gamepad" : tab == Tab.Credits ? "ic-people" : "ic-monitor";
        var head = E("o-head", panel);
        E("o-head-icon " + icon, head).pickingMode = PickingMode.Ignore;
        Lb(title, "o-head-text", head);
        var body = E("o-body", panel);
        if (tab == Tab.General) BuildGeneral(body);
        else if (tab == Tab.Sound) BuildSound(body);
        else if (tab == Tab.Controls) BuildControls(body);
        else if (tab == Tab.Credits) BuildCredits(body);
        else
        {
            var c = E("o-idle", body);
            Lb(L("Elige un casete", "Choose a tape", "Choisis une cassette"), "o-idle-text typewriter", c);
            Lb("_", "o-idle-cursor typewriter", c);
        }
        BuildFooterScreen(panel);
    }

    private void BuildFooterScreen(VisualElement panel)
    {
        var f = E("o-footer", panel);
        var left = E("o-fgroup", f);
        var back = E("o-fitem", left); back.style.marginLeft = 0;
        Lb("ESC", "o-key", back); Lb(L("Volver", "Back", "Retour"), "o-fl", back);
        back.RegisterCallback<ClickEvent>(e => menu.HandleCancel());
        if (tab == Tab.Idle) return;
        var right = E("o-fgroup", f);
        var reset = E("o-fitem", right);
        Lb("R", "o-key", reset); Lb(L("Restablecer", "Reset", "Réinit."), "o-fl", reset);
        reset.RegisterCallback<ClickEvent>(e => ResetAll());
        if (tab == Tab.General)
        {
            var apply = E("o-fitem", right);
            Lb("A", "o-key", apply); Lb(L("Aplicar", "Apply", "Appliquer"), "o-fl", apply);
            apply.RegisterCallback<ClickEvent>(e => ApplyScreen());
        }
    }

    private void AddTab(VisualElement parent, Tab t, string icon, string text)
    {
        var b = E("o-tab" + (tab == t ? " o-tab--on" : ""), parent);
        var marker = Lb("►", "o-marker typewriter" + (tab == t ? " o-marker--on" : ""), b);
        E("o-tab-icon " + icon, b).pickingMode = PickingMode.Ignore;
        Lb(text, "o-tab-text", b);
        b.RegisterCallback<ClickEvent>(e => SetTab(t));
    }

    private void BuildGeneral(VisualElement body)
    {
        string[] langs = { "Español", "English", "Français" };
        Stepper(body, "ic-globe", L("Idioma", "Language", "Langue"), () => langs[Mathf.Clamp(Lang, 0, 2)], d =>
        {
            int idx = (Lang + d + 3) % 3;
            SetLocale(idx);
            root.schedule.Execute(Build);
        });
        string[] modes = { L("Pantalla completa", "Fullscreen", "Plein écran"), L("Ventana", "Windowed", "Fenêtré"), L("Sin bordes", "Borderless", "Sans bordures") };
        Stepper(body, "ic-monitor", L("Modo de pantalla", "Display mode", "Mode d'affichage"), () => modes[pendingMode], d => { pendingMode = (pendingMode + d + 3) % 3; });
        Stepper(body, "ic-expand", L("Resolución", "Resolution", "Résolution"), () => ResText(resolutions[Mathf.Clamp(pendingRes, 0, resolutions.Count - 1)]), d => { pendingRes = (pendingRes + d + resolutions.Count) % resolutions.Count; });
        SliderRow(body, "ic-sun", L("Sensibilidad", "Sensitivity", "Sensibilité"), 0.5f, 5f, PlayerPrefs.GetFloat("MouseSensitivity", 1.5f), v => ApplySensitivity(v), v => "x" + v.ToString("F1"));
        Check(body, "V-Sync", GetFlag("Opt_VSync", true) , v => { SetFlag("Opt_VSync", v); QualitySettings.vSyncCount = v ? 1 : 0; });
        Check(body, L("Mostrar HUD", "Show HUD", "Afficher le HUD"), GetFlag("Opt_HUD", true), v => SetFlag("Opt_HUD", v));
        Check(body, L("Subtítulos", "Subtitles", "Sous-titres"), GetFlag("Opt_Subs", true), v => SetFlag("Opt_Subs", v));
        Check(body, L("Efecto de grano (Film Grain)", "Film grain effect", "Effet de grain"), GetFlag("Opt_Grain", true), v => { SetFlag("Opt_Grain", v); ApplyGrain(); });
    }

    private void BuildSound(VisualElement body)
    {
        Func<float, string> pct = v => Mathf.RoundToInt(v * 100f) + "%";
        SliderRow(body, "ic-speaker", L("Volumen General", "Master Volume", "Volume général"), 0f, 1f, PlayerPrefs.GetFloat("MasterVolume", 1f), v => { SetVolume("MasterVolume", v); }, pct);
        SliderRow(body, "ic-note", L("Música", "Music", "Musique"), 0f, 1f, PlayerPrefs.GetFloat("MusicVolume", 1f), v => { SetVolume("MusicVolume", v); }, pct);
        SliderRow(body, "ic-star", L("Efectos de Sonido", "Sound Effects", "Effets sonores"), 0f, 1f, PlayerPrefs.GetFloat("SFXVolume", 1f), v => { SetVolume("SFXVolume", v); }, pct);
    }

    private void BuildControls(VisualElement body)
    {
        var tabs = E("o-tabs2", body);
        AddSubTab(tabs, true, "ic-keyboard", L("Teclado y Ratón", "Keyboard & Mouse", "Clavier et souris"));
        AddSubTab(tabs, false, "ic-gamepad", L("Mando (Gamepad)", "Gamepad", "Manette"));
        var th = E("o-th", body);
        Lb(L("ACCIÓN", "ACTION", "ACTION"), "o-th-l", th);
        Lb(kbMode ? L("TECLA", "KEY", "TOUCHE") : L("BOTÓN", "BUTTON", "BOUTON"), "o-th-r", th);
        var sv = new ScrollView(ScrollViewMode.Vertical);
        sv.style.height = screenMode ? 350 : 520;
        sv.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        body.Add(sv);
        string[][] kb = {
            new[] { L("Moverse", "Move", "Se déplacer"), "W A S D" },
            new[] { L("Mirar", "Look", "Regarder"), L("Ratón", "Mouse", "Souris") },
            new[] { L("Correr", "Sprint", "Courir"), "Shift" },
            new[] { L("Saltar", "Jump", "Sauter"), L("Espacio", "Space", "Espace") },
            new[] { L("Agacharse", "Crouch", "S'accroupir"), "C" },
            new[] { L("Interactuar / Usar", "Interact / Use", "Interagir"), "E" },
            new[] { L("Usar linterna", "Flashlight", "Lampe torche"), L("Clic der.", "Right click", "Clic droit") },
            new[] { L("Tomar foto", "Take photo", "Prendre une photo"), L("Clic izq.", "Left click", "Clic gauche") },
            new[] { L("Cambiar objeto", "Switch item", "Changer d'objet"), "1 - 6" },
            new[] { L("Inventario / Ordenar", "Inventory / Sort", "Inventaire"), "Tab" },
            new[] { L("Soltar objeto", "Drop item", "Lâcher l'objet"), "Q" },
            new[] { L("Pausar / Volver", "Pause / Back", "Pause / Retour"), "Esc" }
        };
        string[][] pad = {
            new[] { L("Moverse", "Move", "Se déplacer"), L("Stick izq.", "Left stick", "Stick gauche") },
            new[] { L("Mirar", "Look", "Regarder"), L("Stick der.", "Right stick", "Stick droit") },
            new[] { L("Correr", "Sprint", "Courir"), "L3" },
            new[] { L("Saltar", "Jump", "Sauter"), "A" },
            new[] { L("Agacharse", "Crouch", "S'accroupir"), "B" },
            new[] { L("Usar linterna", "Flashlight", "Lampe torche"), "RT" },
            new[] { L("Objeto anterior", "Previous item", "Objet précédent"), "D-Pad ←" },
            new[] { L("Objeto siguiente", "Next item", "Objet suivant"), "D-Pad →" }
        };
        foreach (var r in (kbMode ? kb : pad))
        {
            var row = E("o-crow", sv);
            Lb(r[0], "o-clabel", row);
            Lb(r[1], "o-keybox", row);
        }
    }

    private void AddSubTab(VisualElement parent, bool kbTab, string icon, string text)
    {
        var b = E("o-subtab" + (kbMode == kbTab ? " o-subtab--on" : ""), parent);
        E("o-subtab-icon " + icon, b).pickingMode = PickingMode.Ignore;
        Lb(text, "o-subtab-text", b);
        b.RegisterCallback<ClickEvent>(e => { kbMode = kbTab; Build(); });
    }

    private void BuildCredits(VisualElement body)
    {
        string[][] roles = {
            new[] { L("Dirección y Diseño", "Direction & Design", "Direction et conception"), "Juan Diego Perala. R." },
            new[] { L("Arte y Modelado 3D", "Art & 3D Modeling", "Art et modélisation 3D"), "Juan Diego Perala. R." },
            new[] { L("Programación", "Programming", "Programmation"), "Juan Diego Perala. R." },
            new[] { L("Diseño de Sonido", "Sound Design", "Conception sonore"), "Juan Diego Perala. R." },
            new[] { L("Desarrollado por", "Developed by", "Développé par"), "Sweet Dream Team" }
        };
        foreach (var r in roles)
        {
            var c = E("o-credit", body);
            Lb(r[0], "o-credit-role", c);
            Lb(r[1], "o-credit-name", c);
        }
        Lb(L("A nuestros docentes, compañeros y a todos los que hicieron posible este proyecto.", "To our teachers, classmates and everyone who made this project possible.", "À nos enseignants, camarades et à tous ceux qui ont rendu ce projet possible."), "o-thanks", body);
    }

    private void BuildFooter()
    {
        var f = E("o-footer", root);
        var left = E("o-fgroup", f);
        var back = E("o-fitem", left); back.style.marginLeft = 0;
        Lb("ESC", "o-key", back); Lb(L("Volver", "Back", "Retour"), "o-fl", back);
        back.RegisterCallback<ClickEvent>(e => menu.HandleCancel());
        var right = E("o-fgroup", f);
        var reset = E("o-fitem", right);
        Lb("R", "o-key", reset); Lb(L("Restablecer valores", "Reset to defaults", "Réinitialiser"), "o-fl", reset);
        reset.RegisterCallback<ClickEvent>(e => ResetAll());
        if (tab == Tab.General)
        {
            var apply = E("o-fitem", right);
            Lb("A", "o-key", apply); Lb(L("Aplicar cambios", "Apply changes", "Appliquer"), "o-fl", apply);
            apply.RegisterCallback<ClickEvent>(e => ApplyScreen());
        }
    }
}
