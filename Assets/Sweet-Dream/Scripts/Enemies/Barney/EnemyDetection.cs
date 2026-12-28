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

    [BoxGroup("Visión"), Min(0f), Tooltip("Te percibe a esta distancia aunque estés a su espalda.")]
    [SerializeField] private float closeSenseRange = 1.5f;

    [BoxGroup("Visión"), Min(1f), Tooltip("Con la linterna encendida te ve desde más lejos.")]
    [SerializeField] private float flashlightRangeMultiplier = 1.4f;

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
    private FlashlightSystem[] flashlights;
    private Collider playerBody;

    public bool PlayerFlashlightOn
    {
        get
        {
            if (flashlights == null)
                flashlights = FindObjectsByType<FlashlightSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (var light in flashlights)
                if (light != null && light.isActiveAndEnabled && light.IsOn)
                    return true;

            return false;
        }
    }

    public float EffectiveRange => PlayerFlashlightOn ? detectionRange * flashlightRangeMultiplier : detectionRange;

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

        if (playerBody == null)
            playerBody = playerTransform.GetComponent<CharacterController>();

        // Cabeza, torso y piernas: basta con que se vea uno. Sigue la altura real del cuerpo.
        Vector3 center = playerBody != null ? playerBody.bounds.center : playerTransform.position;
        float half = playerBody != null ? playerBody.bounds.extents.y : 1f;

        Vector3 toBody = center - origin;
        Vector3 horizontal = Vector3.ProjectOnPlane(toBody, Vector3.up);
        bool isClose = horizontal.magnitude <= closeSenseRange && Mathf.Abs(center.y - transform.position.y) < 2.5f;

        if (!isClose)
        {
            float range = EffectiveRange;
            if (toBody.sqrMagnitude > range * range)
                return false;

            if (horizontal.sqrMagnitude > 0.0001f && Vector3.Angle(transform.forward, horizontal) > viewAngle * 0.5f)
                return false;
        }

        return HasLineOfSight(origin, center + Vector3.up * (half * 0.75f))
            || HasLineOfSight(origin, center)
            || HasLineOfSight(origin, center - Vector3.up * (half * 0.6f));
    }

    private bool HasLineOfSight(Vector3 origin, Vector3 target)
    {
        if (Physics.Linecast(origin, target, out RaycastHit hit, obstacleMask, QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(playerTransform))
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
