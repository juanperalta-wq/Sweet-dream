using MoreMountains.Feedbacks;
using MoreMountains.Tools;
using Sirenix.OdinInspector;
using System.Collections;
using UnityEngine;

public class FlashlightSystem : MonoBehaviour
{
    [TabGroup("Light")]
    [Required]
    [SerializeField] private Light flashlight;

    [TabGroup("Light")]
    [SerializeField] private bool attachLightToPickup;

    [TabGroup("Camera")]
    [Required]
    [SerializeField] private Camera playerCamera;

    [TabGroup("Light")]
    [Range(1, 20)]
    [SerializeField] private float flashlightDistance = 12f;

    [TabGroup("Light")]
    [SerializeField] private float detectRadius = 0.35f;

    [TabGroup("Sound")]
    [Required]
    [SerializeField] private MMF_Player toggleFeedback;

    public MMProgressBar TargetProgressBar;

    [SerializeField] private LayerMask enemyLayer;

    // Paredes que bloquean la luz. Si se deja vacio usa las capas Walls y Door
    [SerializeField] private LayerMask obstacleLayer;

    private float battery = 100f;
    private float drainBattery = 1f;
    private float baseIntensity = 10f;
    private bool isOn;
    private ItemPickUp pickUp;
    private Coroutine batteryCoroutine;
    private Coroutine flickerCoroutine;

    private void Awake()
    {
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
        bool shouldFlicker = isOn && battery <= 50;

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

            flashlight.intensity = baseIntensity;
        }
    }

    public void Recharge(float amount)
    {
        Battery += amount;
    }

    private IEnumerator BatteryDrainRoutine()
    {
        var wait = new WaitForSeconds(1f);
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
            battery = Mathf.Clamp(value, 0f, 100f);

            if (TargetProgressBar != null)
                TargetProgressBar.UpdateBar(battery, 0f, 100f);

            UpdateFlickerRoutine();

            if (battery <= 0 && isOn)
            {
                SetOn(false);
                toggleFeedback?.PlayFeedbacks();
            }
        }
    }

    public bool IsOn => isOn;
}
