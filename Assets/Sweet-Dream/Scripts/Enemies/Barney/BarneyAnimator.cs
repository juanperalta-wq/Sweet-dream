using UnityEngine;

// Compatibilidad con los prototipos que todavía utilizan BarneyController.
public class BarneyAnimator : EnemyLocomotionAnimator
{
    [SerializeField] private BarneyController controller;
    [SerializeField, HideInInspector] private float turnYaw;

    protected override Transform ActorRoot => controller != null ? controller.transform : null;
    protected override bool ActorActive => controller != null && controller.isActiveAndEnabled;
    protected override float ActorSpeed => controller.CurrentSpeed;
    protected override float RunThreshold => controller.RunSpeed * 0.5f;
    protected override float TurnYaw { get => turnYaw; set => turnYaw = value; }

    protected override void Awake()
    {
        if (controller == null)
            controller = GetComponentInParent<BarneyController>();

        base.Awake();
    }
}
