using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Capa de daño: valores que DamageVolumeWeight calcula cada frame.
public struct DamagePostProcessLayer
{
    public float weight;

    public float drain;
    public float saturationAdd;
    public float contrastAdd;
    public float exposureAdd;
    public Color stressTint;
    public float tintT;

    public float vignetteAdd;
    public float vignetteSmoothness;
    public Color vignetteColor;
    public Vector2 vignetteCenter;

    public float chromaticAdd;
    public float lensAdd;
    public float filmGrainAdd;
}

// Mezcla el perfil base, la cordura y el daño en el Volume de la escena.
[DisallowMultipleComponent]
[RequireComponent(typeof(Volume))]
[DefaultExecutionOrder(1000)]
public class PostProcessingController : MonoBehaviour
{
    [Header("Cordura")]
    [SerializeField] private SanityPostProcessing sanity = new SanityPostProcessing();

    [Header("Susto de cordura")]
    [SerializeField] private AnimationCurve scarePulse =
        new AnimationCurve(new Keyframe(0f, 0f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0f));
    [SerializeField, Min(0f)] private float scareVignetteDuration = 0.2f;
    [SerializeField, Range(0f, 1f)] private float scareVignetteIntensity = 1f;
    [SerializeField, Min(0f)] private float scareColorDuration = 1f;
    [SerializeField] private float scareExposure = 1f;
    [SerializeField, Range(-100f, 100f)] private float scareSaturation = -100f;

    private Volume outputVolume;
    private float scareStartTime = float.NegativeInfinity;

    public static PostProcessingController Instance { get; private set; }

    private ColorAdjustments colorAdjustments;
    private Vignette vignette;
    private ChromaticAberration chromaticAberration;
    private LensDistortion lensDistortion;
    private FilmGrain filmGrain;
    private Bloom bloom;
    private MotionBlur motionBlur;
    private DepthOfField depthOfField;
    private ShadowsMidtonesHighlights shadowsMidtonesHighlights;

    // Look base leido del perfil del Volume.
    private float baseExposure, baseContrast, baseSaturation;
    private Color baseColorFilter = Color.white;
    private float baseVignette, baseVignetteSmoothness = 0.42f;
    private Color baseVignetteColor = Color.black;
    private Vector2 baseVignetteCenter = new Vector2(0.5f, 0.5f);
    private float baseChromatic, baseLens, baseGrain, baseBloom, baseMotionBlur;
    private float baseFocalLength = 10f, baseAperture = 22f;
    private Vector4 baseShadows = new Vector4(1f, 1f, 1f, 0f);
    private Vector4 baseMidtones = new Vector4(1f, 1f, 1f, 0f);
    private Vector4 baseHighlights = new Vector4(1f, 1f, 1f, 0f);

