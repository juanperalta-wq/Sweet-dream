using UnityEngine;

public class EnemyAnimator : EnemyLocomotionAnimator
{
    [SerializeField] private EnemyController controller;
    // Curva de rotación extraída de los clips de giro.
    [SerializeField, HideInInspector] private float turnYaw;

    protected override Transform ActorRoot => controller != null ? controller.transform : null;
    protected override bool ActorActive => controller != null && controller.isActiveAndEnabled && !controller.IsDead;
    protected override float ActorSpeed => controller.CurrentSpeed;
    protected override float RunThreshold => controller.RunSpeed * 0.5f;
    protected override float TurnYaw { get => turnYaw; set => turnYaw = value; }

    protected override void Awake()
    {
        if (controller == null)
            controller = GetComponentInParent<EnemyController>();

        base.Awake();
    }
}
