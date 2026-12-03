using UnityEngine;
using UnityEngine.SceneManagement;

public class FinishTrigger : MonoBehaviour
{
    private string mainMenuSceneName = "MainMenuScene";
    private string playerTag = "Player";

    private bool isTriggered;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (isTriggered) return;

        if (other.CompareTag(playerTag) || other.GetComponentInParent<PlayerBehaviour>() != null)
        {
            isTriggered = true;
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}
