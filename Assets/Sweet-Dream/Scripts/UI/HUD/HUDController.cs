using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// HUD en UI Toolkit: barras de cordura y bateria arriba, inventario abajo.
[RequireComponent(typeof(UIDocument))]
public class HUDController : MonoBehaviour
{
    [SerializeField] private float trailSpeed = 0.35f;   // fraccion de barra por segundo
    [SerializeField] private float trailDelay = 0.4f;

    private class Bar
    {
        public VisualElement root, fill, trail;
        public Label value;
        public float current = -1f, trailValue, wait;
        public float displayedTrail = -1f;
        public int displayedValue = -1;
    }

    private Bar sanityBar, batteryBar;
    private readonly List<VisualElement> slots = new();
    private readonly List<VisualElement> icons = new();
    private Label itemName;
    private FlashlightSystem flashlight;
    private VisualElement flash;
    private CircularDoubleLinkedList<IInteractable> inventory;
    private int selected = -1;

    private VisualElement hud;
    private bool hudVisible = true;

    private void OnEnable()
    {
        var root = GetComponent<UIDocument>().rootVisualElement;
        hud = root.Q("hud");
        hudVisible = true;
        if (!TryGetComponent(out PauseMenu _)) gameObject.AddComponent<PauseMenu>();
        if (!TryGetComponent(out HUDEffects _)) gameObject.AddComponent<HUDEffects>();
        sanityBar = CreateBar(root.Q("sanity"));
        batteryBar = CreateBar(root.Q("battery"));
        itemName = root.Q<Label>("item-name");
        flash = root.Q("flash");

        slots.Clear();
        icons.Clear();
        root.Query(className: "slot").ForEach(slot =>
        {
            slots.Add(slot);
            icons.Add(slot.Q(className: "slot-icon"));
        });

        InventoryManager.OnInventoryChange += HandleInventory;
        InventoryManager.OnItemSelect += HandleSelect;
        CameraSystem.OnPhotoTaken += HandlePhoto;
        RefreshSlots();
    }

    private void OnDisable()
    {
        InventoryManager.OnInventoryChange -= HandleInventory;
        InventoryManager.OnItemSelect -= HandleSelect;
        CameraSystem.OnPhotoTaken -= HandlePhoto;
    }

    // Opción "Mostrar HUD". El destello de la foto se mantiene siempre.
    private void ApplyVisibility()
    {
        bool visible = PlayerPrefs.GetInt("Opt_HUD", 1) == 1;
        if (visible == hudVisible || hud == null) return;

        hudVisible = visible;
        foreach (var child in hud.Children())
            if (child != flash) child.style.visibility = visible ? Visibility.Visible : Visibility.Hidden;
    }

    private void Update()
    {
        ApplyVisibility();

        if (PlayerStats.Instance != null)
            UpdateBar(sanityBar, PlayerStats.Instance.Sanity / 100f);

        batteryBar.root.EnableInClassList("bar--off", flashlight == null);
        if (flashlight != null)
            UpdateBar(batteryBar, flashlight.Battery / 100f);
    }

    private static Bar CreateBar(VisualElement root) => new()
    {
        root = root,
        fill = root.Q(className: "bar-fill"),
        trail = root.Q(className: "bar-trail"),
        value = root.Q<Label>(className: "bar-value")
    };

    private void UpdateBar(Bar bar, float target)
    {
        if (!Mathf.Approximately(bar.current, target))
        {
            // La primera lectura no deja rastro
            if (bar.current < 0f) bar.trailValue = target;
            else if (target < bar.current) bar.wait = trailDelay;

            bar.current = target;
            bar.fill.style.width = Length.Percent(target * 100f);
            int value = Mathf.CeilToInt(target * 100f);
            if (bar.value != null && value != bar.displayedValue)
            {
                bar.displayedValue = value;
                bar.value.text = value.ToString();
            }
            bar.root.EnableInClassList("bar--low", target <= 0.25f);
        }

        if (bar.wait > 0f)
            bar.wait -= Time.deltaTime;
        else
            bar.trailValue = Mathf.MoveTowards(bar.trailValue, target, trailSpeed * Time.deltaTime);

        bar.trailValue = Mathf.Max(bar.trailValue, target);
        if (bar.trailValue != bar.displayedTrail)
        {
            bar.displayedTrail = bar.trailValue;
            bar.trail.style.width = Length.Percent(bar.trailValue * 100f);
        }
    }

    private void HandleInventory(CircularDoubleLinkedList<IInteractable> data)
    {
        inventory = data;
        if (inventory.Count == 0) selected = -1;
        flashlight = FindFlashlight(inventory);
        RefreshSlots();
    }

    // La bateria solo aparece activa si la linterna esta en el inventario
    private static FlashlightSystem FindFlashlight(CircularDoubleLinkedList<IInteractable> data)
    {
        var node = data.head;
        for (int i = 0; i < data.Count && node != null; i++)
        {
            if (node.Value is ItemPickUp item && item.TryGetComponent(out FlashlightSystem light))
                return light;
            node = node.Next;
        }
        return null;
    }

    private void HandlePhoto()
    {
        if (flash == null) return;
        flash.AddToClassList("flash--on");
        flash.schedule.Execute(() => flash.RemoveFromClassList("flash--on")).ExecuteLater(70);
    }

    private void HandleSelect(int index)
    {
        selected = index;
        RefreshSlots();
    }

    private void RefreshSlots()
    {
        var node = inventory?.head;
        string selectedName = "";

        for (int i = 0; i < slots.Count; i++)
        {
            ItemData data = null;
            if (inventory != null && i < inventory.Count && node != null)
            {
                data = (node.Value as ItemPickUp)?.ItemData;
                node = node.Next;
            }

            Sprite sprite = data != null ? data.Icon : null;
            icons[i].style.backgroundImage = sprite != null
                ? new StyleBackground(sprite)
                : new StyleBackground(StyleKeyword.None);

            slots[i].EnableInClassList("slot--filled", data != null);
            slots[i].EnableInClassList("slot--selected", i == selected);
            if (i == selected && data != null) selectedName = HUDEffects.DisplayName(data.ItemName);
        }

        itemName.text = selectedName;
    }
}
