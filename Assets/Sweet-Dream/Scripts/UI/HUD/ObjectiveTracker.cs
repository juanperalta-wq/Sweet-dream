using System;
using System.Collections.Generic;
using UnityEngine;

// Objetivo actual del jugador. Para cambiar la lista en un nivel, añade este componente
// al objeto del HUD y edita los pasos en el Inspector.
[DisallowMultipleComponent]
public class ObjectiveTracker : MonoBehaviour
{
    [Serializable]
    public class Step
    {
        [Tooltip("Item Name (ItemData) que completa el paso al recogerlo. Vacío = paso final.")]
        public string requiredItem;
        public string es, en, fr;
    }

    [SerializeField] private List<Step> steps = new()
    {
        new Step { requiredItem = "Light", es = "Busca la linterna", en = "Find the flashlight", fr = "Trouve la lampe torche" },
        new Step { requiredItem = "Camera", es = "Busca la cámara", en = "Find the camera", fr = "Trouve l'appareil photo" },
        new Step { requiredItem = "", es = "Explora y encuentra la salida", en = "Explore and find the way out", fr = "Explore et trouve la sortie" },
    };

    private readonly HashSet<string> collected = new();
    private int index;
    private string manualText;

    public string Current
    {
        get
        {
            if (!string.IsNullOrEmpty(manualText)) return manualText;
            if (index >= steps.Count) return "";

            int language = PlayerPrefs.GetInt("Language", 0);
            Step step = steps[index];
            return language == 1 ? step.en : language == 2 ? step.fr : step.es;
        }
    }

    // Para cinemáticas o eventos propios. Pasar null devuelve la lista automática.
    public void SetObjective(string text) => manualText = text;

    private void OnEnable() => InventoryManager.OnInventoryChange += HandleInventory;
    private void OnDisable() => InventoryManager.OnInventoryChange -= HandleInventory;

    private void HandleInventory(CircularDoubleLinkedList<IInteractable> inventory)
    {
        var node = inventory.head;
        for (int i = 0; i < inventory.Count && node != null; i++, node = node.Next)
        {
            if (node.Value is ItemPickUp item && item.ItemData != null)
                collected.Add(item.ItemData.ItemName);
        }

        while (index < steps.Count && collected.Contains(steps[index].requiredItem))
            index++;
    }
}
