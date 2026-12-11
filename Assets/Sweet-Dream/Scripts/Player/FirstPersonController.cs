using UnityEngine;
using Unity.Cinemachine;
using Sirenix.OdinInspector;

public class FirstPersonController : MonoBehaviour
{
    [TabGroup("Referencias"), Required]
    [SerializeField] private CharacterController controller;

    [TabGroup("Referencias"), Required]
    [SerializeField] private CinemachineCamera characterCamera;

    [TabGroup("Movimiento"), LabelWidth(110)]
    [PropertyRange(0.1f, 20f)]
    [SerializeField] private float sprintSpeed = 10f;
    private float baseMoveSpeed;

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
    [SerializeField] private float stepDistance = 2f;

    private float distanceTravelled;
    private Vector3 lastPosition;

    private string[] footstepNames =
    {
    "FootStep01",
    "FootStep02",
    "FootStep03"
    };

    public void Awake()
    {
        baseMoveSpeed = moveSpeed;
        controller = GetComponent<CharacterController>();
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;

        lastPosition = transform.position;
    }

    public void OnEnable()
    {
        PlayerInputs.OnSprint += HandleSprint;
        PlayerInputs.OnMoveInputChange += HandleMove;
        PlayerInputs.OnJump += HandleJump;
        PlayerInputs.OnInteract += Interact;
    }

    public void OnDisable()
    {
        PlayerInputs.OnMoveInputChange -= HandleMove;
        PlayerInputs.OnJump -= HandleJump;
        PlayerInputs.OnInteract -= Interact;
        PlayerInputs.OnSprint -= HandleSprint;
    }

    public void Update()
    {
        isGrounded = controller.isGrounded;
        Move();

        HandleFootsteps();
    }

    #region Move
    private void HandleMove(Vector2 input)
    {
        moveInput = input;
    }

    public void Move()
    {
        Vector3 cameraForwardDir = characterCamera.transform.forward;
        cameraForwardDir.y = 0;
        cameraForwardDir.Normalize();

        if (cameraForwardDir != Vector3.zero)
            transform.rotation = Quaternion.LookRotation(cameraForwardDir);

        Vector3 moveDir = (cameraForwardDir * moveInput.y + transform.right * moveInput.x) * moveSpeed;

        verticalVelocity += Physics.gravity.y * Time.deltaTime;

        if (controller.isGrounded && verticalVelocity < 0)
            verticalVelocity = -2f;

        moveDir.y = verticalVelocity;

        controller.Move(moveDir * Time.deltaTime);
    }
    #endregion

    private void HandleFootsteps()
    {
        if (!controller.isGrounded)
        {
            distanceTravelled = 0;
            lastPosition = transform.position;
            return;
        }

        if (moveInput == Vector2.zero)
        {
            distanceTravelled = 0;
            lastPosition = transform.position;
            return;
        }

        distanceTravelled += Vector3.Distance(transform.position,lastPosition);

        lastPosition = transform.position;

        if (distanceTravelled >= stepDistance)
        {
            int randomIndex = Random.Range(0, footstepNames.Length);

            //GameManager.Instance.musicPool.PlayAudio(footstepNames[randomIndex]);

            distanceTravelled = 0;
        }
    }

    #region Jump
    private void HandleJump()
    {
        if (!controller.isGrounded) return;
        verticalVelocity = jumpForce;
    }
    #endregion

    #region Sprint
    private void HandleSprint(bool isHolding)
    {
        if (isHolding)
            moveSpeed = sprintSpeed;
        else
            moveSpeed = baseMoveSpeed;
    }
    #endregion

    #region Collider
    public void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Vector3 pushDir = (hit.transform.position - transform.position).normalized;

        if (hit.rigidbody != null && hit.rigidbody.linearVelocity == Vector3.zero)
            hit.rigidbody.AddForce(pushDir * pushForce, ForceMode.Impulse);
    }
    #endregion

    #region Gizmos
    private void OnDrawGizmos()
    {
        if (characterCamera != null)
        {
            // muestra la dirección de la cámara y la distancia de interacción
            Gizmos.color = Color.red;
            Gizmos.DrawRay(characterCamera.transform.position, characterCamera.transform.forward * distancia);
            // muestra un punto en la distancia de interacción
            Gizmos.color = Color.blue;
            Gizmos.DrawSphere(characterCamera.transform.position + characterCamera.transform.forward * distancia, 0.1f);
        }
    }
    #endregion

    #region Interact
    public void Interact()
    {
        Ray ray = new Ray(characterCamera.transform.position, characterCamera.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, distancia, Interactable))
        {
            IInteractable interactable = hit.collider.GetComponent<IInteractable>();
            if (interactable != null)
            {
                interactable.Interact();
            }
        }
    }
    #endregion

    #region Getters
    public float CurrentSpeed => controller.velocity.magnitude;
    public float MoveSpeed => moveSpeed;
    public float JumpForce => jumpForce;
    public float PushForce => pushForce;
    public bool IsGrounded => isGrounded;
    #endregion
}