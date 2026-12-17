using Sirenix.OdinInspector;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Vaivén de cabeza (head bob) procedural aplicado como extensión de Cinemachine.
/// Va en el mismo GameObject que la CinemachineCamera (FirstPersonCamera) y modifica
/// el CameraState en la etapa Finalize, así no pelea con el Brain ni con HardLockToTarget/PanTilt.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Sweet Dream/Camera/Cinemachine Head Bob")]
public class CinemachineHeadBob : CinemachineExtension
{
    private class HeadBobState : VcamExtraStateBase
    {
        public float Phase;
        public float Weight;
    }

    [TabGroup("Referencias")]
    [Tooltip("Jugador del que se leen velocidad, movimiento y suelo. Si se deja vacío se busca automáticamente.")]
    [SerializeField] private FirstPersonController player;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Desactiva el efecto sin quitar el componente (útil para una opción de accesibilidad).")]
    [SerializeField] private bool effectEnabled = true;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [PropertyRange(0f, 2f)]
    [SerializeField] private float intensity = 1f;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Amplitud vertical en metros (la cabeza sube y baja).")]
    [PropertyRange(0f, 0.2f)]
    [SerializeField] private float verticalAmplitude = 0.045f;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Amplitud lateral en metros (el balanceo izquierda-derecha).")]
    [PropertyRange(0f, 0.2f)]
    [SerializeField] private float lateralAmplitude = 0.03f;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Inclinación lateral (roll) en grados.")]
    [PropertyRange(0f, 3f)]
    [SerializeField] private float rollAmplitude = 0.35f;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Distancia recorrida para completar un ciclo de vaivén (2 pasos). Con stepDistance = 2 m, usar 4 m.")]
    [PropertyRange(0.5f, 12f)]
    [SerializeField] private float cycleDistance = 4f;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Por debajo de esta velocidad horizontal no se mueve la cámara.")]
    [PropertyRange(0f, 2f)]
    [SerializeField] private float minSpeed = 0.1f;

    [TabGroup("Vaiven"), LabelWidth(140)]
    [Tooltip("Velocidad con la que el efecto entra y sale al empezar/parar de caminar.")]
    [PropertyRange(0.5f, 30f)]
    [SerializeField] private float blendSpeed = 6f;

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

    protected override void Awake()
    {
        base.Awake();

        if (player == null)
            player = FindFirstObjectByType<FirstPersonController>();
    }

    protected override void PostPipelineStageCallback(
        CinemachineVirtualCameraBase vcam,
        CinemachineCore.Stage stage,
        ref CameraState state,
        float deltaTime)
    {
        if (stage != CinemachineCore.Stage.Finalize) return;

        HeadBobState extra = GetExtraState<HeadBobState>(vcam);

        if (!effectEnabled || player == null || deltaTime <= 0f)
        {
            extra.Weight = 0f;
            extra.Phase = 0f;
            return;
        }

        float speed = player.HorizontalSpeed;
        bool moving = player.IsGrounded && player.IsMoving && speed > minSpeed;

        float targetWeight = moving
            ? Mathf.Clamp01(speed / Mathf.Max(0.01f, player.MoveSpeed))
            : 0f;

        // Interpolación independiente del framerate.
        float blend = 1f - Mathf.Exp(-blendSpeed * deltaTime);
        extra.Weight = Mathf.Lerp(extra.Weight, targetWeight, blend);

        if (moving)
        {
            float cyclesPerSecond = speed / Mathf.Max(0.1f, cycleDistance);
            extra.Phase = Mathf.Repeat(extra.Phase + cyclesPerSecond * Mathf.PI * 2f * deltaTime, Mathf.PI * 2f);
        }
        else if (extra.Weight < 0.001f)
        {
            extra.Weight = 0f;
            extra.Phase = 0f;
        }

        float weight = extra.Weight * intensity;
        if (weight <= 0f) return;

        // Un ciclo completo = 2 pasos: vertical dos veces por ciclo (una por paso), lateral y roll una vez.
        float vertical = -Mathf.Sin(extra.Phase * 2f) * verticalAmplitude * weight;
        float lateral = Mathf.Sin(extra.Phase) * lateralAmplitude * weight;
        float roll = Mathf.Sin(extra.Phase) * rollAmplitude * weight;

        // Offset en espacio local de la cámara (X derecha, Y arriba).
        Vector3 localOffset = new Vector3(lateral, vertical, 0f);
        state.PositionCorrection += state.GetFinalOrientation() * localOffset;
        state.OrientationCorrection *= Quaternion.Euler(0f, 0f, roll);
    }
}
