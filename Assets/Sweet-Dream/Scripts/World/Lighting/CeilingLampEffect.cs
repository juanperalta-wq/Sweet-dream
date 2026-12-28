using Sirenix.OdinInspector;
using UnityEngine;

/// <summary>
/// Hace que una lampara de techo se balancee ligeramente como movida por una brisa
/// y que su luz falle/parpadee de forma aleatoria de vez en cuando.
/// Se coloca en la raiz de la lampara; busca automaticamente la malla que cuelga y su Light.
/// </summary>
[Title("Lampara de Techo", "Balanceo por brisa + fallo de luz aleatorio", titleAlignment: TitleAlignments.Centered)]
[InfoBox("El pivote es el punto de anclaje al techo: la malla y la luz giran alrededor de el.", InfoMessageType.Info)]
public class CeilingLampEffect : MonoBehaviour
{
    // ─────────────────────────────────────────
    // REFERENCIAS
    // ─────────────────────────────────────────

    [FoldoutGroup("Referencias")]
    [Required]
    [LabelText("Pivote de balanceo")]
    [PropertyTooltip("Transform que rota (la malla que cuelga). Si esta vacio se busca automaticamente el primer hijo con MeshRenderer.")]
    [SerializeField] private Transform swingPivot;

    [FoldoutGroup("Referencias")]
    [Required]
    [LabelText("Luz de la lampara")]
    [PropertyTooltip("Light que parpadea. Si esta vacio se busca automaticamente en los hijos.")]
    [SerializeField] private Light lampLight;

    // ─────────────────────────────────────────
    // BALANCEO (BRISA)
    // ─────────────────────────────────────────

    [FoldoutGroup("Balanceo (Brisa)")]
    [LabelText("Angulo maximo X")]
    [PropertyTooltip("Angulo maximo de balanceo en X (grados).")]
    [Range(0f, 15f), SuffixLabel("°", true)]
    [SerializeField] private float swingAngleX = 2.5f;

    [FoldoutGroup("Balanceo (Brisa)")]
    [LabelText("Angulo maximo Z")]
    [PropertyTooltip("Angulo maximo de balanceo en Z (grados).")]
    [Range(0f, 15f), SuffixLabel("°", true)]
    [SerializeField] private float swingAngleZ = 3.5f;

    [FoldoutGroup("Balanceo (Brisa)")]
    [LabelText("Velocidad de balanceo")]
    [PropertyTooltip("Velocidad base del balanceo.")]
    [Range(0.05f, 2f)]
    [SerializeField] private float swaySpeed = 0.35f;

    [FoldoutGroup("Balanceo (Brisa)")]
    [LabelText("Velocidad de rafagas")]
    [PropertyTooltip("Velocidad con la que aparecen las rafagas de brisa.")]
    [Range(0.02f, 1f)]
    [SerializeField] private float gustSpeed = 0.12f;

    [FoldoutGroup("Balanceo (Brisa)")]
    [LabelText("Fuerza de rafagas")]
    [PropertyTooltip("Cuantas veces se amplifica el balanceo durante una rafaga.")]
    [Range(0f, 5f)]
    [SerializeField] private float gustStrength = 1.8f;

    // ─────────────────────────────────────────
    // FALLO DE LUZ
    // ─────────────────────────────────────────

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Espera minima")]
    [PropertyTooltip("Tiempo minimo (segundos) entre fallos.")]
    [MinValue(0f), SuffixLabel("s", true)]
    [SerializeField] private float minDelay = 5f;

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Espera maxima")]
    [PropertyTooltip("Tiempo maximo (segundos) entre fallos.")]
    [MinValue(0f), SuffixLabel("s", true)]
    [SerializeField] private float maxDelay = 14f;

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Duracion minima del fallo")]
    [PropertyTooltip("Duracion minima de un fallo (segundos).")]
    [MinValue(0.01f), SuffixLabel("s", true)]
    [SerializeField] private float minFailDuration = 0.15f;

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Duracion maxima del fallo")]
    [PropertyTooltip("Duracion maxima de un fallo (segundos).")]
    [MinValue(0.01f), SuffixLabel("s", true)]
    [SerializeField] private float maxFailDuration = 1.2f;

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Intervalo minimo de parpadeo")]
    [PropertyTooltip("Intervalo minimo entre parpadeos dentro de un fallo.")]
    [MinValue(0.01f), SuffixLabel("s", true)]
    [SerializeField] private float minFlickerInterval = 0.03f;

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Intervalo maximo de parpadeo")]
    [PropertyTooltip("Intervalo maximo entre parpadeos dentro de un fallo.")]
    [MinValue(0.01f), SuffixLabel("s", true)]
    [SerializeField] private float maxFlickerInterval = 0.15f;

    [FoldoutGroup("Fallo de Luz")]
    [LabelText("Intensidad tenue maxima")]
    [PropertyTooltip("Intensidad maxima (factor de la original) durante un parpadeo tenue.")]
    [Range(0f, 1f)]
    [SerializeField] private float maxDimFactor = 0.35f;

