using MoreMountains.Feedbacks;
using UnityEngine;

public class ZoneCharger : MonoBehaviour
{
    [SerializeField] private MMF_Player BaseCharger;
    [SerializeField] private Light Light_Charger;

    private bool playerInside;
    private bool isOpen;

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
        if (playerInside == isOpen ||
            BaseCharger.HasFeedbackStillPlaying())
            return;

        isOpen = playerInside;

        if (isOpen)
            BaseCharger.PlayFeedbacksTopToBottom();
        else
            BaseCharger.PlayFeedbacksBottomToTop();

        Light_Charger.enabled = isOpen;
    }
}