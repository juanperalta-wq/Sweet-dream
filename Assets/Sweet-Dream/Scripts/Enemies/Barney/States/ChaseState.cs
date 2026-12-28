using UnityEngine;

public class ChaseState : IState
{
    private StateMachine stateMachine;
    private EnemyController enemyController;

    private const float DestinationUpdateThreshold = 0.5f;

    // Cuántos segundos persiste persiguiendo sin ver al jugador antes de pasar a SearchState
    private float lostSightTimer = 0f;
    private float lostSightDuration = 3f; // segundos de "fe ciega"

    // Anti-stuck para puertas
    private float stuckTimer;
    private Vector3 lastPosition;
    private const float StuckInterval = 1.2f;
    private const float StuckMinMovement = 0.1f;

    private Vector3 lastKnownDestination;
    private float nextPathRetry;
    private int lastNoiseCounter;
    private bool anticipated;

    public ChaseState(StateMachine stateMachine, EnemyController enemyController)
    {
        this.stateMachine = stateMachine;
        this.enemyController = enemyController;
    }

    public void Enter()
    {
        anticipated = false;
        enemyController.SetAgentSpeed(enemyController.RunSpeed);

        Transform player = enemyController.PlayerTransform;
        lastKnownDestination = enemyController.RemembersPlayer()
            ? enemyController.LastSeenPosition
            : (player != null ? player.position : enemyController.transform.position);
        enemyController.MoveTo(lastKnownDestination);
        lastPosition = enemyController.transform.position;
        lostSightTimer = 0f;
        stuckTimer = 0f;
        nextPathRetry = Time.time + StuckInterval;
        lastNoiseCounter = enemyController.LastNoiseCounter;
    }

    public void Update()
    {
        float distance = enemyController.DistanceToPlayer();

        // Entrar en ataque 
        bool visible = enemyController.CanSeePlayer();
        if (distance <= enemyController.AttackRange && visible)
        {
            stateMachine.ChangeState(enemyController.AttackState);
            return;
        }

        if (visible)
        {
            // Ve al jugador, resetear timer y actualizar destino
            lostSightTimer = 0f;

            anticipated = false;
            float moved = Vector3.Distance(
                enemyController.PlayerTransform.position,
                lastKnownDestination);

            if (moved > DestinationUpdateThreshold)
            {
                lastKnownDestination = enemyController.PlayerTransform.position;
                enemyController.MoveTo(lastKnownDestination);
            }

            ResetStuckTimer();
        }
        else
        {
            // No ve al jugador, contar tiempo
            // Durante el giro el cono de vision sigue cambiando. No perder el rastro por esa pausa.
            if (enemyController.IsTurning) return;

            lostSightTimer += Time.deltaTime;

            // Al perderte, se adelanta hacia donde huías.
            if (!anticipated && lostSightTimer >= 0.3f && enemyController.RemembersPlayer())
            {
                anticipated = true;
                lastKnownDestination = enemyController.PredictEscapePoint();
                enemyController.MoveTo(lastKnownDestination);
                ResetStuckTimer();
            }

            // Si oye un ruido más reciente que la última vez que vio al jugador, va hacia allí.
            if (enemyController.LastNoiseCounter != lastNoiseCounter)
            {
                lastNoiseCounter = enemyController.LastNoiseCounter;
                if (enemyController.HasRecentNoise(3f) &&
                    enemyController.LastNoiseTime > enemyController.LastTimeSeenPlayer)
                {
                    lastKnownDestination = enemyController.LastNoisePosition;
                    enemyController.MoveTo(lastKnownDestination);
                    ResetStuckTimer();
                }
            }

            // Seguir yendo a la última posición conocida
            var agent = enemyController.Agent;
            if (!agent.pathPending && Time.time >= nextPathRetry &&
                (!agent.hasPath || agent.pathStatus != UnityEngine.AI.NavMeshPathStatus.PathComplete))
            {
                nextPathRetry = Time.time + StuckInterval;
                enemyController.MoveTo(lastKnownDestination);
            }

            CheckIfStuck();

            // Si lleva demasiado tiempo sin ver, SearchState
            if (lostSightTimer >= lostSightDuration)
            {
                stateMachine.ChangeState(enemyController.SearchState);
            }
        }
    }

    public void Exit()
    {
        enemyController.SearchOrigin = lastKnownDestination;
        enemyController.StopMoving();
    }

    private void CheckIfStuck()
    {
        stuckTimer += Time.deltaTime;

        if (stuckTimer >= StuckInterval)
        {
            float distanceMoved = Vector3.Distance(enemyController.transform.position, lastPosition);

            if (distanceMoved < StuckMinMovement)
            {
                enemyController.TryOpenNearbyDoor();
            }

            lastPosition = enemyController.transform.position;
            stuckTimer = 0f;
        }
    }
    private void ResetStuckTimer()
    {
        stuckTimer = 0f;
        lastPosition = enemyController.transform.position;
    }
}