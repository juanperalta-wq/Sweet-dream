using UnityEngine;
using UnityEngine.UIElements;

// Aviso de interacción, objetivo, HUD que se esconde solo y efecto de cordura baja.
[DisallowMultipleComponent]
public class HUDEffects : MonoBehaviour
{
    private const float ShowSeconds = 4f;
    private const float SanityStep = 5f;      // cambio que vuelve a mostrar la barra
    private const float BatteryStep = 3f;
    private const float SanityAlwaysVisible = 50f;
    private const float BatteryAlwaysVisible = 25f;
    private const float DreadStarts = 55f;    // cordura a la que empieza el efecto
    private const float DreadFull = 10f;

    private VisualElement sanityBar, batteryBar, bottom, prompt, dread;
    private Label promptText, objective;
    private FirstPersonController player;
    private ObjectiveTracker tracker;
    private FlashlightSystem flashlight;
    private AudioSource heart;
    private AudioClip heartClip;
    private Texture2D dreadTexture;

    private float sanityShownAt = -1f, batteryShownAt = -1f;
    private float sanityUntil, batteryUntil, bottomUntil, objectiveUntil;
    private float nextBeat, pulse;
    private string objectiveShown;

    private void OnEnable()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        var hud = root.Q("hud");

        sanityBar = root.Q("sanity");
        batteryBar = root.Q("battery");
        bottom = root.Q(className: "bottom");
        sanityBar.AddToClassList("fade");
        batteryBar.AddToClassList("fade");
        bottom.AddToClassList("fade");

        objective = new Label { pickingMode = PickingMode.Ignore };
        objective.AddToClassList("objective");
        hud.Add(objective);

        prompt = new VisualElement { pickingMode = PickingMode.Ignore };
        prompt.AddToClassList("prompt");
        var key = new Label("E") { pickingMode = PickingMode.Ignore };
        key.AddToClassList("prompt-key");
        promptText = new Label { pickingMode = PickingMode.Ignore };
        promptText.AddToClassList("prompt-text");
        prompt.Add(key);
        prompt.Add(promptText);
        hud.Add(prompt);

        // Fuera de "hud": el miedo se sigue viendo aunque el HUD esté oculto.
        dreadTexture = BuildDreadTexture();
        dread = new VisualElement { pickingMode = PickingMode.Ignore };
        dread.AddToClassList("dread");
        dread.style.backgroundImage = new StyleBackground(dreadTexture);
        dread.style.opacity = 0f;
        root.Insert(0, dread);

        if (!TryGetComponent(out tracker)) tracker = gameObject.AddComponent<ObjectiveTracker>();

        if (heart == null)
        {
            heart = gameObject.AddComponent<AudioSource>();
            heart.playOnAwake = false;
            heart.spatialBlend = 0f;
        }
        heartClip = BuildHeartbeat();

        objectiveShown = null;
        float until = Time.time + ShowSeconds;
        sanityUntil = batteryUntil = bottomUntil = until;

