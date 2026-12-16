using Sirenix.OdinInspector;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerAnimator : MonoBehaviour
{
    private const float HolsterBlendDuration = 0.08f;
    private static readonly int WalkSpeedHash = Animator.StringToHash("WalkSpeed");
    private static readonly int FlashlightEquipStateHash = Animator.StringToHash("Base Layer.Equip_Linterna");
    private static readonly int CameraEquipStateHash = Animator.StringToHash("Base Layer.Equipar_Camara");
    private static readonly int FlashlightHolsterStateHash = Animator.StringToHash("Base Layer.Guardar_Linterna");
    private static readonly int CameraHolsterStateHash = Animator.StringToHash("Base Layer.Guardar_Camara");

    [TabGroup("Referencias"), Required]
    [SerializeField] private Animator anim;

    [TabGroup("Referencias"), Required]
    [SerializeField] private FirstPersonController player;

    [TabGroup("Referencias"), Required]
    [SerializeField] private ItemData flashlightItem;

    [TabGroup("Referencias")]
    [SerializeField] private ItemData cameraItem;

    [TabGroup("Configuración"), Min(0f)]
    [SerializeField] private float walkSpeed = 1f;

    [TabGroup("Configuración"), Min(0f)]
    [SerializeField] private float runSpeed = 1.5f;

    [TabGroup("Configuración"), Min(0f)]
    [SerializeField] private float movementThreshold = 0.1f;

    private InventoryManager inventory;
    private CharacterController characterController;
    private ItemPickUp holsteringItem;
    private ItemPickUp animatedItem;

    private void Awake()
    {
        if (anim == null || player == null || flashlightItem == null || anim.transform.parent != transform)
        {
            Debug.LogError("PlayerAnimator requiere el Animator de un hijo directo, el jugador y el ItemData de la linterna.", this);
            enabled = false;
            return;
        }

        inventory = player.GetComponent<InventoryManager>();
        characterController = player.GetComponent<CharacterController>();

        if (inventory == null || characterController == null)
        {
            Debug.LogError("PlayerAnimator requiere InventoryManager y CharacterController en el jugador.", this);
            enabled = false;
        }
    }

    private void OnEnable()
    {
        if (inventory != null)
            inventory.EquipmentAnimator = this;
    }

    internal bool CanHolster(ItemPickUp item)
    {
        return isActiveAndEnabled && GetEquipmentStates(item).holster != 0;
    }

    internal bool TryHolster(ItemPickUp item)
    {
        var states = GetEquipmentStates(item);
        if (!isActiveAndEnabled || states.holster == 0 || animatedItem != item
            || !anim.isInitialized || !anim.HasState(0, states.holster))
            return false;

        if (holsteringItem == item)
            return true;

        holsteringItem = item;
        var state = anim.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash == states.equip && !anim.IsInTransition(0))
        {
            // El estado invertido empieza en el final del clip cuando su tiempo es 0.
            anim.Play(states.holster, 0, 1f - Mathf.Clamp01(state.normalizedTime));
        }
        else
        {
            anim.CrossFadeInFixedTime(states.holster, HolsterBlendDuration, 0, 0f, 0f);
        }

        return true;
    }

    internal void CancelHolster(ItemPickUp item)
    {
        if (holsteringItem != item)
            return;

        holsteringItem = null;
        animatedItem = null;
        anim.gameObject.SetActive(false);
    }

    private (int equip, int holster) GetEquipmentStates(ItemPickUp item)
    {
        if (item == null)
            return default;

        if (item.ItemData == flashlightItem)
            return (FlashlightEquipStateHash, FlashlightHolsterStateHash);

        if (cameraItem != null && item.ItemData == cameraItem)
            return (CameraEquipStateHash, CameraHolsterStateHash);

        return default;
    }

    private bool UpdateViewModel()
    {
        var item = inventory.EquippedItem;
        int equipState = item != null && item.IsEquipped ? GetEquipmentStates(item).equip : 0;
        bool visible = equipState != 0;

        if (anim.gameObject.activeSelf != visible)
            anim.gameObject.SetActive(visible);

        if (!visible)
        {
            animatedItem = null;
            return false;
        }

        if (!anim.isInitialized)
            return false;

        if (animatedItem != item)
        {
            animatedItem = item;
            anim.Play(equipState, 0, 0f);
            // Evalúa la pose de entrada antes de mostrar el nuevo objeto en la mano.
            anim.Update(0f);
        }

        return true;
    }

    private void LateUpdate()
    {
        if (!UpdateViewModel())
            return;

        if (holsteringItem != null)
        {
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash == GetEquipmentStates(holsteringItem).holster && state.normalizedTime >= 1f)
            {
                var item = holsteringItem;
                holsteringItem = null;
                animatedItem = null;
                inventory.CompleteHolster(item);
                UpdateViewModel();
            }

            return;
        }

        // IsGrounded se lee antes de Move. La colisión actual detecta el despegue en ese mismo frame.
        bool movingOnGround = player.IsGrounded && characterController.isGrounded
            && player.HorizontalSpeed > movementThreshold;

        float speed = 0f;
        if (movingOnGround)
            speed = player.IsSprinting ? runSpeed : walkSpeed;

        anim.SetFloat(WalkSpeedHash, speed);
    }

    private void OnDisable()
    {
        if (inventory != null && inventory.EquipmentAnimator == this)
        {
            inventory.EquipmentAnimator = null;
            if (Application.isPlaying && inventory.isActiveAndEnabled && holsteringItem != null)
                inventory.CompleteHolster(holsteringItem);
        }

        holsteringItem = null;
        animatedItem = null;
        if (Application.isPlaying && anim != null && anim.transform.parent == transform && anim.gameObject.activeSelf)
            anim.gameObject.SetActive(false);
    }
}
