using System.Collections;
using Unity.Cinemachine;
using Unity.VisualScripting;
using UnityEngine;

public class Charger : MonoBehaviour, IInteractable
{
    [SerializeField] private Transform pointCharger;
    [SerializeField] private float chargeTime = 3f;
    [SerializeField] private float rechargeAmount = 100f;
    [SerializeField] private PlayerInputs playerInputs;

    [Header("Indicador de carga (opcional)")]
    [SerializeField] private Light chargeLight;
    [SerializeField] private float pulseSpeed = 8f;
    [SerializeField] private ZoneCharger ZoneCharger;
    private bool isCharging;
    private bool cancelRequested;

    [Header("Contacto de la mano (fracción del clip)")]
    [SerializeField, Range(0.1f, 0.9f)] private float releasePhase = 20f / 49f;
    [SerializeField, Range(0.1f, 0.9f)] private float grabPhase = 21f / 44f;

    [Header("Inclinación de cámara")]
    [SerializeField] private float leanTime = 0.45f;
    [Tooltip("Posición de la linterna respecto a la cámara cuando la mano llega al frente")]
    [SerializeField] private Vector3 handPoint = new Vector3(0.031f, -0.198f, 0.665f);
    [SerializeField] private float leanRoll = 4f;
    [SerializeField] private float zoomIn = 0f;
    [Tooltip("Fuerza de los golpes y balanceos de cámara. 0 los desactiva")]
    [SerializeField, Range(0f, 2f)] private float cameraEffects = 1f;
    private ChargerCameraFx fx;

    private ZoneCharger mouth;
    private PlayerAnimator arms;
    private ItemPickUp heldItem;
    private Transform grip;
    private bool placing;
    private bool transferred;
    private Pose restPose;
    private Vector3 correction;
    private Quaternion twist;

    private void Awake() => mouth = transform.parent.GetComponentInChildren<ZoneCharger>();


    public void Interact()
    {
        if (isCharging) return;

        // Validar que la boca esté completamente abierta.
        if (mouth == null || !mouth.CanInteract) return;

        var inventory = InventoryManager.Instance;

        if (inventory.GetSelectedItem() is not ItemPickUp item ||
            inventory.EquippedItem != item ||
            !item.TryGetComponent(out FlashlightSystem flashlight) ||
            flashlight.Battery >= flashlight.MaxBattery)
            return;

        arms = inventory.EquipmentAnimator;

        if (arms == null ||
            !arms.CanPlayCharger(true) ||
            !arms.CanPlayCharger(false))
            return;

        Transform equipPoint = inventory.equipPoint;

        if (equipPoint == null || pointCharger == null)
            return;

        StartCoroutine(ChargeRoutine(flashlight, item, equipPoint));
    }


