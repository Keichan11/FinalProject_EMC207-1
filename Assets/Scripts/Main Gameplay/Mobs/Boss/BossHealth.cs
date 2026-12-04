using UnityEngine;
using UnityEngine.UI;

public class BossHealth : MonoBehaviour
{
    [Header("Health Values")]
    [SerializeField] private int maxHealth = 200;
    public int Current { get; private set; }
    public float Fraction => maxHealth > 0 ? (float)Current / maxHealth : 0f;

    public event System.Action<int> Damaged;

    public event System.Action Died;

    [Header("Player Bullets")]
    [SerializeField] private string bulletTag = "PlayerBullet";
    [SerializeField] private int bulletDamage = 5;

    [Header("Health Bar Image (Image Type = Filled)")]
    [SerializeField] private Image barImage;

    private void Awake()
    {
        InitializeHealth();
    }

    public void InitializeHealth()
    {
        Current = maxHealth;
        RefreshBar();
    }

    public void TakeDamage(int amount)
    {
        if (Current <= 0 || amount <= 0) return;

        Current = Mathf.Max(0, Current - amount);
        RefreshBar();
        Damaged?.Invoke(amount);
        if (Current == 0) Died?.Invoke();
    }

    public void RefreshBar()
    {
        if (barImage == null) return;

        barImage.fillAmount = Mathf.Clamp01(Fraction);
    }

    private void OnTriggerEnter2D(Collider2D other) => HitByBullet(other.gameObject);

    private void OnCollisionEnter2D(Collision2D collision) => HitByBullet(collision.gameObject);

    private void HitByBullet(GameObject other)
    {
        if (!other.CompareTag(bulletTag)) return;

        Destroy(other);
        TakeDamage(bulletDamage);
    }
}