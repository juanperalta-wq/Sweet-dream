using Sirenix.OdinInspector;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Reacción de cámara al recibir daño (estilo Outlast): un golpe seco que desplaza,
/// inclina y gira la cámara en la dirección del impacto, con retorno amortiguado
/// (muelle subamortiguado que rebota ligeramente antes de estabilizarse).
/// Va en el mismo GameObject que la CinemachineCamera (FirstPersonCamera) y modifica
/// el CameraState en la etapa Finalize, igual que CinemachineHeadBob.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Sweet Dream/Camera/Cinemachine Damage Recoil")]
public class CinemachineDamageRecoil : CinemachineExtension
{
    private const string Tabs = "Tabs";

    // ── General ──────────────────────────────────────────────────
    [BoxGroup("General"), LabelText("Activado"), LabelWidth(150), ToggleLeft]
    [Tooltip("Desactiva la reacción sin quitar el componente.")]
    [SerializeField] private bool effectEnabled = true;

    [BoxGroup("General"), LabelText("Intensidad global"), LabelWidth(150), EnableIf(nameof(effectEnabled))]
    [PropertyRange(0f, 2f)]
    [SerializeField] private float intensity = 1f;

    // ── Giro de cámara ───────────────────────────────────────────
    [TabGroup(Tabs, "Giro", SdfIconType.ArrowDownUp, TextColor = "cyan")]
    [LabelText("Pitch (grados)"), LabelWidth(190)]
    [PropertyRange(0f, 25f), SuffixLabel("°", true)]
    [Tooltip("Cuánto se levanta la vista cuando el golpe empuja hacia atrás.")]
    [SerializeField] private float pitchKick = 7f;

    [TabGroup(Tabs, "Giro")]
    [LabelText("Yaw (grados)"), LabelWidth(190)]
    [PropertyRange(0f, 25f), SuffixLabel("°", true)]
    [Tooltip("Cuánto gira la cámara hacia el lado en el que empuja el golpe.")]
    [SerializeField] private float yawKick = 8f;

    [TabGroup(Tabs, "Giro")]
    [LabelText("Roll / inclinación (grados)"), LabelWidth(190)]
    [PropertyRange(0f, 30f), SuffixLabel("°", true)]
    [Tooltip("Inclinación lateral de la cabeza al recibir el golpe de lado.")]
    [SerializeField] private float rollKick = 14f;

    // ── Desplazamiento ───────────────────────────────────────────
    [TabGroup(Tabs, "Desplazamiento", SdfIconType.PersonFill, TextColor = "orange")]
    [LabelText("Empuje lateral / trasero"), LabelWidth(190)]
    [PropertyRange(0f, 0.5f), SuffixLabel("m", true)]
    [Tooltip("Cuánto se desplaza la cámara en la dirección del empuje.")]
    [SerializeField] private float positionKick = 0.12f;

    [TabGroup(Tabs, "Desplazamiento")]
    [LabelText("Hundida vertical"), LabelWidth(190)]
    [PropertyRange(0f, 0.3f), SuffixLabel("m", true)]
    [Tooltip("Cuánto baja la cámara en el golpe (sensación de peso).")]
    [SerializeField] private float verticalDip = 0.05f;

    // ── FOV ──────────────────────────────────────────────────────
    [TabGroup(Tabs, "FOV", SdfIconType.LightningFill, TextColor = "yellow")]
    [LabelText("Golpe de FOV (grados)"), LabelWidth(190)]
    [PropertyRange(0f, 20f), SuffixLabel("°", true)]
    [Tooltip("Estrechamiento breve del campo de visión al recibir el golpe.")]
    [SerializeField] private float fovKick = 6f;

    [TabGroup(Tabs, "FOV")]
    [LabelText("Recuperación del FOV"), LabelWidth(190)]
    [PropertyRange(1f, 30f)]
    [SerializeField] private float fovRecovery = 8f;

    // ── Muelle ───────────────────────────────────────────────────
    [TabGroup(Tabs, "Muelle", SdfIconType.Link45deg, TextColor = "green")]
    [LabelText("Frecuencia angular"), LabelWidth(190)]
    [PropertyRange(4f, 50f), SuffixLabel("rad/s", true)]
    [Tooltip("Rapidez del retorno de la rotación. Más alto = golpe más seco.")]
    [SerializeField] private float angularFrequency = 18f;

    [TabGroup(Tabs, "Muelle")]
    [LabelText("Amortiguación angular"), LabelWidth(190)]
    [PropertyRange(0f, 1.5f)]
    [Tooltip("Menor = rebota más veces antes de estabilizarse.")]
    [SerializeField] private float angularDamping = 0.42f;

    [TabGroup(Tabs, "Muelle")]
    [LabelText("Frecuencia posicional"), LabelWidth(190)]
    [PropertyRange(4f, 50f), SuffixLabel("rad/s", true)]
    [SerializeField] private float positionFrequency = 14f;

    [TabGroup(Tabs, "Muelle")]
    [LabelText("Amortiguación posicional"), LabelWidth(190)]
    [PropertyRange(0f, 1.5f)]
    [SerializeField] private float positionDamping = 0.5f;

