using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavMeshAgent))]
public class EnemyController : MonoBehaviour
{
    [BoxGroup("References"), Required]
    [SerializeField] private EnemyDetection detection;

    // Datos de las escenas anteriores, empleados al inicializar un detector que aún no existe.
    [SerializeField, HideInInspector, FormerlySerializedAs("PlayerTransform")]
    private Transform legacyPlayer;
    [SerializeField, HideInInspector, FormerlySerializedAs("EyePoint")]
    private Transform legacyEyePoint;
    [SerializeField, HideInInspector, FormerlySerializedAs("DetectionRange")]
    private float legacyDetectionRange = 50f;
    [SerializeField, HideInInspector, FormerlySerializedAs("ViewAngle")]
    private float legacyViewAngle = 180f;
    [SerializeField, HideInInspector, FormerlySerializedAs("MemoryDuration")]
    private float legacyMemoryDuration = 5f;
    [SerializeField, HideInInspector, FormerlySerializedAs("ObstacleMask")]
    private LayerMask legacyObstacleMask;

    [BoxGroup("Combat"), MinValue(0.5f)]
    public float AttackRange = 2f;
    [BoxGroup("Combat"), MinValue(0.1f)]
    public float AttackCooldown = 1.5f;
    [BoxGroup("Combat"), MinValue(1)]
    public float AttackDamage = 10f;

    [BoxGroup("Movement")]
    public float WalkSpeed = 2f;
    [BoxGroup("Movement")]
    public float RunSpeed = 5f;
    [BoxGroup("Movement")]
    public float RotationSpeed = 10f;
    [BoxGroup("Movement"), Range(30f, 90f)]
    [SerializeField] private float turnThreshold = 55f;

    [BoxGroup("Patrol"), Required]
    public ZoneNode StartingNode;
    [BoxGroup("Patrol")]
    public float NodeWaitTime = 3f;
    [BoxGroup("Patrol"), Required]
    public PatrolZone[] PatrolZones = System.Array.Empty<PatrolZone>();
    [BoxGroup("Patrol")]
    public int MinNodesPerZone = 2;
    [BoxGroup("Patrol")]
    public int MaxNodesPerZone = 5;

    [BoxGroup("Health")]
    public float MaxHealth = 100f;
    [BoxGroup("Health"), ReadOnly]
    public float CurrentHealth;
    [BoxGroup("References"), ReadOnly]
    public NavMeshAgent Agent;

    [BoxGroup("Flashlight"), Range(0.1f, 1f)]
    public float FlashlightSlowMultiplier = 0.4f;
    [BoxGroup("Flashlight")]
    public float FlashlightSlowDuration = 3f;

    public StateMachine StateMachine;
    public RoamState RoamState;
    public ChaseState ChaseState;
    public SearchState SearchState;
    public AttackState AttackState;
    public DeadState DeadState;

    [HideInInspector] public IDoor NearbyDoor;

    public EnemyDetection Detection => detection;
    public Transform PlayerTransform => detection != null ? detection.PlayerTransform : legacyPlayer;
    public Transform EyePoint => detection != null ? detection.EyePoint : legacyEyePoint;
    public Vector3 LastSeenPosition => detection != null ? detection.LastSeenPosition : Vector3.zero;
    public Vector3 LastSeenDirection => detection != null ? detection.LastSeenDirection : Vector3.zero;
    public float LastTimeSeenPlayer => detection != null ? detection.LastTimeSeenPlayer : 0f;
    public bool IsDead => StateMachine != null && StateMachine.CurrentState == DeadState;
    public bool IsTurning => enemyAnimator != null && enemyAnimator.IsTurning;
    public float CurrentSpeed => CanNavigate && !Agent.isStopped ? Agent.velocity.magnitude : 0f;

    [BoxGroup("Debug"), ShowInInspector, ReadOnly]
    public string CurrentState => StateMachine?.CurrentState?.GetType().Name ?? "Sin inicializar";