    private IEnumerator ChargeRoutine(FlashlightSystem flashlight, ItemPickUp item, Transform equipPoint)
    {
        isCharging = true;
        cancelRequested = false;

        // Apagada mientras carga: no gasta bateria ni afecta a los enemigos
        bool wasOn = flashlight.IsOn;
        flashlight.SetPower(false);
        playerInputs.enabled = false;

        grip = equipPoint;
        Quaternion startRotation = Quaternion.identity;
        var body = FindFirstObjectByType<FirstPersonController>();
        CharacterController capsule = null;
        Vector3 startPosition = Vector3.zero;
        if (body != null)
        {
            capsule = body.GetComponent<CharacterController>();
            body.enabled = false;
            capsule.enabled = false;
            startPosition = body.transform.position;
            yield return null; // los ojos vuelven a su altura y la camara los sigue
        }


        var panTilt = FindFirstObjectByType<CinemachinePanTilt>();
        CinemachineCamera vcam = null;
        CinemachineInputAxisController look = null;
        float pan = 0f, tilt = 0f, roll = 0f, fov = 0f;

        if (panTilt != null)
        {
            vcam = panTilt.GetComponent<CinemachineCamera>();
            look = panTilt.GetComponent<CinemachineInputAxisController>();
            if (look != null) look.enabled = false;

            fx = panTilt.GetComponent<ChargerCameraFx>();
            if (fx == null) fx = panTilt.gameObject.AddComponent<ChargerCameraFx>();
            fx.Intensity = cameraEffects;

            pan = panTilt.PanAxis.Value;
            tilt = panTilt.TiltAxis.Value;
            roll = vcam.Lens.Dutch;
            fov = vcam.Lens.FieldOfView;

            Transform view = Camera.main.transform;
            Transform eyes = vcam.Target.TrackingTarget;
            Vector3 eyePosition = eyes != null ? eyes.position : view.position;

            // Se mira de frente al cargador (desde el lado de su zona)
            Vector3 front = pointCharger.position - (mouth != null ? mouth.GetComponent<Collider>().bounds.center : view.position);
            float yaw = Mathf.Atan2(front.x, front.z) * Mathf.Rad2Deg;

            // Inclinacion con la que la mano queda justo a la altura de la boca
            float height = pointCharger.position.y - eyePosition.y;
            Vector3 reach = handPoint;
            float low = -60f, high = 60f;
            for (int i = 0; i < 20; i++)
            {
                float mid = (low + high) * 0.5f;
                if ((Quaternion.Euler(mid, yaw, roll + leanRoll) * reach).y > height) low = mid;
                else high = mid;
            }
            float pitch = (low + high) * 0.5f;

            // El jugador se coloca donde la mano llega exactamente al cargador
            Vector3 desiredEyes = pointCharger.position - Quaternion.Euler(pitch, yaw, roll + leanRoll) * reach;
            if (body != null)
            {
                startRotation = body.transform.rotation;
                Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
                Vector3 offset = Quaternion.Inverse(startRotation) * (eyePosition - startPosition);
                Vector3 destination = desiredEyes - facing * offset;
                destination.y = startPosition.y;
                StartCoroutine(MoveBody(body.transform, destination, facing));
            }

            Vector3 now = view.forward;
            float yawDelta = Mathf.DeltaAngle(Mathf.Atan2(now.x, now.z) * Mathf.Rad2Deg, yaw);
            float pitchDelta = pitch + Mathf.Asin(now.y) * Mathf.Rad2Deg;

            yield return Lean(panTilt, vcam, pan + yawDelta, tilt + pitchDelta, roll + leanRoll, fov - zoomIn);
        }

        yield return WaitForMouth();
        heldItem = item;
        yield return Reach(true);
        if (mouth != null) mouth.SetStoring(true);
        // La boca tarda 0.4 s en cerrarse: el respingo llega con el mordisco
        if (fx != null) fx.Kick(new Vector3(1.6f, 0f, -1f), new Vector3(0f, -0.008f, -0.02f), 0.4f);

        while (arms.ChargerProgress < 1f) yield return null;

        // Solo queda activa la accion de interactuar, para poder cancelar
        var interact = playerInputs.Actions.Player.Interact;
        interact.performed += CancelCharge;
        interact.Enable();

        if (fx != null) fx.Breathing = true;
        yield return FillBattery(flashlight);
        if (fx != null) fx.Breathing = false;

        interact.performed -= CancelCharge;
        interact.Disable();

        // Primero termina de cerrarse y luego se abre para devolver la linterna
        yield return WaitForMouth();
        if (mouth != null) mouth.SetStoring(false);
        if (fx != null) fx.Kick(new Vector3(-1f, 0f, 0.6f), new Vector3(0f, 0f, -0.012f), 0.15f);
        yield return WaitForMouth();

        yield return Reach(false);
        while (arms.ChargerProgress < 1f) yield return null;
        arms.EndCharger();
        heldItem = null;

        if (body != null)
            StartCoroutine(MoveBody(body.transform, startPosition, startRotation));
        if (panTilt != null)
            yield return Lean(panTilt, vcam, pan, tilt, roll, fov);
        else yield return new WaitForSeconds(leanTime);

        if (body != null)
        {
            body.transform.SetPositionAndRotation(startPosition, startRotation);
            capsule.enabled = true;
            body.enabled = true;
        }
        if (look != null) look.enabled = true;
        flashlight.SetPower(wasOn);
        playerInputs.enabled = true;
        isCharging = false;
    }

    private IEnumerator Reach(bool place)
    {
        placing = place;
        transferred = false;
        restPose = new Pose(arms.transform.localPosition, arms.transform.localRotation);
        arms.PlayCharger(place);
        while (!transferred) yield return null;
    }

