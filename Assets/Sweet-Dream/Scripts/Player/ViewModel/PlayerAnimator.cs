using Sirenix.OdinInspector;
using UnityEngine;

[DisallowMultipleComponent]
public class PlayerAnimator : MonoBehaviour
{
    private const float HolsterBlendDuration = 0.08f;
    private static readonly int StepCycleHash = Animator.StringToHash("StepCycle");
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

    [TabGroup("Configuración"), LabelText("Desfase linterna"), Range(0f, 1f)]
    [Tooltip("Punto del ciclo de la animación en que la mano está más baja. Ajusta la coincidencia con la pisada.")]
    [SerializeField] private float flashlightCycleOffset = 0.45f;

    [TabGroup("Configuración"), LabelText("Desfase cámara"), Range(0f, 1f)]
    [SerializeField] private float cameraCycleOffset = 0.25f;

    [TabGroup("Configuración"), LabelText("Suavizado al reanudar"), Range(1f, 30f)]
    [SerializeField] private float resyncSpeed = 8f;

    // Posición actual del ciclo del brazo y diferencia que queda por absorber (1 = dos pasos).
    private float armCycle;
    private float armResidual;
    private bool wasStepping;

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

    private bool atCharger;

    private int chargerState;
    private float chargerProgress;

    internal bool CanPlayCharger(bool place)
    {
        int state = Animator.StringToHash(place ? "Base Layer.Colocar_Linterna" : "Base Layer.Recoger_Linterna");
        return isActiveAndEnabled && anim.isActiveAndEnabled && anim.HasState(0, state);
    }

    internal float ChargerProgress
    {
        get
        {
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash != chargerState)
                state = anim.GetNextAnimatorStateInfo(0);
            if (state.fullPathHash == chargerState)
                chargerProgress = Mathf.Clamp01(state.normalizedTime);
            else if (chargerProgress > 0f)
                chargerProgress = 1f;
            return chargerProgress;
        }
    }

    internal void PlayCharger(bool place)
    {
        chargerState = Animator.StringToHash(place ? "Base Layer.Colocar_Linterna" : "Base Layer.Recoger_Linterna");
        atCharger = true;
        chargerProgress = 0f;
        anim.CrossFadeInFixedTime(chargerState, HolsterBlendDuration, 0, 0f);
    }

    internal void EndCharger()
    {
        if (!atCharger) return;

        atCharger = false;
        anim.CrossFadeInFixedTime("Base Layer.Caminar_Linterna", 0.15f, 0);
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
        if (atCharger || !UpdateViewModel())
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

        UpdateArmCycle(movingOnGround);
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


// El ciclo del brazo sale de la misma fase que las pisadas y el balanceo de la cámara.
    private void UpdateArmCycle(bool moving)
    {
        bool stepping = moving && player.IsWalkingOnGround;
        if (stepping)
        {
            float offset = animatedItem != null && animatedItem.ItemData == cameraItem
                ? cameraCycleOffset
                : flashlightCycleOffset;
            // StepPhase va de 0 a 2: un ciclo completo de la animación son dos pasos.
            float target = player.StepPhase * 0.5f + offset;

            // Al reanudar la marcha se parte de la pose actual para que la mano no salte.
            if (!wasStepping)
                armResidual = Mathf.DeltaAngle(target * 360f, armCycle * 360f) / 360f;
            else
                armResidual *= Mathf.Exp(-resyncSpeed * Time.deltaTime);

            armCycle = Mathf.Repeat(target + armResidual, 1f);
        }

        wasStepping = stepping;
        anim.SetFloat(StepCycleHash, armCycle);
    }
}
