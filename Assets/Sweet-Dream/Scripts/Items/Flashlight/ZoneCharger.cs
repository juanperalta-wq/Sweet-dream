
using MoreMountains.Feedbacks;
using UnityEngine;

public class ZoneCharger : MonoBehaviour
{
    [SerializeField] private MMF_Player BaseCharger;
    [SerializeField] private Light Light_Charger;

    private bool playerInside;
    private bool isOpen;
    private bool isStoring;

    private bool WantsOpen => playerInside && !isStoring;

    public bool IsMoving => isOpen != WantsOpen || BaseCharger.HasFeedbackStillPlaying();

    public bool CanInteract => isOpen && WantsOpen && !IsMoving;

    public void SetStoring(bool storing) => isStoring = storing;

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            playerInside = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
            playerInside = false;
    }

    private void Update()
    {
        if (WantsOpen == isOpen ||
            BaseCharger.HasFeedbackStillPlaying())
            return;

        isOpen = WantsOpen;

        if (isOpen)
            BaseCharger.PlayFeedbacksTopToBottom();
        else
            BaseCharger.PlayFeedbacksBottomToTop();

        Light_Charger.enabled = playerInside;
    }
}