    // ── Estado en tiempo de ejecución ────────────────────────────
    private Vector3 angularOffset;      // pitch (x), yaw (y), roll (z) en grados
    private Vector3 angularVelocity;
    private Vector3 positionOffset;     // offset local de cámara en metros
    private Vector3 positionVelocity;
    private float fovOffset;

    private Vector3 pendingAngular;
    private Vector3 pendingPosition;
    private float pendingFov;
    private bool hasPendingImpact;

    private PlayerStats playerStats;

    public bool EffectEnabled
    {
        get => effectEnabled;
        set => effectEnabled = value;
    }

    public float Intensity
    {
        get => intensity;
        set => intensity = Mathf.Clamp(value, 0f, 2f);
    }

    private void Start()
    {
        playerStats = PlayerStats.Instance;
        if (playerStats == null)
            playerStats = FindFirstObjectByType<PlayerStats>(FindObjectsInactive.Include);
        if (playerStats != null)
            playerStats.OnDamaged += HandleDamaged;
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (playerStats != null)
            playerStats.OnDamaged -= HandleDamaged;
    }

    private void OnDisable()
    {
        ResetRecoil();
    }

    private void HandleDamaged(float severity, Vector3 pushDirectionWorld)
    {
        TriggerRecoil(severity, pushDirectionWorld);
    }

    /// <summary>
    /// Dispara la reacción de cámara. pushDirectionWorld es la dirección (mundial)
    /// en la que el golpe empuja al jugador (del atacante hacia el jugador).
    /// </summary>
    public void TriggerRecoil(float severity, Vector3 pushDirectionWorld)
    {
        if (!effectEnabled) return;

        float sev = Mathf.Clamp01(severity) * intensity;
        if (sev <= 0f) return;

        // Pasamos la dirección al espacio local de la cámara: x derecha, y arriba, z delante.
        Vector3 local = transform.InverseTransformDirection(pushDirectionWorld);

        // Empuje frontal (local.z negativo) => la vista se va hacia arriba y atrás.
        // Empuje lateral => giro e inclinación hacia ese lado.
        Vector3 angularImpulse = new Vector3(
            (local.z * 0.85f - local.y * 0.55f) * pitchKick,
            local.x * yawKick,
            -local.x * rollKick) * sev;

        Vector3 positionImpulse = new Vector3(
            local.x * positionKick,
            -verticalDip * (0.6f + 0.4f * Mathf.Abs(local.x)),
            local.z * positionKick) * sev;

        pendingAngular += angularImpulse;
        pendingPosition += positionImpulse;
        pendingFov -= fovKick * sev;
        hasPendingImpact = true;
    }

    public void ResetRecoil()
    {
        angularOffset = angularVelocity = Vector3.zero;
        positionOffset = positionVelocity = Vector3.zero;
        pendingAngular = pendingPosition = Vector3.zero;
        pendingFov = 0f;
        fovOffset = 0f;
        hasPendingImpact = false;
    }

    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize) return;

        if (!effectEnabled || deltaTime <= 0f)
        {
            if (!effectEnabled) ResetRecoil();
            return;
        }

        // Aplicamos el golpe pendiente: golpe seco (offset inmediato) + algo de inercia.
        if (hasPendingImpact)
        {
            angularOffset += pendingAngular;
            angularVelocity += pendingAngular * 2.2f;
            positionOffset += pendingPosition;
            positionVelocity += pendingPosition * 2.2f;
            fovOffset += pendingFov;

            pendingAngular = pendingPosition = Vector3.zero;
            pendingFov = 0f;
            hasPendingImpact = false;

            // Límites de seguridad para golpes encadenados.
            angularOffset = new Vector3(
                Mathf.Clamp(angularOffset.x, -30f, 30f),
                Mathf.Clamp(angularOffset.y, -30f, 30f),
                Mathf.Clamp(angularOffset.z, -35f, 35f));
            positionOffset = Vector3.ClampMagnitude(positionOffset, 0.4f);
        }

        StepSpring(ref angularOffset, ref angularVelocity,
            angularFrequency, angularDamping, deltaTime);
        StepSpring(ref positionOffset, ref positionVelocity,
            positionFrequency, positionDamping, deltaTime);

        fovOffset *= Mathf.Exp(-fovRecovery * deltaTime);

        // Correcciones finales sobre el CameraState (mismo patrón que CinemachineHeadBob).
        state.PositionCorrection += state.GetFinalOrientation() * positionOffset;
        state.OrientationCorrection *= Quaternion.Euler(angularOffset.x, angularOffset.y, angularOffset.z);
        state.Lens.FieldOfView += fovOffset;
    }

    // Muelle amortiguado integrado con subpasos para que sea estable a cualquier FPS.
    private static void StepSpring(
        ref Vector3 offset, ref Vector3 velocity,
        float frequency, float dampingRatio, float deltaTime)
    {
        int steps = Mathf.Clamp(Mathf.CeilToInt(deltaTime / 0.012f), 1, 8);
        float step = deltaTime / steps;
        float stiffness = frequency * frequency;
        float damping = 2f * dampingRatio * frequency;

        for (int i = 0; i < steps; i++)
        {
            Vector3 acceleration = -stiffness * offset - damping * velocity;
            velocity += acceleration * step;
            offset += velocity * step;
        }
    }
}
