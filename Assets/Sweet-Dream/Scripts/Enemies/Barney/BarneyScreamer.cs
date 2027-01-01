using System.Collections;
using MoreMountains.Feedbacks;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.AI;

// Agarre estilo Outlast: screamer, empujón, unos segundos para huir y vuelta a la persecución.
[RequireComponent(typeof(EnemyController))]
public class BarneyScreamer : MonoBehaviour
{
    private const string ScreamerState = "Base Layer.Screamer";

    [SerializeField] private Transform povCamera;
    [SerializeField] private MMF_Player screamFeedback;

    [Header("Ritmo")]
    [Tooltip("Segundos que se mantiene la cara al terminar la animación")]
    [SerializeField] private float holdTime = 0.4f;
    [Tooltip("Segundos que Barney queda quieto para que puedas huir")]
    [SerializeField] private float escapeTime = 3f;
    [Tooltip("Tiempo mínimo entre dos screamers; mientras tanto ataca normal")]
    [SerializeField] private float cooldown = 20f;

    [Header("Consecuencias")]
    [SerializeField] private float damage = 25f;
    [SerializeField] private float pushDistance = 1.5f;
    [SerializeField] private float shake = 1.5f;

    private EnemyController enemy;
    private float readyAt;
    private bool grabbing;

    private readonly Plane[] viewPlanes = new Plane[6];
    private CapsuleCollider body;

    private void Awake()
    {
        enemy = GetComponent<EnemyController>();
        body = GetComponent<CapsuleCollider>();
    }

    private bool IsInPlayerView()
    {
        var camera = Camera.main;
        if (camera == null) return true;

        // Basta con ver parte del cuerpo por el borde para evitar el giro de cámara.
        GeometryUtility.CalculateFrustumPlanes(camera, viewPlanes);
        if (body != null && body.enabled)
            return GeometryUtility.TestPlanesAABB(viewPlanes, body.bounds);

        Vector3 head = enemy.EyePoint != null ? enemy.EyePoint.position : transform.position + Vector3.up * 1.6f;
        return GeometryUtility.TestPlanesAABB(viewPlanes, new Bounds(head, Vector3.one * 0.5f));
    }

    public bool TryGrab()
    {
        if (!isActiveAndEnabled || grabbing || Time.time < readyAt || povCamera == null || enemy.PlayerTransform == null)
            return false;

        var player = enemy.PlayerTransform.GetComponentInParent<FirstPersonController>();
        // Si el control está bloqueado (cargador, muerte...) no se interrumpe esa secuencia
        if (player == null || !player.enabled || Time.timeScale == 0f || IsInPlayerView()) return false;

        var panTilt = FindFirstObjectByType<CinemachinePanTilt>();
        var anim = GetComponent<Animator>();
        if (panTilt == null || anim == null || !anim.isActiveAndEnabled ||
            !anim.HasState(0, Animator.StringToHash(ScreamerState))) return false;

        StartCoroutine(GrabRoutine(player, panTilt, anim));
        return true;
    }