    // El ParentConstraint de Socket_Object ya ha seguido a hand.R en este fotograma.
    private void LateUpdate()
    {
        if (heldItem == null || arms == null) return;
        var root = arms.transform;
        root.SetLocalPositionAndRotation(restPose.position, restPose.rotation);
        float phase = arms.ChargerProgress;
        float contact = placing ? releasePhase : grabPhase;

        // La cámara acompaña al brazo: avanza con la mano y vuelve al retirarse
        if (fx != null)
            fx.Lean = !transferred ? Vector3.forward * (0.05f * Mathf.SmoothStep(0f, 1f, phase / contact)) : Vector3.zero;
        float weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(contact - 0.21f, contact, phase));
        if (weight <= 0f) return;

        var hand = heldItem.GetEquipPose(grip);
        if (!transferred)
        {
            if (placing)
            {
                // Nivela el eje largo (X) con el cargador, girando lo menos posible
                Vector3 axis = hand.rotation * Vector3.right;
                Vector3 level = pointCharger.right;
                if (Vector3.Dot(axis, level) < 0f) level = -level;
                twist = Quaternion.FromToRotation(axis, level);
            }
            else twist = heldItem.transform.rotation * Quaternion.Inverse(hand.rotation);
            correction = pointCharger.position - hand.position;
        }
        else
        {
            weight = 1f - Mathf.SmoothStep(0f, 1f, (phase - contact) / 0.21f);
        }

        Quaternion turn = Quaternion.Slerp(Quaternion.identity, twist, weight);
        Vector3 pivot = hand.position;
        root.SetPositionAndRotation(pivot + correction * weight + turn * (root.position - pivot), turn * root.rotation);

        if (transferred || phase < contact) return;
        transferred = true;
        if (placing) heldItem.transform.SetParent(pointCharger, true);
        else heldItem.OnEquip(grip);

        if (fx == null) return;
        fx.Lean = Vector3.zero;
        // Golpe hacia delante al encajarla; tirón hacia atrás al sacarla
        if (placing) fx.Kick(new Vector3(2.2f, 0f, 0.8f), new Vector3(0f, -0.01f, 0.02f));
        else fx.Kick(new Vector3(-1.8f, 0f, -0.8f), new Vector3(0f, 0.005f, -0.035f));
    }

    private IEnumerator MoveBody(Transform body, Vector3 target, Quaternion facing)
    {
        Quaternion initial = body.rotation;
        Vector3 from = body.position;

        for (float t = 0f; t < leanTime; )
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / leanTime);
            body.SetPositionAndRotation(Vector3.Lerp(from, target, k), Quaternion.Slerp(initial, facing, k));
            yield return null;
        }
    }

    private IEnumerator Lean(CinemachinePanTilt panTilt, CinemachineCamera vcam, float pan, float tilt, float roll, float fov)
    {
        float fromPan = panTilt.PanAxis.Value, fromTilt = panTilt.TiltAxis.Value;
        float fromRoll = vcam.Lens.Dutch, fromFov = vcam.Lens.FieldOfView;

        for (float t = 0f; t < leanTime; )
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / leanTime);
            panTilt.PanAxis.Value = panTilt.PanAxis.ClampValue(Mathf.LerpAngle(fromPan, pan, k));
            panTilt.TiltAxis.Value = panTilt.TiltAxis.ClampValue(Mathf.Lerp(fromTilt, tilt, k));
            vcam.Lens.Dutch = Mathf.Lerp(fromRoll, roll, k);
            vcam.Lens.FieldOfView = Mathf.Lerp(fromFov, fov, k);
            yield return null;
        }
    }

    private IEnumerator WaitForMouth()
    {
        while (mouth != null && mouth.IsMoving)
            yield return null;
    }

    // La bateria sube poco a poco; al cancelar se conserva lo cargado
private IEnumerator FillBattery(FlashlightSystem flashlight)
    {
        // Dura siempre chargeTime, tenga la bateria que tenga
        float duration = Mathf.Max(0.05f, chargeTime);
        float start = flashlight.Battery;
        float target = Mathf.Min(flashlight.MaxBattery, start + rechargeAmount);
        float elapsed = 0f;
        float baseIntensity = chargeLight != null ? chargeLight.intensity : 0f;

        while (!cancelRequested && elapsed < duration)
        {
            elapsed += Time.deltaTime;
            flashlight.Battery = Mathf.Lerp(start, target, elapsed / duration);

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


}