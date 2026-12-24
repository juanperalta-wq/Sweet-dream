using MoreMountains.Feedbacks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Controla el postprocesado de daño (PostProccessingVolumeDamage).
// Combina dos capas:
//  1) Daño persistente según la salud restante: los bordes se van poniendo rojos y
//     aparece un latido lento que se intensifica al estar malherido (estilo Outlast).
//  2) Pulso transitorio por golpe: latido rápido, aberración cromática, distorsión,
//     grano, desaturación y viñeta direccional desde el lado del atacante.
[RequireComponent(typeof(Volume))]
public class DamageVolumeWeight : MonoBehaviour
{
    [Header("Referencias")]
    // FeedBackDamage (Cinemachine Impulse + Flash). Lo reproduce PlayerStats;
    // los feedbacks de volumen quedan desactivados para que este script los controle.
    [SerializeField] private MMF_Player damageFeedback;
    [SerializeField] private float fadeOutSpeed = 4f;

    [Header("Vignette / pulso rojo")]
    [SerializeField] private Color bloodColor = new Color(0.55f, 0.03f, 0.04f, 1f);
    [SerializeField] private float vignetteBaseIntensity = 0.38f;
    [SerializeField] private float vignetteMaxIntensity = 0.82f;
    [SerializeField] private float vignetteSmoothness = 0.42f;
    [SerializeField] private float directionShift = 0.16f;

    [Header("Latido del golpe")]
    [SerializeField] private float effectDuration = 1.8f;
    [SerializeField] private float heartbeatBpm = 78f;
    [SerializeField] private float pulseStrength = 0.28f;

    [Header("Aberración cromática")]
    [SerializeField] private float chromaticBase = 0.22f;
    [SerializeField] private float chromaticMax = 0.85f;
    [SerializeField] private float chromaticDecay = 3.2f;

    [Header("Distorsión de lente")]
    [SerializeField] private float lensBase = -0.12f;
    [SerializeField] private float lensMax = -0.42f;
    [SerializeField] private float lensDecay = 5.5f;

    [Header("Grano de película")]
    [SerializeField] private float grainBase = 0.12f;
    [SerializeField] private float grainMax = 0.65f;
    [SerializeField] private float grainDecay = 1.3f;

    [Header("Color del golpe")]
    [SerializeField] private float saturationDrop = -55f;
    [SerializeField] private float contrastBoost = 14f;
    [SerializeField] private float exposureDrop = -0.4f;
    [SerializeField] private Color stressTint = new Color(1f, 0.84f, 0.82f, 1f);

    [Header("Daño persistente (salud baja)")]
    [SerializeField] private float persistentVignetteMax = 0.7f;
    [SerializeField] private float persistentVignetteCurve = 1.15f;
    [SerializeField] private float persistentVignetteSmoothness = 0.52f;
    [SerializeField] private float lowHealthBpmMin = 55f;
    [SerializeField] private float lowHealthBpmMax = 115f;
    [SerializeField] private float lowHealthPulseStrength = 0.2f;
    [SerializeField] private float persistentSaturationDrop = -32f;
    [SerializeField] private float persistentContrastBoost = 6f;
    [SerializeField] private float persistentChromaticMax = 0.18f;
    [SerializeField] private float persistentGrainMax = 0.2f;

    private Volume volume;
    private Vignette vignette;
    private ChromaticAberration chromaticAberration;
    private LensDistortion lensDistortion;
    private FilmGrain filmGrain;
    private ColorAdjustments colorAdjustments;

    // Efecto transitorio del golpe.
    private bool active;
    private float elapsed;
    private float severity;
    private Vector2 hitDirection; // x = derecha, y = arriba en pantalla (de dónde viene el golpe)
    private float directionWeight;

    // Efecto persistente según salud (0 = sano, 1 = a punto de morir).
    private float damageLevel;

    public float DamageLevel => damageLevel;

    // Volumenes que quedan debajo de este: el look base de la escena y la cordura.
    private Volume baseVolume;
    private Volume sanityVolume;

    // El volumen global de menor prioridad que no pertenece al jugador.
    public static Volume FindBaseVolume(Transform player)
    {
        Volume found = null;
        foreach (Volume candidate in FindObjectsByType<Volume>(FindObjectsSortMode.None))
        {
            if (!candidate.isGlobal || candidate.transform.IsChildOf(player.root))
                continue;
            if (found == null || candidate.priority < found.priority)
                found = candidate;
        }
        return found;
    }