    private IEnumerator GrabRoutine(FirstPersonController player, CinemachinePanTilt panTilt, Animator anim)
    {
        grabbing = true;

        var capsule = player.GetComponent<CharacterController>();
        var inputs = player.GetComponent<PlayerInputs>();
        var look = panTilt.GetComponent<CinemachineInputAxisController>();
        var locomotion = GetComponent<EnemyAnimator>();

        bool restoreInputs = inputs != null && inputs.enabled;
        bool restoreLook = look != null && look.enabled;
        player.enabled = false;
        if (inputs != null) inputs.enabled = false;
        if (look != null) look.enabled = false;

        // Barney deja de pensar y de moverse mientras dura el agarre
        enemy.StopMoving();
        enemy.enabled = false;
        if (locomotion != null)
        {
            locomotion.CancelTurn();
            locomotion.enabled = false;
        }

        var previousCulling = anim.cullingMode;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        FacePlayer(player.transform.position);

        // Se ocultan los brazos y lo que lleven en la mano
        var arms = FindFirstObjectByType<PlayerAnimator>();
        var hidden = arms != null ? arms.GetComponentsInChildren<Renderer>() : new Renderer[0];
        foreach (var r in hidden) r.forceRenderingOff = true;

        var view = panTilt.GetComponent<ScreamerCamera>();
        if (view == null) view = panTilt.gameObject.AddComponent<ScreamerCamera>();
        view.Target = povCamera;
        view.Owner = transform;
        view.Player = player.transform;
        view.Shake = shake;

        var lamp = new GameObject("LuzScreamer").AddComponent<Light>();
        lamp.type = LightType.Point;
        lamp.range = 3f;
        lamp.intensity = 1.5f;
        lamp.color = new Color(1f, 0.85f, 0.7f);
        lamp.transform.SetParent(povCamera, false);

        if (screamFeedback != null)
            screamFeedback.PlayFeedbacks();

        // Los triggers de Any State pendientes pueden cortar el clip al frenar.
        anim.ResetTrigger(EnemyAnimator.IdleHash);
        anim.ResetTrigger(EnemyAnimator.WalkHash);
        anim.ResetTrigger(EnemyAnimator.RunHash);
        anim.CrossFadeInFixedTime(ScreamerState, 0.1f, 0, 0f);

        var voice = screamFeedback?.GetFeedbackOfType<MMF_AudioSource>()?.TargetAudioSource;
        float startVolume = voice != null ? voice.volume : 0f;

        // El clip incluye las curvas de Screamer_POV. Esperar al final real del estado.
        float elapsed = 0f;
        while (true)
        {
            elapsed += Time.deltaTime;
            view.Weight = Mathf.SmoothStep(0f, 1f, elapsed / 0.15f);
            yield return null;

            if (anim.IsInTransition(0)) continue;
            var state = anim.GetCurrentAnimatorStateInfo(0);
            if (!state.IsName(ScreamerState) || state.normalizedTime >= 1f) break;

            // El fundido sigue el último 20 % del gesto, incluso si cambia la velocidad.
            if (voice != null && state.normalizedTime >= 0.8f)
                voice.volume = startVolume * Mathf.InverseLerp(1f, 0.8f, state.normalizedTime);
        }

        if (screamFeedback != null)
            screamFeedback.StopFeedbacks();
        if (voice != null)
            voice.volume = startVolume;

        yield return new WaitForSeconds(holdTime);

        // Te suelta: la cámara vuelve a tus ojos mientras sales empujado
        Destroy(lamp.gameObject);
        Vector3 away = player.transform.position - transform.position;
        away.y = 0f;
        away = away.sqrMagnitude > 0.01f ? away.normalized : transform.forward;
        anim.CrossFadeInFixedTime("Base Layer.Barney_Idle", 0.3f, 0);

        const float release = 0.35f;
        for (float t = 0f; t < release; )
        {
            float step = Mathf.Min(Time.deltaTime, release - t);
            t += step;
            view.Weight = 1f - Mathf.SmoothStep(0f, 1f, t / release);
            if (capsule.enabled)
                capsule.Move((away * (pushDistance / release) + Vector3.down * 4f) * step);
            yield return null;
        }

        anim.cullingMode = previousCulling;
        view.Weight = 0f;
        view.Target = null;
        foreach (var r in hidden)
            if (r != null) r.forceRenderingOff = false;

        player.enabled = true;
        if (restoreInputs) inputs.enabled = true;
        if (restoreLook) look.enabled = true;

        // El agarre siempre deja una oportunidad de escapar, incluso con poca vida.
        var stats = PlayerStats.Instance;
        if (stats != null && stats.Health > 1f && damage > 0f)
            stats.TakeDamage(Mathf.Min(damage, stats.Health - 1f), transform.position);

        yield return new WaitForSeconds(escapeTime);

        readyAt = Time.time + cooldown;
        enemy.enabled = true;
        if (locomotion != null)
        {
            locomotion.enabled = true;
            locomotion.Resync();
        }
        if (!enemy.IsDead)
            enemy.StateMachine.ChangeState(enemy.ChaseState);
        grabbing = false;
    }

    // Encara al jugador y, si hay sitio en el NavMesh, se coloca a la distancia que pide la animación
    private void FacePlayer(Vector3 player)
    {
        Vector3 direction = player - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.01f) return;

        direction.Normalize();
        transform.rotation = Quaternion.LookRotation(direction);

        Vector3 spot = player - direction * 1.7f;
        spot.y = transform.position.y;
        var agent = enemy.Agent;
        if (agent != null && agent.isOnNavMesh &&
            NavMesh.SamplePosition(spot, out NavMeshHit hit, 0.8f, NavMesh.AllAreas) &&
            !agent.Raycast(hit.position, out _))
            agent.Warp(hit.position);
    }
}
