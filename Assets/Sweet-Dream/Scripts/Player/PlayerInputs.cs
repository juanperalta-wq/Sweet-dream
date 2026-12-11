using System;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInputs : MonoBehaviour
{
    public InputSystem_Actions inputs;

    public static event Action<Vector2> OnMoveInputChange;
    public static event Action OnJump;
    public static event Action OnFlashlight;
    public static event Action OnTakePhoto;
    public static event Action OnInteract;
    public static event Action OnInventory;
    public static event Action<bool> OnSprint;
    public static event Action<int> OnSlotSelect;
    public static event Action<float> OnSlotScroll;
    public static event Action OnRemoveItem;
    public static event Action OnSortInventory;

    private Action<InputAction.CallbackContext>[] slotHandlers;
    private InputAction[] slotActions;

    private void Awake()
    {
        inputs = new();
        var p = inputs.Player;
        slotActions = new[] { p.Slot1, p.Slot2, p.Slot3, p.Slot4, p.Slot5, p.Slot6 };
        slotHandlers = new Action<InputAction.CallbackContext>[slotActions.Length];
        for (int i = 0; i < slotHandlers.Length; i++)
        {
            int slot = i;
            slotHandlers[i] = _ => OnSlotSelect?.Invoke(slot);
        }
    }

    private void OnEnable()
    {
        for (int i = 0; i < slotActions.Length; i++)
            slotActions[i].performed += slotHandlers[i];

        var p = inputs.Player;
        p.RemoveItem.performed += HandleRemoveItem;
        p.SlotScroll.performed += HandleSlotScroll;
        p.Move.performed += HandleMove;
        p.Move.canceled += HandleMove;
        p.Jump.performed += HandleJump;
        p.Interact.performed += HandleInteract;
        p.Sprint.started += HandleSprintStarted;
        p.Sprint.canceled += HandleSprintCanceled;
        p.Inventory.performed += HandleInventory;
        p.Flashlight.performed += HandleFlashlight;
        p.Photo.performed += HandlePhoto;
        p.SortInventory.performed += HandleSortInventory;

        inputs.Enable();
    }

    private void OnDisable()
    {
        // Primero se desactiva: asi Move y Sprint envian canceled y el player no se queda caminando
        inputs.Disable();

        for (int i = 0; i < slotActions.Length; i++)
            slotActions[i].performed -= slotHandlers[i];

        var p = inputs.Player;
        p.RemoveItem.performed -= HandleRemoveItem;
        p.SlotScroll.performed -= HandleSlotScroll;
        p.Move.performed -= HandleMove;
        p.Move.canceled -= HandleMove;
        p.Jump.performed -= HandleJump;
        p.Interact.performed -= HandleInteract;
        p.Sprint.started -= HandleSprintStarted;
        p.Sprint.canceled -= HandleSprintCanceled;
        p.Inventory.performed -= HandleInventory;
        p.Flashlight.performed -= HandleFlashlight;
        p.Photo.performed -= HandlePhoto;
        p.SortInventory.performed -= HandleSortInventory;
    }

    private void OnDestroy() => inputs.Dispose();

    private void HandleMove(InputAction.CallbackContext ctx) => OnMoveInputChange?.Invoke(ctx.ReadValue<Vector2>());
    private void HandleJump(InputAction.CallbackContext ctx) => OnJump?.Invoke();
    private void HandleInteract(InputAction.CallbackContext ctx) => OnInteract?.Invoke();
    private void HandleSprintStarted(InputAction.CallbackContext ctx) => OnSprint?.Invoke(true);
    private void HandleSprintCanceled(InputAction.CallbackContext ctx) => OnSprint?.Invoke(false);
    private void HandleInventory(InputAction.CallbackContext ctx) => OnInventory?.Invoke();
    private void HandleFlashlight(InputAction.CallbackContext ctx) => OnFlashlight?.Invoke();
    private void HandlePhoto(InputAction.CallbackContext ctx) => OnTakePhoto?.Invoke();
    private void HandleRemoveItem(InputAction.CallbackContext ctx) => OnRemoveItem?.Invoke();
    private void HandleSlotScroll(InputAction.CallbackContext ctx) => OnSlotScroll?.Invoke(ctx.ReadValue<Vector2>().y);
    private void HandleSortInventory(InputAction.CallbackContext ctx) => OnSortInventory?.Invoke();
}
