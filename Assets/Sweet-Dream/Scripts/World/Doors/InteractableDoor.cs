using MoreMountains.Feedbacks;
using Sirenix.OdinInspector;
using UnityEngine;

public class InteractableDoor : MonoBehaviour, IInteractable
{
    [TabGroup("Feedbacks"), Required]
    [SerializeField] private MMF_Player doorFeedback;

    [TabGroup("Feedbacks")]
    [SerializeField] private MMF_Player soundOpen;

    [TabGroup("Feedbacks")]
    [SerializeField] private MMF_Player soundClose;

    [TabGroup("Referencias")]
    [SerializeField] private DoorNavMesh doorNavMesh;

    [TabGroup("Configuracion"), MinValue(0)]
    [SerializeField] private float cooldown = 1f;

    [TabGroup("Debug"), ReadOnly]
    [SerializeField] private float cooldownTimer;

    [TabGroup("Debug"), ReadOnly]
    [SerializeField] private bool abierta;

    private void Update()
    {
        CoolDown();
    }

    #region Cooldown

    private void CoolDown()
    {
        if (cooldownTimer > 0)
        {
            cooldownTimer -= Time.deltaTime;
        }
    }

    #endregion

    #region Interaccion

    public void Interact()
    {
        if (doorFeedback == null) return;

        if (cooldownTimer > 0 || doorFeedback.IsPlaying)
            return;

        doorFeedback.PlayFeedbacks();

        if (!abierta)
        {
            soundOpen?.PlayFeedbacks();
            doorNavMesh?.OpenDoor();
        }
        else
        {
            soundClose?.PlayFeedbacks();
            doorNavMesh?.CloseDoor();
        }

        abierta = !abierta;
        cooldownTimer = cooldown;
    }

    #endregion
}