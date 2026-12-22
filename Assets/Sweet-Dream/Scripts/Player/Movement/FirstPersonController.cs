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

    [TabGroup("Referencias"), Required]
    [SerializeField] private CharacterController controller;

    [TabGroup("Referencias"), Required]
    [SerializeField] private CinemachineCamera characterCamera;

    [TabGroup("Movimiento"), LabelWidth(110)]
    [PropertyRange(0.1f, 20f)]
    [SerializeField] private float sprintSpeed = 10f;

    [TabGroup("Movimiento"), LabelWidth(110)]
    [PropertyRange(0.1f, 10f)]
    [SerializeField] private float moveSpeed = 5f;

    [TabGroup("Movimiento"), LabelWidth(110)]
    [PropertyRange(0.1f, 20f)]
    [SerializeField] private float jumpForce = 10f;

    [TabGroup("Movimiento"), LabelWidth(110)]
    [Range(1, 10)]
    [SerializeField] private float pushForce = 4f;

    [TabGroup("Debug"), ReadOnly]
    [SerializeField] private Vector2 moveInput;

    [TabGroup("Debug"), ReadOnly]
    [SerializeField] private float verticalVelocity;

    [TabGroup("Debug"), ReadOnly]
    [SerializeField] private bool isGrounded;

    [TabGroup("Interaccion"), LabelWidth(110)]
    [SerializeField] private LayerMask Interactable;

    [TabGroup("Interaccion")]
    [SerializeField] private float distancia = 2f;

    [TabGroup("Audio")]
    [PropertyRange(0.1f, 10f)]
    [SerializeField] private float stepDistance = 2f;

    private Transform cameraTransform;
    private float stepPhase = InitialStepPhase;
    private float horizontalSpeed;
    private bool walkingOnGround;
    private bool isSprinting;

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

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;

    }

    private void OnEnable()
    {
        PlayerInputs.OnSprint += HandleSprint;
        PlayerInputs.OnMoveInputChange += HandleMove;
        PlayerInputs.OnJump += HandleJump;
        PlayerInputs.OnInteract += Interact;
    }

    private void OnDisable()
    {
        PlayerInputs.OnSprint -= HandleSprint;
        PlayerInputs.OnMoveInputChange -= HandleMove;
        PlayerInputs.OnJump -= HandleJump;
        PlayerInputs.OnInteract -= Interact;
        isSprinting = false;
        HandleMove(Vector2.zero);
        walkingOnGround = false;
    }

    private void Update()
    {
        isGrounded = controller.isGrounded;
        Vector3 previousPosition = transform.position;
        Move();
        UpdateFootsteps(transform.position - previousPosition);
    }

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

        float currentSpeed = MoveSpeed;
        Vector3 horizontalVelocity = (cameraForward * moveInput.y + transform.right * moveInput.x) * currentSpeed;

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
        if (controller == null || !controller.isGrounded) return;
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
    public void Interact()
    {
        if (cameraTransform == null) return;

        Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
        if (!Physics.Raycast(ray, out RaycastHit hit, distancia, Interactable)) return;

        IInteractable interactable = hit.collider.GetComponentInParent<IInteractable>();
        if (interactable != null)
            interactable.Interact();
    }
    #endregion

    #region Getters
    public float CurrentSpeed => controller != null ? controller.velocity.magnitude : 0f;
    public float MoveSpeed => isSprinting ? sprintSpeed : moveSpeed;
    public float JumpForce => jumpForce;
    public float PushForce => pushForce;
    public bool IsGrounded => isGrounded;
    public bool IsSprinting => isSprinting;
    public Vector2 MoveInput => moveInput;
    public float StepDistance => stepDistance;
    // Cada entero representa un contacto y el ciclo alterna ambos pies.
    public float StepPhase => stepPhase;
    public bool IsWalkingOnGround => walkingOnGround;

    [ShowInInspector, ReadOnly, TabGroup("Debug")]
    public float HorizontalSpeed => horizontalSpeed;

    [ShowInInspector, ReadOnly, TabGroup("Debug")]
    public bool IsMoving => moveInput.sqrMagnitude > MoveDeadzoneSqr;
    #endregion
}
