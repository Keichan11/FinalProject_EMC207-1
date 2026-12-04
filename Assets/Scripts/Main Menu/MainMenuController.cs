using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

public class MainMenuController : MonoBehaviour
{
    [Header("Menu UI Panels")]
    [SerializeField] private GameObject TitleScreenPanel; // title screen panel reference
    [SerializeField] private GameObject StartGameScreenPanel; // start game screen panel reference

    [Header("Buttons")]
    [SerializeField] private Button StartGameButton; // start game button reference

    [Header("Scene Settings")]
    private string gameSceneName = "MainGameScene"; // string variable for the MainGameScene

    private bool isLoadingScene = false; // bool indication if scene is currently loading

    private void Awake()
    {
        if (StartGameButton != null)
        {
            StartGameButton.onClick.AddListener(OnStartGameButtonClicked);
        }
    }

    private void Start()
    {
        Time.timeScale = 1f;
        isLoadingScene = false;
        ShowTitleScreen();
    }

    private void OnDestroy()
    {
        if (StartGameButton != null)
        {
            StartGameButton.onClick.RemoveListener(OnStartGameButtonClicked);
        }
    }

    private void Update()
    {
        PressSpace();
        PressEscape();
    }

    private void PressSpace()
    {
        if (isLoadingScene) return;

        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            if (TitleScreenPanel != null && TitleScreenPanel.activeSelf)
            {
                ShowStartGameScreen();
            }
        }
    }

    private void PressEscape()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    private void ShowTitleScreen()
    {
        SetPanelActive(TitleScreenPanel, true);
        SetPanelActive(StartGameScreenPanel, false);
    }

    public void ShowStartGameScreen()
    {
        SetPanelActive(TitleScreenPanel, false);
        SetPanelActive(StartGameScreenPanel, true);
    }

    private void OnStartGameButtonClicked()
    {
        if (isLoadingScene) return;
        isLoadingScene = true;

        if (StartGameButton != null) StartGameButton.interactable = false;

        SetPanelActive(StartGameScreenPanel, false);

        if (!string.IsNullOrWhiteSpace(gameSceneName))
        {
            SceneManager.LoadScene(gameSceneName);
        }
        else
        {
            Debug.LogWarning("Game Scene Name is empty on SimpleMainMenuController", this);
            isLoadingScene = false;
            if (StartGameButton != null) StartGameButton.interactable = true;
        }
    }

    private void SetPanelActive(GameObject panel, bool isActive)
    {
        if (panel != null)
        {
            panel.SetActive(isActive);
        }
    }
}