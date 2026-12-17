using MoreMountains.Feedbacks;
using Sirenix.OdinInspector;
using System;
using Unity.Cinemachine;
using UnityEngine;

public class MainMenu : MonoBehaviour
{
    public enum MenuState { Main, Cassettes, Screen, Playing }

    [BoxGroup("Referencias"), Required]
    public CinemachineCamera CameraIU;

    [BoxGroup("Referencias"), Required]
    [SerializeField] private CorrutinaCamera CorrutinaCamera;

    [BoxGroup("Opciones")]
    [SerializeField] private CinemachineCamera cameraCasets;

    [BoxGroup("Opciones")]
    [SerializeField] private CinemachineCamera cameraPCOptions;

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
    public event Action<MenuState> onStateChanged;
    public event Action<int> onTabChanged;

    public MenuState State { get; private set; } = MenuState.Main;
    public int CurrentTab { get; private set; } = -1;
    public bool MainOpen => State == MenuState.Main;
    public bool OptionsOpen => State == MenuState.Cassettes || State == MenuState.Screen;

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
        ApplyCameras();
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
        if (!MainOpen) return;
        BTNFeedBack?.PlayFeedbacks();
        CameraIU.Priority = 20;
        CorrutinaCamera.InitiationCoroutine();
        MusicPlayer.Instance.Stop();
        SetState(MenuState.Playing);
    }

    public void OpenOptions()
    {
        BTNFeedBack?.PlayFeedbacks();
        CurrentTab = -1;
        SetState(MenuState.Cassettes);
    }

    public void SelectTab(int tab)
    {
        if (tab < 0 || tab > 3) return;
        BTNFeedBack?.PlayFeedbacks();
        CurrentTab = tab;
        SetState(MenuState.Screen);
        onTabChanged?.Invoke(tab);
    }

    public void QuitGame()
    {
        BTNFeedBack?.PlayFeedbacks();
        Application.Quit();
    }

    public void HandleCancel()
    {
        if (State == MenuState.Screen) { CurrentTab = -1; SetState(MenuState.Cassettes); }
        else if (State == MenuState.Cassettes) SetState(MenuState.Main);
    }

    private void SetState(MenuState s)
    {
        State = s;
        ApplyCameras();
        onStateChanged?.Invoke(s);
    }

    private void ApplyCameras()
    {
        if (cameraCasets != null)
        {
            if (State == MenuState.Cassettes || State == MenuState.Screen) cameraCasets.Priority = 30;
            else cameraCasets.Priority = new PrioritySettings { Enabled = false, Value = 0 };
        }
        if (cameraPCOptions != null)
        {
            if (State == MenuState.Screen && CurrentTab >= 0) cameraPCOptions.Priority = 31;
            else cameraPCOptions.Priority = new PrioritySettings { Enabled = false, Value = 0 };
        }
    }
}
