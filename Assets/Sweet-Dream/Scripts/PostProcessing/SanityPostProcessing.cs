using UnityEngine;

// Capa de cordura que se mezcla con el perfil base.
// El controlador los combina con el look base y con la capa de daño.
public struct SanityPostProcessLayer
{
    public float weight;

    public float saturationDelta;
    public float contrastDelta;
    public float exposureDelta;
    public Color colorFilter;

    public float vignetteDelta;
    public float vignetteSmoothnessDelta;
    public Color vignetteColor;
    public Vector2 vignetteCenterOffset;

    public float chromaticDelta;
    public float lensDelta;
    public float filmGrainDelta;
    public float bloomDelta;
    public float motionBlurDelta;

    public bool depthOfField;
    public float focalLength;
    public float aperture;

    public Vector4 shadows;
    public Vector4 midtones;
    public Vector4 highlights;
}

[System.Serializable]
public sealed class SanityPostProcessing
{
    [SerializeField, Min(0.01f)] private float sanityEffectSmoothing = 2.5f;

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
    private float sanityLayerWeight;

    // Efectos de cordura: tendencia suavizada + latido visual y oscilación orgánica.
    // A cordura 100 todo queda neutro; los primeros síntomas aparecen desde 90-85
    // y los efectos fuertes se reservan para cordura baja.
    public SanityPostProcessLayer Evaluate(float sanity, float deltaTime, bool snap)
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

        // Con la cordura llena la capa no pesa; entra por completo a partir de 90.
        float targetWeight = Mathf.Clamp01((100f - sanity) / 10f);
        sanityLayerWeight = snap
            ? targetWeight
            : Mathf.MoveTowards(sanityLayerWeight, targetWeight, deltaTime * 2f);

        SanityPostProcessLayer layer = default;
        layer.weight = sanityLayerWeight;

        layer.saturationDelta = Mathf.Clamp(smoothSaturation - beat * 4f * deepT, -100f, 0f);
        layer.contrastDelta = smoothContrast + beat * 1.5f * deepT;
        layer.exposureDelta = smoothExposure - beat * 0.03f * deepT;
        layer.colorFilter = smoothColorFilter;

        layer.vignetteDelta = smoothVignette * (1f + 0.28f * beat);
        layer.vignetteSmoothnessDelta = smoothVignetteSmoothness - 0.42f;
        layer.vignetteColor = new Color(0.07f, 0f, 0.09f, 1f);
        layer.vignetteCenterOffset = new Vector2(
            wobbleX * 0.012f * deepT,
            wobbleY * 0.018f * deepT);

        layer.chromaticDelta = smoothChromatic * (1f + 0.35f * beat)
                             + Mathf.Abs(wobbleX) * 0.06f * deepT;
        layer.lensDelta = smoothLens
                        + wobbleY * 0.06f * deepT
                        + Mathf.Sin(time * 0.7f) * 0.015f * midT;
        layer.filmGrainDelta = smoothGrain + beat * 0.08f * deepT;
        layer.bloomDelta = smoothBloom + beat * 0.05f * midT;
        layer.motionBlurDelta = smoothMotionBlur;

        layer.depthOfField = smoothFocalLength > 10.5f;
        layer.focalLength = smoothFocalLength;
        layer.aperture = smoothAperture;

        layer.shadows = smoothShadows;
        layer.midtones = smoothMidtones;
        layer.highlights = smoothHighlights;

        return layer;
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
}