    private SanityPostProcessLayer sanityLayer;
    private DamagePostProcessLayer damageLayer;
    private bool grainEnabled = true;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            enabled = false;
            return;
        }
        Instance = this;

        outputVolume = GetComponent<Volume>();
        grainEnabled = PlayerPrefs.GetInt("Opt_Grain", 1) == 1;
        SetupRuntimeProfile();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void SetupRuntimeProfile()
    {
        if (outputVolume == null)
        {
            Debug.LogWarning("[PostProcessingController] No hay Volume de salida asignado.", this);
            return;
        }

        VolumeProfile profile = outputVolume.profile;
        if (profile == null) return;

        profile.TryGet(out colorAdjustments);
        profile.TryGet(out vignette);
        profile.TryGet(out chromaticAberration);
        profile.TryGet(out lensDistortion);
        profile.TryGet(out filmGrain);
        profile.TryGet(out bloom);
        profile.TryGet(out motionBlur);
        profile.TryGet(out depthOfField);
        profile.TryGet(out shadowsMidtonesHighlights);

        bool hadDepthOfField = depthOfField != null;

        if (colorAdjustments == null) colorAdjustments = profile.Add<ColorAdjustments>(true);
        if (vignette == null) vignette = profile.Add<Vignette>(true);
        if (chromaticAberration == null) chromaticAberration = profile.Add<ChromaticAberration>(true);
        if (lensDistortion == null) lensDistortion = profile.Add<LensDistortion>(true);
        if (filmGrain == null) filmGrain = profile.Add<FilmGrain>(true);
        if (bloom == null) bloom = profile.Add<Bloom>(true);
        if (motionBlur == null) motionBlur = profile.Add<MotionBlur>(true);
        if (depthOfField == null) depthOfField = profile.Add<DepthOfField>(true);
        if (shadowsMidtonesHighlights == null) shadowsMidtonesHighlights = profile.Add<ShadowsMidtonesHighlights>(true);

        // Look base autorado en el perfil.
        if (colorAdjustments != null)
        {
            if (colorAdjustments.postExposure.overrideState) baseExposure = colorAdjustments.postExposure.value;
            if (colorAdjustments.contrast.overrideState) baseContrast = colorAdjustments.contrast.value;
            if (colorAdjustments.saturation.overrideState) baseSaturation = colorAdjustments.saturation.value;
            if (colorAdjustments.colorFilter.overrideState) baseColorFilter = colorAdjustments.colorFilter.value;

            colorAdjustments.postExposure.overrideState = true;
            colorAdjustments.contrast.overrideState = true;
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.colorFilter.overrideState = true;
        }
        if (vignette != null)
        {
            if (vignette.intensity.overrideState) baseVignette = vignette.intensity.value;
            if (vignette.smoothness.overrideState) baseVignetteSmoothness = vignette.smoothness.value;
            if (vignette.color.overrideState) baseVignetteColor = vignette.color.value;
            if (vignette.center.overrideState) baseVignetteCenter = vignette.center.value;

            vignette.intensity.overrideState = true;
            vignette.smoothness.overrideState = true;
            vignette.color.overrideState = true;
            vignette.center.overrideState = true;
        }
        if (chromaticAberration != null)
        {
            if (chromaticAberration.intensity.overrideState) baseChromatic = chromaticAberration.intensity.value;
            chromaticAberration.intensity.overrideState = true;
        }
        if (lensDistortion != null)
        {
            if (lensDistortion.intensity.overrideState) baseLens = lensDistortion.intensity.value;
            lensDistortion.intensity.overrideState = true;
        }
        if (filmGrain != null)
        {
            if (filmGrain.intensity.overrideState) baseGrain = filmGrain.intensity.value;
            filmGrain.intensity.overrideState = true;
        }
        if (bloom != null)
        {
            if (bloom.intensity.overrideState) baseBloom = bloom.intensity.value;
            bloom.intensity.overrideState = true;
        }
        if (motionBlur != null)
        {
            if (motionBlur.intensity.overrideState) baseMotionBlur = motionBlur.intensity.value;
            motionBlur.intensity.overrideState = true;
        }
        if (shadowsMidtonesHighlights != null)
        {
            if (shadowsMidtonesHighlights.shadows.overrideState) baseShadows = shadowsMidtonesHighlights.shadows.value;
            if (shadowsMidtonesHighlights.midtones.overrideState) baseMidtones = shadowsMidtonesHighlights.midtones.value;
            if (shadowsMidtonesHighlights.highlights.overrideState) baseHighlights = shadowsMidtonesHighlights.highlights.value;

            shadowsMidtonesHighlights.shadows.overrideState = true;
            shadowsMidtonesHighlights.midtones.overrideState = true;
            shadowsMidtonesHighlights.highlights.overrideState = true;
        }
        if (depthOfField != null)
        {
            if (hadDepthOfField)
            {
                if (depthOfField.focalLength.overrideState) baseFocalLength = depthOfField.focalLength.value;
                if (depthOfField.aperture.overrideState) baseAperture = depthOfField.aperture.value;
            }
            else
            {
                baseFocalLength = 10f;
                baseAperture = 22f;
            }
            depthOfField.mode.overrideState = true;
            depthOfField.mode.value = DepthOfFieldMode.Bokeh;
            depthOfField.focusDistance.overrideState = true;
            depthOfField.focusDistance.value = 3f;
            depthOfField.focalLength.overrideState = true;
            depthOfField.aperture.overrideState = true;
            depthOfField.active = false;
        }

        if (outputVolume != null)
        {
            outputVolume.enabled = true;
            outputVolume.weight = 1f;
        }

        Apply();
    }

    public void UpdateSanity(float value, float deltaTime, bool snap = false)
    {
        sanityLayer = sanity.Evaluate(value, deltaTime, snap);
    }

    public void PlaySanityScare() => scareStartTime = Time.time;

    public void SetDamage(DamagePostProcessLayer layer) => damageLayer = layer;

    private float EvaluateScarePulse(float elapsed, float duration)
    {
        if (elapsed < 0f || elapsed >= duration)
            return 0f;

        return Mathf.Clamp01(scarePulse.Evaluate(elapsed / duration));
    }

    public void SetFilmGrainEnabled(bool enabledGrain)
    {
        grainEnabled = enabledGrain;
        if (filmGrain != null) filmGrain.active = grainEnabled;
    }

    private void LateUpdate()
    {
        Apply();
    }

    private void Apply()
    {
        if (outputVolume == null) return;

        float wS = Mathf.Clamp01(sanityLayer.weight);

        // ── Look base + cordura (lo que habia debajo del volumen de dano) ──
        float sSaturation = Mathf.Clamp(baseSaturation + sanityLayer.saturationDelta, -100f, 100f);
        float uSaturation = Mathf.Lerp(baseSaturation, sSaturation, wS);

        float uContrast = Mathf.Lerp(baseContrast, baseContrast + sanityLayer.contrastDelta, wS);
        float uExposure = Mathf.Lerp(baseExposure, baseExposure + sanityLayer.exposureDelta, wS);

        Color sFilter = baseColorFilter * sanityLayer.colorFilter;
        Color uFilter = Color.Lerp(baseColorFilter, sFilter, wS);

        float sVignette = Mathf.Clamp01(baseVignette + sanityLayer.vignetteDelta);
        float uVignette = Mathf.Lerp(baseVignette, sVignette, wS);

        float sVignetteSmoothness = Mathf.Clamp01(baseVignetteSmoothness + sanityLayer.vignetteSmoothnessDelta);
        float uVignetteSmoothness = Mathf.Lerp(baseVignetteSmoothness, sVignetteSmoothness, wS);

        Color uVignetteColor = Color.Lerp(baseVignetteColor, sanityLayer.vignetteColor, wS);

        Vector2 sVignetteCenter = baseVignetteCenter + sanityLayer.vignetteCenterOffset;
        Vector2 uVignetteCenter = Vector2.Lerp(baseVignetteCenter, sVignetteCenter, wS);

        float sChromatic = Mathf.Clamp01(baseChromatic + sanityLayer.chromaticDelta);
        float uChromatic = Mathf.Lerp(baseChromatic, sChromatic, wS);

        float sLens = baseLens + sanityLayer.lensDelta;
        float uLens = Mathf.Lerp(baseLens, sLens, wS);

        float sGrain = Mathf.Clamp01(baseGrain + sanityLayer.filmGrainDelta);
        float uGrain = Mathf.Lerp(baseGrain, sGrain, wS);

        float sBloom = Mathf.Max(0f, baseBloom + sanityLayer.bloomDelta);
        float uBloom = Mathf.Lerp(baseBloom, sBloom, wS);

        float sMotionBlur = Mathf.Clamp01(baseMotionBlur + sanityLayer.motionBlurDelta);
        float uMotionBlur = Mathf.Lerp(baseMotionBlur, sMotionBlur, wS);

        Vector4 sShadows = Vector4.Scale(baseShadows, sanityLayer.shadows);
        Vector4 uShadows = Vector4.Lerp(baseShadows, sShadows, wS);
        Vector4 sMidtones = Vector4.Scale(baseMidtones, sanityLayer.midtones);
        Vector4 uMidtones = Vector4.Lerp(baseMidtones, sMidtones, wS);
        Vector4 sHighlights = Vector4.Scale(baseHighlights, sanityLayer.highlights);
        Vector4 uHighlights = Vector4.Lerp(baseHighlights, sHighlights, wS);

        bool uDofActive = sanityLayer.depthOfField && wS > 0.001f;
        float uFocal = Mathf.Lerp(baseFocalLength, sanityLayer.focalLength, wS);
        float uAperture = Mathf.Lerp(baseAperture, sanityLayer.aperture, wS);

        // ── Dano encima de base + cordura ──
        float wD = Mathf.Clamp01(damageLayer.weight);

        float dSaturationTarget = Mathf.Lerp(uSaturation, Mathf.Min(uSaturation, 0f), Mathf.Clamp01(damageLayer.drain))
                                + damageLayer.saturationAdd;
        float finalSaturation = Mathf.Clamp(
            Mathf.Lerp(uSaturation, Mathf.Clamp(dSaturationTarget, -100f, 100f), wD), -100f, 100f);

        float finalContrast = Mathf.Lerp(uContrast, uContrast + damageLayer.contrastAdd, wD);
        float finalExposure = Mathf.Lerp(uExposure, uExposure + damageLayer.exposureAdd, wD);

        Color damageFilter = uFilter * Color.Lerp(Color.white, damageLayer.stressTint, Mathf.Clamp01(damageLayer.tintT));
        Color finalFilter = Color.Lerp(uFilter, damageFilter, wD);

        float dVignetteTarget = Mathf.Clamp01(uVignette + damageLayer.vignetteAdd);
        float finalVignette = Mathf.Lerp(uVignette, dVignetteTarget, wD);
        float finalVignetteSmoothness = Mathf.Lerp(uVignetteSmoothness, damageLayer.vignetteSmoothness, wD);
        Color finalVignetteColor = Color.Lerp(uVignetteColor, damageLayer.vignetteColor, wD);
        Vector2 finalVignetteCenter = Vector2.Lerp(uVignetteCenter, damageLayer.vignetteCenter, wD);

        float dChromaticTarget = Mathf.Clamp01(uChromatic + damageLayer.chromaticAdd);
        float finalChromatic = Mathf.Lerp(uChromatic, dChromaticTarget, wD);

        float dLensTarget = Mathf.Clamp(uLens + damageLayer.lensAdd, -1f, 1f);
        float finalLens = Mathf.Lerp(uLens, dLensTarget, wD);

        float dGrainTarget = Mathf.Clamp01(uGrain + damageLayer.filmGrainAdd);
        float finalGrain = Mathf.Lerp(uGrain, dGrainTarget, wD);

        float scareElapsed = Time.time - scareStartTime;
        float scareColorWeight = EvaluateScarePulse(scareElapsed, scareColorDuration);
        finalExposure = Mathf.Lerp(finalExposure, scareExposure, scareColorWeight);
        finalSaturation = Mathf.Lerp(finalSaturation, scareSaturation, scareColorWeight);
        finalVignette = Mathf.Lerp(finalVignette, scareVignetteIntensity,
            EvaluateScarePulse(scareElapsed, scareVignetteDuration));

        // Escritura única al perfil de salida.
        if (colorAdjustments != null)
        {
            colorAdjustments.saturation.value = finalSaturation;
            colorAdjustments.contrast.value = finalContrast;
            colorAdjustments.postExposure.value = finalExposure;
            colorAdjustments.colorFilter.value = finalFilter;
        }

        if (vignette != null)
        {
            vignette.intensity.value = finalVignette;
            vignette.smoothness.value = finalVignetteSmoothness;
            vignette.color.value = finalVignetteColor;
            vignette.center.value = finalVignetteCenter;
        }

        if (chromaticAberration != null)
            chromaticAberration.intensity.value = finalChromatic;

        if (lensDistortion != null)
            lensDistortion.intensity.value = finalLens;

        if (filmGrain != null)
        {
            filmGrain.active = grainEnabled;
            filmGrain.intensity.value = finalGrain;
        }

        if (bloom != null)
            bloom.intensity.value = uBloom;

        if (motionBlur != null)
            motionBlur.intensity.value = uMotionBlur;

        if (depthOfField != null)
        {
            depthOfField.active = uDofActive;
            depthOfField.focalLength.value = uFocal;
            depthOfField.aperture.value = uAperture;
        }

        if (shadowsMidtonesHighlights != null)
        {
            shadowsMidtonesHighlights.shadows.value = uShadows;
            shadowsMidtonesHighlights.midtones.value = uMidtones;
            shadowsMidtonesHighlights.highlights.value = uHighlights;
        }
    }
}
