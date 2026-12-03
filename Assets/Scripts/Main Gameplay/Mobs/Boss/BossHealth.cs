using UnityEngine;
using UnityEngine.UI;

public class BossHealth : MonoBehaviour
{
    [Header("Health Values")]
    [SerializeField] private int maxHealth = 200;
    public int Current { get; private set; }
    public float Fraction => maxHealth > 0 ? (float)Current / maxHealth : 0f;

    public event System.Action<int> Damaged;   // amount of damage taken

    public event System.Action Died;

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
}