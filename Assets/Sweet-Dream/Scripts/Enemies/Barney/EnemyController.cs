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
    [BoxGroup("Combat"), Min(0f)]
    [Tooltip("Segundo de la animación de ataque en el que golpea.")]
    public float AttackHitTime = 0.43f;
    [BoxGroup("Combat"), Min(0.1f)]
    [Tooltip("Duración de la animación de ataque.")]
    public float AttackDuration = 1f;
    [BoxGroup("Combat"), Min(0f)]
    [Tooltip("Margen extra sobre AttackRange para que el golpe todavía conecte.")]
    public float AttackReachMargin = 0.3f;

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

    // ── Oído y sospecha ──────────────────────────────────────────
    [BoxGroup("Oído y sospecha"), Min(0f)]
    [Tooltip("Multiplicador del radio audible de los ruidos.")]
    public float HearingSensitivity = 1f;
    [BoxGroup("Oído y sospecha"), Min(0f)]
    [Tooltip("Velocidad a la que sube la sospecha al ver al jugador (0..1 por segundo).")]
    public float SightSuspicionPerSecond = 1.6f;
    [BoxGroup("Oído y sospecha"), Min(0f)]
    [Tooltip("Velocidad a la que baja la sospecha cuando deja de ver u oír al jugador.")]
    public float SuspicionDecayPerSecond = 0.15f;
    [BoxGroup("Oído y sospecha"), Range(0f, 1f)]
    [Tooltip("Sospecha necesaria para ir a investigar (0..1).")]
    public float InvestigateThreshold = 0.35f;
    [BoxGroup("Oído y sospecha"), Range(0f, 1f)]
    [Tooltip("Sospecha máxima que pueden generar solo los ruidos (sin ver al jugador).")]
    public float MaxNoiseSuspicion = 0.85f;
    [BoxGroup("Oído y sospecha"), Min(0f)]
    [Tooltip("Sospecha que añade un ruido perfectamente audible.")]
    public float NoiseSuspicionGain = 0.35f;

    [BoxGroup("Oído y sospecha"), Range(0.1f, 1f)]
    [Tooltip("Cuánto queda del alcance de un ruido por cada pared en medio.")]
    public float WallHearingFactor = 0.5f;
    [BoxGroup("Oído y sospecha"), Min(1f)]
    [Tooltip("Con la linterna encendida sospecha más rápido.")]
    public float FlashlightSightMultiplier = 1.5f;

    [BoxGroup("Anticipación y alerta"), Min(0f)]
    [Tooltip("Metros que se adelanta en la dirección de huida al perderte.")]
    public float EscapePredictionDistance = 3f;
    [BoxGroup("Anticipación y alerta"), Min(0f)]
    [Tooltip("Segundos que sigue en alerta después de rendirse.")]
    public float AlertDuration = 60f;
    [BoxGroup("Anticipación y alerta"), Min(0f)]
    [Tooltip("Radio alrededor de donde te perdió por el que patrulla en alerta.")]
    public float AlertPatrolRadius = 10f;

    // Punto desde el que empieza a buscar.
    public Vector3 SearchOrigin { get; set; }
    public Vector3 AlertPoint { get; private set; }
    public bool IsOnAlert => Time.time < alertUntil;
    public float PatrolSpeed => IsOnAlert ? WalkSpeed * 1.15f : WalkSpeed;
    public float CurrentInvestigateThreshold => IsOnAlert ? InvestigateThreshold * 0.5f : InvestigateThreshold;
    private float alertUntil;

    public void StartAlert()
    {
        AlertPoint = SearchOrigin;
        alertUntil = Time.time + AlertDuration;
    }

    // Punto por delante de donde te vio por última vez, sin atravesar paredes del NavMesh.
    public Vector3 PredictEscapePoint()
    {
        Vector3 lastSeen = LastSeenPosition;
        if (!NavMesh.SamplePosition(lastSeen, out NavMeshHit from, 2f, NavMesh.AllAreas))
            return lastSeen;

        Vector3 ahead = from.position + LastSeenDirection * EscapePredictionDistance;
        return NavMesh.Raycast(from.position, ahead, out NavMeshHit edge, NavMesh.AllAreas) ? edge.position : ahead;
    }

    private int CountWallsBetween(Vector3 from, GameObject source)
    {
        Vector3 ear = EyePoint != null ? EyePoint.position : transform.position + Vector3.up * 1.6f;
        Vector3 direction = ear - from;
        int mask = detection != null ? detection.ObstacleMask.value : LayerMask.GetMask("Default");
        int walls = 0;

        foreach (RaycastHit hit in Physics.RaycastAll(from, direction.normalized, direction.magnitude, mask, QueryTriggerInteraction.Ignore))
        {
            Transform t = hit.transform;
            if (t.IsChildOf(transform)) continue;
            if (source != null && t.IsChildOf(source.transform)) continue;
            if (PlayerTransform != null && t.IsChildOf(PlayerTransform)) continue;
            walls++;
        }

        return walls;
    }

    public StateMachine StateMachine;
    public RoamState RoamState;
    public ChaseState ChaseState;
    public SearchState SearchState;
    public InvestigateState InvestigateState;
    public AttackState AttackState;
    public DeadState DeadState;

    [HideInInspector] public IDoor NearbyDoor;

    public EnemyDetection Detection => detection;
    public BarneyScreamer Screamer { get; private set; }
    public Transform PlayerTransform => detection != null ? detection.PlayerTransform : legacyPlayer;
    public Transform EyePoint => detection != null ? detection.EyePoint : legacyEyePoint;
    public Vector3 LastSeenPosition => detection != null ? detection.LastSeenPosition : Vector3.zero;
    public Vector3 LastSeenDirection => detection != null ? detection.LastSeenDirection : Vector3.zero;
    public float LastTimeSeenPlayer => detection != null ? detection.LastTimeSeenPlayer : 0f;
    public void StartAttackAnimation()
    {
        if (enemyAnimator != null) enemyAnimator.StartAttack();
    }

    public void EndAttackAnimation()
    {
        if (enemyAnimator != null) enemyAnimator.EndAttack();
    }

    public bool IsDead => StateMachine != null && StateMachine.CurrentState == DeadState;
    public bool IsTurning => enemyAnimator != null && enemyAnimator.IsTurning;

    // Nivel de sospecha actual (0 = tranquilo, 1 = persecución).
    public float Suspicion => suspicion;
    public Vector3 LastNoisePosition => lastNoisePosition;
    public float LastNoiseTime => lastNoiseTime;
    public int LastNoiseCounter => lastNoiseCounter;
    public bool HasRecentNoise(float maxAge) => hasHeardNoise && Time.time - lastNoiseTime <= maxAge;
    public float CurrentSpeed => CanNavigate && !Agent.isStopped ? Agent.velocity.magnitude : 0f;

    [BoxGroup("Debug"), ShowInInspector, ReadOnly]
    public string CurrentState => StateMachine?.CurrentState?.GetType().Name ?? "Sin inicializar";

    private EnemyAnimator enemyAnimator;
    private bool movementRequested;
    private Vector3 requestedDestination;
    private IDoor openingDoor;
    private float doorOpenDeadline;
    private float nextDoorAttempt;
    private const float DoorOpenTimeout = 5f;
    private const float DoorRetryDelay = 1f;
    private bool controlsRotation;
    private bool previousUpdateRotation;
    private bool facingRequested;
    private Quaternion facingTarget;
    private float facingSmoothing;
    private float baseAgentSpeed;
    private float speedMultiplier = 1f;
    private float slowUntil;

    // Estado de alerta / oído.
    private float suspicion;
    private Vector3 lastNoisePosition;
    private float lastNoiseTime = float.NegativeInfinity;
    private bool hasHeardNoise;
    private int lastNoiseCounter;
    private FirstPersonController playerMovement;

    private bool IsAlerted => StateMachine != null &&
        (StateMachine.CurrentState == ChaseState || StateMachine.CurrentState == AttackState);

    private bool CanNavigate => Agent != null && Agent.isActiveAndEnabled && Agent.isOnNavMesh;
    private bool CanAnimateTurns => enemyAnimator != null && enemyAnimator.isActiveAndEnabled && enemyAnimator.SupportsTurns;

    private void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        enemyAnimator = GetComponentInChildren<EnemyAnimator>();
        Screamer = GetComponent<BarneyScreamer>();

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
        InvestigateState = new InvestigateState(StateMachine, this);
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

        UpdateSuspicion();
        facingRequested = false;
        if (UpdateDoorNavigation())
            return;

        StateMachine.Update();

        if (!IsDead && CanNavigate && openingDoor == null)
            UpdateNavigationFacing();
    }

    // Actualiza la sospecha según lo que ve y oye. La usan los estados para pasar
    // de patrulla a investigar y de investigar a persecución.
    private void UpdateSuspicion()
    {
        if (StateMachine == null || IsDead) return;

        if (IsAlerted)
        {
            suspicion = 1f;
            return;
        }
        if (StateMachine.CurrentState == SearchState)
        {
            suspicion = Mathf.Max(suspicion, 0.9f);
            return;
        }

        if (CanSeePlayer())
        {
            if (playerMovement == null && PlayerTransform != null)
                playerMovement = PlayerTransform.GetComponentInParent<FirstPersonController>();

            float range = detection != null ? Mathf.Max(0.01f, detection.EffectiveRange) : 12f;
            float proximity = 1f - Mathf.Clamp01(DistanceToPlayer() / range);
            float gainRate = SightSuspicionPerSecond * (0.6f + 0.8f * proximity);
            if (playerMovement != null && playerMovement.IsSprinting)
                gainRate *= 1.2f;
            if (detection != null && detection.PlayerFlashlightOn)
                gainRate *= FlashlightSightMultiplier;

            suspicion = Mathf.Min(1f, suspicion + gainRate * Time.deltaTime);
        }
        else
        {
            suspicion = Mathf.Max(0f, suspicion - SuspicionDecayPerSecond * Time.deltaTime);
        }
    }

    private void HandleNoise(Vector3 position, float radius, GameObject source)
    {
        if (IsDead || StateMachine == null) return;
        if (source != null && (source == gameObject || source.GetComponentInParent<EnemyController>() != null))
            return;

        float effectiveRadius = radius * Mathf.Max(0.01f, HearingSensitivity) * (IsOnAlert ? 1.4f : 1f);
        float distance = Vector3.Distance(transform.position, position);
        if (distance > effectiveRadius) return;

        // Las paredes amortiguan el ruido.
        effectiveRadius *= Mathf.Pow(WallHearingFactor, CountWallsBetween(position, source));
        if (distance > effectiveRadius) return;

        float closeness = 1f - (distance / effectiveRadius);
        lastNoisePosition = position;
        lastNoiseTime = Time.time;
        hasHeardNoise = true;
        lastNoiseCounter++;

        // Los ruidos generan sospecha hasta un tope; hace falta ver al jugador para pasar a persecución.
        if (StateMachine.CurrentState == RoamState || StateMachine.CurrentState == InvestigateState)
        {
            float cap = Mathf.Min(1f, Mathf.Max(suspicion, MaxNoiseSuspicion));
            suspicion = Mathf.Min(suspicion + NoiseSuspicionGain * closeness, cap);
        }
    }

    // Al volver a patrullar se olvida todo lo anterior.
    public void ResetAlertState()
    {
        suspicion = 0f;
        hasHeardNoise = false;
        lastNoiseTime = float.NegativeInfinity;
    }

    public void MoveTo(Vector3 destination)
    {
        if (!CanNavigate) return;

        movementRequested = true;
        requestedDestination = destination;
        if (openingDoor != null)
            return;

        if (!Agent.hasPath || IsTurning)
            SetAgentStopped(true);

        Agent.SetDestination(destination);
    }

    public void StopMoving()
    {
        movementRequested = false;
        openingDoor = null;
        if (!CanNavigate) return;

        Agent.ResetPath();
        SetAgentStopped(true);
    }

    public bool HasReachedDestination()
    {
        return CanNavigate && openingDoor == null && !IsTurning && !Agent.pathPending &&
            (!Agent.hasPath || Agent.remainingDistance <= Agent.stoppingDistance);
    }

    public bool CanPlanRoute(Vector3 destination, NavMeshPath path)
    {
        if (!CanNavigate || !Agent.CalculatePath(destination, path))
            return false;

        if (path.status == NavMeshPathStatus.PathComplete)
            return true;

        // Una ruta parcial puede terminar ante una puerta que Barney puede abrir.
        Vector3[] corners = path.corners;
        if (path.status != NavMeshPathStatus.PathPartial || corners.Length == 0)
            return false;

        Vector3 approach = corners[corners.Length - 1] + Vector3.up * Agent.radius;
        foreach (Collider collider in Physics.OverlapSphere(approach, Agent.radius, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            if (collider.isTrigger && collider.TryGetComponent(out EnemyDoorAdapter door) &&
                door.isActiveAndEnabled && !door.IsPassable)
                return true;
        }

        return false;
    }

    private bool UpdateDoorNavigation()
    {
        if (!movementRequested)
            return false;

        if (openingDoor != null)
        {
            if ((openingDoor is Object doorObject && doorObject == null) || Time.time >= doorOpenDeadline)
            {
                openingDoor = null;
                nextDoorAttempt = Time.time + DoorRetryDelay;
                Agent.SetDestination(requestedDestination);
                return false;
            }

            if (openingDoor.IsPassable)
            {
                openingDoor = null;
                Agent.SetDestination(requestedDestination);
                return true;
            }

            if (!openingDoor.IsOpen)
                openingDoor.Open(transform);

            return true;
        }

        if (Agent.pathPending || IsTurning || NearbyDoor == null ||
            (NearbyDoor is Object nearbyObject && nearbyObject == null) || NearbyDoor.IsPassable)
            return false;

        if (NearbyDoor.IsOpen)
            return BeginDoorOpening();

        float approachDistance = Mathf.Max(Agent.stoppingDistance, Agent.radius + 0.15f);
        if (Agent.hasPath)
        {
            if (Agent.pathStatus == NavMeshPathStatus.PathComplete || Agent.remainingDistance > approachDistance)
                return false;
        }
        else if (Vector3.ProjectOnPlane(requestedDestination - transform.position, Vector3.up).sqrMagnitude <= approachDistance * approachDistance)
        {
            return false;
        }

        return BeginDoorOpening();
    }

    private bool BeginDoorOpening()
    {
        if (!movementRequested || !CanNavigate || openingDoor != null || NearbyDoor == null ||
            (NearbyDoor is Object doorObject && doorObject == null) || NearbyDoor.IsPassable || Time.time < nextDoorAttempt)
            return false;

        openingDoor = NearbyDoor;
        doorOpenDeadline = Time.time + DoorOpenTimeout;
        SetAgentStopped(true);
        openingDoor.Open(transform);
        return true;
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
            // En persecución/ataque no se permite que una animación de giro frene al enemigo.
            if (IsAlerted)
                enemyAnimator.CancelTurn();
            else
            {
                SetAgentStopped(true);
                return;
            }
        }

        if (facingRequested)
        {
            SetAgentStopped(true);
            // Al mirar alrededor (buscar/investigar) usa la animación de giro; en ataque Face la omite.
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
            // Si ya va corriendo o está alerta, gira sin detenerse; la animación de giro es solo para patrullar/buscar.
            bool running = IsAlerted || (!Agent.isStopped && Agent.velocity.magnitude > WalkSpeed);
            float smoothing = running ? RotationSpeed * (IsAlerted ? 1.4f : 1f) : 0f;
            if (direction.sqrMagnitude > 0.0025f &&
                !Face(Quaternion.LookRotation(direction), smoothing, !running))
                return;
        }

        SetAgentStopped(false);
    }

private bool Face(Quaternion target, float smoothing, bool allowTurnAnimation = true)
    {
        if (allowTurnAnimation && !IsAlerted && CanAnimateTurns)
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
        BeginDoorOpening();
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

    private void OnEnable()
    {
        NoiseSystem.OnNoise += HandleNoise;
    }

    private void OnDisable()
    {
        NoiseSystem.OnNoise -= HandleNoise;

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