    // ─────────────────────────────────────────
    // DEBUG
    // ─────────────────────────────────────────

    [ShowInInspector, ReadOnly, HideInEditorMode]
    [LabelText("Estado")]
    private string EstadoActual => isFailing ? "Parpadeando" : "Normal";

    [Button("Forzar parpadeo"), DisableInEditorMode]
    [PropertyTooltip("Lanza un fallo de luz inmediato para probarlo en Play Mode.")]
    private void ForceFlicker()
    {
        if (lampLight == null)
            return;

        isFailing = true;
        failTimer = Random.Range(minFailDuration, maxFailDuration);
        flickerTimer = 0f;
    }

    // Balanceo
    private Quaternion baseWorldRotation;
    private Quaternion baseLightWorldRotation;
    private bool lightFollowsPivot;
    private float seedX;
    private float seedZ;
    private float seedGust;
    private float timeOffset;

    // Luz
    private float baseIntensity;
    private float quietTimer;
    private float failTimer;
    private float flickerTimer;
    private bool isFailing;

    private void Awake()
    {
        if (swingPivot == null)
        {
            // La malla que cuelga es el primer hijo con MeshRenderer.
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.transform != transform)
                {
                    swingPivot = renderer.transform;
                    break;
                }
            }
        }

        if (swingPivot == null)
            swingPivot = transform;

        if (lampLight == null)
            lampLight = GetComponentInChildren<Light>(true);

        baseWorldRotation = swingPivot.rotation;
        baseIntensity = lampLight != null ? lampLight.intensity : 0f;

        // Si la luz no cuelga del pivote (esta en paralelo), la rotamos junto con la malla.
        if (lampLight != null)
        {
            lightFollowsPivot = lampLight.transform.IsChildOf(swingPivot);
            baseLightWorldRotation = lampLight.transform.rotation;
        }

        // Semillas distintas por instancia para que las lamparas no se muevan sincronizadas.
        seedX = Random.Range(0f, 1000f);
        seedZ = Random.Range(0f, 1000f);
        seedGust = Random.Range(0f, 1000f);
        timeOffset = Random.Range(0f, 100f);

        quietTimer = Random.Range(minDelay, maxDelay);
    }

    private void OnEnable()
    {
        isFailing = false;
        if (lampLight != null)
        {
            lampLight.intensity = baseIntensity;
            quietTimer = Random.Range(minDelay, maxDelay);
        }
    }

    private void OnDisable()
    {
        if (lampLight != null)
            lampLight.intensity = baseIntensity;

        if (swingPivot != null)
            swingPivot.rotation = baseWorldRotation;

        if (lampLight != null && !lightFollowsPivot)
            lampLight.transform.rotation = baseLightWorldRotation;
    }

    private void Update()
    {
        UpdateSway();
        UpdateFlicker();
    }

    private void UpdateSway()
    {
        float t = Time.time + timeOffset;

        // Rafagas: picos suaves ocasionales que amplifican el balanceo.
        float gustNoise = Mathf.PerlinNoise(seedGust, t * gustSpeed);
        float gust = 1f + Mathf.Pow(Mathf.Max(0f, gustNoise - 0.45f), 2f) * 4f * gustStrength;

        float noiseX = Mathf.PerlinNoise(seedX, t * swaySpeed) - 0.5f;
        float noiseZ = Mathf.PerlinNoise(seedZ, t * swaySpeed * 0.85f) - 0.5f;

        float angleX = noiseX * 2f * swingAngleX * gust;
        float angleZ = noiseZ * 2f * swingAngleZ * gust;

        Quaternion delta = Quaternion.Euler(angleX, 0f, angleZ);
        swingPivot.rotation = delta * baseWorldRotation;

        if (lampLight != null && !lightFollowsPivot)
            lampLight.transform.rotation = delta * baseLightWorldRotation;
    }

    private void UpdateFlicker()
    {
        if (lampLight == null)
            return;

        if (!isFailing)
        {
            quietTimer -= Time.deltaTime;
            if (quietTimer <= 0f)
            {
                isFailing = true;
                failTimer = Random.Range(minFailDuration, maxFailDuration);
                flickerTimer = 0f;
            }
            return;
        }

        failTimer -= Time.deltaTime;
        flickerTimer -= Time.deltaTime;

        if (failTimer <= 0f)
        {
            isFailing = false;
            lampLight.intensity = baseIntensity;
            quietTimer = Random.Range(minDelay, maxDelay);
            return;
        }

        if (flickerTimer <= 0f)
        {
            float roll = Random.value;
            float factor;

            if (roll < 0.45f)
            {
                // Casi apagada.
                factor = Random.Range(0f, 0.1f);
            }
            else if (roll < 0.8f)
            {
                // Bajada tenue.
                factor = Random.Range(maxDimFactor * 0.4f, maxDimFactor);
            }
            else
            {
                // Destello a intensidad normal.
                factor = 1f;
            }

            lampLight.intensity = baseIntensity * factor;
            flickerTimer = Random.Range(minFlickerInterval, maxFlickerInterval);
        }
    }
}
