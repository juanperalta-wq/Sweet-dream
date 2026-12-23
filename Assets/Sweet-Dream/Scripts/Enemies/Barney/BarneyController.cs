using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.AI;

public class BarneyController : MonoBehaviour
{
    [TabGroup("Referencias"), Required]
    [SerializeField] private NavMeshAgent agent;

    [TabGroup("Movimiento"), Range(1, 10)]
    [SerializeField] private float walkSpeed = 1f;

    [TabGroup("Movimiento"), Range(1, 10)]
    [SerializeField] private float runSpeed = 4f;

    [TabGroup("Movimiento"), Range(30f, 90f)]
    [Tooltip("Ángulo mínimo para detenerse y reproducir una animación de giro.")]
    [SerializeField] private float turnThreshold = 55f;

    [TabGroup("Debug"), ReadOnly]
    [SerializeField] private float currentSpeed;

    private BarneyAnimator turnAnimator;
    private bool controlsRotation;
    private bool previousUpdateRotation;
    private bool pausedForTurn;

    public void Start()
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        turnAnimator = GetComponentInChildren<BarneyAnimator>();
        if (agent != null)
            agent.speed = walkSpeed;
    }

    private void Update()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
        {
            currentSpeed = 0f;
            return;
        }

        if (turnAnimator != null && turnAnimator.isActiveAndEnabled && turnAnimator.SupportsTurns)
        {
            if (!controlsRotation)
            {
                previousUpdateRotation = agent.updateRotation;
                agent.updateRotation = false;
                controlsRotation = true;
            }

            UpdateFacing();
        }
        else
        {
            RestoreNavigation();
        }

        currentSpeed = pausedForTurn ? 0f : agent.velocity.magnitude;
    }

    private void UpdateFacing()
    {
        if (turnAnimator.IsTurning || agent.pathPending)
        {
            PauseForTurn();
            return;
        }

        if (agent.hasPath && agent.remainingDistance > agent.stoppingDistance)
        {
            Vector3 direction = agent.steeringTarget - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.0025f)
            {
                float angle = Vector3.SignedAngle(transform.forward, direction, Vector3.up);
                if (Mathf.Abs(angle) >= turnThreshold)
                {
                    PauseForTurn();
                    turnAnimator.TryStartTurn(angle);
                    return;
                }

                Quaternion target = Quaternion.LookRotation(direction);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, agent.angularSpeed * Time.deltaTime);
            }
        }

        ResumeAfterTurn();
    }

    private void PauseForTurn()
    {
        if (!pausedForTurn)
        {
            pausedForTurn = true;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }
    }

    private void ResumeAfterTurn()
    {
        if (!pausedForTurn) return;

        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            agent.isStopped = false;

        pausedForTurn = false;
    }

    private void RestoreNavigation()
    {
        if (controlsRotation && agent != null)
            agent.updateRotation = previousUpdateRotation;

        controlsRotation = false;
        ResumeAfterTurn();
    }

    private void OnDisable()
    {
        if (turnAnimator != null)
            turnAnimator.CancelTurn();

        RestoreNavigation();
        currentSpeed = 0f;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("BoxTransition"))
            Destroy(gameObject);
    }

    public float WalkSpeed => walkSpeed;
    public float RunSpeed => runSpeed;
    public float CurrentSpeed => currentSpeed;
}
