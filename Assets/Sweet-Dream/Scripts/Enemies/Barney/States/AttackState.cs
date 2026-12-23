using UnityEngine;

public class AttackState : IState, IDamageDealer
{
    private StateMachine stateMachine;
    private EnemyController enemyController;

    private float cooldownTimer;

    public AttackState(StateMachine stateMachine, EnemyController enemyController)
    {
        this.stateMachine = stateMachine;
        this.enemyController = enemyController;
    }

    public void Enter()
    {
        Debug.Log("Entrando en estado de ataque");

        enemyController.StopMoving();

        // Empezar con cooldown completo: el primer ataque requiere que el enemigo "se prepare" antes de golpear
        cooldownTimer = enemyController.AttackCooldown;
    }

    public void Update()
    {
        float distanceToPlayer = enemyController.DistanceToPlayer();

        // Si el jugador se aleja, volvemos a perseguir
        if (distanceToPlayer > enemyController.AttackRange)
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }
        if (enemyController.PlayerTransform != null)
            enemyController.RotateTowards(enemyController.PlayerTransform.position);

        // El giro debe terminar y el jugador estar al alcance antes de atacar.
        if (!enemyController.IsFacingPlayer(15f)) return;
        if (!enemyController.CanSeePlayer())
        {
            stateMachine.ChangeState(enemyController.ChaseState);
            return;
        }

        cooldownTimer -= Time.deltaTime;

        if (cooldownTimer <= 0f)
        {
            DealDamage();
            cooldownTimer = enemyController.AttackCooldown;
        }
    }

    public void Exit()
    {
        enemyController.StopMoving();
    }

    private void DealDamage()
    {
        Debug.Log("Barney ataco al jugador por " + enemyController.AttackDamage + " de dano");

        if (PlayerStats.Instance != null)
            PlayerStats.Instance.TakeDamage(enemyController.AttackDamage, enemyController.transform.position);
    }
}