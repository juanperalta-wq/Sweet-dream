using UnityEngine;

public abstract class EnemyLocomotionAnimator : MonoBehaviour
{
    protected abstract Transform ActorRoot { get; }
    protected abstract bool ActorActive { get; }
    protected abstract float ActorSpeed { get; }
    protected abstract float RunThreshold { get; }
    protected abstract float TurnYaw { get; set; }

    private Animator anim;
    private string currentAnim;
    private int turnState;
    private float requestedAngle;
    private float clipAngle;
    private float turnProgress;
    private Quaternion initialRotation;
    private AnimatorCullingMode previousCullingMode;
    private bool supportsTurns;
    private bool enteredTurn;
    private float turnRequestedAt;

    public static readonly int IdleHash = Animator.StringToHash("Idle");
    public static readonly int WalkHash = Animator.StringToHash("Walk");
    public static readonly int RunHash = Animator.StringToHash("Run");

    private static readonly int Right90State = Animator.StringToHash("Base Layer.Giro_Der_90");
    private static readonly int Right180State = Animator.StringToHash("Base Layer.Giro_Der_180");
    private static readonly int Left90State = Animator.StringToHash("Base Layer.Giro_Izq_90");
    private static readonly int Left180State = Animator.StringToHash("Base Layer.Giro_Izq_180");

    private static readonly int Right90Trigger = Animator.StringToHash("TurnRight90");
    private static readonly int Right180Trigger = Animator.StringToHash("TurnRight180");
    private static readonly int Left90Trigger = Animator.StringToHash("TurnLeft90");
    private static readonly int Left180Trigger = Animator.StringToHash("TurnLeft180");

    public bool SupportsTurns => supportsTurns && anim != null && anim.isInitialized;
    public bool IsTurning { get; private set; }
    public bool IsAttacking { get; private set; }

    private static readonly int AttackTrigger = Animator.StringToHash("Attack");

    protected virtual void Awake()
    {
        anim = GetComponentInChildren<Animator>();
    }

    protected virtual void Start()
    {
        supportsTurns = anim != null &&
            anim.HasState(0, Right90State) && anim.HasState(0, Right180State) &&
            anim.HasState(0, Left90State) && anim.HasState(0, Left180State);
    }

    protected virtual void Update()
    {
        Animations();
    }

    public void Animations()
    {
        if (!ActorActive || anim == null || !anim.isInitialized || IsTurning || IsAttacking)
            return;

        if (ActorSpeed < 0.1f)
            SetAnimation("Idle", IdleHash);
        else if (ActorSpeed >= RunThreshold)
            SetAnimation("Run", RunHash);
        else
            SetAnimation("Walk", WalkHash);
    }

    public bool TryStartTurn(float angle)
    {
        if (!SupportsTurns || IsTurning || !ActorActive || ActorRoot == null)
            return false;

        var current = anim.GetCurrentAnimatorStateInfo(0);
        if (IsTurnState(current.fullPathHash))
            return false;

        bool right = angle >= 0f;
        bool large = Mathf.Abs(angle) >= 135f;
        turnState = right
            ? (large ? Right180State : Right90State)
            : (large ? Left180State : Left90State);

        int trigger = right
            ? (large ? Right180Trigger : Right90Trigger)
            : (large ? Left180Trigger : Left90Trigger);

        ResetLocomotionTriggers();
        ResetTurnTriggers();

        initialRotation = ActorRoot.rotation;
        requestedAngle = angle;
        clipAngle = large ? 180f : 90f;
        TurnYaw = 0f;
        turnProgress = 0f;
        enteredTurn = false;
        turnRequestedAt = Time.time;
        currentAnim = null;
        previousCullingMode = anim.cullingMode;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        IsTurning = true;
        anim.SetTrigger(trigger);
        return true;
    }

    protected virtual void LateUpdate()
    {
        if (!IsTurning) return;

        if (!ActorActive || ActorRoot == null || anim == null || !anim.isActiveAndEnabled)
        {
            CancelTurn();
            return;
        }

        var state = anim.GetCurrentAnimatorStateInfo(0);
        bool active = state.fullPathHash == turnState;
        bool entering = anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).fullPathHash == turnState;
        if (!active && !entering)
        {
            if (enteredTurn || Time.time - turnRequestedAt > 0.5f)
                CancelTurn();

            return;
        }

        enteredTurn = true;

        turnProgress = Mathf.Max(turnProgress, Mathf.Clamp01(Mathf.Abs(TurnYaw) / clipAngle));
        ActorRoot.rotation = initialRotation * Quaternion.AngleAxis(requestedAngle * turnProgress, Vector3.up);

        if (!active || anim.IsInTransition(0) || state.normalizedTime < 1f)
            return;

        ActorRoot.rotation = initialRotation * Quaternion.AngleAxis(requestedAngle, Vector3.up);
        CancelTurn();
        SetAnimation("Idle", IdleHash);
    }

    public void StartAttack()
    {
        if (anim == null || !anim.isInitialized) return;

        CancelTurn();
        ResetLocomotionTriggers();
        IsAttacking = true;
        currentAnim = null;
        anim.SetTrigger(AttackTrigger);
    }

    public void EndAttack()
    {
        if (!IsAttacking) return;

        IsAttacking = false;
        currentAnim = null;
        if (anim != null && anim.isInitialized)
            anim.ResetTrigger(AttackTrigger);
    }

    public void CancelTurn()
    {
        if (!IsTurning) return;

        IsTurning = false;
        currentAnim = null;
        if (anim != null)
        {
            anim.cullingMode = previousCullingMode;
            if (anim.isInitialized)
                ResetTurnTriggers();
        }
    }

    protected virtual void OnDisable()
    {
        CancelTurn();
    }

    // Tras una animación externa, vuelve a lanzar el trigger de locomoción que toque
    public void Resync() => currentAnim = null;

    public void SetAnimation(string state, int hash)
    {
        if (currentAnim == state || anim == null || IsTurning || IsAttacking) return;

        currentAnim = state;
        ResetLocomotionTriggers();
        anim.SetTrigger(hash);
    }

    private static bool IsTurnState(int state)
    {
        return state == Right90State || state == Right180State ||
            state == Left90State || state == Left180State;
    }

    private void ResetTurnTriggers()
    {
        anim.ResetTrigger(Right90Trigger);
        anim.ResetTrigger(Right180Trigger);
        anim.ResetTrigger(Left90Trigger);
        anim.ResetTrigger(Left180Trigger);
    }

    private void ResetLocomotionTriggers()
    {
        anim.ResetTrigger(IdleHash);
        anim.ResetTrigger(WalkHash);
        anim.ResetTrigger(RunHash);
    }
}