    public static void ReadColor(Volume source, out float exposure, out float contrast,
                                 out float saturation, out Color filter)
    {
        exposure = contrast = saturation = 0f;
        filter = Color.white;
        if (source == null || source.profile == null || !source.profile.TryGet(out ColorAdjustments color))
            return;

        if (color.postExposure.overrideState) exposure = color.postExposure.value;
        if (color.contrast.overrideState) contrast = color.contrast.value;
        if (color.saturation.overrideState) saturation = color.saturation.value;
        if (color.colorFilter.overrideState) filter = color.colorFilter.value;
    }

    // Color que se ve sin el dano: la base mezclada con la cordura segun su peso.
    private void ReadUnderlying(out float exposure, out float contrast, out float saturation, out Color filter)
    {
        ReadColor(baseVolume, out exposure, out contrast, out saturation, out filter);
        if (sanityVolume == null || sanityVolume.weight <= 0f)
            return;

        ReadColor(sanityVolume, out float e, out float c, out float s, out Color f);
        float w = sanityVolume.weight;
        exposure = Mathf.Lerp(exposure, e, w);
        contrast = Mathf.Lerp(contrast, c, w);
        saturation = Mathf.Lerp(saturation, s, w);
        filter = Color.Lerp(filter, f, w);
    }

    // Valores de los efectos que ya estan activos debajo del dano (base + cordura).
    private static void ReadEffectValues(Volume source, out float vig, out float chroma, out float lens, out float grain)
    {
        vig = chroma = lens = grain = 0f;
        if (source == null || source.profile == null) return;
        VolumeProfile p = source.profile;
        if (p.TryGet(out Vignette v) && v.intensity.overrideState) vig = v.intensity.value;
        if (p.TryGet(out ChromaticAberration c) && c.intensity.overrideState) chroma = c.intensity.value;
        if (p.TryGet(out LensDistortion l) && l.intensity.overrideState) lens = l.intensity.value;
        if (p.TryGet(out FilmGrain fg) && fg.intensity.overrideState) grain = fg.intensity.value;
    }

    private void ReadUnderlyingEffects(out float vig, out float chroma, out float lens, out float grain)
    {
        ReadEffectValues(baseVolume, out vig, out chroma, out lens, out grain);
        if (sanityVolume == null || sanityVolume.weight <= 0f)
            return;

        ReadEffectValues(sanityVolume, out float v, out float c, out float l, out float g);
        float w = sanityVolume.weight;
        vig = Mathf.Lerp(vig, v, w);
        chroma = Mathf.Lerp(chroma, c, w);
        lens = Mathf.Lerp(lens, l, w);
        grain = Mathf.Lerp(grain, g, w);
    }

    private void Start()
    {
        baseVolume = FindBaseVolume(transform);
        foreach (Volume candidate in transform.root.GetComponentsInChildren<Volume>())
            if (candidate != volume && candidate.priority < volume.priority
                && (sanityVolume == null || candidate.priority > sanityVolume.priority))
                sanityVolume = candidate;
    }

    private void Awake()
    {
        volume = GetComponent<Volume>();
        CacheOverrides();
        ResetOverrides();
        if (volume != null) volume.weight = 0f;
    }

    private void OnDisable()
    {
        active = false;
        ResetOverrides();
        if (volume != null) volume.weight = 0f;
    }

    private void CacheOverrides()
    {
        if (volume == null) return;

        VolumeProfile profile = volume.profile;
        if (profile == null) return;

        profile.TryGet(out vignette);
        profile.TryGet(out chromaticAberration);
        profile.TryGet(out lensDistortion);
        profile.TryGet(out filmGrain);
        if (!profile.TryGet(out colorAdjustments))
            colorAdjustments = profile.Add<ColorAdjustments>(true);

        if (vignette != null)
        {
            vignette.color.overrideState = true;
            vignette.center.overrideState = true;
            vignette.intensity.overrideState = true;
            vignette.smoothness.overrideState = true;
        }
        if (chromaticAberration != null)
            chromaticAberration.intensity.overrideState = true;
        if (lensDistortion != null)
            lensDistortion.intensity.overrideState = true;
        if (filmGrain != null)
            filmGrain.intensity.overrideState = true;
        if (colorAdjustments != null)
        {
            colorAdjustments.postExposure.overrideState = true;
            colorAdjustments.contrast.overrideState = true;
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.colorFilter.overrideState = true;
        }
    }

