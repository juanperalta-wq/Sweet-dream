using MoreMountains.Feedbacks;
using MoreMountains.Tools;
using Sirenix.OdinInspector;
using System.Collections;
using UnityEngine;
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

    // Se dispara en cada golpe recibido: severidad (0..1) y dirección en la que el golpe empuja al jugador.
    // Lo usan la reacción de cámara y cualquier otro sistema de feedback de daño.
    public event System.Action<float, Vector3> OnDamaged;

    private Coroutine drainCoroutine;
    public MMProgressBar TargetProgressBar;

    private float baseHeadBobIntensity = 1f;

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
    {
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
    private void UpdateSanityEffects(float deltaTime, bool snap = false)
    {
        PostProcessingController.Instance?.UpdateSanity(sanity, deltaTime, snap);

        if (headBob != null)
        {
            float insanity = 1f - Mathf.Clamp01(sanity / 100f);
            headBob.Intensity = Mathf.Lerp(baseHeadBobIntensity, lowSanityHeadBobIntensity, Mathf.Pow(insanity, 1.3f));
        }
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

            if ((previous > 50f && sanity <= 50f) || (previous > 25f && sanity <= 25f))
                PostProcessingController.Instance?.PlaySanityScare();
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