using UnityEngine;
using UnityEngine.SceneManagement;

public class GameOverUI : MonoBehaviour
{
    private const string DefaultLevel = "SweetDream_Greybox";

    // Nivel en el que murió el jugador; "Reintentar" vuelve a él.
    public static string LastLevel;

    private void Start()
    {
        // Mostrar el cursor al entrar a la escena de derrota
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        Time.timeScale = 1f; // Por si el juego estaba pausado
    }
    public void Retry()
    {
        Time.timeScale = 1f;
        bool valid = !string.IsNullOrEmpty(LastLevel) && Application.CanStreamedLevelBeLoaded(LastLevel);
        SceneManager.LoadScene(valid ? LastLevel : DefaultLevel);
    }

    // Regresa al menú principal
    public void MainMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene("UI_Inicio"); // Cambia "MainMenu" por el nombre de tu escena de inicio
    }

    public void QuitGame()
    {
        Application.Quit();

#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}