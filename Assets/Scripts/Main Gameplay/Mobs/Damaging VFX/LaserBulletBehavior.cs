using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class LaserBullet : MonoBehaviour
{
    [SerializeField] private int damage = 10;
    [SerializeField] private float lifetime = 5f;
    [Tooltip("Bullet is destroyed when it touches anything on this layer.")]
    [SerializeField] private LayerMask wallsLayer;

    private Rigidbody2D rb;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous; // fast bullets can't skip thin walls
    }

    // Called by whatever fires the bullet. The shooter decides the speed.
    public void Launch(float speed)
    {
        rb.linearVelocity = transform.up * speed;
        Destroy(gameObject, lifetime);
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

        if ((wallsLayer.value & (1 << other.gameObject.layer)) != 0)
            Destroy(gameObject);
    }
}