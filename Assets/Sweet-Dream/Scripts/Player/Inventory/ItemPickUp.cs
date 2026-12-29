using UnityEngine;

public class ItemPickUp : MonoBehaviour, IInteractable
{
    [SerializeField] public ItemData itemData;
    [SerializeField] private Transform equipPointOverride;
    [SerializeField] private Vector3 equipPosition;
    [SerializeField] private Vector3 equipRotation;
    private Vector3 originalScale;
    [SerializeField] private Rigidbody rb;
    [SerializeField] private Collider coll;
    private bool isEquipped = false;
    private Renderer[] renderers;
    private MaterialPropertyBlock noGlow;
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private ObjectDescription objectDescription;

    private void Awake()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (coll == null) coll = GetComponent<Collider>();
        originalScale = transform.localScale;
        objectDescription = GetComponent<ObjectDescription>();
        renderers = GetComponentsInChildren<Renderer>(true);
    }

    public void Interact()
    {
        // Evita agregar otra vez el item que ya tienes en la mano
        if (isEquipped || itemData == null) return;

        if (InventoryManager.Instance == null) return;

        if (itemData.Type == ItemType.Equipment || itemData.Type == ItemType.EasterEgg)
            InventoryManager.Instance.AddItem(this);
    }

    public void OnEquip(Transform equipPoint)
    {
        Transform mount = equipPointOverride != null ? equipPointOverride : equipPoint;
        if (mount == null) return;

        isEquipped = true;
        if (rb != null)
        {
            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.isKinematic = true;
            }
        }
        if (coll != null)
        {
            coll.isTrigger = true;
            coll.enabled = false;
        }
        SetProximityGlow(false);
        transform.SetParent(mount);
        ApplyEquipPose();
        transform.localScale = originalScale;
        gameObject.SetActive(true);

        if (objectDescription != null) objectDescription.Agarrar();
    }

    // Pose en el mundo que tendrá el objeto al volver a la mano
    public (Vector3 position, Quaternion rotation) GetEquipPose(Transform equipPoint)
    {
        Transform mount = equipPointOverride != null ? equipPointOverride : equipPoint;
        return (mount.TransformPoint(equipPosition), mount.rotation * Quaternion.Euler(equipRotation));
    }

    
public void ApplyEquipPose()
    {
        if (!isEquipped) return;

        transform.SetLocalPositionAndRotation(equipPosition, Quaternion.Euler(equipRotation));
    }

    public void OnUnequip()
    {
        isEquipped = false;
        transform.SetParent(null);
        gameObject.SetActive(false);

        if (objectDescription != null) objectDescription.Soltar();
    }

    public void OnDrop(Vector3 dropPosition)
    {
        isEquipped = false;
        if (rb != null) rb.isKinematic = false;
        if (coll != null)
        {
            coll.isTrigger = false;
            coll.enabled = true;
        }
        SetProximityGlow(true);
        transform.SetParent(null);
        transform.position = dropPosition;
        transform.localScale = originalScale;
        gameObject.SetActive(true);

        if (objectDescription != null) objectDescription.Soltar();
    }

    // El shader Item_Interactable_Proximity brilla al acercarte. En la mano no debe brillar.
    private void SetProximityGlow(bool on)
    {
        if (renderers == null) return;

        if (!on && noGlow == null)
        {
            noGlow = new MaterialPropertyBlock();
            noGlow.SetFloat(IntensityId, 0f);
        }

        foreach (Renderer r in renderers)
            r.SetPropertyBlock(on ? null : noGlow);
    }

    public ItemData ItemData => itemData;
    public bool IsEquipped => isEquipped;
}