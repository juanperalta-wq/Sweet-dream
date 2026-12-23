using UnityEngine;

/// <summary>
/// Pisadas 3D de Barney. Va en el mismo GameObject que el Animator: los clips de
/// caminar y correr llaman a Footstep() con un Animation Event cuando un pie toca el suelo.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(AudioSource))]
public sealed class BarneyFootstepAudio : MonoBehaviour
{
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField, Range(0f, 1f)] private float walkVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] private float runVolume = 1f;
    [SerializeField, Tooltip("Variación aleatoria del tono para que no suene repetitivo.")]
    private Vector2 pitchRange = new Vector2(0.95f, 1.05f);

    private AudioSource audioSource;
    private int lastClipIndex = -1;

[SerializeField, Range(0f, 1f)] private float turnVolume = 0.6f;
    [SerializeField, Min(0.05f), Tooltip("Segundos en que se apaga el eco cuando Barney se detiene.")]
    private float stopFadeTime = 0.3f;

    private EnemyController controller;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        controller = GetComponentInParent<EnemyController>();
    }

    private bool IsTurning => controller != null && controller.IsTurning;
    private bool IsMoving => controller == null || controller.CurrentSpeed > 0.1f;

    // Al quedarse quieto, apaga la cola del eco para que no parezca un paso de más.
    private void Update()
    {
        if (!IsMoving && !IsTurning)
            audioSource.volume = Mathf.MoveTowards(audioSource.volume, 0f, Time.deltaTime / stopFadeTime);
    }

    // Llamado por Animation Event.
public void Footstep(AnimationEvent animationEvent)
    {
        // Durante una mezcla de animaciones solo suena el clip con más peso.
        if (animationEvent.animatorClipInfo.weight < 0.5f) return;
        if (footstepClips == null || footstepClips.Length == 0) return;

        // floatParameter del evento: 0 = caminar, 1 = correr, 2 = girar.
        int gait = Mathf.RoundToInt(animationEvent.floatParameter);

        // Descarta pasos de una animación que ya se está mezclando con la parada o el giro.
        if (gait == 2 ? !IsTurning : IsTurning || !IsMoving) return;

        int count = footstepClips.Length;
        int index;
        if (count > 1 && lastClipIndex >= 0 && lastClipIndex < count)
        {
            index = Random.Range(0, count - 1);
            if (index >= lastClipIndex) index++;
        }
        else
        {
            index = Random.Range(0, count);
        }

        lastClipIndex = index;
        AudioClip clip = footstepClips[index];
        if (clip == null) return;

        float volume = gait == 2 ? turnVolume : gait == 1 ? runVolume : walkVolume;
        audioSource.volume = 1f;
        audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        audioSource.PlayOneShot(clip, volume * PlayerPrefs.GetFloat("SFXVolume", 1f));
    }
}
