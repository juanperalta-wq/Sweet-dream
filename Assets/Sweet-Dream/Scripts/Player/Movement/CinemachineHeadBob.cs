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
            return;
        }

        float speed = player.HorizontalSpeed;
        bool moving = player.IsWalkingOnGround && speed > minSpeed;

        float targetWeight = moving
            ? Mathf.Clamp01(speed / Mathf.Max(0.01f, player.MoveSpeed))
            : 0f;

        // Interpolación independiente del framerate.
        float blend = 1f - Mathf.Exp(-blendSpeed * deltaTime);
        extra.Weight = Mathf.Lerp(extra.Weight, targetWeight, blend);

        float weight = extra.Weight * intensity;
        if (weight < 0.001f) return;

        // Cada contacto es un mínimo vertical. El movimiento lateral alterna de pie.
        float phase = player.StepPhase * Mathf.PI;
        float vertical = -Mathf.Cos(phase * 2f) * verticalAmplitude * weight;
        float sway = Mathf.Cos(phase) * weight;
        float lateral = sway * lateralAmplitude;
        float roll = sway * rollAmplitude;

        // Offset en espacio local de la cámara (X derecha, Y arriba).
        Vector3 localOffset = new Vector3(lateral, vertical, 0f);
        state.PositionCorrection += state.GetFinalOrientation() * localOffset;
        state.OrientationCorrection *= Quaternion.Euler(0f, 0f, roll);
    }
}