    private EnemyAnimator enemyAnimator;
    private bool movementRequested;
    private bool controlsRotation;
    private bool previousUpdateRotation;
    private bool facingRequested;
    private Quaternion facingTarget;
    private float facingSmoothing;
    private float baseAgentSpeed;
    private float speedMultiplier = 1f;
    private float slowUntil;

    private bool CanNavigate => Agent != null && Agent.isActiveAndEnabled && Agent.isOnNavMesh;
    private bool CanAnimateTurns => enemyAnimator != null && enemyAnimator.isActiveAndEnabled && enemyAnimator.SupportsTurns;

    private void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        enemyAnimator = GetComponentInChildren<EnemyAnimator>();

        if (detection == null)
            detection = GetComponent<EnemyDetection>();

        if (detection == null)
        {
            detection = gameObject.AddComponent<EnemyDetection>();
            detection.ConfigureLegacy(legacyPlayer, legacyEyePoint, legacyDetectionRange,
                                      legacyViewAngle, legacyMemoryDuration, legacyObstacleMask);
        }
    }

    private void Start()
    {
        if (!CanNavigate || StartingNode == null || StartingNode.Zone == null ||
            PatrolZones == null || PatrolZones.Length == 0)
        {
            Debug.LogWarning("EnemyController necesita un NavMesh válido y una zona de patrulla con nodo inicial.", this);
            enabled = false;
            return;
        }

        CurrentHealth = MaxHealth;
        StateMachine = new StateMachine();
        RoamState = new RoamState(StateMachine, this);
        ChaseState = new ChaseState(StateMachine, this);
        SearchState = new SearchState(StateMachine, this);
        AttackState = new AttackState(StateMachine, this);
        DeadState = new DeadState(StateMachine, this);
        StateMachine.Initialize(RoamState);
    }

    private void Update()
    {
        if (StateMachine == null || IsDead || !CanNavigate)
            return;

        if (speedMultiplier != 1f && Time.time >= slowUntil)
        {
            speedMultiplier = 1f;
            Agent.speed = baseAgentSpeed;
        }

        facingRequested = false;
        StateMachine.Update();

        if (!IsDead && CanNavigate)
            UpdateNavigationFacing();
    }

    public void MoveTo(Vector3 destination)
    {
        if (!CanNavigate) return;

        movementRequested = true;
        if (!Agent.hasPath || IsTurning)
            SetAgentStopped(true);

        Agent.SetDestination(destination);
    }

    public void StopMoving()
    {
        movementRequested = false;
        if (!CanNavigate) return;

        Agent.ResetPath();
        SetAgentStopped(true);
    }

    public bool HasReachedDestination()
    {
        return CanNavigate && !IsTurning && !Agent.pathPending &&
            (!Agent.hasPath || Agent.remainingDistance <= Agent.stoppingDistance);
    }

    public void RotateTowards(Vector3 target)
    {
        Vector3 direction = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
        if (direction.sqrMagnitude > 0.0001f)
            RequestFacing(Quaternion.LookRotation(direction), RotationSpeed);
    }

    public void RequestFacing(Quaternion target, float smoothing)
    {
        facingRequested = true;
        facingTarget = target;
        facingSmoothing = smoothing;
    }

    public bool IsFacingPlayer(float tolerance)
    {
        if (PlayerTransform == null || IsTurning) return false;

        Vector3 direction = Vector3.ProjectOnPlane(PlayerTransform.position - transform.position, Vector3.up);
        return direction.sqrMagnitude <= 0.0001f || Vector3.Angle(transform.forward, direction) <= tolerance;
    }