    // Deja todos los parámetros en su estado neutro (el volumen no altera la imagen).
    private void ResetOverrides()
    {
        ReadUnderlyingEffects(out float underVig, out float underCa, out float underLens, out float underGrain);

        if (vignette != null)
        {
            vignette.color.value = bloodColor;
            vignette.center.value = new Vector2(0.5f, 0.5f);
            vignette.intensity.value = Mathf.Clamp01(underVig);
            vignette.smoothness.value = vignetteSmoothness;
        }
        if (chromaticAberration != null)
            chromaticAberration.intensity.value = Mathf.Clamp01(underCa);
        if (lensDistortion != null)
            lensDistortion.intensity.value = Mathf.Clamp(underLens, -1f, 1f);
        if (filmGrain != null)
            filmGrain.intensity.value = Mathf.Clamp01(underGrain);
        if (colorAdjustments != null)
        {
            ReadUnderlying(out float exposure, out float contrast, out float saturation, out Color filter);
            colorAdjustments.postExposure.value = exposure;
            colorAdjustments.contrast.value = contrast;
            colorAdjustments.saturation.value = saturation;
            colorAdjustments.colorFilter.value = filter;
        }
    }

    // Lo llama PlayerStats con el nivel de daño acumulado: 0 = salud completa, 1 = salud 0.
    public void SetDamageLevel(float normalizedDamage)
    {
        damageLevel = Mathf.Clamp01(normalizedDamage);
    }

    // Llamado por PlayerStats.TakeDamage().
    // severity: 0..1 (intensidad global del golpe).
    // hitRight: -1 (golpe por la izquierda) a 1 (por la derecha).
    // hitUp: -1 (por abajo) a 1 (por arriba).
    public void TriggerDamage(float damageSeverity, float hitRight, float hitUp)
    {
        if (volume == null) return;

        severity = Mathf.Clamp01(damageSeverity);
        Vector2 dir = new Vector2(hitRight, hitUp);
        directionWeight = Mathf.Clamp01(dir.magnitude);
        hitDirection = directionWeight > 0.001f ? dir / directionWeight : Vector2.zero;

        elapsed = 0f;
        active = true;
        volume.weight = 1f;
        ApplyEffects(0f, true);
    }

    // Corta solo el pulso transitorio del golpe (el daño persistente por salud sigue activo).
    public void ResetDamage()
    {
        active = false;
        elapsed = 0f;
        if (volume != null && damageLevel <= 0.0005f)
        {
            ResetOverrides();
            volume.weight = 0f;
        }
    }

    private void Update()
    {
        if (volume == null) return;

        bool transientActive = active;
        if (active)
        {
            elapsed += Time.unscaledDeltaTime;
            if (elapsed >= effectDuration)
            {
                active = false;
                transientActive = false;
                elapsed = 0f;
            }
        }

        float persistent = Mathf.Clamp01(damageLevel);
        if (!transientActive && persistent <= 0.0005f)
        {
            ResetOverrides();
            if (volume.weight > 0f)
            {
                volume.weight = Mathf.MoveTowards(volume.weight, 0f, fadeOutSpeed * Time.unscaledDeltaTime);
                if (volume.weight <= 0.0001f) volume.weight = 0f;
            }
            return;
        }

        volume.weight = Mathf.MoveTowards(volume.weight, 1f, fadeOutSpeed * 6f * Time.unscaledDeltaTime);
        ApplyEffects(transientActive ? elapsed : 0f, transientActive);
    }

