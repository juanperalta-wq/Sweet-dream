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
        public bool WasWalking;
        // Offset del frame anterior y diferencia que queda por absorber (x lateral, y vertical, z roll).
        public Vector3 Applied;
        public Vector3 Residual;
        public float BreathPhase;
        public float Exertion;
        public float StrafeRoll;
        public float FovBoost;
        public float AirTime;
        public float Dip;
        public float DipVelocity;
        // Suavizado vertical (escalones): ultima Y base filtrada y estado de suelo.
        public float SmoothedBaseY;
        public bool HasSmoothedY;
        public bool WasGrounded;
    }

    private const string Tabs = "Tabs";
    private const string Amplitud = "Tabs/Balanceo/Amplitud";
    private const string Transicion = "Tabs/Balanceo/Transición";
    private const string Respiracion = "Tabs/Cuerpo/Respiración";
    private const string Impacto = "Tabs/Cuerpo/Inclinación y aterrizaje";

    // ── General (siempre visible) ────────────────────────────────
    [BoxGroup("General"), LabelText("Activado"), LabelWidth(130), ToggleLeft]
    [Tooltip("Desactiva el efecto sin quitar el componente (útil como opción de accesibilidad).")]
    [SerializeField] private bool effectEnabled = true;

    [BoxGroup("General"), LabelText("Intensidad global"), LabelWidth(130), EnableIf(nameof(effectEnabled))]
    [PropertyRange(0f, 2f)]
    [SerializeField] private float intensity = 1f;

    // ── Balanceo al caminar ──────────────────────────────────────
    [TabGroup(Tabs, "Balanceo", SdfIconType.ArrowDownUp, TextColor = "cyan")]
    [BoxGroup(Amplitud), LabelText("Vertical"), LabelWidth(130)]
    [Tooltip("Cuánto sube y baja la cabeza.")]
    [PropertyRange(0f, 0.2f), SuffixLabel("m", true)]
    [SerializeField] private float verticalAmplitude = 0.045f;

    [BoxGroup(Amplitud), LabelText("Lateral"), LabelWidth(130)]
    [PropertyRange(0f, 0.2f), SuffixLabel("m", true)]
    [SerializeField] private float lateralAmplitude = 0.03f;

    [BoxGroup(Amplitud), LabelText("Giro (roll)"), LabelWidth(130)]
    [PropertyRange(0f, 3f), SuffixLabel("°", true)]
    [SerializeField] private float rollAmplitude = 0.35f;

    [BoxGroup(Transicion), LabelText("Velocidad mínima"), LabelWidth(130)]
    [Tooltip("Por debajo de esta velocidad la cámara no se balancea.")]
    [PropertyRange(0f, 2f), SuffixLabel("m/s", true)]
    [SerializeField] private float minSpeed = 0.1f;

    [BoxGroup(Transicion), LabelText("Entrada y salida"), LabelWidth(130)]
    [Tooltip("Rapidez con la que el efecto aparece y desaparece.")]
    [PropertyRange(0.5f, 30f)]
    [SerializeField] private float blendSpeed = 6f;

    [BoxGroup(Transicion), LabelText("Suavizado al reanudar"), LabelWidth(130)]
    [Tooltip("Evita el salto de cámara al volver a andar. Menor es más suave.")]
    [PropertyRange(1f, 30f)]
    [SerializeField] private float restartSmoothing = 12f;

    // ── Correr ───────────────────────────────────────────────────
    [TabGroup(Tabs, "Correr", SdfIconType.LightningFill, TextColor = "orange")]
    [LabelText("Balanceo extra"), LabelWidth(130)]
    [PropertyRange(1f, 3f), SuffixLabel("x", true)]
    [SerializeField] private float sprintMultiplier = 1.5f;

    [TabGroup(Tabs, "Correr")]
    [LabelText("Apertura de visión"), LabelWidth(130)]
    [PropertyRange(0f, 20f), SuffixLabel("°", true)]
    [SerializeField] private float sprintFov = 7f;

    // ── Cuerpo ───────────────────────────────────────────────────
    [TabGroup(Tabs, "Cuerpo", SdfIconType.PersonFill, TextColor = "green")]
    [BoxGroup(Respiracion), LabelText("Amplitud"), LabelWidth(130)]
    [PropertyRange(0f, 0.03f), SuffixLabel("m", true)]
    [SerializeField] private float breathAmplitude = 0.006f;

    [BoxGroup(Respiracion), LabelText("Tiempo hasta agitarse"), LabelWidth(130)]
    [Tooltip("Segundos corriendo para quedar agitado. Recuperarse tarda el doble.")]
    [PropertyRange(1f, 20f), SuffixLabel("s", true)]
    [SerializeField] private float exertionTime = 5f;

    [BoxGroup(Impacto), LabelText("Inclinación lateral"), LabelWidth(130)]
    [PropertyRange(0f, 5f), SuffixLabel("°", true)]
    [SerializeField] private float strafeTilt = 1.2f;

    [BoxGroup(Impacto), LabelText("Hundimiento al caer"), LabelWidth(130)]
    [PropertyRange(0f, 0.4f)]
    [SerializeField] private float landingDip = 0.14f;

    [BoxGroup(Impacto), LabelText("Suavizado de escalones"), LabelWidth(130)]
    [Tooltip("Absorbe los saltos verticales al subir escalones (solo eje Y, no afecta X/Z). 0 = desactivado.")]
    [PropertyRange(0f, 40f), SuffixLabel("1/s", true)]
    [SerializeField] private float verticalSmoothing = 16f;

    // ── Referencias ──────────────────────────────────────────────
    [TabGroup(Tabs, "Referencias", SdfIconType.Link45deg, TextColor = "yellow")]
    [LabelText("Jugador"), LabelWidth(130)]
    [InfoBox("Si se deja vacío, se busca automáticamente al iniciar.")]
    [SerializeField] private FirstPersonController player;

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
            extra.WasWalking = false;
            extra.Applied = Vector3.zero;
            extra.Residual = Vector3.zero;
            extra.StrafeRoll = 0f;
            extra.FovBoost = 0f;
            extra.AirTime = 0f;
            extra.Dip = 0f;
            extra.DipVelocity = 0f;
            extra.SmoothedBaseY = 0f;
            extra.HasSmoothedY = false;
            extra.WasGrounded = false;
            return;
        }

        float speed = player.HorizontalSpeed;
        bool walking = player.IsWalkingOnGround;
        bool moving = walking && speed > minSpeed;
        bool sprinting = player.IsSprinting && speed > minSpeed;

        float targetWeight = moving
            ? Mathf.Clamp01(speed / Mathf.Max(0.01f, player.MoveSpeed)) * (sprinting ? sprintMultiplier : 1f)
            : 0f;

        // Interpolación independiente del framerate.
        float blend = 1f - Mathf.Exp(-blendSpeed * deltaTime);
        extra.Weight = Mathf.Lerp(extra.Weight, targetWeight, blend);

        float weight = extra.Weight * intensity;

        // Cada contacto es un mínimo vertical. El movimiento lateral alterna de pie.
        float phase = player.StepPhase * Mathf.PI;
        float sway = Mathf.Cos(phase) * weight;
        Vector3 bob = new Vector3(
            sway * lateralAmplitude,
            -Mathf.Cos(phase * 2f) * verticalAmplitude * weight,
            sway * rollAmplitude);

        // Al reanudar la marcha la fase de pasos se reinicia: se parte de donde estaba la cámara.
        if (walking && !extra.WasWalking)
            extra.Residual = extra.Applied - bob;
        else
            extra.Residual *= Mathf.Exp(-restartSmoothing * deltaTime);

        extra.WasWalking = walking;
        extra.Applied = bob + extra.Residual;

        // Respiración: se acelera y se marca más después de correr.
        extra.Exertion = Mathf.MoveTowards(extra.Exertion, sprinting ? 1f : 0f,
            deltaTime / (sprinting ? exertionTime : exertionTime * 2f));
        extra.BreathPhase = Mathf.Repeat(
            extra.BreathPhase + deltaTime * Mathf.Lerp(0.25f, 0.8f, extra.Exertion) * 2f * Mathf.PI,
            2f * Mathf.PI);
        float breath = Mathf.Sin(extra.BreathPhase) * Mathf.Lerp(1f, 3f, extra.Exertion) * intensity;

        // Inclinación del cuerpo al desplazarse de lado.
        float targetRoll = moving ? -player.MoveInput.x * strafeTilt * intensity : 0f;
        extra.StrafeRoll = Mathf.Lerp(extra.StrafeRoll, targetRoll, blend);

        // Aterrizaje: un muelle amortiguado hunde la cámara según el tiempo en el aire.
        if (!player.IsGrounded)
        {
            extra.AirTime += deltaTime;
        }
        else
        {
            if (extra.AirTime > 0.2f)
                extra.DipVelocity += Mathf.Clamp01(extra.AirTime) * landingDip * 30f * intensity;
            extra.AirTime = 0f;
        }

        const float dipStiffness = 12f;
        float dipStep = Mathf.Min(deltaTime, 0.033f);
        extra.DipVelocity += (-dipStiffness * dipStiffness * extra.Dip
            - 2f * dipStiffness * extra.DipVelocity) * dipStep;
        extra.Dip += extra.DipVelocity * dipStep;

        extra.FovBoost = Mathf.Lerp(extra.FovBoost, sprinting ? sprintFov * intensity : 0f, blend);
        state.Lens.FieldOfView += extra.FovBoost;

        // Suavizado vertical: absorbe los escalones del CharacterController sin tocar X/Z.
        // Solo actua en suelo; en el aire la camara sigue al objetivo directamente.
        if (verticalSmoothing > 0.001f)
        {
            float rawY = state.GetFinalPosition().y;
            bool groundedNow = player.IsGrounded;
            if (groundedNow && extra.WasGrounded && extra.HasSmoothedY)
            {
                extra.SmoothedBaseY = Mathf.Lerp(extra.SmoothedBaseY, rawY,
                    1f - Mathf.Exp(-verticalSmoothing * deltaTime));
                state.PositionCorrection += Vector3.up * (extra.SmoothedBaseY - rawY);
            }
            else
            {
                extra.SmoothedBaseY = rawY;
            }
            extra.HasSmoothedY = true;
            extra.WasGrounded = groundedNow;
        }
        else
        {
            extra.HasSmoothedY = false;
            extra.WasGrounded = false;
        }

        // Offset en espacio local de la cámara (X derecha, Y arriba).
        Vector3 localOffset = new Vector3(
            extra.Applied.x,
            extra.Applied.y + breath * breathAmplitude - extra.Dip,
            0f);
        state.PositionCorrection += state.GetFinalOrientation() * localOffset;

        // Cabeceo leve: respiración y golpe de cabeza al aterrizar.
        float pitch = breath * 0.2f + extra.Dip * 25f;
        state.OrientationCorrection *= Quaternion.Euler(pitch, 0f, extra.Applied.z + extra.StrafeRoll);
    }
}
