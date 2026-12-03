using UnityEngine;

public class Explosion : MonoBehaviour
{
    [SerializeField] private int damage = 20;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Start()
    {
    }

    // Update is called once per frame
    private void Update()
    {
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
        if (health != null)
        {
            health.TakeDamage(damage);
            Destroy(gameObject);
            return;
        }
    }

    private void DestroyOnAnimationFinish()
    {
        if (transform.root != null)
        {
            Destroy(transform.root.gameObject);
            if (gameObject != null)
                Destroy(gameObject);
        }
    }
}