    private void ApplyEffects(float time, bool transientActive)
    {
        float sev = Mathf.Clamp01(severity);
        float persistent = Mathf.Clamp01(damageLevel);

        // ── Capa transitoria (golpe) ─────────────────────────────
        float envelope = 0f;
        float pulse = 0f;
        float shift = 0f;

        if (transientActive)
        {
            float t = Mathf.Clamp01(time / effectDuration);
            float attack = Mathf.Clamp01(time / 0.06f);
            float decay = Mathf.Pow(1f - t, 1.7f);
            envelope = attack * decay;

            // Doble latido rápido (lub-dub) que se apaga con el golpe.
            float beatPeriod = 60f / Mathf.Max(20f, heartbeatBpm);
            float phase = Mathf.Repeat(time, beatPeriod);
            float beat = Bump(phase, 0.05f, 0.045f, beatPeriod)
                       + 0.62f * Bump(phase, 0.24f, 0.065f, beatPeriod);
            pulse = beat * pulseStrength * Mathf.Pow(1f - t, 0.7f) * attack;
            shift = directionWeight * directionShift * Mathf.Pow(1f - t, 0.8f);
        }

        // ── Capa persistente (salud baja) ────────────────────────
        float persistentVigCurve = Mathf.Pow(persistent, persistentVignetteCurve);
        float persistentBpm = Mathf.Lerp(lowHealthBpmMin, lowHealthBpmMax, persistent);
        float persistentPeriod = 60f / Mathf.Max(20f, persistentBpm);
        float persistentPhase = Mathf.Repeat(Time.unscaledTime, persistentPeriod);
        float persistentBeat = Bump(persistentPhase, 0.06f, 0.055f, persistentPeriod)
                             + 0.62f * Bump(persistentPhase, 0.25f, 0.075f, persistentPeriod);
        float persistentPulse = persistentBeat * lowHealthPulseStrength
                              * Mathf.Clamp01(persistent * 1.6f);

        ReadUnderlyingEffects(out float underVig, out float underCa, out float underLens, out float underGrain);

        if (vignette != null)
        {
            float transientVig = Mathf.Lerp(vignetteBaseIntensity, vignetteMaxIntensity, sev)
                               * envelope * (1f + pulse);
            float persistentVig = persistentVignetteMax * persistentVigCurve * (1f + persistentPulse);
            vignette.intensity.value = Mathf.Clamp01(underVig + persistentVig + transientVig);
            vignette.color.value = bloodColor;
            vignette.smoothness.value = Mathf.Lerp(persistentVignetteSmoothness, vignetteSmoothness, envelope);
            // El centro solo se desplaza durante el golpe; en reposo queda centrado.
            vignette.center.value = new Vector2(
                0.5f - hitDirection.x * shift,
                0.5f - hitDirection.y * shift);
        }

        if (chromaticAberration != null)
        {
            float transientCa = Mathf.Lerp(chromaticBase, chromaticMax, sev)
                              * Mathf.Exp(-time * chromaticDecay) + pulse * 0.10f;
            float persistentCa = persistentChromaticMax * persistent * persistent;
            chromaticAberration.intensity.value = Mathf.Clamp01(
                underCa + persistentCa + (transientActive ? transientCa : 0f));
        }

        if (lensDistortion != null)
        {
            float lens = transientActive
                ? Mathf.Lerp(lensBase, lensMax, sev) * Mathf.Exp(-time * lensDecay)
                : 0f;
            lensDistortion.intensity.value = Mathf.Clamp(underLens + lens, -1f, 1f);
        }

        if (filmGrain != null)
        {
            float transientGrain = Mathf.Lerp(grainBase, grainMax, sev)
                                 * Mathf.Exp(-time * grainDecay) + pulse * 0.08f;
            float persistentGrain = persistentGrainMax * persistent * persistent;
            filmGrain.intensity.value = Mathf.Clamp01(
                underGrain + persistentGrain + (transientActive ? transientGrain : 0f));
        }

        if (colorAdjustments != null)
        {
            float colorT = sev * envelope;
            ReadUnderlying(out float exposure, out float contrast, out float saturation, out Color filter);
            // El dano quita primero la saturacion extra del look base, para que la imagen tienda al blanco y negro.
            float drain = Mathf.Clamp01(Mathf.Max(persistent * 4f, colorT * 3f));
            float drained = Mathf.Lerp(saturation, Mathf.Min(saturation, 0f), drain);
            colorAdjustments.saturation.value = Mathf.Clamp(
                drained + persistentSaturationDrop * persistent + saturationDrop * colorT, -100f, 100f);
            colorAdjustments.contrast.value = contrast + persistentContrastBoost * persistent + contrastBoost * colorT;
            colorAdjustments.postExposure.value = exposure + exposureDrop * colorT;
            float tintT = Mathf.Clamp01((colorT + persistent * 0.5f) * 0.6f);
            colorAdjustments.colorFilter.value = filter * Color.Lerp(Color.white, stressTint, tintT);
        }
    }

    // Pulso gaussiano periódico y continuo en los extremos del periodo.
    private static float Bump(float phase, float center, float width, float period)
    {
        float half = period * 0.5f;
        float delta = Mathf.Repeat(phase - center + half, period) - half;
        float d = delta / Mathf.Max(0.0001f, width);
        return Mathf.Exp(-d * d);
    }
}
