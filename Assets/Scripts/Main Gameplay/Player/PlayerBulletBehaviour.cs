using UnityEngine;

public class PlayerBulletBehaviour : MonoBehaviour
{
    private float lifeTime = 0.6f; // seconds before bullet self-destructs
    private int damage = 2;

    private void Start()
    {
        Destroy(gameObject, lifeTime);
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.TryGetComponent<EnemyHealth>(out var enemyHealth) ||
            (enemyHealth = collision.GetComponentInParent<EnemyHealth>()) != null)
        {
            enemyHealth.TakeDamage(damage);
            Destroy(gameObject);
            return;
        }

        if (collision.CompareTag("Destructibles") || collision.CompareTag("Walls"))
        {
            Destroy(gameObject);
        }
    }
}