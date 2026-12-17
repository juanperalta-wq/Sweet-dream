using MoreMountains.Feedbacks;
using Sirenix.OdinInspector;
using System;
using System.Collections;
using UnityEngine;

public class CameraSystem : MonoBehaviour
{
    // El HUD escucha este evento para mostrar el flash
    public static event Action OnPhotoTaken;

    [TabGroup("Referencias"), Required]
    [SerializeField] private Camera playerCamera;

    [TabGroup("Referencias")]
    [Tooltip("Opcional: objeto que se muestra 0.1 s al tomar la foto")]
    [SerializeField] private GameObject flashEffect;

    [TabGroup("Referencias")]
    [Tooltip("Opcional: sonido del obturador u otros efectos de Feel")]
    [SerializeField] private MMF_Player photoFeedback;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [PropertyRange(1f, 30f)]
    [SerializeField] private float photoDistance = 15f;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [Tooltip("Margen de punteria: la foto cuenta si el enemigo esta cerca del centro")]
    [SerializeField] private float photoRadius = 0.4f;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [SerializeField] private float cooldown = 1.5f;

    [TabGroup("Configuracion"), LabelWidth(120)]
    [SerializeField] private LayerMask enemyLayer;

    // Paredes que bloquean la foto. Si se deja vacio usa las capas Walls y Door
    [TabGroup("Configuracion"), LabelWidth(120)]
    [SerializeField] private LayerMask obstacleLayer;

    [SerializeField] private Camera previewCamera;
    private ItemPickUp pickUp;
    private float nextPhotoTime;

    public float CooldownRemaining => Mathf.Max(0f, nextPhotoTime - Time.time);

    private void Awake()
    {
        pickUp = GetComponent<ItemPickUp>();
        if (previewCamera == null)
        {
            foreach (var camera in GetComponentsInChildren<Camera>(true))
            {
                if (camera != playerCamera && camera.targetTexture != null)
                {
                    previewCamera = camera;
                    break;
                }
            }
        }

        UpdatePreview();
        if (obstacleLayer.value == 0) obstacleLayer = LayerMask.GetMask("Walls", "Door");
    }

    private void OnEnable()
    {
        PlayerInputs.OnTakePhoto += TakePhoto;
        UpdatePreview();
    }

    private void OnDisable()
    {
        PlayerInputs.OnTakePhoto -= TakePhoto;
        if (previewCamera != null) previewCamera.enabled = false;

        if (flashEffect != null)
            flashEffect.SetActive(false);
    }

    private void LateUpdate() => UpdatePreview();

    private void UpdatePreview()
    {
        if (previewCamera == null || pickUp == null) return;

        if (previewCamera.enabled != pickUp.IsEquipped)
            previewCamera.enabled = pickUp.IsEquipped;
    }

    #region TakePhoto
    public void TakePhoto()
    {
        // Solo funciona en la mano, no tirada en el suelo
        if (pickUp != null && !pickUp.IsEquipped) return;
        if (playerCamera == null || Time.time < nextPhotoTime) return;
        nextPhotoTime = Time.time + cooldown;

        OnPhotoTaken?.Invoke();
        photoFeedback?.PlayFeedbacks();
        if (flashEffect != null)
            StartCoroutine(FlashCoroutine());

        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);

        if (LineOfSight.TryHit(ray, photoDistance, enemyLayer, obstacleLayer, out RaycastHit hit, photoRadius))
        {
            // Las Shadows viven en ShadowAI: la foto las hace desaparecer (ReturnToPool).
            ShadowAI shadow = hit.collider.GetComponentInParent<ShadowAI>();
            if (shadow != null)
                shadow.OnPhotoHit();
        }
    }
    #endregion

    #region Flash
    private IEnumerator FlashCoroutine()
    {
        flashEffect.SetActive(true);
        yield return new WaitForSeconds(0.1f);
        flashEffect.SetActive(false);
    }
    #endregion

    #region Gizmos
    private void OnDrawGizmos()
    {
        if (playerCamera != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawRay(playerCamera.transform.position, playerCamera.transform.forward * photoDistance);

            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(playerCamera.transform.position + playerCamera.transform.forward * photoDistance, photoRadius);
        }
    }
    #endregion
}
