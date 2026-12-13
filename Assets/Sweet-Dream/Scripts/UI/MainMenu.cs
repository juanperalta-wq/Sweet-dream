using MoreMountains.Feedbacks;
using Sirenix.OdinInspector;
using System;
using Unity.Cinemachine;
using UnityEngine;

public class MainMenu : MonoBehaviour
{
    [BoxGroup("Referencias"), Required]
    public CinemachineCamera CameraIU;

    [BoxGroup("Referencias"), Required]
    [SerializeField] private CorrutinaCamera CorrutinaCamera;

    [BoxGroup("Sound"), Required]
    [SerializeField] private MMF_Player BTNFeedBack;

    [BoxGroup("Sound"), Required]
    [SerializeField] private AudioClip menuMusic;

    public const int ItemPlay = 0;
    public const int ItemOptions = 1;
    public const int ItemQuit = 2;
    private const int ItemCount = 3;

    public event Action<int> onHighlight;
    public event Action<int> onSelect;

    public bool MainOpen { get; private set; } = true;
    public bool OptionsOpen { get; private set; }

    [FoldoutGroup("Debug"), ReadOnly, ShowInInspector]
    private int current;

    private void OnEnable()
    {
        MenuInputs.OnNavigate += HandleNavigate;
        MenuInputs.OnSubmit += HandleSubmit;
        MenuInputs.OnCancel += HandleCancel;
    }

    private void OnDisable()
    {
        MenuInputs.OnNavigate -= HandleNavigate;
        MenuInputs.OnSubmit -= HandleSubmit;
        MenuInputs.OnCancel -= HandleCancel;
    }

    private void Start()
    {
        current = ItemPlay;
        onHighlight?.Invoke(current);
        MusicPlayer.Instance.Play(menuMusic);
    }

    public void SetCurrent(int index)
    {
        if (index < 0 || index >= ItemCount) return;
        current = index;
        onHighlight?.Invoke(current);
    }

    private void HandleNavigate(Vector2 input)
    {
        if (!MainOpen) return;

        if (input.y < 0)
            current = (current + 1) % ItemCount;
        else if (input.y > 0)
            current = (current + ItemCount - 1) % ItemCount;
        else
            return;

        onHighlight?.Invoke(current);
    }

    private void HandleSubmit()
    {
        if (!MainOpen) return;
        onSelect?.Invoke(current);

        if (current == ItemPlay) PlayGame();
        else if (current == ItemOptions) OpenOptions();
        else if (current == ItemQuit) QuitGame();
    }

    public void PlayClick() => BTNFeedBack?.PlayFeedbacks();

    public void PlayGame()
    {
        BTNFeedBack?.PlayFeedbacks();
        CameraIU.Priority = 20;
        MainOpen = false;
        CorrutinaCamera.InitiationCoroutine();
        MusicPlayer.Instance.Stop();
    }

    public void OpenOptions()
    {
        BTNFeedBack?.PlayFeedbacks();
        MainOpen = false;
        OptionsOpen = true;
    }

    public void QuitGame()
    {
        BTNFeedBack?.PlayFeedbacks();
        Application.Quit();
    }

    public void HandleCancel()
    {
        if (OptionsOpen)
        {
            OptionsOpen = false;
            MainOpen = true;
        }
    }
}
