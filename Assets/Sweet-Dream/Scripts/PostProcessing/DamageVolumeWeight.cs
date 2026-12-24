using UnityEngine;

// Calcula la capa de postprocesado de daño del jugador.
// Combina dos capas:
//  1) Daño persistente según la salud restante: los bordes se van poniendo rojos y
//     aparece un latido lento que se intensifica al estar malherido (estilo Outlast).
//  2) Pulso transitorio por golpe: latido rápido, aberración cromática, distorsión,
//     grano, desaturación y viñeta direccional desde el lado del atacante.
// Ya no escribe ningun Volume: entrega su capa a PostProcessingController.
public class DamageVolumeWeight : MonoBehaviour
{
    [Header("Transición")]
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

    // Efecto transitorio del golpe.
    private bool active;
    private float elapsed;
    private float severity;
    private Vector2 hitDirection; // x = derecha, y = arriba en pantalla (de dónde viene el golpe)
    private float directionWeight;

    // Efecto persistente según salud (0 = sano, 1 = a punto de morir).
    private float damageLevel;

    // Peso del volumen de daño (0 = inactivo, 1 = aplicado).
    private float damageWeight;

    public float DamageLevel => damageLevel;

    private void Awake()
    {
        damageWeight = 0f;
    }

    private void OnDisable()
    {
        active = false;
        damageWeight = 0f;
        PostProcessingController.Instance?.SetDamage(new DamagePostProcessLayer());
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
        if (!isActiveAndEnabled) return;

        severity = Mathf.Clamp01(damageSeverity);
        Vector2 dir = new Vector2(hitRight, hitUp);
        directionWeight = Mathf.Clamp01(dir.magnitude);
        hitDirection = directionWeight > 0.001f ? dir / directionWeight : Vector2.zero;

        elapsed = 0f;
        active = true;
        damageWeight = 1f;
        PushLayer(true, 0f);
    }

    // Corta solo el pulso transitorio del golpe (el daño persistente por salud sigue activo).
    public void ResetDamage()
    {
        active = false;
        elapsed = 0f;
        if (damageLevel <= 0.0005f)
        {
            damageWeight = 0f;
            PushLayer(false, 0f);
        }
    }

    private void Update()
    {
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
            damageWeight = Mathf.MoveTowards(damageWeight, 0f, fadeOutSpeed * Time.unscaledDeltaTime);
            if (damageWeight <= 0.0001f) damageWeight = 0f;
            PushLayer(false, 0f);
            return;
        }

        damageWeight = Mathf.MoveTowards(damageWeight, 1f, fadeOutSpeed * 6f * Time.unscaledDeltaTime);
        PushLayer(transientActive, transientActive ? elapsed : 0f);
    }

    private void PushLayer(bool transientActive, float time)
    {
        DamagePostProcessLayer layer = ComputeLayer(transientActive, time);
        layer.weight = damageWeight;
        PostProcessingController.Instance?.SetDamage(layer);
    }

    private DamagePostProcessLayer ComputeLayer(bool transientActive, float time)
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

        float transientVig = Mathf.Lerp(vignetteBaseIntensity, vignetteMaxIntensity, sev)
                           * envelope * (1f + pulse);
        float persistentVig = persistentVignetteMax * persistentVigCurve * (1f + persistentPulse);

        float transientCa = Mathf.Lerp(chromaticBase, chromaticMax, sev)
                          * Mathf.Exp(-time * chromaticDecay) + pulse * 0.10f;
        float persistentCa = persistentChromaticMax * persistent * persistent;

        float lens = transientActive
            ? Mathf.Lerp(lensBase, lensMax, sev) * Mathf.Exp(-time * lensDecay)
            : 0f;

        float transientGrain = Mathf.Lerp(grainBase, grainMax, sev)
                             * Mathf.Exp(-time * grainDecay) + pulse * 0.08f;
        float persistentGrain = persistentGrainMax * persistent * persistent;

        float colorT = sev * envelope;

        DamagePostProcessLayer layer = default;
        layer.drain = Mathf.Clamp01(Mathf.Max(persistent * 4f, colorT * 3f));
        layer.saturationAdd = persistentSaturationDrop * persistent + saturationDrop * colorT;
        layer.contrastAdd = persistentContrastBoost * persistent + contrastBoost * colorT;
        layer.exposureAdd = exposureDrop * colorT;
        layer.stressTint = stressTint;
        layer.tintT = Mathf.Clamp01((colorT + persistent * 0.5f) * 0.6f);

        layer.vignetteAdd = persistentVig + transientVig;
        layer.vignetteSmoothness = Mathf.Lerp(persistentVignetteSmoothness, vignetteSmoothness, envelope);
        layer.vignetteColor = bloodColor;
        layer.vignetteCenter = new Vector2(
            0.5f - hitDirection.x * shift,
            0.5f - hitDirection.y * shift);

        layer.chromaticAdd = persistentCa + (transientActive ? transientCa : 0f);
        layer.lensAdd = lens;
        layer.filmGrainAdd = persistentGrain + (transientActive ? transientGrain : 0f);
        return layer;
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
