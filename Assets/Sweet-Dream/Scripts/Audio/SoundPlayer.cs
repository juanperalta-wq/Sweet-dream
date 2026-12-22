using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class SoundPlayer : MonoBehaviour
{
    private AudioSource audioSource;
    private Object playbackOwner;

    private void Awake()
    {
        audioSource = GetComponent<AudioSource>();
    }

    // Se mantiene por compatibilidad: usa el volumen guardado en PlayerPrefs.
    public void PlayAudio(AudioClip clip)
    {
        PlayAudio(clip, PlayerPrefs.GetFloat("SFXVolume", 1f));
    }

    // Sobrecarga: permite especificar el volumen manualmente (la usa MusicPool
    // cuando quiere forzar un volumen distinto al de la configuración del jugador).
    public void PlayAudio(AudioClip clip, float volume)
    {
        PlayAudio(clip, volume, startSample: 0);
    }

    internal void PlayAudio(AudioClip clip, float volume, int startSample, Object owner = null)
    {
        if (clip == null)
        {
            Debug.LogWarning($"{nameof(SoundPlayer)}: se intentó reproducir un clip null.");
            ReturnToPool();
            return;
        }

        // Evita dobles Invoke si este objeto se reutiliza antes de tiempo.
        CancelInvoke(nameof(ReturnToPool));
        playbackOwner = owner;

        startSample = Mathf.Clamp(startSample, 0, Mathf.Max(0, clip.samples - 1));
        audioSource.clip = clip;
        audioSource.volume = volume;
        if (startSample > 0)
            audioSource.timeSamples = startSample;
        audioSource.Play();

        Invoke(nameof(ReturnToPool), clip.length - (float)startSample / clip.frequency);
    }

    internal void StopIfOwnedBy(Object owner)
    {
        if (playbackOwner == owner)
            ReturnToPool();
    }

    public void ReturnToPool()
    {
        CancelInvoke(nameof(ReturnToPool));
        playbackOwner = null;
        audioSource.Stop();
        audioSource.clip = null;
        MusicPool.OnFinishAudio?.Invoke(this);
    }
}