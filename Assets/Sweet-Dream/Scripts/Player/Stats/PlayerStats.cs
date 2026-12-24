using MoreMountains.Feedbacks;
using MoreMountains.Tools;
using Sirenix.OdinInspector;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public class PlayerStats : MonoBehaviour, IDamageable
{
    #region Variables
    public static PlayerStats Instance { get; private set; }

    [TabGroup("Stats"), LabelWidth(80)]
    [PropertyRange(0f, 100f)]
    [SerializeField] private float sanity = 100f;

    [TabGroup("Stats"), LabelWidth(120)]
    [SerializeField] private float drainAmount = 1f;

    [TabGroup("Stats")]
    [SerializeField] private float maxHealth = 30f;

    [TabGroup("Stats")]
    [Tooltip("Salud recuperada por segundo tras el periodo de gracia.")]
    [SerializeField] private float healthRegenPerSecond = 2f;

    [TabGroup("Stats")]
    [Tooltip("Segundos sin recibir daño antes de empezar a regenerar salud.")]
    [SerializeField] private float regenDelay = 4f;

    [TabGroup("Stats")]
    [SerializeField] private float invincibilityTime = 1f;

    [TabGroup("Effects")]
    [SerializeField] private Volume postProcessVolume;

    [TabGroup("Effects")]
    [SerializeField] private MMF_Player sanityScareAt50;

    [TabGroup("Effects")]
    [SerializeField] private MMF_Player sanityScareAt25;

    [TabGroup("Effects")]
    [SerializeField] private MMF_Player damageFeedback;

    [TabGroup("Effects")]
    [SerializeField] private DamageVolumeWeight damageVolume;

    [TabGroup("Effects")]
    [SerializeField] private MMF_Player gameOverFeedback;

    [TabGroup("Effects")]
    [Tooltip("Balanceo de cabeza al que se conecta la cordura (opcional).")]
    [SerializeField] private CinemachineHeadBob headBob;

    [TabGroup("Effects")]
    [Tooltip("Intensidad del balanceo de cabeza con la cordura a 0.")]
    [SerializeField] private float lowSanityHeadBobIntensity = 1.55f;

    [TabGroup("Effects")]
    [Tooltip("Velocidad de suavizado de los efectos de cordura.")]
    [SerializeField] private float sanityEffectSmoothing = 2.5f;

    // Se dispara en cada golpe recibido: severidad (0..1) y dirección en la que el golpe empuja al jugador.
    // Lo usan la reacción de cámara y cualquier otro sistema de feedback de daño.
    public event System.Action<float, Vector3> OnDamaged;

    private Coroutine drainCoroutine;
    public MMProgressBar TargetProgressBar;
    private ColorAdjustments colorAdjustments;
    private Vignette vignette;
    private ChromaticAberration chromaticAberration;
    private LensDistortion lensDistortion;
    private DepthOfField depthOfField;
    private FilmGrain filmGrain;
    private MotionBlur motionBlur;
    private Bloom bloom;
    private ShadowsMidtonesHighlights shadowsMidtonesHighlights;

    // Valores suavizados de la tendencia lenta; los pulsos y oscilaciones se añaden al aplicarlos.
    private float smoothSaturation, smoothContrast, smoothExposure;
    private Color smoothColorFilter = Color.white;
    private float smoothVignette, smoothVignetteSmoothness = 0.42f;
    private float smoothChromatic, smoothLens, smoothGrain;
    private float smoothBloom, smoothMotionBlur;
    private float smoothFocalLength = 10f, smoothAperture = 22f;
    private Vector4 smoothShadows = new Vector4(1f, 1f, 1f, 0f);
    private Vector4 smoothMidtones = new Vector4(1f, 1f, 1f, 0f);
    private Vector4 smoothHighlights = new Vector4(1f, 1f, 1f, 0f);
    private float baseHeadBobIntensity = 1f;

    // Look base de la escena: cordura y daño se suman a estos valores, no los reemplazan.
    private float baseExposure, baseContrast, baseSaturation;
    private Color baseColorFilter = Color.white;
    private float baseVignette, baseVignetteSmoothness = 0.42f;
    private float baseChromatic, baseGrain, baseBloom;
    private Vector4 baseShadows = new Vector4(1f, 1f, 1f, 0f);
    private Vector4 baseMidtones = new Vector4(1f, 1f, 1f, 0f);
    private Vector4 baseHighlights = new Vector4(1f, 1f, 1f, 0f);

    private float currentHealth;
    private float lastDamageTime = float.NegativeInfinity;
    private bool isDead;
    private int drainPauses;

    public float Health => currentHealth;
    public float MaxHealth => maxHealth;
    public float HealthNormalized => maxHealth > 0f ? Mathf.Clamp01(currentHealth / maxHealth) : 0f;
    #endregion
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Solo destruimos el componente duplicado: PlayerStats vive en el Player
            // y destruir el GameObject se llevaría por delante al jugador entero.
            enabled = false;
            Destroy(this);
            return;
        }
        Instance = this;
        currentHealth = maxHealth;
    }

    private void Start()
    {// Inicializamos los efectos de postprocesado
        if (postProcessVolume != null)
        {
            VolumeProfile profile = postProcessVolume.profile;
            profile.TryGet(out colorAdjustments);
            profile.TryGet(out vignette);
            profile.TryGet(out chromaticAberration);
            profile.TryGet(out lensDistortion);
            profile.TryGet(out depthOfField);
            profile.TryGet(out filmGrain);
            profile.TryGet(out motionBlur);
            profile.TryGet(out bloom);
            profile.TryGet(out shadowsMidtonesHighlights);

            // Lo que no controla la cordura lo hereda del volumen base (umbral/tinte del bloom, tipo de grano...).
            if (bloom != null)
            {
                bloom.threshold.overrideState = false;
                bloom.scatter.overrideState = false;
                bloom.tint.overrideState = false;
                bloom.highQualityFiltering.overrideState = false;
                bloom.filter.overrideState = false;
                bloom.downscale.overrideState = false;
            }
            if (filmGrain != null)
            {
                filmGrain.type.overrideState = false;
                filmGrain.response.overrideState = false;
                filmGrain.texture.overrideState = false;
            }
            if (colorAdjustments != null)
                colorAdjustments.hueShift.overrideState = false;
            if (vignette != null)
                vignette.rounded.overrideState = false;

            ReadBaseLook(DamageVolumeWeight.FindBaseVolume(transform));
        }

        if (headBob == null)
            headBob = FindFirstObjectByType<CinemachineHeadBob>(FindObjectsInactive.Include);
        if (headBob != null)
            baseHeadBobIntensity = headBob.Intensity;

        if (damageVolume == null)
            damageVolume = FindFirstObjectByType<DamageVolumeWeight>(FindObjectsInactive.Include);
        if (damageVolume != null)
            damageVolume.SetDamageLevel(1f - HealthNormalized);

        UpdateSanityEffects(0f, true);
        drainCoroutine = StartCoroutine(SanityDrainRoutine());
    }

    // Lee el aspecto base de la escena (volumen de menor prioridad) para sumar encima.
    private void ReadBaseLook(Volume baseVolume)
    {
        baseExposure = baseContrast = baseSaturation = 0f;
        baseColorFilter = Color.white;
        baseVignette = 0f;
        baseVignetteSmoothness = 0.42f;
        baseChromatic = baseGrain = baseBloom = 0f;
        baseShadows = baseMidtones = baseHighlights = new Vector4(1f, 1f, 1f, 0f);
        if (baseVolume == null || baseVolume.profile == null) return;

        VolumeProfile baseProfile = baseVolume.profile;
        if (baseProfile.TryGet(out ColorAdjustments baseColor))
        {
            if (baseColor.postExposure.overrideState) baseExposure = baseColor.postExposure.value;
            if (baseColor.contrast.overrideState) baseContrast = baseColor.contrast.value;
            if (baseColor.saturation.overrideState) baseSaturation = baseColor.saturation.value;
            if (baseColor.colorFilter.overrideState) baseColorFilter = baseColor.colorFilter.value;
        }
        if (baseProfile.TryGet(out Vignette baseVig))
        {
            if (baseVig.intensity.overrideState) baseVignette = baseVig.intensity.value;
            if (baseVig.smoothness.overrideState) baseVignetteSmoothness = baseVig.smoothness.value;
        }
        if (baseProfile.TryGet(out ChromaticAberration baseCa) && baseCa.intensity.overrideState)
            baseChromatic = baseCa.intensity.value;
        if (baseProfile.TryGet(out FilmGrain baseFg) && baseFg.intensity.overrideState)
            baseGrain = baseFg.intensity.value;
        if (baseProfile.TryGet(out Bloom baseBloomComp) && baseBloomComp.intensity.overrideState)
            baseBloom = baseBloomComp.intensity.value;
        if (baseProfile.TryGet(out ShadowsMidtonesHighlights baseSmh))
        {
            if (baseSmh.shadows.overrideState) baseShadows = baseSmh.shadows.value;
            if (baseSmh.midtones.overrideState) baseMidtones = baseSmh.midtones.value;
            if (baseSmh.highlights.overrideState) baseHighlights = baseSmh.highlights.value;
        }
    }

    private void Update()
    {
        UpdateSanityEffects(Time.deltaTime);

        if (isDead || currentHealth >= maxHealth) return;
        if (Time.time - lastDamageTime < regenDelay) return;
        if (healthRegenPerSecond <= 0f) return;

        currentHealth = Mathf.Min(maxHealth, currentHealth + healthRegenPerSecond * Time.deltaTime);
        if (damageVolume == null)
            damageVolume = FindFirstObjectByType<DamageVolumeWeight>(FindObjectsInactive.Include);
        if (damageVolume != null)
            damageVolume.SetDamageLevel(1f - HealthNormalized);
    }
    // Aseguramos que la instancia se limpie al destruirse el objeto
    private void OnDestroy()
    {
        if (drainCoroutine != null)
            StopCoroutine(drainCoroutine);
        if (Instance == this)
            Instance = null;
    }
    // Efectos de cordura: tendencia suavizada + latido visual y oscilación orgánica.
    // A cordura 100 todo queda neutro; los primeros síntomas aparecen desde 90-85
    // y los efectos fuertes se reservan para cordura baja.
    private void UpdateSanityEffects(float deltaTime, bool snap = false)
    {
        float s = Mathf.Clamp01(sanity / 100f);
        float insanity = 1f - s;

        float grainT = Smooth01(Mathf.InverseLerp(90f, 0f, sanity));
        float midT = Smooth01(Mathf.InverseLerp(65f, 0f, sanity));
        float dofT = Smooth01(Mathf.InverseLerp(55f, 0f, sanity));
        float deepT = Smooth01(Mathf.InverseLerp(40f, 0f, sanity));

        float targetSaturation = -90f * Mathf.Pow(insanity, 1.25f);
        float targetContrast = 12f * deepT;
        float targetExposure = -0.22f * deepT;
        Color targetColorFilter = Color.Lerp(Color.white, new Color(0.90f, 0.84f, 0.95f, 1f), midT * 0.75f);
        float targetVignette = 0.62f * Mathf.Pow(insanity, 1.05f);
        float targetVignetteSmoothness = Mathf.Lerp(0.42f, 0.55f, deepT);
        float targetChromatic = 0.65f * Mathf.Pow(midT, 1.1f);
        float targetLens = -0.35f * deepT;
        float targetGrain = 0.5f * grainT;
        float targetBloom = 0.28f * midT;
        float targetMotionBlur = 0.25f * deepT;
        float targetFocal = Mathf.Lerp(10f, 65f, dofT);
        float targetAperture = Mathf.Lerp(22f, 8f, dofT);
        Vector4 targetShadows = Vector4.Lerp(new Vector4(1f, 1f, 1f, 0f), new Vector4(0.87f, 0.94f, 1f, -0.016f), midT);
        Vector4 targetMidtones = Vector4.Lerp(new Vector4(1f, 1f, 1f, 0f), new Vector4(0.96f, 1f, 0.995f, -0.016f), midT);
        Vector4 targetHighlights = Vector4.Lerp(new Vector4(1f, 1f, 1f, 0f), new Vector4(1f, 0.95f, 0.94f, 0f), midT);

        if (snap)
        {
            smoothSaturation = targetSaturation;
            smoothContrast = targetContrast;
            smoothExposure = targetExposure;
            smoothColorFilter = targetColorFilter;
            smoothVignette = targetVignette;
            smoothVignetteSmoothness = targetVignetteSmoothness;
            smoothChromatic = targetChromatic;
            smoothLens = targetLens;
            smoothGrain = targetGrain;
            smoothBloom = targetBloom;
            smoothMotionBlur = targetMotionBlur;
            smoothFocalLength = targetFocal;
            smoothAperture = targetAperture;
            smoothShadows = targetShadows;
            smoothMidtones = targetMidtones;
            smoothHighlights = targetHighlights;
        }
        else
        {
            float blend = 1f - Mathf.Exp(-Mathf.Max(0.01f, sanityEffectSmoothing) * deltaTime);
            smoothSaturation = Mathf.Lerp(smoothSaturation, targetSaturation, blend);
            smoothContrast = Mathf.Lerp(smoothContrast, targetContrast, blend);
            smoothExposure = Mathf.Lerp(smoothExposure, targetExposure, blend);
            smoothColorFilter = Color.Lerp(smoothColorFilter, targetColorFilter, blend);
            smoothVignette = Mathf.Lerp(smoothVignette, targetVignette, blend);
            smoothVignetteSmoothness = Mathf.Lerp(smoothVignetteSmoothness, targetVignetteSmoothness, blend);
            smoothChromatic = Mathf.Lerp(smoothChromatic, targetChromatic, blend);
            smoothLens = Mathf.Lerp(smoothLens, targetLens, blend);
            smoothGrain = Mathf.Lerp(smoothGrain, targetGrain, blend);
            smoothBloom = Mathf.Lerp(smoothBloom, targetBloom, blend);
            smoothMotionBlur = Mathf.Lerp(smoothMotionBlur, targetMotionBlur, blend);
            smoothFocalLength = Mathf.Lerp(smoothFocalLength, targetFocal, blend);
            smoothAperture = Mathf.Lerp(smoothAperture, targetAperture, blend);
            smoothShadows = Vector4.Lerp(smoothShadows, targetShadows, blend);
            smoothMidtones = Vector4.Lerp(smoothMidtones, targetMidtones, blend);
            smoothHighlights = Vector4.Lerp(smoothHighlights, targetHighlights, blend);
        }

        // Latido visual: se acelera al bajar la cordura y solo se nota cuando ya está afectada.
        float time = Time.unscaledTime;
        float bpm = Mathf.Lerp(52f, 112f, insanity);
        float period = 60f / Mathf.Max(20f, bpm);
        float phase = Mathf.Repeat(time, period);
        float beat = Bump(phase, 0.05f, 0.055f, period) + 0.62f * Bump(phase, 0.24f, 0.07f, period);
        beat *= Mathf.Clamp01(0.35f * midT + 0.65f * deepT);

        // Deriva orgánica lenta (Perlin) para la visión.
        float noiseT = time * 0.35f;
        float wobbleX = Mathf.PerlinNoise(noiseT, 0.13f) * 2f - 1f;
        float wobbleY = Mathf.PerlinNoise(0.57f, noiseT) * 2f - 1f;

        // Con la cordura llena el volumen no pesa; entra por completo a partir de 90.
        if (postProcessVolume != null)
        {
            float targetWeight = Mathf.Clamp01((100f - sanity) / 10f);
            postProcessVolume.weight = snap
                ? targetWeight
                : Mathf.MoveTowards(postProcessVolume.weight, targetWeight, deltaTime * 2f);
        }

        if (colorAdjustments != null)
        {
            colorAdjustments.saturation.value = Mathf.Clamp(
                baseSaturation + Mathf.Clamp(smoothSaturation - beat * 4f * deepT, -100f, 0f), -100f, 100f);
            colorAdjustments.contrast.value = baseContrast + smoothContrast + beat * 1.5f * deepT;
            colorAdjustments.postExposure.value = baseExposure + smoothExposure - beat * 0.03f * deepT;
            colorAdjustments.colorFilter.value = baseColorFilter * smoothColorFilter;
        }

        if (vignette != null)
        {
            vignette.intensity.value = Mathf.Clamp01(baseVignette + smoothVignette * (1f + 0.28f * beat));
            vignette.color.value = new Color(0.07f, 0f, 0.09f, 1f);
            vignette.smoothness.value = Mathf.Clamp01(baseVignetteSmoothness + smoothVignetteSmoothness - 0.42f);
            vignette.center.value = new Vector2(
                0.5f + wobbleX * 0.012f * deepT,
                0.5f + wobbleY * 0.018f * deepT);
        }

        if (chromaticAberration != null)
        {
            chromaticAberration.intensity.value = Mathf.Clamp01(
                baseChromatic + smoothChromatic * (1f + 0.35f * beat) + Mathf.Abs(wobbleX) * 0.06f * deepT);
        }

        if (lensDistortion != null)
        {
            lensDistortion.intensity.value = Mathf.Clamp(
                smoothLens + wobbleY * 0.06f * deepT + Mathf.Sin(time * 0.7f) * 0.015f * midT, -1f, 1f);
        }

        if (filmGrain != null)
            filmGrain.intensity.value = Mathf.Clamp01(baseGrain + smoothGrain + beat * 0.08f * deepT);

        if (bloom != null)
            bloom.intensity.value = Mathf.Max(0f, baseBloom + smoothBloom + beat * 0.05f * midT);

        if (motionBlur != null)
            motionBlur.intensity.value = Mathf.Clamp01(smoothMotionBlur);

        if (depthOfField != null)
        {
            // El desenfoque solo se calcula cuando realmente se ve.
            depthOfField.active = smoothFocalLength > 10.5f;
            depthOfField.focalLength.value = smoothFocalLength;
            depthOfField.aperture.value = smoothAperture;
        }

        if (shadowsMidtonesHighlights != null)
        {
            shadowsMidtonesHighlights.shadows.value = Vector4.Scale(baseShadows, smoothShadows);
            shadowsMidtonesHighlights.midtones.value = Vector4.Scale(baseMidtones, smoothMidtones);
            shadowsMidtonesHighlights.highlights.value = Vector4.Scale(baseHighlights, smoothHighlights);
        }

        if (headBob != null)
            headBob.Intensity = Mathf.Lerp(baseHeadBobIntensity, lowSanityHeadBobIntensity, Mathf.Pow(insanity, 1.3f));
    }

    private static float Smooth01(float value) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(value));

    // Pulso gaussiano periódico y continuo en los extremos del periodo.
    private static float Bump(float phase, float center, float width, float period)
    {
        float half = period * 0.5f;
        float delta = Mathf.Repeat(phase - center + half, period) - half;
        float d = delta / Mathf.Max(0.0001f, width);
        return Mathf.Exp(-d * d);
    }

    public void TakeDamage()
    {
        Transform view = GetViewTransform();
        Vector3 fallbackSource = view.position + view.forward * 2f;
        TakeDamage(1f, fallbackSource);
    }

    public void TakeDamage(float amount)
    {
        Transform view = GetViewTransform();
        Vector3 fallbackSource = view.position + view.forward * 2f;
        TakeDamage(amount, fallbackSource);
    }

    // amount: daño en puntos de salud. sourcePosition: posición del atacante para orientar el feedback.
    public void TakeDamage(float amount, Vector3 sourcePosition)
    {
        if (isDead || Time.time - lastDamageTime < invincibilityTime) return;
        lastDamageTime = Time.time;

        float appliedDamage = Mathf.Max(0.01f, amount);
        currentHealth = Mathf.Max(0f, currentHealth - appliedDamage);
        TriggerDamageFeedback(appliedDamage, sourcePosition);
        damageFeedback?.PlayFeedbacks();

        if (currentHealth <= 0f)
            GameOver();
    }

    private Transform GetViewTransform()
    {
        Camera cam = Camera.main;
        return cam != null ? cam.transform : transform;
    }

    private void TriggerDamageFeedback(float amount, Vector3 sourcePosition)
    {
        Transform view = GetViewTransform();
        Vector3 toSource = sourcePosition - view.position;
        float verticalDelta = toSource.y;
        toSource.y = 0f;

        float hitRight = 0f;
        float hitUp = 0f;
        if (toSource.sqrMagnitude > 0.0001f)
        {
            Vector3 dir = toSource.normalized;
            Vector3 viewRight = view.right;
            viewRight.y = 0f;
            viewRight.Normalize();

            // Componente lateral: positivo si el golpe viene por la derecha del jugador.
            hitRight = Vector3.Dot(dir, viewRight);
            // Componente vertical suave segñn la altura del atacante respecto al jugador.
            hitUp = Mathf.Clamp(verticalDelta / Mathf.Max(0.01f, toSource.magnitude), -1f, 1f) * 0.5f;
        }

        // Severidad del pulso: segñn el daño recibido y lo malherido que está el jugador.
        float healthDamage = 1f - HealthNormalized;
        float damageRatio = Mathf.Clamp01(amount / Mathf.Max(0.01f, maxHealth));
        float severity = Mathf.Clamp01(0.35f + damageRatio * 0.9f + healthDamage * 0.3f);

        if (damageVolume == null)
            damageVolume = FindFirstObjectByType<DamageVolumeWeight>(FindObjectsInactive.Include);
        if (damageVolume != null)
        {
            damageVolume.SetDamageLevel(healthDamage);
            damageVolume.TriggerDamage(severity, hitRight, hitUp);
        }

        // Dirección del empuje: del atacante hacia el jugador (horizontal).
        Vector3 pushDirection = -toSource;
        pushDirection.y = 0f;
        if (pushDirection.sqrMagnitude < 0.0001f)
        {
            pushDirection = -view.forward;
            pushDirection.y = 0f;
        }
        if (pushDirection.sqrMagnitude < 0.0001f)
            pushDirection = Vector3.back;
        pushDirection.Normalize();

        OnDamaged?.Invoke(severity, pushDirection);
    }
    private void GameOver()
    {
        isDead = true;
        if (damageVolume != null)
            damageVolume.SetDamageLevel(1f);
        StartCoroutine(GameOverRoutine());
    }

    // Espera a que termine el feedback antes de cambiar de escena
    private IEnumerator GameOverRoutine()
    {
        if (gameOverFeedback != null)
        {
            gameOverFeedback.PlayFeedbacks();
            yield return new WaitForSecondsRealtime(gameOverFeedback.TotalDuration);
        }
        SceneManager.LoadScene("UI_Derrota");
    }

    private IEnumerator SanityDrainRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(1f);
            if (drainPauses == 0)
                Sanity -= drainAmount;
        }
    }

    public float Sanity
    {
        get => sanity;
        set
        {
            float previous = sanity;
            sanity = Mathf.Clamp(value, 0, 100);
            TargetProgressBar?.UpdateBar(sanity, 0f, 100f);

            if (previous > 50f && sanity <= 50f)
                sanityScareAt50?.PlayFeedbacks();

            if (previous > 25f && sanity <= 25f)
                sanityScareAt25?.PlayFeedbacks();
        }
    }

    // NUEVO: expone drainAmount para que buffs como SanityDrainPauseBuff puedan
    // pausarlo temporalmente y restaurarlo después, sin tocar el resto del script.
    // Pausar sin modificar drainAmount, para no pisar cambios de otros sistemas
    public void PauseDrain() => drainPauses++;
    public void ResumeDrain() => drainPauses = Mathf.Max(0, drainPauses - 1);

    public float DrainAmount
    {
        get => drainAmount;
        set => drainAmount = value;
    }
}