private void UpdateNavigationFacing()
    {
        if (CanAnimateTurns && !controlsRotation)
        {
            previousUpdateRotation = Agent.updateRotation;
            Agent.updateRotation = false;
            controlsRotation = true;
        }
        else if (!CanAnimateTurns && controlsRotation)
        {
            Agent.updateRotation = previousUpdateRotation;
            controlsRotation = false;
        }

        if (CanAnimateTurns && IsTurning)
        {
            SetAgentStopped(true);
            return;
        }

        if (facingRequested)
        {
            SetAgentStopped(true);
            Face(facingTarget, facingSmoothing);
            return;
        }

        // Mientras se recalcula la ruta, el agente sigue avanzando por la anterior.
        if (!movementRequested || (Agent.pathPending && !Agent.hasPath))
        {
            SetAgentStopped(true);
            return;
        }

        if (CanAnimateTurns && Agent.hasPath && Agent.remainingDistance > Agent.stoppingDistance)
        {
            Vector3 direction = Vector3.ProjectOnPlane(Agent.steeringTarget - transform.position, Vector3.up);
            // Si ya va corriendo, gira sin detenerse; la animación de giro es solo para arrancar o caminar.
            bool running = !Agent.isStopped && Agent.velocity.magnitude > WalkSpeed;
            if (direction.sqrMagnitude > 0.0025f &&
                !Face(Quaternion.LookRotation(direction), running ? RotationSpeed : 0f, !running))
                return;
        }

        SetAgentStopped(false);
    }

private bool Face(Quaternion target, float smoothing, bool allowTurnAnimation = true)
    {
        if (allowTurnAnimation && CanAnimateTurns)
        {
            float angle = Vector3.SignedAngle(transform.forward, target * Vector3.forward, Vector3.up);
            if (Mathf.Abs(angle) >= turnThreshold)
            {
                SetAgentStopped(true);
                enemyAnimator.TryStartTurn(angle);
                return false;
            }
        }

        transform.rotation = smoothing > 0f
            ? Quaternion.Slerp(transform.rotation, target, smoothing * Time.deltaTime)
            : Quaternion.RotateTowards(transform.rotation, target, Agent.angularSpeed * Time.deltaTime);
        return true;
    }

    private void SetAgentStopped(bool stopped)
    {
        if (Agent.isStopped == stopped) return;

        Agent.isStopped = stopped;
        if (stopped)
            Agent.velocity = Vector3.zero;
    }

    public float DistanceToPlayer()
    {
        return PlayerTransform != null ? Vector3.Distance(transform.position, PlayerTransform.position) : Mathf.Infinity;
    }

    public bool CanSeePlayer() => detection != null && detection.isActiveAndEnabled && detection.CanSeePlayer();
    public bool RemembersPlayer() => detection != null && detection.RemembersPlayer();

    public void TryOpenNearbyDoor()
    {
        if (NearbyDoor != null)
            NearbyDoor.Open(transform);
    }

    public void TakeDamage(float damage)
    {
        if (IsDead || StateMachine == null) return;

        CurrentHealth -= damage;
        if (CurrentHealth <= 0f)
        {
            CurrentHealth = 0f;
            if (enemyAnimator != null)
            {
                enemyAnimator.CancelTurn();
                enemyAnimator.SetAnimation("Idle", EnemyAnimator.IdleHash);
            }
            StateMachine.ChangeState(DeadState);
        }
    }

    public void SetAgentSpeed(float speed)
    {
        if (Mathf.Approximately(speed, baseAgentSpeed) && Mathf.Approximately(Agent.speed, speed * speedMultiplier))
            return;

        baseAgentSpeed = speed;
        Agent.speed = baseAgentSpeed * speedMultiplier;
    }

    public void OnFlashlightHit()
    {
        if (IsDead || StateMachine == null || !CanNavigate) return;

        slowUntil = Time.time + FlashlightSlowDuration;
        if (speedMultiplier == FlashlightSlowMultiplier) return;

        speedMultiplier = FlashlightSlowMultiplier;
        Agent.speed = baseAgentSpeed * speedMultiplier;
    }

    private void OnDisable()
    {
        if (enemyAnimator != null)
            enemyAnimator.CancelTurn();

        if (controlsRotation && Agent != null)
            Agent.updateRotation = previousUpdateRotation;

        controlsRotation = false;
        if (CanNavigate)
            SetAgentStopped(true);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, AttackRange);
    }
}
