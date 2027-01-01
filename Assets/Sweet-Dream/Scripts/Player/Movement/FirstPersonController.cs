using System;
using Sirenix.OdinInspector;
using Unity.Cinemachine;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    private const float MoveDeadzoneSqr = 0.01f;
    private const float GroundedGravity = -2f;
    private const float StepsPerCycle = 2f;
    // El primer contacto llega tras un cuarto de paso.
    private const float InitialStepPhase = StepsPerCycle - 0.25f;

    private const string Tabs = "Tabs";
    private const string Velocidad = "Tabs/Movimiento/Velocidad";
    private const string Inercia = "Tabs/Movimiento/Inercia";
    private const string Fisica = "Tabs/Movimiento/Salto y empuje";
    private const string Agacharse = "Tabs/Movimiento/Agacharse";

    // ── Movimiento ───────────────────────────────────────────────
    [TabGroup(Tabs, "Movimiento", SdfIconType.LightningFill, TextColor = "orange")]
    [BoxGroup(Velocidad), LabelText("Caminar"), LabelWidth(120)]
    [PropertyRange(0.1f, 10f), SuffixLabel("m/s", true)]
    [SerializeField] private float moveSpeed = 3f;

    [BoxGroup(Velocidad), LabelText("Correr"), LabelWidth(120)]
    [PropertyRange(0.1f, 20f), SuffixLabel("m/s", true)]
    [InfoBox("Correr debería ser más rápido que caminar.", InfoMessageType.Warning, "@sprintSpeed <= moveSpeed")]
    [SerializeField] private float sprintSpeed = 5f;

    [BoxGroup(Inercia), LabelText("Arranque"), LabelWidth(120)]
    [Tooltip("Metros por segundo que gana cada segundo al arrancar.")]
    [PropertyRange(1f, 40f), SuffixLabel("m/s²", true)]
    [SerializeField] private float acceleration = 8f;

    [BoxGroup(Inercia), LabelText("Frenado"), LabelWidth(120)]
    [Tooltip("Metros por segundo que pierde cada segundo al frenar.")]
    [PropertyRange(1f, 40f), SuffixLabel("m/s²", true)]
    [SerializeField] private float deceleration = 16f;

    [BoxGroup(Fisica), LabelText("Fuerza de salto"), LabelWidth(120)]
    [PropertyRange(0.1f, 20f)]
    [SerializeField] private float jumpForce = 10f;

    [BoxGroup(Fisica), LabelText("Fuerza de empuje"), LabelWidth(120)]
    [PropertyRange(1f, 10f)]
    [SerializeField] private float pushForce = 4f;

    // ── Agacharse ────────────────────────────────────────────────
    [BoxGroup(Agacharse), LabelText("Altura agachado"), LabelWidth(130)]
    [Tooltip("Altura del CharacterController al agacharse.")]
    [PropertyRange(0.8f, 1.8f), SuffixLabel("m", true)]
    [SerializeField] private float crouchHeight = 1.2f;

    [BoxGroup(Agacharse), LabelText("Bajada de vista"), LabelWidth(130)]
    [Tooltip("Cuanto baja la camara (ojos) al estar completamente agachado.")]
    [PropertyRange(0f, 1.2f), SuffixLabel("m", true)]
    [SerializeField] private float crouchEyeDrop = 0.5f;

    [BoxGroup(Agacharse), LabelText("Velocidad agachado"), LabelWidth(130)]
    [Tooltip("Multiplicador de velocidad de caminar mientras esta agachado.")]
    [PropertyRange(0.1f, 1f), SuffixLabel("x", true)]
    [SerializeField] private float crouchSpeedMultiplier = 0.5f;

    [BoxGroup(Agacharse), LabelText("Suavidad transicion"), LabelWidth(130)]
    [Tooltip("Rapidez con la que el cuerpo y la camara pasan de pie a agachado.")]
    [PropertyRange(1f, 30f)]
    [SerializeField] private float crouchTransitionSpeed = 8f;

    // ── Interacción ──────────────────────────────────────────────
    [TabGroup(Tabs, "Interacción", SdfIconType.HandIndexFill, TextColor = "cyan")]
    [LabelText("Capas"), LabelWidth(120)]
    [SerializeField] private LayerMask Interactable;

    [TabGroup(Tabs, "Interacción")]
    [LabelText("Alcance"), LabelWidth(120), MinValue(0f), SuffixLabel("m", true)]
    [SerializeField] private float distancia = 2f;

    // ── Audio ────────────────────────────────────────────────────
    [TabGroup(Tabs, "Audio", SdfIconType.VolumeUpFill, TextColor = "green")]
    [LabelText("Distancia por paso"), LabelWidth(120)]
    [PropertyRange(0.1f, 10f), SuffixLabel("m", true)]
    [SerializeField] private float stepDistance = 2f;

    // ── Referencias ──────────────────────────────────────────────
    [TabGroup(Tabs, "Referencias", SdfIconType.Link45deg, TextColor = "yellow")]
    [Required, LabelText("Character Controller"), LabelWidth(140)]
    [SerializeField] private CharacterController controller;

    [TabGroup(Tabs, "Referencias")]
    [Required, LabelText("Cámara"), LabelWidth(140)]
    [SerializeField] private CinemachineCamera characterCamera;

    // ── Estado en tiempo real ────────────────────────────────────
    [TabGroup(Tabs, "Estado", SdfIconType.BugFill, TextColor = "red")]
    [ShowInInspector, LabelText("Velocidad actual"), LabelWidth(120)]
    [ProgressBar(0, "@sprintSpeed", ColorGetter = "@isSprinting ? new Color(1f, 0.55f, 0.1f) : new Color(0.3f, 0.75f, 0.4f)")]
    public float HorizontalSpeed => horizontalSpeed;

    [TabGroup(Tabs, "Estado")]
    [ShowInInspector, LabelText("Moviéndose"), LabelWidth(120)]
    public bool IsMoving => moveInput.sqrMagnitude > MoveDeadzoneSqr;

    [TabGroup(Tabs, "Estado"), LabelText("En el suelo"), LabelWidth(120), ReadOnly]
    [SerializeField] private bool isGrounded;

    [TabGroup(Tabs, "Estado"), LabelText("Entrada"), LabelWidth(120), ReadOnly]
    [SerializeField] private Vector2 moveInput;

    [TabGroup(Tabs, "Estado"), LabelText("Velocidad vertical"), LabelWidth(120), ReadOnly]
    [SerializeField] private float verticalVelocity;

    // Velocidad en el plano relativa a la mirada (x lateral, y adelante): girar la cámara no patina.
    private Vector2 localVelocity;
    private Transform cameraTransform;
    private float stepPhase = InitialStepPhase;
    private float horizontalSpeed;
    private bool walkingOnGround;
    private bool isSprinting;

    // Agacharse
    private bool crouchRequested;
    private bool isCrouched;
    private float standingHeight;
    private float standingCenterY;
    private Transform cameraTarget;
    private Vector3 eyesBaseLocalPosition;

    /// <summary>Se dispara al cruzar un contacto del ciclo de pasos. El parámetro es la velocidad horizontal actual.</summary>
    public event Action<float> OnFootstep;
    public event Action OnMovementReleased;

    private void Awake()
    {
        if (controller == null)
            controller = GetComponent<CharacterController>();

        cameraTransform = characterCamera != null
            ? characterCamera.transform
            : (Camera.main != null ? Camera.main.transform : transform);

        standingHeight = controller.height;
        standingCenterY = controller.center.y;

        if (characterCamera != null && characterCamera.Target.TrackingTarget != null)
        {
            cameraTarget = characterCamera.Target.TrackingTarget;
            eyesBaseLocalPosition = cameraTarget.localPosition;
        }

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;

    }

    private void OnEnable()
    {
        PlayerInputs.OnSprint += HandleSprint;
        PlayerInputs.OnCrouchChanged += HandleCrouch;
        PlayerInputs.OnMoveInputChange += HandleMove;
        PlayerInputs.OnJump += HandleJump;
        PlayerInputs.OnInteract += Interact;
    }

    private void OnDisable()
    {
        PlayerInputs.OnSprint -= HandleSprint;
        PlayerInputs.OnCrouchChanged -= HandleCrouch;
        PlayerInputs.OnMoveInputChange -= HandleMove;
        PlayerInputs.OnJump -= HandleJump;
        PlayerInputs.OnInteract -= Interact;
        isSprinting = false;
        crouchRequested = false;
        isCrouched = false;
        if (controller != null && standingHeight > 0f)
        {
            controller.height = standingHeight;
            Vector3 center = controller.center;
            center.y = standingCenterY;
            controller.center = center;
        }
        if (cameraTarget != null)
            cameraTarget.localPosition = eyesBaseLocalPosition;
        HandleMove(Vector2.zero);
        walkingOnGround = false;
        localVelocity = Vector2.zero;
    }

    private void Update()
    {
        isGrounded = controller.isGrounded;
        UpdateCrouch();
        Vector3 previousPosition = transform.position;
        Move();
        UpdateFootsteps(transform.position - previousPosition);
    }

    #region Crouch
    private void HandleCrouch(bool pressed)
    {
        if (!pressed) return;
        crouchRequested = !crouchRequested;
    }

    private void UpdateCrouch()
    {
        if (controller == null || standingHeight <= 0f) return;

        // Si se pide levantarse pero hay algo arriba, se queda agachado hasta que haya espacio.
        bool shouldCrouch = crouchRequested || !CanStandUp();
        isCrouched = shouldCrouch;

        float targetHeight = shouldCrouch
            ? Mathf.Min(crouchHeight, standingHeight - 0.01f)
            : standingHeight;

        float blend = 1f - Mathf.Exp(-crouchTransitionSpeed * Time.deltaTime);
        float newHeight = Mathf.Lerp(controller.height, targetHeight, blend);
        if (Mathf.Abs(newHeight - targetHeight) < 0.001f)
            newHeight = targetHeight;

        controller.height = newHeight;

        // Los pies quedan fijos: el centro sube/baja la mitad de lo que cambia la altura.
        Vector3 center = controller.center;
        center.y = standingCenterY - (standingHeight - newHeight) * 0.5f;
        controller.center = center;

        if (cameraTarget != null)
        {
            float crouchRange = Mathf.Max(0.01f, standingHeight - crouchHeight);
            float crouchFraction = Mathf.Clamp01((standingHeight - newHeight) / crouchRange);
            Vector3 local = eyesBaseLocalPosition;
            local.y = eyesBaseLocalPosition.y - crouchEyeDrop * crouchFraction;
            cameraTarget.localPosition = local;
        }
    }

    private bool CanStandUp()
    {
        if (controller == null || controller.height >= standingHeight - 0.01f)
            return true;

        float radius = controller.radius * 0.95f;
        Vector3 feet = transform.TransformPoint(controller.center - Vector3.up * (controller.height * 0.5f));
        Vector3 bottom = feet + Vector3.up * radius;
        Vector3 top = feet + Vector3.up * (standingHeight - radius);
        int mask = ~(1 << gameObject.layer);

        return !Physics.CheckCapsule(bottom, top, radius, mask, QueryTriggerInteraction.Ignore);
    }
    #endregion

    #region Move
    private void HandleMove(Vector2 input)
    {
        bool wasMoving = IsMoving;
        moveInput = input;

        if (wasMoving && !IsMoving)
            OnMovementReleased?.Invoke();
    }

    public void Move()
    {
        Vector3 cameraForward = cameraTransform.forward;
        cameraForward.y = 0f;

        if (cameraForward.sqrMagnitude > 0.0001f)
        {
            cameraForward.Normalize();
            transform.rotation = Quaternion.LookRotation(cameraForward);
        }
        else
        {
            cameraForward = transform.forward;
        }

        Vector2 targetVelocity = IsMoving ? moveInput * MoveSpeed : Vector2.zero;
        float rate = targetVelocity.sqrMagnitude > localVelocity.sqrMagnitude ? acceleration : deceleration;
        localVelocity = Vector2.MoveTowards(localVelocity, targetVelocity, rate * Time.deltaTime);
        Vector3 horizontalVelocity = cameraForward * localVelocity.y + transform.right * localVelocity.x;

        verticalVelocity += Physics.gravity.y * Time.deltaTime;

        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = GroundedGravity;

        controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);

        Vector3 velocity = controller.velocity;
        velocity.y = 0f;
        horizontalSpeed = velocity.magnitude;
    }
    #endregion

    #region Footsteps
    private void UpdateFootsteps(Vector3 displacement)
    {
        if (!controller.isGrounded || !IsMoving || stepDistance <= 0f)
        {
            walkingOnGround = false;
            return;
        }

        if (!walkingOnGround)
            stepPhase = InitialStepPhase;

        walkingOnGround = true;
        displacement.y = 0f;
        float nextPhase = stepPhase + displacement.magnitude / stepDistance;
        bool madeContact = Mathf.FloorToInt(nextPhase) > Mathf.FloorToInt(stepPhase);
        stepPhase = Mathf.Repeat(nextPhase, StepsPerCycle);

        if (madeContact)
            OnFootstep?.Invoke(horizontalSpeed);
    }
    #endregion

    #region Jump
    private void HandleJump()
    {
        if (controller == null || !controller.isGrounded || isCrouched) return;
        verticalVelocity = jumpForce;
    }
    #endregion

    #region Sprint
    private void HandleSprint(bool isHolding) => isSprinting = isHolding;
    #endregion

    #region Collider
    public void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Rigidbody body = hit.rigidbody;
        if (body == null || body.isKinematic || body.linearVelocity.sqrMagnitude > 0.0001f) return;

        Vector3 pushDir = hit.transform.position - transform.position;
        if (pushDir.sqrMagnitude < 0.0001f) return;

        body.AddForce(pushDir.normalized * pushForce, ForceMode.Impulse);
    }
    #endregion

    #region Gizmos
    private void OnDrawGizmos()
    {
        if (characterCamera == null) return;

        Transform cam = characterCamera.transform;

        // muestra la direccion de la camara y la distancia de interaccion
        Gizmos.color = Color.red;
        Gizmos.DrawRay(cam.position, cam.forward * distancia);
        // muestra un punto en la distancia de interaccion
        Gizmos.color = Color.blue;
        Gizmos.DrawSphere(cam.position + cam.forward * distancia, 0.1f);
    }
    #endregion

    #region Interact
    public void Interact() => GetLookTarget()?.Interact();

    // Lo que el jugador está mirando a distancia de interacción. Lo usa también el aviso del HUD.
    public IInteractable GetLookTarget()
    {
        if (cameraTransform == null) return null;

        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, distancia, Interactable)) return null;

        return hit.collider.GetComponentInParent<IInteractable>();
    }
    #endregion

    #region Getters
    public float CurrentSpeed => controller != null ? controller.velocity.magnitude : 0f;
    public float MoveSpeed => (isSprinting && !isCrouched ? sprintSpeed : moveSpeed) * (isCrouched ? crouchSpeedMultiplier : 1f);
    public float JumpForce => jumpForce;
    public float PushForce => pushForce;
    public bool IsGrounded => isGrounded;
    public bool IsSprinting => isSprinting && !isCrouched;
    public bool IsCrouched => isCrouched;
    public Vector2 MoveInput => moveInput;
    public float StepDistance => stepDistance;
    // Cada entero representa un contacto y el ciclo alterna ambos pies.
    public float StepPhase => stepPhase;
    public bool IsWalkingOnGround => walkingOnGround;
    #endregion
}
