using System.Collections;
using UnityEngine;

public class BossTriggers : MonoBehaviour // For all things about the Bossfight
{
    [Header("Boss & Arena")]
    [SerializeField] private BossBehavior BossObject;
    [SerializeField] private BossHealth bossHealth;
    [SerializeField] private GameObject BossGate;

    [Header("Health Bar Slide (Global Position)")]
    [SerializeField] private RectTransform healthBarRect;
    [SerializeField] private Vector3 hiddenPos;
    [SerializeField] private Vector3 shownPos;
    [SerializeField] private float slideDuration = 0.4f;

    private BoxCollider2D triggerCol;
    private Coroutine slideRoutine;
    private bool bossFightActive;

    private void Awake()
    {
        triggerCol = GetComponent<BoxCollider2D>();

        if (bossHealth == null && BossObject != null)
        {
            bossHealth = BossObject.GetComponent<BossHealth>();
        }

        if (healthBarRect != null)
        {
            healthBarRect.position = hiddenPos;
            healthBarRect.gameObject.SetActive(false);
        }
    }

    private void OnEnable()
    {
        if (bossHealth != null)
        {
            bossHealth.Died += HandleBossDied;
        }
    }

    private void OnDisable()
    {
        if (bossHealth != null)
        {
            bossHealth.Died -= HandleBossDied;
        }
    }

    private void Update()
    {
        if (bossFightActive && BossObject == null && BossGate != null)
        {
            BossGate.SetActive(false);
            bossFightActive = false;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Player")) return;

        bossFightActive = true;

        if (bossHealth != null)
        {
            bossHealth.InitializeHealth();
        }

        if (BossObject != null)
        {
            BossObject.Wake();
        }

        if (BossGate != null)
        {
            BossGate.SetActive(true);
        }

        StartSlide(shownPos, disableAfter: false);
        Destroy(triggerCol);
    }

    private void HandleBossDied()
    {
        StartSlide(hiddenPos, disableAfter: true);

        if (BossGate != null)
        {
            BossGate.SetActive(false);
        }

        bossFightActive = false;
    }

    private void StartSlide(Vector3 targetPos, bool disableAfter)
    {
        if (healthBarRect == null) return;

        if (slideRoutine != null)
        {
            StopCoroutine(slideRoutine);
        }

        healthBarRect.gameObject.SetActive(true);
        slideRoutine = StartCoroutine(SlideBossUI(targetPos, disableAfter));
    }

    private IEnumerator SlideBossUI(Vector3 targetPos, bool disableAfter)
    {
        Vector3 startPos = healthBarRect.position;
        float elapsed = 0f;

        while (elapsed < slideDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / slideDuration);
            healthBarRect.position = Vector3.Lerp(startPos, targetPos, t);
            yield return null;
        }

        healthBarRect.position = targetPos;
        slideRoutine = null;

        if (disableAfter)
        {
            healthBarRect.gameObject.SetActive(false);
        }
    }
}