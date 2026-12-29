using MoreMountains.Feedbacks;
using Sirenix.OdinInspector;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class CameraSystem : MonoBehaviour
{
    // El HUD escucha este evento para mostrar el flash
    public static event Action OnPhotoTaken;

    [TabGroup("Referencias"), Required]
    [SerializeField] private Camera playerCamera;

    [TabGroup("Referencias")]
    [Tooltip("Opcional: objeto que se muestra 0.1 s al tomar la foto")]
    [SerializeField] private GameObject flashEffect;

    [TabGroup("Referencias")]
    [Tooltip("Opcional: sonido del obturador u otros efectos de Feel")]
    [SerializeField] private MMF_Player photoFeedback;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [PropertyRange(1f, 30f)]
    [SerializeField] private float photoDistance = 15f;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [Tooltip("Margen de punteria: la foto cuenta si el enemigo esta cerca del centro")]
    [SerializeField] private float photoRadius = 0.4f;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [SerializeField] private float cooldown = 1.5f;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [SerializeField] private LayerMask enemyLayer;

    // Paredes que bloquean la foto. Si se deja vacio usa las capas Walls y Door
    [TabGroup("Configuracion"), LabelWidth(120)]
    [SerializeField] private LayerMask obstacleLayer;

    [TabGroup("Vision nocturna")]
    [Tooltip("Feedback opcional al encender o apagar la vision nocturna.")]
    [SerializeField] private MMF_Player nightVisionFeedback;

    [TabGroup("Vision nocturna")]
    [Tooltip("Color del efecto de vision nocturna en la pantalla de la camara.")]
    [SerializeField] private Color nightVisionColor = new Color(0.32f, 1f, 0.5f, 1f);

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [Tooltip("Exposicion extra para amplificar la poca luz en la pantalla.")]
    [PropertyRange(0f, 5f)]
    [SerializeField] private float nightVisionExposure = 2.8f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [Tooltip("Luz infrarroja de la camara para ver en la oscuridad.")]
    [PropertyRange(0f, 12f)]
    [SerializeField] private float nightVisionLightIntensity = 5f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(1f, 25f), SuffixLabel("m", true)]
    [SerializeField] private float nightVisionLightRange = 12f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(10f, 120f)]
    [SerializeField] private float nightVisionLightAngle = 70f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(-100f, 100f)]
    [SerializeField] private float nightVisionContrast = 28f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(0f, 1f)]
    [SerializeField] private float nightVisionVignette = 0.62f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(0f, 1f)]
    [SerializeField] private float nightVisionGrain = 0.75f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(0f, 1f)]
    [SerializeField] private float nightVisionChromatic = 0.35f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(-1f, 1f)]
    [SerializeField] private float nightVisionLens = -0.12f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(0f, 4f)]
    [SerializeField] private float nightVisionBloom = 0.45f;

    [TabGroup("Vision nocturna"), LabelWidth(130)]
    [PropertyRange(0.1f, 30f)]
    [SerializeField] private float nightVisionSmoothing = 8f;

    [TabGroup("Vision nocturna"), ShowInInspector, ReadOnly, LabelText("Vision nocturna activa")]
    public bool NightVisionOn { get; private set; }

    private const int NightVisionVolumeLayer = 12;

    [SerializeField] private Camera previewCamera;
    private ItemPickUp pickUp;
    private float nextPhotoTime;
    private Volume nightVisionVolume;
    private VolumeProfile nightVisionProfile;
    private Light nightVisionLight;
    private float nightVisionWeight;

    public float CooldownRemaining => Mathf.Max(0f, nextPhotoTime - Time.time);

    private void Awake()
    {
        pickUp = GetComponent<ItemPickUp>();
        if (previewCamera == null)
        {
            foreach (var camera in GetComponentsInChildren<Camera>(true))
            {
                if (camera != playerCamera && camera.targetTexture != null)
                {
                    previewCamera = camera;
                    break;
                }
            }
        }

        UpdatePreview();
        if (obstacleLayer.value == 0) obstacleLayer = LayerMask.GetMask("Walls", "Door");
        SetupNightVisionEffect();
    }

    private void OnEnable()
    {
        PlayerInputs.OnTakePhoto += TakePhoto;
        PlayerInputs.OnNightVisionToggle += ToggleNightVision;
        UpdatePreview();
    }

    private void OnDisable()
    {
        PlayerInputs.OnTakePhoto -= TakePhoto;
        PlayerInputs.OnNightVisionToggle -= ToggleNightVision;
        SetNightVision(false);
        nightVisionWeight = 0f;
        if (nightVisionVolume != null) nightVisionVolume.weight = 0f;
        if (nightVisionLight != null) nightVisionLight.enabled = false;
        if (previewCamera != null) previewCamera.enabled = false;

        if (flashEffect != null)
            flashEffect.SetActive(false);
    }

    private void OnDestroy()
    {
        if (nightVisionProfile != null)
            Destroy(nightVisionProfile);
    }

    private void LateUpdate()
    {
        UpdatePreview();

        // Al desequipar la camara se apaga sola (tambien si se guarda o se suelta).
        if (NightVisionOn && pickUp != null && !pickUp.IsEquipped)
            SetNightVision(false);

        UpdateNightVisionEffect(Time.unscaledDeltaTime);
    }

    private void UpdatePreview()
    {
        if (previewCamera == null || pickUp == null) return;

        if (previewCamera.enabled != pickUp.IsEquipped)
            previewCamera.enabled = pickUp.IsEquipped;
    }

    #region NightVision
    // El efecto solo afecta a la camara de la pantalla (previewCamera), no a la vista del jugador.
    private void SetupNightVisionEffect()
    {
        if (previewCamera == null) return;

        UniversalAdditionalCameraData cameraData = previewCamera.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData != null)
        {
            cameraData.renderPostProcessing = true;
            // Solo el volumen de vision nocturna; excluye el post-procesado global del juego.
            cameraData.volumeLayerMask = 1 << NightVisionVolumeLayer;
        }

        GameObject volumeGo = new GameObject("NightVisionVolume");
        volumeGo.layer = NightVisionVolumeLayer;
        volumeGo.transform.SetParent(previewCamera.transform, false);

        nightVisionProfile = ScriptableObject.CreateInstance<VolumeProfile>();

        ColorAdjustments color = nightVisionProfile.Add<ColorAdjustments>(true);
        color.postExposure.value = nightVisionExposure;
        color.contrast.value = nightVisionContrast;
        color.saturation.value = -100f;
        color.colorFilter.value = nightVisionColor;

        Vignette vignette = nightVisionProfile.Add<Vignette>(true);
        vignette.intensity.value = nightVisionVignette;
        vignette.smoothness.value = 0.55f;
        vignette.color.value = new Color(0f, 0.02f, 0f, 1f);

        FilmGrain grain = nightVisionProfile.Add<FilmGrain>(true);
        grain.intensity.value = nightVisionGrain;

        ChromaticAberration chromatic = nightVisionProfile.Add<ChromaticAberration>(true);
        chromatic.intensity.value = nightVisionChromatic;

        LensDistortion lens = nightVisionProfile.Add<LensDistortion>(true);
        lens.intensity.value = nightVisionLens;

        Bloom bloom = nightVisionProfile.Add<Bloom>(true);
        bloom.intensity.value = nightVisionBloom;

        nightVisionVolume = volumeGo.AddComponent<Volume>();
        nightVisionVolume.isGlobal = true;
        nightVisionVolume.priority = 100f;
        nightVisionVolume.weight = 0f;
        nightVisionVolume.sharedProfile = nightVisionProfile;

        // Luz infrarroja para que la camara vea en la oscuridad total.
        GameObject lightGo = new GameObject("NightVisionLight");
        lightGo.transform.SetParent(previewCamera.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0f, 0.05f);

        nightVisionLight = lightGo.AddComponent<Light>();
        nightVisionLight.type = LightType.Spot;
        nightVisionLight.color = new Color(0.75f, 1f, 0.82f, 1f);
        nightVisionLight.intensity = nightVisionLightIntensity;
        nightVisionLight.range = nightVisionLightRange;
        nightVisionLight.spotAngle = nightVisionLightAngle;
        nightVisionLight.innerSpotAngle = nightVisionLightAngle * 0.6f;
        nightVisionLight.shadows = LightShadows.None;
        nightVisionLight.enabled = false;
    }

    private void UpdateNightVisionEffect(float deltaTime)
    {
        if (nightVisionVolume == null) return;

        float target = NightVisionOn ? 1f : 0f;
        float blend = 1f - Mathf.Exp(-Mathf.Max(0.1f, nightVisionSmoothing) * deltaTime);
        nightVisionWeight = Mathf.Lerp(nightVisionWeight, target, blend);
        if (Mathf.Abs(nightVisionWeight - target) < 0.002f)
            nightVisionWeight = target;

        nightVisionVolume.weight = nightVisionWeight;
        if (nightVisionLight != null)
            nightVisionLight.enabled = nightVisionWeight > 0.01f;
    }

    public void ToggleNightVision()
    {
        // Solo funciona con la camara en la mano, no tirada en el suelo
        if (pickUp != null && !pickUp.IsEquipped) return;
        SetNightVision(!NightVisionOn);
    }

    public void SetNightVision(bool on)
    {
        if (NightVisionOn == on) return;
        NightVisionOn = on;
        nightVisionFeedback?.PlayFeedbacks();
    }
    #endregion

    #region TakePhoto
    public void TakePhoto()
    {
        // Solo funciona en la mano, no tirada en el suelo
        if (pickUp != null && !pickUp.IsEquipped) return;
        if (playerCamera == null || Time.time < nextPhotoTime) return;
        nextPhotoTime = Time.time + cooldown;

        OnPhotoTaken?.Invoke();
        photoFeedback?.PlayFeedbacks();
        if (flashEffect != null)
            StartCoroutine(FlashCoroutine());

        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);

        if (LineOfSight.TryHit(ray, photoDistance, enemyLayer, obstacleLayer, out RaycastHit hit, photoRadius))
        {
            // Las Shadows viven en ShadowAI: la foto las hace desaparecer (ReturnToPool).
            ShadowAI shadow = hit.collider.GetComponentInParent<ShadowAI>();
            if (shadow != null)
                shadow.OnPhotoHit();
        }
    }
    #endregion

    #region Flash
    private IEnumerator FlashCoroutine()
    {
        flashEffect.SetActive(true);
        yield return new WaitForSeconds(0.1f);
        flashEffect.SetActive(false);
    }
    #endregion

    #region Gizmos
    private void OnDrawGizmos()
    {
        if (playerCamera != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawRay(playerCamera.transform.position, playerCamera.transform.forward * photoDistance);

            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(playerCamera.transform.position + playerCamera.transform.forward * photoDistance, photoRadius);
        }
    }
    #endregion
}
