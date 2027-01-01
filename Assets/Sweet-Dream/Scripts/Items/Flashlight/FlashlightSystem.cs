using MoreMountains.Feedbacks;
using MoreMountains.Tools;
using Sirenix.OdinInspector;
using System.Collections;
using UnityEngine;

[Title("Flashlight System", "Gestión de batería, iluminación y detección de enemigos")]
[InfoBox("La luz solo responde si la linterna está equipada. Al agotarse la batería se apaga automáticamente.", InfoMessageType.None)]
[HideMonoScript]
public class FlashlightSystem : MonoBehaviour
{
    // ───────────────────────────── General ─────────────────────────────

    [TabGroup("General")]
    [Required]
    [LabelText("Luz (Light)")]
    [PropertyTooltip("Light que controla el haz de la linterna.")]
    [SerializeField] private Light flashlight;

    [TabGroup("General")]
    [LabelText("Anclar luz al objeto")]
    [PropertyTooltip("Si está activo, la luz se convierte en hija de este objeto al iniciar.")]
    [SerializeField] private bool attachLightToPickup;

    [TabGroup("General")]
    [Required]
    [LabelText("Cámara del jugador")]
    [PropertyTooltip("Se usa como origen del rayo de detección de enemigos.")]
    [SerializeField] private Camera playerCamera;

    [TabGroup("General")]
    [Required]
    [LabelText("Feedback al alternar")]
    [PropertyTooltip("Feedback (sonido/efectos) que se reproduce al encender o apagar.")]
    [SerializeField] private MMF_Player toggleFeedback;

    [TabGroup("General")]
    [LabelText("Barra de progreso")]
    [PropertyTooltip("Barra opcional que refleja la batería actual.")]
    public MMProgressBar TargetProgressBar;

    // ───────────────────────────── Batería ─────────────────────────────

    [TabGroup("Batería")]
    [MinValue(1f)]
    [LabelText("Batería máxima")]
    [SuffixLabel("uds", true)]
    [PropertyTooltip("Capacidad máxima de la batería.")]
    [SerializeField] private float maxBattery = 100f;

    [TabGroup("Batería")]
    [MinValue(0f)]
    [LabelText("Consumo por segundo")]
    [SuffixLabel("uds/s", true)]
    [PropertyTooltip("Unidades de batería que se descuentan en cada intervalo mientras la linterna está encendida.")]
    [SerializeField] private float drainBattery = 1f;

    [TabGroup("Batería")]
    [MinValue(0.05f)]
    [LabelText("Intervalo de consumo")]
    [SuffixLabel("s", true)]
    [PropertyTooltip("Cada cuántos segundos se aplica el consumo de batería.")]
    [SerializeField] private float drainInterval = 1f;

    [TabGroup("Batería")]
    [MinValue(0f)]
    [LabelText("Umbral de parpadeo")]
    [SuffixLabel("uds", true)]
    [PropertyTooltip("Por debajo de este nivel la linterna empieza a parpadear.")]
    [SerializeField] private float lowBatteryThreshold = 50f;

    // ───────────────────────────── Detección ─────────────────────────────

    [TabGroup("Detección")]
    [Range(1f, 20f)]
    [LabelText("Distancia de detección")]
    [SuffixLabel("m", true)]
    [PropertyTooltip("Alcance máximo del rayo que detecta enemigos.")]
    [SerializeField] private float flashlightDistance = 12f;

    [TabGroup("Detección")]
    [MinValue(0f)]
    [LabelText("Radio de detección")]
    [SuffixLabel("m", true)]
    [PropertyTooltip("Grosor del rayo de detección (SphereCast).")]
    [SerializeField] private float detectRadius = 0.35f;

    [TabGroup("Detección")]
    [LabelText("Capa de enemigos")]
    [PropertyTooltip("Capas que se consideran enemigos para la detección.")]
    [SerializeField] private LayerMask enemyLayer;

