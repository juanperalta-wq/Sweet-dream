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
    [InfoBox("Las estadísticas y acciones de prueba solo están disponibles en Play Mode.", InfoMessageType.Info)]
    [Button("Alternar linterna", ButtonSizes.Medium)]
    [DisableInEditorMode]
    [GUIColor(0.35f, 0.75f, 1f, 1f)]
    private void InspectorToggle()
    {
        ToggleFlashlight();
    }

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

    private float battery = 100f;
    private float baseIntensity = 10f;
    private bool isOn;
    private ItemPickUp pickUp;
    private Coroutine batteryCoroutine;
    private Coroutine flickerCoroutine;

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

                flashlight.enabled = isOn;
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

    public void OnEnable()
    {
        PlayerInputs.OnFlashlight += ToggleFlashlight;

        if (!isOn) return;

        // Una linterna encendida que se suelta no sigue gastando bateria en el suelo
        if (pickUp != null && !pickUp.IsEquipped)
        {
            SetOn(false);
            return;
        }

        // Al volver a equiparla se reanudan drenaje y parpadeo
        if (batteryCoroutine == null)
            batteryCoroutine = StartCoroutine(BatteryDrainRoutine());
        UpdateFlickerRoutine();
    }

    private void OnDisable()
    {
        PlayerInputs.OnFlashlight -= ToggleFlashlight;

        // Unity detiene las corrutinas al desactivar, pero las referencias hay que limpiarlas
        batteryCoroutine = null;
        flickerCoroutine = null;

        if (flashlight != null)
            flashlight.intensity = baseIntensity;
    }

    private void Update()
    {
        if (isOn)
            DetectEnemy();
    }

    private void ToggleFlashlight()
    {
        // Solo responde si esta en la mano, no tirada en el suelo
        if (pickUp != null && !pickUp.IsEquipped) return;
        if (battery <= 0 && !isOn) return;

        SetOn(!isOn);
        toggleFeedback?.PlayFeedbacks();   // se dispara para ambos casos
    }

    private void SetOn(bool on)
    {
        isOn = on;
        if (flashlight != null)
            flashlight.enabled = on;

        if (on)
        {
            if (batteryCoroutine == null)
                batteryCoroutine = StartCoroutine(BatteryDrainRoutine());
        }
        else if (batteryCoroutine != null)
        {
            StopCoroutine(batteryCoroutine);
            batteryCoroutine = null;
        }

        UpdateFlickerRoutine();
    }

    private void UpdateFlickerRoutine()
    {
        bool shouldFlicker = isOn && battery <= lowBatteryThreshold;

        if (shouldFlicker)
        {
            if (flickerCoroutine == null)
                flickerCoroutine = StartCoroutine(FlickerCoroutine());
        }
        else
        {
            if (flickerCoroutine != null)
            {
                StopCoroutine(flickerCoroutine);
                flickerCoroutine = null;
            }

            if (flashlight != null)
                flashlight.intensity = baseIntensity;
        }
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

    // Solo existe mientras la linterna esta encendida con poca bateria
    private IEnumerator FlickerCoroutine()
    {
        var shortWait = new WaitForSeconds(0.05f);

        while (isOn)
        {
            if (Random.value < 0.3f)
            {
                // apagon breve
                flashlight.intensity = 0f;
                yield return shortWait;

                // a veces doble apagon
                if (Random.value < 0.3f)
                    yield return shortWait;
            }
            else
            {
                // intensidad variable, no solo on/off
                flashlight.intensity = Random.Range(0.5f, baseIntensity);
                yield return new WaitForSeconds(Random.Range(0.08f, 0.25f));
            }
        }
    }

    // Barney vive en EnemyController. La luz no atraviesa paredes.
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
            battery = Mathf.Clamp(value, 0f, maxBattery);

            UpdateBatteryBar();
            UpdateFlickerRoutine();

            if (battery <= 0 && isOn)
            {
                SetOn(false);
                toggleFeedback?.PlayFeedbacks();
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
