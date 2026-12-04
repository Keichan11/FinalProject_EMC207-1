using UnityEngine;

public class HealthOrb : MonoBehaviour
{
    [SerializeField] private int HealAmount = 10;

    private bool isCollected;

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (isCollected || !collision.CompareTag("Player")) return;

        PlayerHealth playerHealth = collision.GetComponent<PlayerHealth>();

        if (playerHealth != null)
        {
            isCollected = true;
            playerHealth.Heal(HealAmount);
            Destroy(gameObject);
        }
    }
}