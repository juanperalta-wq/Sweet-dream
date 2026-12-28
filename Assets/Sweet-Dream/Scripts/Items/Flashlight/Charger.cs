using System.Collections;
using UnityEngine;

public class Charger : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform pointCharger;
    [SerializeField] private float chargeTime = 3f;
    [SerializeField] private float rechargeAmount = 100f;
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private PlayerInputs playerInputs;

    [Header("Indicador de carga (opcional)")]
    [SerializeField] private Light chargeLight;
    [SerializeField] private float pulseSpeed = 8f;

    private bool isCharging;
    private bool cancelRequested;

public void Interact()
    {
        if (isCharging) return;

        if (InventoryManager.Instance.GetSelectedItem() is not ItemPickUp item ||
            !item.TryGetComponent(out FlashlightSystem flashlight)) return;

        // Con la bateria llena no hay nada que cargar
        if (flashlight.Battery >= flashlight.MaxBattery) return;

        Transform equipPoint = InventoryManager.Instance.equipPoint;
        if (equipPoint == null) return;

        StartCoroutine(ChargeRoutine(flashlight, item, equipPoint));
    }

    // Lleva la linterna al cargador, la recarga y la devuelve al equipPoint
private IEnumerator ChargeRoutine(FlashlightSystem flashlight, ItemPickUp item, Transform equipPoint)
    {
        isCharging = true;
        cancelRequested = false;

        // Apagada mientras carga: no gasta bateria ni afecta a los enemigos
        bool wasOn = flashlight.IsOn;
        flashlight.SetPower(false);

        playerInputs.enabled = false;
        item.transform.SetParent(null);

        yield return MoveToTarget(item.transform, pointCharger);

        // Solo queda activa la accion de interactuar, para poder cancelar
        var interact = playerInputs.Actions.Player.Interact;
        interact.performed += CancelCharge;
        interact.Enable();

        yield return FillBattery(flashlight);

        interact.performed -= CancelCharge;
        interact.Disable();

        yield return MoveToTarget(item.transform, equipPoint);

        item.OnEquip(equipPoint);
        flashlight.SetPower(wasOn);
        playerInputs.enabled = true;
        isCharging = false;
    }

    // La bateria sube poco a poco; al cancelar se conserva lo cargado
    private IEnumerator FillBattery(FlashlightSystem flashlight)
    {
        float rate = rechargeAmount / Mathf.Max(0.05f, chargeTime);
        float baseIntensity = chargeLight != null ? chargeLight.intensity : 0f;

        while (!cancelRequested && flashlight.Battery < flashlight.MaxBattery)
        {
            flashlight.Recharge(rate * Time.deltaTime);

            if (chargeLight != null)
                chargeLight.intensity = baseIntensity * Mathf.Lerp(0.3f, 1.5f, Mathf.PingPong(Time.time * pulseSpeed, 1f));

            yield return null;
        }

        if (chargeLight != null)
            chargeLight.intensity = baseIntensity;
    }

    private void CancelCharge(UnityEngine.InputSystem.InputAction.CallbackContext context)
    {
        cancelRequested = true;
    }

    private IEnumerator MoveToTarget(Transform obj, Transform target)
    {
        while (obj.position != target.position || Quaternion.Angle(obj.rotation, target.rotation) > 0.1f)
        {
            obj.position = Vector3.MoveTowards(obj.position, target.position, moveSpeed * Time.deltaTime);
            obj.rotation = Quaternion.RotateTowards(obj.rotation, target.rotation, moveSpeed * 180f * Time.deltaTime);
            yield return null;
        }
    }
}