    [TabGroup("Detección")]
    [LabelText("Capas de obstáculos")]
    [PropertyTooltip("Paredes/puertas que bloquean el haz. Si se deja vacío se usan las capas Walls y Door.")]
    [SerializeField] private LayerMask obstacleLayer;

    // ───────────────────────────── Estado ─────────────────────────────

    [TabGroup("Estado")]
    [ShowInInspector, ReadOnly, HideInEditorMode]
    [LabelText("Batería")]
    [ProgressBar(0, 100, 0.2f, 0.85f, 0.4f, ColorGetter = nameof(GetBatteryColor))]
    private float BatteryPercent => maxBattery > 0f ? battery / maxBattery * 100f : 0f;

    [TabGroup("Estado")]
    [ShowInInspector, ReadOnly, HideInEditorMode]
    [LabelText("Autonomía estimada")]
    private string EstimatedRemainingTime
    {
        get
        {
            if (drainBattery <= 0f) return "∞";
            float seconds = battery / drainBattery * Mathf.Max(0.05f, drainInterval);
            return $"{Mathf.FloorToInt(seconds / 60f):00}:{Mathf.FloorToInt(seconds % 60f):00}";
        }
    }

    [TabGroup("Estado")]
    [ShowInInspector, ReadOnly, HideInEditorMode]
    [LabelText("Equipada")]
    private bool IsEquipped => pickUp != null && pickUp.IsEquipped;

    [TabGroup("Estado")]
    [Button("Recargar al máximo", ButtonSizes.Medium)]
    [DisableInEditorMode]
    [GUIColor(0.35f, 0.85f, 0.45f, 1f)]
    public void RechargeToFull()
    {
        Recharge(maxBattery);
    }

    [TabGroup("Estado")]
    [Button("Consumir 10%", ButtonSizes.Medium)]
    [DisableInEditorMode]
    [GUIColor(0.95f, 0.72f, 0.2f, 1f)]
    public void DrainTenPercent()
    {
        Battery -= maxBattery * 0.1f;
    }

    [TabGroup("Estado")]
    [Button("Agotar batería", ButtonSizes.Medium)]
    [DisableInEditorMode]
    [GUIColor(0.9f, 0.3f, 0.25f, 1f)]
    public void DepleteBattery()
    {
        Battery = 0f;
    }

    // ───────────────────────────── Runtime ─────────────────────────────

    private float battery;
    private float baseIntensity;
    private bool isOn;
    private ItemPickUp pickUp;
    private Coroutine batteryCoroutine;
    private float nextFlicker;

    private void Awake()
    {
        battery = maxBattery;

        pickUp = GetComponent<ItemPickUp>();
        if (flashlight != null)
        {
            baseIntensity = flashlight.intensity;

            if (attachLightToPickup)
            {
                if (!flashlight.transform.IsChildOf(transform))
                    flashlight.transform.SetParent(transform, true);

                flashlight.enabled = false;
            }
        }
        if (obstacleLayer.value == 0) obstacleLayer = LayerMask.GetMask("Walls", "Door");
    }

    private void Start()
    {
        UpdateBatteryBar();
    }

    private void OnValidate()
    {
        maxBattery = Mathf.Max(1f, maxBattery);
        drainBattery = Mathf.Max(0f, drainBattery);
        drainInterval = Mathf.Max(0.05f, drainInterval);
        lowBatteryThreshold = Mathf.Clamp(lowBatteryThreshold, 0f, maxBattery);
        flashlightDistance = Mathf.Clamp(flashlightDistance, 1f, 20f);
        detectRadius = Mathf.Max(0f, detectRadius);
    }

    private void OnEnable()
    {
        PlayerInputs.OnFlashlight += ToggleFlashlight;
        if (isOn)
            SetOn(pickUp == null || pickUp.IsEquipped);
    }

    private void OnDisable()
    {
        PlayerInputs.OnFlashlight -= ToggleFlashlight;
        StopDrain();
        ResetIntensity();
    }

