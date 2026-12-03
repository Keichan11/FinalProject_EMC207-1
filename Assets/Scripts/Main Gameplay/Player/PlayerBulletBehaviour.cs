using UnityEngine;

public class PlayerBulletBehaviour : MonoBehaviour
{
    private float lifeTime = 0.5f; // seconds before bullet self-destructs

    private void Start()
    {
        Destroy(gameObject, lifeTime);
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Destructibles") || collision.CompareTag("Walls"))
        {
            Destroy(gameObject);
        }
    }
}
