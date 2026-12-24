using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(FirstPersonController))]
public sealed class PlayerFootstepAudio : MonoBehaviour
{
    [SerializeField] private MusicPool musicPool;
    [SerializeField] private AudioClip[] footstepClips;
    [SerializeField, Tooltip("Tiempo de inicio en milisegundos para cada clip, en el mismo orden.")]
    private float[] clipStartMilliseconds;

    [SerializeField, Range(0f, 1f)] private float walkVolume = 0.6f;
    [SerializeField, Range(0f, 1f)] private float sprintVolume = 1f;
    [SerializeField, Min(0f), Tooltip("Segundos que tarda en apagarse el paso al soltar el movimiento.")]
    private float releaseFadeTime = 0.025f;

    [Header("Ruido para enemigos")]
    [SerializeField, Min(0f), Tooltip("Radio (m) en el que se oye un paso caminando.")]
    private float walkNoiseRadius = 6f;
    [SerializeField, Min(0f), Tooltip("Radio (m) en el que se oye un paso corriendo.")]
    private float sprintNoiseRadius = 12f;

    private FirstPersonController controller;
    private int lastClipIndex = -1;

    private void Awake()
    {
        controller = GetComponent<FirstPersonController>();
    }

    private void Start()
    {
        if (footstepClips == null) return;

        foreach (AudioClip clip in footstepClips)
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
                clip.LoadAudioData();
    }

    private void OnEnable()
    {
        controller.OnFootstep += PlayFootstep;
        controller.OnMovementReleased += StopFootsteps;
    }

    private void OnDisable()
    {
        controller.OnFootstep -= PlayFootstep;
        controller.OnMovementReleased -= StopFootsteps;
        StopFootsteps();
    }

    private void StopFootsteps()
    {
        if (musicPool != null)
            musicPool.StopAudio(this, releaseFadeTime);
    }

    private void PlayFootstep(float speed)
    {
        // El ruido se emite siempre que suena un paso, aunque no haya AudioSource disponible.
        NoiseSystem.EmitNoise(transform.position,
            controller.IsSprinting ? sprintNoiseRadius : walkNoiseRadius,
            controller.gameObject);

        if (!controller.IsMoving || musicPool == null || !musicPool.isActiveAndEnabled ||
            musicPool.SoundPlayerPrefab == null || footstepClips == null || footstepClips.Length == 0)
            return;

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

        float startMilliseconds = clipStartMilliseconds != null && index < clipStartMilliseconds.Length
            ? clipStartMilliseconds[index]
            : 0f;
        int startSample = Mathf.RoundToInt(startMilliseconds * 0.001f * clip.frequency);
        float volume = controller.IsSprinting ? sprintVolume : walkVolume;
        musicPool.PlayAudio(clip, startSample, this, volume);
    }
}