    private void Update()
    {
        if (!isOn) return;

        if (flashlight != null && battery <= lowBatteryThreshold && Time.time >= nextFlicker)
            Flicker();

        if (playerCamera != null)
            DetectEnemy();
    }

    [TabGroup("Estado")]
    [Button("Alternar linterna", ButtonSizes.Medium)]
    [DisableInEditorMode]
    [GUIColor(0.35f, 0.75f, 1f, 1f)]
    private void ToggleFlashlight()
    {
        if (pickUp != null && !IsEquipped) return;
        if (!isOn && battery <= 0f) return;

        SetOn(!isOn);
        toggleFeedback?.PlayFeedbacks();
    }

    private void SetOn(bool on, bool playFeedback = false)
    {
        isOn = on;
        if (flashlight != null)
            flashlight.enabled = on;

        if (on && isActiveAndEnabled)
        {
            if (batteryCoroutine == null && drainBattery > 0f)
                batteryCoroutine = StartCoroutine(BatteryDrainRoutine());
        }
        else
        {
            StopDrain();
            ResetIntensity();
        }

        if (playFeedback)
            toggleFeedback?.PlayFeedbacks();
    }

    private void StopDrain()
    {
        if (batteryCoroutine == null) return;
        StopCoroutine(batteryCoroutine);
        batteryCoroutine = null;
    }

    private void ResetIntensity()
    {
        nextFlicker = 0f;
        if (flashlight != null)
            flashlight.intensity = baseIntensity;
    }

    public void Recharge(float amount)
    {
        Battery += amount;
    }

    // Encendido/apagado forzado por otros sistemas (p. ej. el cargador)
    public void SetPower(bool on)
    {
        if (on == isOn || (on && battery <= 0f)) return;
        SetOn(on);
    }

    private IEnumerator BatteryDrainRoutine()
    {
        var wait = new WaitForSeconds(Mathf.Max(0.05f, drainInterval));
        while (isOn)
        {
            yield return wait;
            Battery -= drainBattery;
        }
    }

    // Se programa el siguiente cambio sin crear esperas nuevas en cada parpadeo.
    private void Flicker()
    {
        if (Random.value < 0.3f)
        {
            flashlight.intensity = 0f;
            nextFlicker = Time.time + (Random.value < 0.3f ? 0.1f : 0.05f);
        }
        else
        {
            flashlight.intensity = Random.Range(0.5f, baseIntensity);
            nextFlicker = Time.time + Random.Range(0.08f, 0.25f);
        }
    }

    private void DetectEnemy()
    {
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);

        if (LineOfSight.TryHit(ray, flashlightDistance, enemyLayer, obstacleLayer, out RaycastHit hit, detectRadius))
        {
            EnemyController barney = hit.collider.GetComponentInParent<EnemyController>();
            if (barney != null)
                barney.OnFlashlightHit();
        }
    }

    public float Battery
    {
        get => battery;
        set
        {
            float previous = battery;
            battery = Mathf.Clamp(value, 0f, maxBattery);
            if (battery == previous) return;

            UpdateBatteryBar();
            if (previous <= lowBatteryThreshold && battery > lowBatteryThreshold)
                ResetIntensity();

            if (battery <= 0f && isOn)
            {
                SetOn(false, playFeedback: true);
            }
        }
    }

    public float MaxBattery => maxBattery;

    public bool IsOn => isOn;

    private void UpdateBatteryBar()
    {
        if (TargetProgressBar != null)
            TargetProgressBar.UpdateBar(battery, 0f, maxBattery);
    }

    private Color GetBatteryColor()
    {
        float percent = BatteryPercent;
        if (percent > 50f) return new Color(0.2f, 0.85f, 0.4f);
        if (percent > 20f) return new Color(0.95f, 0.72f, 0.2f);
        return new Color(0.9f, 0.3f, 0.25f);
    }
}
