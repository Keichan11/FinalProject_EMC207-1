using System.Collections;
using UnityEngine;

public class EnemyExhaustBehaviour : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject ExhaustParticleSystem;
    [SerializeField] private GameObject SquareCollider;

    [Header("Damage")]
    [SerializeField] private int damagePerTick = 1;
    [SerializeField] private float tickInterval = 0.4f;
    private float tickTimer;

    [Header("Cycle")]
    [SerializeField] private float activeDuration = 2.0f;
    [SerializeField] private float inactiveDuration = 1.0f;

    [Header("Debug")]
    [SerializeField] private bool logDebug = false;

    private BoxCollider2D ownBoxCollider;
    private PlayerHealth playerInside;

    private void Awake()
    {
        ownBoxCollider = GetComponent<BoxCollider2D>();
    }

    private void Start()
    {
        if (ExhaustParticleSystem != null) ExhaustParticleSystem.SetActive(false);
        if (SquareCollider != null) SquareCollider.SetActive(false);
        if (ownBoxCollider != null) ownBoxCollider.enabled = false;

        StartCoroutine(ExhaustCycleRoutine());
    }

    private IEnumerator ExhaustCycleRoutine()
    {
        while (true)
        {
            if (ExhaustParticleSystem != null)
                ExhaustParticleSystem.SetActive(true);

            if (ownBoxCollider != null)
                ownBoxCollider.enabled = true;

            if (SquareCollider != null)
                SquareCollider.SetActive(true);

            yield return new WaitForSeconds(activeDuration);

            if (ExhaustParticleSystem != null)
                ExhaustParticleSystem.SetActive(false);

            if (SquareCollider != null)
                SquareCollider.SetActive(false);

            if (ownBoxCollider != null)
                ownBoxCollider.enabled = false;

            playerInside = null;

            yield return new WaitForSeconds(inactiveDuration);
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (!collision.CompareTag("Player")) return;

        if (collision.TryGetComponent(out Rigidbody2D rb))
        {
            rb.WakeUp();
        }

        playerInside = collision.GetComponent<PlayerHealth>()
            ?? collision.GetComponentInParent<PlayerHealth>();

        tickTimer = 0f;
        if (logDebug) Debug.Log($"[Exhaust] Entered by {collision.name}");
    }

    private void OnTriggerStay2D(Collider2D collision)
    {
        if (!collision.CompareTag("Player")) return;

        if (collision.TryGetComponent(out Rigidbody2D rb) && rb.IsSleeping())
        {
            rb.WakeUp();
        }

        if (playerInside == null)
        {
            playerInside = collision.GetComponent<PlayerHealth>()
                ?? collision.GetComponentInParent<PlayerHealth>();
        }

        tickTimer -= Time.deltaTime;
        if (tickTimer <= 0f)
        {
            tickTimer = tickInterval;

            if (playerInside != null)
            {
                playerInside.TakeDamage(damagePerTick);
                if (logDebug) Debug.Log($"[Exhaust] Dealt {damagePerTick} damage to {playerInside.name}");
            }
        }
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (!collision.CompareTag("Player")) return;

        PlayerHealth exitingHealth = collision.GetComponent<PlayerHealth>()
            ?? collision.GetComponentInParent<PlayerHealth>();

        if (exitingHealth == playerInside)
        {
            playerInside = null;
        }
    }
}