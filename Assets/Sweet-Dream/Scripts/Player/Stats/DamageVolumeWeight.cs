using MoreMountains.Feedbacks;
using UnityEngine;
using UnityEngine.Rendering;

// El volumen de daño solo pesa mientras suena el feedback, para no anular los efectos de cordura.
[RequireComponent(typeof(Volume))]
public class DamageVolumeWeight : MonoBehaviour
{
    [SerializeField] private MMF_Player damageFeedback;
    [SerializeField] private float fadeOutSpeed = 4f;

    private Volume volume;

    private void Awake()
    {
        volume = GetComponent<Volume>();
        volume.weight = 0f;
    }

    private void Update()
    {
        bool playing = damageFeedback != null && damageFeedback.IsPlaying;
        volume.weight = playing ? 1f : Mathf.MoveTowards(volume.weight, 0f, fadeOutSpeed * Time.deltaTime);
    }
}