        InventoryManager.OnInventoryChange += HandleInventory;
        InventoryManager.OnItemSelect += HandleSelect;
    }

    private void Start()
    {
        var mixer = PauseMenu.SharedMixer;
        if (mixer == null) return;

        var groups = mixer.FindMatchingGroups("SFX");
        if (groups.Length > 0) heart.outputAudioMixerGroup = groups[0];
    }

    private void OnDisable()
    {
        InventoryManager.OnInventoryChange -= HandleInventory;
        InventoryManager.OnItemSelect -= HandleSelect;
        prompt?.RemoveFromHierarchy();
        objective?.RemoveFromHierarchy();
        dread?.RemoveFromHierarchy();
        if (dreadTexture != null) Destroy(dreadTexture);
        if (heartClip != null) Destroy(heartClip);
    }

    private void Update()
    {
        UpdateBars();
        UpdateObjective();
        UpdatePrompt();
        UpdateDread();
    }

    private void HandleInventory(CircularDoubleLinkedList<IInteractable> inventory)
    {
        flashlight = null;
        var node = inventory.head;
        for (int i = 0; i < inventory.Count && node != null; i++, node = node.Next)
        {
            if (node.Value is ItemPickUp item && item.TryGetComponent(out FlashlightSystem light))
                flashlight = light;
        }

        bottomUntil = Time.time + ShowSeconds;
    }

    private void HandleSelect(int index) => bottomUntil = Time.time + ShowSeconds;

    private void UpdateBars()
    {
        var stats = PlayerStats.Instance;
        bool showSanity = false;
        if (stats != null)
        {
            float sanity = stats.Sanity;
            if (sanityShownAt < 0f) sanityShownAt = sanity;
            if (Mathf.Abs(sanity - sanityShownAt) >= SanityStep)
            {
                sanityShownAt = sanity;
                sanityUntil = Time.time + ShowSeconds;
            }
            showSanity = sanity <= SanityAlwaysVisible || Time.time < sanityUntil;
        }

        bool showBattery = false;
        if (flashlight != null)
        {
            float battery = flashlight.Battery;
            if (batteryShownAt < 0f || Mathf.Abs(battery - batteryShownAt) >= BatteryStep)
            {
                batteryShownAt = battery;
                batteryUntil = Time.time + ShowSeconds;
            }
            showBattery = battery <= BatteryAlwaysVisible || Time.time < batteryUntil;
        }

        sanityBar.EnableInClassList("faded", !showSanity);
        batteryBar.EnableInClassList("faded", !showBattery);
        bottom.EnableInClassList("faded", Time.time >= bottomUntil);
    }

    private void UpdateObjective()
    {
        string text = tracker.Current;
        if (text != objectiveShown)
        {
            objectiveShown = text;
            objective.text = string.IsNullOrEmpty(text) ? "" : "> " + text;
            objectiveUntil = Time.time + ShowSeconds * 2f;
        }

        objective.EnableInClassList("objective--dim", Time.time >= objectiveUntil);
    }

    private void UpdatePrompt()
    {
        if (player == null) player = FindFirstObjectByType<FirstPersonController>();

        string text = null;
        if (player != null && player.isActiveAndEnabled && Time.timeScale > 0f)
            text = Describe(player.GetLookTarget());

        prompt.EnableInClassList("prompt--on", text != null);
        if (text != null) promptText.text = text;
    }

    public static string Describe(IInteractable target)
    {
        if (target == null) return null;

        if (target is ItemPickUp item)
        {
            if (item.IsEquipped || item.ItemData == null) return null;
            if (item.TryGetComponent(out Barnilla _)) return L("Usar ", "Use ", "Utiliser ") + ItemLabel(item.ItemData.ItemName);
            return L("Recoger ", "Pick up ", "Ramasser ") + ItemLabel(item.ItemData.ItemName);
        }

        if (target is InteractableDoor door)
            return door.IsOpen ? L("Cerrar puerta", "Close door", "Fermer la porte") : L("Abrir puerta", "Open door", "Ouvrir la porte");

        if (target is Charger) return L("Cargar linterna", "Charge flashlight", "Recharger la lampe");
        if (target is PCEnd || target is CamerasPC) return L("Usar computadora", "Use computer", "Utiliser l'ordinateur");

        return L("Usar", "Use", "Utiliser");
    }

    // Nombre para el inventario, con mayúscula inicial.
    public static string DisplayName(string itemName) => itemName switch
    {
        "Light" => L("Linterna", "Flashlight", "Lampe torche"),
        "Camera" => L("Cámara", "Camera", "Appareil photo"),
        _ => itemName
    };

    private static string ItemLabel(string itemName) => itemName switch
    {
        "Light" => L("linterna", "flashlight", "la lampe"),
        "Camera" => L("cámara", "camera", "l'appareil photo"),
        _ => itemName
    };

    private static string L(string es, string en, string fr)
    {
        int language = PlayerPrefs.GetInt("Language", 0);
        return language == 1 ? en : language == 2 ? fr : es;
    }

    // Los bordes se cierran y el corazón se acelera cuanto menor es la cordura.
    private void UpdateDread()
    {
        var stats = PlayerStats.Instance;
        float fear = stats != null ? Mathf.InverseLerp(DreadStarts, DreadFull, stats.Sanity) : 0f;

        pulse = Mathf.MoveTowards(pulse, 0f, Time.deltaTime * 3f);
        if (fear > 0f && Time.timeScale > 0f && Time.time >= nextBeat)
        {
            nextBeat = Time.time + 60f / Mathf.Lerp(60f, 130f, fear);
            heart.PlayOneShot(heartClip, Mathf.Lerp(0.25f, 1f, fear));
            pulse = 1f;
        }

        float scale = Mathf.Lerp(1.45f, 1.05f, fear) - pulse * 0.06f * fear;
        dread.style.scale = new Scale(new Vector3(scale, scale, 1f));
        dread.style.opacity = fear <= 0f ? 0f : Mathf.Lerp(0.35f, 1f, fear);
    }

    private static Texture2D BuildDreadTexture()
    {
        const int size = 256;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = x / (size - 1f) * 2f - 1f;
            float dy = y / (size - 1f) * 2f - 1f;
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1.1f, Mathf.Sqrt(dx * dx + dy * dy)));
            pixels[y * size + x] = new Color(0.1f, 0f, 0.05f, alpha);
        }
        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    // Latido sintetizado ("pum-pum"), así no depende de ningún archivo de audio.
    private static AudioClip BuildHeartbeat()
    {
        const int rate = 44100;
        var samples = new float[(int)(rate * 0.4f)];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            samples[i] = Thump(t, 0f, 0.9f) + Thump(t, 0.17f, 0.6f);
        }
        var clip = AudioClip.Create("Heartbeat", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static float Thump(float time, float start, float volume)
    {
        float t = time - start;
        if (t < 0f) return 0f;
        return Mathf.Sin(2f * Mathf.PI * 58f * t) * Mathf.Exp(-t * 28f) * Mathf.Min(1f, t * 200f) * volume;
    }
}
