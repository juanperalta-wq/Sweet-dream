using System;
using System.Collections.Generic;
using UnityEngine;
using DulceSueño.Algorithms;

public class InventoryManager : MonoBehaviour
{
    public static InventoryManager Instance { get; private set; }

    private CircularDoubleLinkedList<IInteractable> InventoryData = new();
    public static event Action<CircularDoubleLinkedList<IInteractable>> OnInventoryChange;
    public static event Action<int> OnItemSelect;

    public Transform equipPoint;
    [SerializeField] private int slotsMax = 6;

    private ItemPickUp currentEquipped;
    private Node<IInteractable> currentNode;
    private int selectedSlot = 0;
    private bool selectedItemHolstered;

    internal ItemPickUp EquippedItem => currentEquipped;
    internal PlayerAnimator EquipmentAnimator { get; set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // InventoryManager vive en el Player: destruimos solo el componente duplicado.
            enabled = false;
            Destroy(this);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void OnEnable()
    {
        PlayerInputs.OnSlotSelect += SelectSlot;
        PlayerInputs.OnSlotScroll += ScrollSlot;
        PlayerInputs.OnRemoveItem += RemoveCurrentItem;
        PlayerInputs.OnSortInventory += SortInventory;
    }

    private void OnDisable()
    {
        PlayerInputs.OnSlotSelect -= SelectSlot;
        PlayerInputs.OnSlotScroll -= ScrollSlot;
        PlayerInputs.OnRemoveItem -= RemoveCurrentItem;
        PlayerInputs.OnSortInventory -= SortInventory;
    }

    public bool AddItem(IInteractable item)
    {
        if (item == null || InventoryData.Count >= slotsMax || FindItemNode(item) != null)
            return false;

        InventoryData.Add(item);

        currentNode = InventoryData.tail;
        selectedSlot = InventoryData.Count - 1;
        selectedItemHolstered = false;

        OnInventoryChange?.Invoke(InventoryData);
        OnItemSelect?.Invoke(selectedSlot);
        EquipSelectedItem();

        return true;
    }

    private void RemoveCurrentItem()
    {
        if (currentNode != null)
            RemoveItem(currentNode.Value);
    }

    //-> O(n): recorre la lista enlazada buscando el nodo que contiene el item
    public bool RemoveItem(IInteractable item)
    {
        if (item == null) return false;

        var found = FindItemNode(item);
        if (found == null) return false;

        bool removedSelectedItem = found == currentNode;
        if (found.Value is ItemPickUp pickup && pickup != null)
        {
            if (currentEquipped == pickup)
            {
                UnequipCurrentItem();
                if (EquipmentAnimator != null)
                    EquipmentAnimator.CancelHolster(pickup);
            }

            pickup.OnDrop(equipPoint != null ? equipPoint.position : transform.position);
        }

        Node<IInteractable> newCurrent = null;
        if (InventoryData.Count > 1)
        {
            newCurrent = removedSelectedItem ? found.Next : currentNode;
            if (newCurrent == found)
                newCurrent = found.Prev;
        }

        InventoryData.RemoveNode(found);

        currentNode = newCurrent;
        selectedSlot = currentNode != null ? GetIndexOfNode(currentNode) : -1;
        if (removedSelectedItem)
            selectedItemHolstered = false;

        OnInventoryChange?.Invoke(InventoryData);
        if (selectedSlot >= 0)
            OnItemSelect?.Invoke(selectedSlot);
        EquipSelectedItem();

        return true;
    }
    public void SortInventory()
    {
        if (InventoryData.Count <= 1) return;

        IInteractable selected = currentNode?.Value;

        // 1. Extraer todos los items a una lista temporal, recorriendo la lista enlazada
        List<IInteractable> items = new List<IInteractable>();
        Node<IInteractable> node = InventoryData.head;
        for (int i = 0; i < InventoryData.Count; i++)
        {
            items.Add(node.Value);
            node = node.Next;
        }

        // 2. Ordenar por tipo de item y, si empatan, por ID
        SortAlgorithms.SelectionSort(items, (a, b) =>
        {
            ItemData dataA = (a as ItemPickUp)?.itemData;
            ItemData dataB = (b as ItemPickUp)?.itemData;

            if (dataA == null || dataB == null) return 0;

            int typeComparison = dataA.Type.CompareTo(dataB.Type);
            return typeComparison != 0 ? typeComparison : dataA.ID.CompareTo(dataB.ID);
        });

        // 3. Vaciar la lista enlazada actual
        while (InventoryData.Count > 0)
        {
            InventoryData.RemoveNode(InventoryData.head);
        }

        // 4. Reinsertar en el nuevo orden
        foreach (IInteractable item in items)
        {
            InventoryData.Add(item);
        }

        // 5. Reapuntar el nodo seleccionado y avisar a la UI
        // Mantener seleccionado el mismo item despues de ordenar
        selectedSlot = Mathf.Max(0, items.IndexOf(selected));
        currentNode = GetNodeAtIndex(selectedSlot);

        OnInventoryChange?.Invoke(InventoryData);
        OnItemSelect?.Invoke(selectedSlot);
        EquipSelectedItem();
    }
    private void SelectSlot(int index)
    {
        if (InventoryData.Count == 0 || index < 0 || index >= InventoryData.Count)
            return;

        var node = GetNodeAtIndex(index);
        bool toggleHolster = node == currentNode && node?.Value is ItemPickUp item
            && EquipmentAnimator != null && EquipmentAnimator.CanHolster(item);

        selectedItemHolstered = toggleHolster && !selectedItemHolstered;
        selectedSlot = index;
        currentNode = node;

        OnItemSelect?.Invoke(selectedSlot);
        EquipSelectedItem();
    }
    private void ScrollSlot(float direction)
    {
        if (InventoryData.Count == 0)
            return;

        if (currentNode == null)
            currentNode = InventoryData.head;

        var node = direction > 0 ? currentNode.Prev : currentNode.Next;
        if (node != currentNode)
            selectedItemHolstered = false;
        currentNode = node;

        selectedSlot = GetIndexOfNode(currentNode);
        OnItemSelect?.Invoke(selectedSlot);
        EquipSelectedItem();
    }
    private Node<IInteractable> FindItemNode(IInteractable item)
    {
        var node = InventoryData.head;
        for (int i = 0; i < InventoryData.Count && node != null; i++)
        {
            if (node.Value == item)
                return node;

            node = node.Next;
        }

        return null;
    }

    private Node<IInteractable> GetNodeAtIndex(int index)
    {
        Node<IInteractable> current = InventoryData.head;
        for (int i = 0; i < index && current != null; i++)
            current = current.Next;
        return current;
    }
    private int GetIndexOfNode(Node<IInteractable> target)
    {
        if (target == null) return -1;

        Node<IInteractable> current = InventoryData.head;
        for (int i = 0; i < InventoryData.Count; i++)
        {
            if (current == target) return i;
            current = current.Next;
        }
        return -1;
    }

    private void EquipSelectedItem()
    {
        ItemPickUp item = selectedItemHolstered ? null : currentNode?.Value as ItemPickUp;

        if (currentEquipped == item) return;
        if (currentEquipped != null && EquipmentAnimator != null
            && EquipmentAnimator.TryHolster(currentEquipped))
            return;

        UnequipCurrentItem();

        if (item == null) return;
        if (equipPoint == null)
        {
            Debug.LogWarning("[InventoryManager] Falta asignar equipPoint en el Inspector.", this);
            return;
        }

        currentEquipped = item;
        currentEquipped.OnEquip(equipPoint);
    }

    private void UnequipCurrentItem()
    {
        var item = currentEquipped;
        currentEquipped = null;
        if (item != null)
            item.OnUnequip();
    }

    internal void CompleteHolster(ItemPickUp item)
    {
        if (currentEquipped != item) return;

        UnequipCurrentItem();
        EquipSelectedItem();
    }

    public IInteractable GetSelectedItem()
    {
        return currentNode?.Value;
    }
    public void ConsumeCurrentItem()
    {
        if (currentEquipped == null) return;
        GameObject toDestroy = currentEquipped.gameObject;
        RemoveItem(currentEquipped);
        Destroy(toDestroy);
    }
}