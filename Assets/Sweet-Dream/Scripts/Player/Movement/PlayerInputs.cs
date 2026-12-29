using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Traduce las acciones del InputSystem_Actions a eventos estáticos que consumen
/// los sistemas del jugador (controlador, inventario, linterna, cámara...).
/// La cámara (Look) la lee Cinemachine directamente desde el InputAction.
/// </summary>
public class PlayerInputs : MonoBehaviour, InputSystem_Actions.IPlayerActions
{
    public static event Action<Vector2> OnMoveInputChange;
    public static event Action OnJump;
    public static event Action OnFlashlight;
    public static event Action OnTakePhoto;
    public static event Action OnNightVisionToggle;
    public static event Action OnInteract;
    public static event Action OnInventory;
    public static event Action<bool> OnSprint;
    public static event Action<bool> OnCrouchChanged;
    public static event Action<int> OnSlotSelect;
    public static event Action<float> OnSlotScroll;
    public static event Action OnRemoveItem;
    public static event Action OnSortInventory;

    private InputSystem_Actions inputs;

    public InputSystem_Actions Actions => inputs;

    private void Awake()
    {
        inputs = new InputSystem_Actions();
    }

    private void OnEnable()
    {
        if (inputs == null)
            inputs = new InputSystem_Actions();

        inputs.Player.AddCallbacks(this);
        inputs.Enable();
    }

    private void OnDisable()
    {
        if (inputs == null) return;

        // Primero se desactiva: así Move y Sprint dejan de dispararse y el player no se queda caminando.
        inputs.Disable();
        inputs.Player.RemoveCallbacks(this);
    }

    private void OnDestroy()
    {
        inputs?.Dispose();
        inputs = null;
    }

    #region Callbacks IPlayerActions
    // Implementación explícita de la interfaz para no chocar con los nombres de los eventos estáticos.
    void InputSystem_Actions.IPlayerActions.OnMove(InputAction.CallbackContext context)
    {
        if (IsValuePhase(context.phase))
            OnMoveInputChange?.Invoke(context.ReadValue<Vector2>());
    }

    public void OnLook(InputAction.CallbackContext context) { }        // La usa CinemachineInputAxisController
    public void OnAttack(InputAction.CallbackContext context) { }      // Sin uso por ahora
    public void OnPrevious(InputAction.CallbackContext context) { }    // Sin uso por ahora
    public void OnNext(InputAction.CallbackContext context) { }        // Sin uso por ahora
    public void OnAim(InputAction.CallbackContext context) { }         // Sin uso por ahora

    void InputSystem_Actions.IPlayerActions.OnInteract(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnInteract?.Invoke();
    }

    void InputSystem_Actions.IPlayerActions.OnJump(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnJump?.Invoke();
    }

    void InputSystem_Actions.IPlayerActions.OnFlashlight(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnFlashlight?.Invoke();
    }

    public void OnPhoto(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnTakePhoto?.Invoke();
    }

    public void OnNightVision(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnNightVisionToggle?.Invoke();
    }

    void InputSystem_Actions.IPlayerActions.OnInventory(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnInventory?.Invoke();
    }

    void InputSystem_Actions.IPlayerActions.OnSprint(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Started)
            OnSprint?.Invoke(true);
        else if (context.phase == InputActionPhase.Canceled)
            OnSprint?.Invoke(false);
    }

    void InputSystem_Actions.IPlayerActions.OnCrouch(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Started)
            OnCrouchChanged?.Invoke(true);
        else if (context.phase == InputActionPhase.Canceled)
            OnCrouchChanged?.Invoke(false);
    }

    void InputSystem_Actions.IPlayerActions.OnSlotScroll(InputAction.CallbackContext context)
    {
        if (IsValuePhase(context.phase))
            OnSlotScroll?.Invoke(context.ReadValue<Vector2>().y);
    }

    public void OnSlot1(InputAction.CallbackContext context) => InvokeSlot(context, 0);
    public void OnSlot2(InputAction.CallbackContext context) => InvokeSlot(context, 1);
    public void OnSlot3(InputAction.CallbackContext context) => InvokeSlot(context, 2);
    public void OnSlot4(InputAction.CallbackContext context) => InvokeSlot(context, 3);
    public void OnSlot5(InputAction.CallbackContext context) => InvokeSlot(context, 4);
    public void OnSlot6(InputAction.CallbackContext context) => InvokeSlot(context, 5);

    void InputSystem_Actions.IPlayerActions.OnRemoveItem(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnRemoveItem?.Invoke();
    }

    void InputSystem_Actions.IPlayerActions.OnSortInventory(InputAction.CallbackContext context)
    {
        if (context.phase == InputActionPhase.Performed)
            OnSortInventory?.Invoke();
    }
    #endregion

    // Las acciones Value (Move, SlotScroll) disparan performed al cambiar y canceled al soltarse.
    private static bool IsValuePhase(InputActionPhase phase)
        => phase == InputActionPhase.Performed || phase == InputActionPhase.Canceled;

    private static void InvokeSlot(InputAction.CallbackContext context, int slot)
    {
        if (context.phase == InputActionPhase.Performed)
            OnSlotSelect?.Invoke(slot);
    }
}
