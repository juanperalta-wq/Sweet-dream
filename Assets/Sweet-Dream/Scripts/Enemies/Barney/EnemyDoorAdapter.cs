using UnityEngine;

[RequireComponent(typeof(InteractableDoor))]
public class EnemyDoorAdapter : MonoBehaviour, IDoor
{
    private InteractableDoor interactable;

    public bool IsOpen => interactable != null && interactable.IsOpen;
    public bool IsPassable => interactable != null && interactable.IsPassable;

    private void Awake()
    {
        interactable = GetComponent<InteractableDoor>();
    }

    public void Open(Transform opener)
    {
        if (interactable != null)
            interactable.OpenDoor(opener != null ? opener.gameObject : null);
    }

    private void OnTriggerEnter(Collider other)
    {
        var enemy = other.GetComponentInParent<EnemyController>();
        if (enemy != null)
            enemy.NearbyDoor = this;
    }

    private void OnTriggerExit(Collider other)
    {
        var enemy = other.GetComponentInParent<EnemyController>();
        if (enemy != null && enemy.NearbyDoor == (IDoor)this)
            enemy.NearbyDoor = null;
    }
}
