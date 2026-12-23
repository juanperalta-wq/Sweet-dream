using MoreMountains.Feedbacks;
using Sirenix.OdinInspector;
using UnityEngine;

public class InteractableDoor : MonoBehaviour, IInteractable
{
    [TabGroup("Feedbacks"), Required]
    [SerializeField] private MMF_Player doorFeedback;

    [TabGroup("Feedbacks"), Required]
    [SerializeField] private MMF_Player soundFeedback;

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

    public bool IsOpen => abierta;
    public bool IsPassable => abierta && doorFeedback != null && !doorFeedback.IsPlaying;

    public void OpenDoor()
    {
        if (!abierta)
            Interact();
    }

    public void Interact()
    {
        if (doorFeedback == null || soundFeedback == null)
            return;

        if (cooldownTimer > 0 ||
            doorFeedback.IsPlaying ||
            soundFeedback.IsPlaying)
            return;

        doorFeedback.PlayFeedbacks();
        soundFeedback.PlayFeedbacks();

        if (!abierta)
        {
            doorNavMesh?.OpenDoor();
        }
        else
        {
            doorNavMesh?.CloseDoor();
        }

        abierta = !abierta;
        cooldownTimer = cooldown;
    }

    #endregion
}
