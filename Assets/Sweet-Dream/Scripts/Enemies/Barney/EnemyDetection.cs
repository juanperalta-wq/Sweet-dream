using Sirenix.OdinInspector;
using UnityEngine;

[DisallowMultipleComponent]
public class EnemyDetection : MonoBehaviour
{
    [BoxGroup("Referencias"), Required]
    [SerializeField] private Transform playerTransform;

    [BoxGroup("Referencias"), Required]
    [SerializeField] private Transform eyePoint;

    [BoxGroup("Visión"), Min(0f)]
    [SerializeField] private float detectionRange = 50f;

    [BoxGroup("Visión"), Range(0f, 360f)]
    [SerializeField] private float viewAngle = 180f;

    [BoxGroup("Visión")]
    [SerializeField] private LayerMask obstacleMask = 1;

    [BoxGroup("Memoria"), Min(0f)]
    [SerializeField] private float memoryDuration = 5f;

    [BoxGroup("Memoria"), ReadOnly, ShowInInspector]
    public Vector3 LastSeenPosition { get; private set; }

    [BoxGroup("Memoria"), ReadOnly, ShowInInspector]
    public Vector3 LastSeenDirection { get; private set; }

    public float LastTimeSeenPlayer { get; private set; }
    public Transform PlayerTransform => playerTransform;
    public Transform EyePoint => eyePoint;
    public float DetectionRange => detectionRange;
    public float ViewAngle => viewAngle;
    public float MemoryDuration => memoryDuration;
    public LayerMask ObstacleMask => obstacleMask;

    private bool hasSeenPlayer;
    private Vector3 directionAnchor;
    private int sampledFrame = -1;
    private bool visible;

    private void Awake()
    {
        if (playerTransform == null)
        {
            var player = FindFirstObjectByType<FirstPersonController>();
            if (player != null)
                playerTransform = player.transform;
        }
    }

    // Conserva las referencias de escenas anteriores cuando se crea el detector por código.
    internal void ConfigureLegacy(Transform player, Transform eyes, float range,
                                  float angle, float memory, LayerMask obstacles)
    {
        if (player != null)
            playerTransform = player;
        eyePoint = eyes;
        detectionRange = range;
        viewAngle = angle;
        memoryDuration = memory;
        obstacleMask = obstacles.value == 0 ? LayerMask.GetMask("Default") : obstacles;
        sampledFrame = -1;
    }

    public bool CanSeePlayer()
    {
        if (sampledFrame == Time.frameCount)
            return visible;

        sampledFrame = Time.frameCount;
        visible = EvaluateVisibility();
        if (visible)
            RememberPlayer();

        return visible;
    }

    private bool EvaluateVisibility()
    {
        if (playerTransform == null || !playerTransform.gameObject.activeInHierarchy)
            return false;

        Vector3 origin = eyePoint != null ? eyePoint.position : transform.position + Vector3.up * 1.6f;
        Vector3 target = playerTransform.position + Vector3.up * 1f;
        Vector3 toPlayer = target - origin;

        if (toPlayer.sqrMagnitude > detectionRange * detectionRange)
            return false;

        Vector3 horizontal = Vector3.ProjectOnPlane(toPlayer, Vector3.up);
        if (horizontal.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, horizontal) > viewAngle * 0.5f)
            return false;

        float distance = toPlayer.magnitude;
        if (distance > 0.001f && Physics.Raycast(origin, toPlayer / distance, out RaycastHit hit,
                distance, obstacleMask, QueryTriggerInteraction.Ignore))
        {
            Debug.DrawLine(origin, hit.point, Color.red);
            return false;
        }

        Debug.DrawLine(origin, target, Color.green);
        return true;
    }

    private void RememberPlayer()
    {
        Vector3 current = playerTransform.position;
        if (!hasSeenPlayer)
        {
            directionAnchor = current;
            hasSeenPlayer = true;
        }
        else
        {
            Vector3 displacement = Vector3.ProjectOnPlane(current - directionAnchor, Vector3.up);
            if (displacement.sqrMagnitude >= 0.04f)
            {
                LastSeenDirection = displacement.normalized;
                directionAnchor = current;
            }
        }

        LastSeenPosition = current;
        LastTimeSeenPlayer = Time.time;
    }

    public bool RemembersPlayer()
    {
        return hasSeenPlayer && Time.time - LastTimeSeenPlayer <= memoryDuration;
    }

    private void OnEnable()
    {
        sampledFrame = -1;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 origin = eyePoint != null ? eyePoint.position : transform.position;
        Gizmos.color = Color.blue;
        Gizmos.DrawWireSphere(origin, detectionRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawRay(origin, Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward * detectionRange);
        Gizmos.DrawRay(origin, Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward * detectionRange);
    }
}
