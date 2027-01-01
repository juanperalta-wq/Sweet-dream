using UnityEngine;

public class AttackState : IState, IDamageDealer
{
    private StateMachine stateMachine;
    private EnemyController enemyController;

    // No se reinicia al salir del estado: entrar y salir del alcance no evita el golpe.
    private float nextAttackTime;
    private float swingTime;
    private bool swinging;
    private bool hitDone;

    public AttackState(StateMachine stateMachine, EnemyController enemyController)
    {
        this.stateMachine = stateMachine;
        this.enemyController = enemyController;
    }

    public void Enter()
    {

        enemyController.StopMoving();
        swinging = false;
    }

    public void Update()
    {
        // Un golpe ya lanzado se completa aunque el jugador se aleje.
        if (swinging)
        {
            UpdateSwing();
            return;
        }

        // Si el jugador se aleja, volvemos a perseguir
        if (enemyController.DistanceToPlayer() > enemyController.AttackRange)
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }
        FacePlayer();

        // El giro debe terminar y el jugador estar al alcance antes de atacar.
        if (!enemyController.IsFacingPlayer(15f)) return;
        if (!enemyController.CanSeePlayer())
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }

        // Al alcanzarte, primero intenta el agarre con screamer
        if (enemyController.Screamer != null && enemyController.Screamer.TryGrab()) return;

        if (Time.time < nextAttackTime) return;

        swinging = true;
        hitDone = false;
        swingTime = 0f;
        nextAttackTime = Time.time + enemyController.AttackCooldown;
        enemyController.StartAttackAnimation();
    }

    private void UpdateSwing()
    {
        swingTime += Time.deltaTime;

        // Solo corrige la orientación mientras prepara el golpe.
        if (!hitDone)
        {
            FacePlayer();

            if (swingTime >= enemyController.AttackHitTime)
            {
                hitDone = true;
                float reach = enemyController.AttackRange + enemyController.AttackReachMargin;
                if (enemyController.DistanceToPlayer() <= reach &&
                    enemyController.IsFacingPlayer(60f) && enemyController.CanSeePlayer())
                    DealDamage();
            }
        }

        if (swingTime >= enemyController.AttackDuration)
        {
            swinging = false;
            enemyController.EndAttackAnimation();
        }
    }

    private void FacePlayer()
    {
        if (enemyController.PlayerTransform != null)
            enemyController.RotateTowards(enemyController.PlayerTransform.position);
    }

    public void Exit()
    {
        swinging = false;
        enemyController.EndAttackAnimation();
        enemyController.StopMoving();
    }

    private void DealDamage()
    {

        if (PlayerStats.Instance != null)
            PlayerStats.Instance.TakeDamage(enemyController.AttackDamage, enemyController.transform.position);
    }
}