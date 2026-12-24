using UnityEngine;

/// <summary>
/// Barney sospecha: va al último ruido o a la última posición conocida del jugador,
/// mira alrededor y vuelve a patrullar si no encuentra nada. Si la sospecha llega a 1
/// (ve al jugador o lo oye lo suficiente), pasa a persecución.
/// </summary>
public class InvestigateState : IState
{
    private readonly StateMachine stateMachine;
    private readonly EnemyController enemyController;

    private const float InvestigateSpeedMultiplier = 1.25f;
    private const float LookRotationSpeed = 4f;
    private const float LookAngleThreshold = 3f;
    private const float LookInterval = 0.9f;
    private const float StuckInterval = 1.5f;
    private const float StuckMinMovement = 0.1f;
    private const int MaxStuckChecks = 3;

    private static readonly float[] LookAngles = { 0f, 70f, -70f, 130f, -130f };

    private Vector3 target;
    private bool arrived;
    private int lookStepIndex;
    private float lookHoldTimer;
    private Quaternion baseRotation;

    private int lastNoiseCounter;
    private float stuckTimer;
    private Vector3 lastPosition;
    private int stuckChecks;

    public InvestigateState(StateMachine stateMachine, EnemyController enemyController)
    {
        this.stateMachine = stateMachine;
        this.enemyController = enemyController;
    }

    public void Enter()
    {
        enemyController.SetAgentSpeed(enemyController.WalkSpeed * InvestigateSpeedMultiplier);

        target = ResolveTarget();
        enemyController.MoveTo(target);

        arrived = false;
        lookStepIndex = 0;
        lookHoldTimer = 0f;
        lastNoiseCounter = enemyController.LastNoiseCounter;
        lastPosition = enemyController.transform.position;
        stuckTimer = 0f;
        stuckChecks = 0;
    }

    public void Update()
    {
        // Un ruido nuevo mientras investiga actualiza el punto al que ir.
        if (enemyController.LastNoiseCounter != lastNoiseCounter)
        {
            lastNoiseCounter = enemyController.LastNoiseCounter;
            if (enemyController.HasRecentNoise(1.5f))
            {
                target = enemyController.LastNoisePosition;
                enemyController.MoveTo(target);
                arrived = false;
                lookStepIndex = 0;
                lookHoldTimer = 0f;
                lastPosition = enemyController.transform.position;
                stuckTimer = 0f;
                stuckChecks = 0;
            }
        }

        if (enemyController.Suspicion >= 1f)
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }

        if (!arrived)
        {
            if (enemyController.HasReachedDestination())
            {
                arrived = true;
                baseRotation = enemyController.transform.rotation;
                lookStepIndex = 0;
                lookHoldTimer = 0f;
                return;
            }

            if (!enemyController.IsTurning)
                CheckIfStuck();
            return;
        }

        Quaternion desired = baseRotation * Quaternion.Euler(0f, LookAngles[lookStepIndex], 0f);
        enemyController.RequestFacing(desired, LookRotationSpeed);

        if (Quaternion.Angle(enemyController.transform.rotation, desired) < LookAngleThreshold)
        {
            lookHoldTimer += Time.deltaTime;
            if (lookHoldTimer >= LookInterval)
            {
                lookHoldTimer = 0f;
                lookStepIndex++;
                if (lookStepIndex >= LookAngles.Length)
                {
                    enemyController.ResetAlertState();
                    stateMachine.ChangeState(enemyController.RoamState);
                }
            }
        }
        else
        {
            lookHoldTimer = 0f;
        }
    }

    public void Exit()
    {
        enemyController.StopMoving();
    }

    private Vector3 ResolveTarget()
    {
        bool noiseIsRecent = enemyController.HasRecentNoise(8f);
        bool noiseIsNewer = noiseIsRecent && enemyController.LastNoiseTime >= enemyController.LastTimeSeenPlayer;
        if (noiseIsNewer)
            return enemyController.LastNoisePosition;

        if (enemyController.LastTimeSeenPlayer > 0f)
            return enemyController.LastSeenPosition;

        return enemyController.PlayerTransform != null
            ? enemyController.PlayerTransform.position
            : enemyController.transform.position;
    }

    private void CheckIfStuck()
    {
        stuckTimer += Time.deltaTime;
        if (stuckTimer < StuckInterval) return;

        float moved = Vector3.Distance(enemyController.transform.position, lastPosition);
        if (moved < StuckMinMovement)
        {
            enemyController.TryOpenNearbyDoor();
            stuckChecks++;
            if (stuckChecks >= MaxStuckChecks)
            {
                enemyController.ResetAlertState();
                stateMachine.ChangeState(enemyController.RoamState);
                return;
            }
        }
        else
        {
            stuckChecks = 0;
        }

        lastPosition = enemyController.transform.position;
        stuckTimer = 0f;
    }
}
