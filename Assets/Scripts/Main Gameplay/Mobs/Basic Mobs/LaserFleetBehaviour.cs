using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class LaserShipEnemy : MonoBehaviour
{
    private enum State
    {
        Patrol,
        Charging,
        FireAndShield
    }

    [Header("Target & Movement (Up = Front)")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private Transform[] patrolPoints;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float randomRoamRadius = 6f;
    [SerializeField] private float waypointReachDistance = 0.35f;

    [Header("Detection & Combat Ranges")]
    [SerializeField] private float attackRadius = 9f;
    [SerializeField] private float minimumDistance = 2.5f;
    [SerializeField] private float baseVisionAngle = 55f; // half-angle in degrees (cone = 2x this)
    [SerializeField] private float chargingConeMultiplier = 2f;

    [Header("Charging State")]
    [SerializeField] private float chargeDuration = 1.6f;
    [SerializeField] private float chargeTurnSpeed = 90f;
    [Tooltip("Prefab placed at muzzle during charge; scaled & alpha-pulsed.")]
    [SerializeField] private GameObject chargeOrbPrefab;
    [SerializeField] private float minOrbScale = 0.25f;
    [SerializeField] private float maxOrbScale = 1.15f;
    [SerializeField] private float minOrbAlpha = 0.15f;
    [SerializeField] private float maxOrbAlpha = 1f;
    [SerializeField] private float pulseFrequency = 6f;

    [Header("Fire & Shield State")]
    [SerializeField] private GameObject childShieldObject;
    [SerializeField] private int maxShieldHealth = 60;
    [SerializeField] private int maxHullHealth = 100;
    [SerializeField] private float roomSweepTurnSpeed = 30f; // deg/sec when player out of cone
    [SerializeField] private float playerTrackTurnSpeed = 28f; // deg/sec when tracking player

    [Header("Laser Visuals & Damage")]
    [SerializeField] private float fixedLaserLength = 25f;
    [SerializeField] private LineRenderer laserLine; // direct child of LaserShip
    [SerializeField] private GameObject muzzleFlashObject; // direct child of LaserShip
    [SerializeField] private int laserDamagePerSecond = 25;
    [SerializeField] private float damageTickInterval = 0.25f;

    private NavMeshAgent agent;
    private State currentState = State.Patrol;

    private int patrolIndex;
    private Vector3 currentRoamTarget;
    private bool hasRoamTarget;

    private float chargeTimer;
    private GameObject activeChargeOrb;
    private SpriteRenderer activeOrbRenderer;
    private float pulsePhase;

    private int shieldHealth;
    private int hullHealth;
    private float damageTickTimer;

    public bool IsShieldActive => childShieldObject != null && shieldHealth > 0 && childShieldObject.activeSelf;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = false;
        agent.updateUpAxis = false;

        shieldHealth = maxShieldHealth;
        hullHealth = maxHullHealth;

        if (childShieldObject != null)
        {
            childShieldObject.SetActive(false);
        }

        if (laserLine != null)
        {
            laserLine.transform.localRotation = Quaternion.identity;
            laserLine.transform.localScale = Vector3.one;
            laserLine.useWorldSpace = false;
            laserLine.alignment = LineAlignment.TransformZ;
            laserLine.textureMode = LineTextureMode.Tile;
            laserLine.positionCount = 2;
        }

        SetLaserActive(false);
    }

    private void Start()
    {
        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }

        EnterPatrol();
    }

    private void Update()
    {
        switch (currentState)
        {
            case State.Patrol:
                UpdatePatrol();
                break;

            case State.Charging:
                UpdateCharging();
                break;

            case State.FireAndShield:
                UpdateFireAndShield();
                break;
        }
    }

    // --- PATROL ---
    private void EnterPatrol()
    {
        currentState = State.Patrol;
        CleanupChargeOrb();
        SetLaserActive(false);
        SetShieldActive(false);

        agent.isStopped = false;
        agent.speed = patrolSpeed;
        hasRoamTarget = false;

        if (patrolPoints != null && patrolPoints.Length > 0)
        {
            patrolIndex = Mathf.Clamp(patrolIndex, 0, patrolPoints.Length - 1);
            agent.SetDestination(patrolPoints[patrolIndex].position);
        }
        else
        {
            PickRandomNavMeshPoint();
        }
    }

    private void UpdatePatrol()
    {
        FaceMovementDirection();

        if (patrolPoints != null && patrolPoints.Length > 0)
        {
            if (!agent.pathPending && agent.remainingDistance <= waypointReachDistance)
            {
                patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
                agent.SetDestination(patrolPoints[patrolIndex].position);
            }
        }
        else
        {
            if (!hasRoamTarget || (!agent.pathPending && agent.remainingDistance <= waypointReachDistance))
            {
                PickRandomNavMeshPoint();
            }
        }

        if (IsPlayerInAttackRadius() && IsPlayerInVisionCone(baseVisionAngle))
        {
            EnterCharging();
        }
    }

    private void PickRandomNavMeshPoint()
    {
        for (int i = 0; i < 10; i++)
        {
            Vector2 offset = Random.insideUnitCircle * randomRoamRadius;
            Vector3 candidate = transform.position + new Vector3(offset.x, offset.y, 0f);

            if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.5f, NavMesh.AllAreas))
            {
                currentRoamTarget = hit.position;
                hasRoamTarget = true;
                agent.SetDestination(currentRoamTarget);
                return;
            }
        }
    }

    // --- CHARGING ---
    private void EnterCharging()
    {
        currentState = State.Charging;
        chargeTimer = 0f;
        pulsePhase = 0f;

        agent.isStopped = true;
        agent.velocity = Vector2.zero;

        SpawnChargeOrb();
    }

    private void UpdateCharging()
    {
        if (!IsPlayerInAttackRadius())
        {
            AdvancePatrolStep();
            EnterPatrol();
            return;
        }

        float activeHalfAngle = baseVisionAngle * chargingConeMultiplier;
        _ = activeHalfAngle;
        RotateTowardTarget(player.position, chargeTurnSpeed);

        UpdateChargeOrbPulse();

        chargeTimer += Time.deltaTime;
        if (chargeTimer >= chargeDuration)
        {
            if (IsPlayerInAttackRadius())
            {
                EnterFireAndShield();
            }
            else
            {
                AdvancePatrolStep();
                EnterPatrol();
            }
        }
    }

    private void SpawnChargeOrb()
    {
        CleanupChargeOrb();
        if (chargeOrbPrefab == null)
        {
            Debug.LogWarning($"{name}: chargeOrbPrefab is not assigned.", this);
            return;
        }

        Transform parentTarget = muzzlePoint != null ? muzzlePoint : transform;
        activeChargeOrb = Instantiate(chargeOrbPrefab, parentTarget.position, Quaternion.identity, parentTarget);
        activeChargeOrb.SetActive(true);
        activeChargeOrb.transform.localPosition = Vector3.zero;
        activeChargeOrb.transform.localRotation = Quaternion.identity;
        activeChargeOrb.transform.localScale = Vector3.one * minOrbScale;

        activeOrbRenderer = activeChargeOrb.GetComponentInChildren<SpriteRenderer>();
        if (activeOrbRenderer != null)
        {
            Color c = activeOrbRenderer.color;
            c.a = minOrbAlpha;
            activeOrbRenderer.color = c;
        }
    }

    private void UpdateChargeOrbPulse()
    {
        if (activeChargeOrb == null) return;

        pulsePhase += Time.deltaTime * pulseFrequency;
        float wave = 0.5f - 0.5f * Mathf.Cos(pulsePhase);

        float scale = Mathf.Lerp(minOrbScale, maxOrbScale, wave);
        activeChargeOrb.transform.localScale = Vector3.one * scale;

        if (activeOrbRenderer != null)
        {
            Color c = activeOrbRenderer.color;
            c.a = Mathf.Lerp(minOrbAlpha, maxOrbAlpha, wave);
            activeOrbRenderer.color = c;
        }
    }

    private void CleanupChargeOrb()
    {
        if (activeChargeOrb != null)
        {
            Destroy(activeChargeOrb);
            activeChargeOrb = null;
            activeOrbRenderer = null;
        }
    }

    // --- FIRE & SHIELD ---
    private void EnterFireAndShield()
    {
        currentState = State.FireAndShield;
        CleanupChargeOrb();

        agent.isStopped = true;
        agent.velocity = Vector2.zero;

        if (childShieldObject != null && shieldHealth > 0)
        {
            SetShieldActive(true);
        }

        damageTickTimer = 0f;
        SetLaserActive(true);
    }

    private void UpdateFireAndShield()
    {
        if (!IsPlayerInAttackRadius())
        {
            AdvancePatrolStep();
            EnterPatrol();
            return;
        }

        float distToPlayer = Vector2.Distance(transform.position, player.position);
        bool inCone = IsPlayerInVisionCone(baseVisionAngle);

        if (inCone || distToPlayer <= minimumDistance)
        {
            RotateTowardTarget(player.position, playerTrackTurnSpeed);
        }
        else
        {
            transform.Rotate(0f, 0f, roomSweepTurnSpeed * Time.deltaTime);
        }

        UpdateLaserBeam();
    }

    private void UpdateLaserBeam()
    {
        Vector2 origin = muzzlePoint != null ? (Vector2)muzzlePoint.position : (Vector2)transform.position;
        Vector2 dir = transform.up;

        if (laserLine != null)
        {
            laserLine.enabled = true;
            Vector3 localStart = muzzlePoint != null
                ? laserLine.transform.InverseTransformPoint(muzzlePoint.position)
                : Vector3.zero;
            Vector3 localEnd = localStart + Vector3.up * fixedLaserLength;

            laserLine.SetPosition(0, localStart);
            laserLine.SetPosition(1, localEnd);
        }

        RaycastHit2D[] hits = Physics2D.RaycastAll(origin, dir, fixedLaserLength);
        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i].collider != null && hits[i].collider.CompareTag("Player"))
            {
                damageTickTimer -= Time.deltaTime;
                if (damageTickTimer <= 0f)
                {
                    damageTickTimer = damageTickInterval;
                    int tickDamage = Mathf.Max(1, Mathf.RoundToInt(laserDamagePerSecond * damageTickInterval));
                    hits[i].collider.SendMessage("TakeDamage", tickDamage, SendMessageOptions.DontRequireReceiver);
                }
                break;
            }
        }
    }

    private void SetLaserActive(bool active)
    {
        if (laserLine != null) laserLine.enabled = active;
        if (muzzleFlashObject != null) muzzleFlashObject.SetActive(active);
    }

    private void SetShieldActive(bool active)
    {
        if (childShieldObject == null) return;
        childShieldObject.SetActive(active && shieldHealth > 0);
    }

    // --- DAMAGE & SHIELD ---
    public void TakeBulletDamage(int amount)
    {
        if (amount <= 0) return;

        if (IsShieldActive)
        {
            shieldHealth -= amount;
            if (shieldHealth <= 0)
            {
                shieldHealth = 0;
                SetShieldActive(false);
            }
            return;
        }

        hullHealth = Mathf.Max(0, hullHealth - amount);
        if (hullHealth <= 0)
        {
            CleanupChargeOrb();
            Destroy(gameObject);
        }
    }

    // --- HELPERS ---
    private void AdvancePatrolStep()
    {
        if (patrolPoints != null && patrolPoints.Length > 0)
        {
            patrolIndex = (patrolIndex + 1) % patrolPoints.Length;
        }
        hasRoamTarget = false;
    }

    private bool IsPlayerInAttackRadius()
    {
        if (player == null) return false;
        return Vector2.Distance(transform.position, player.position) <= attackRadius;
    }

    private bool IsPlayerInVisionCone(float halfAngleDeg)
    {
        if (player == null) return false;
        Vector2 toPlayer = (Vector2)player.position - (Vector2)transform.position;
        if (toPlayer.sqrMagnitude <= 0.0001f) return true;

        float angle = Vector2.Angle(transform.up, toPlayer.normalized);
        return angle <= halfAngleDeg;
    }

    private Vector2 GetDirectionTo(Vector3 targetPos)
    {
        Vector2 diff = (Vector2)targetPos - (Vector2)transform.position;
        return diff.sqrMagnitude > 0.0001f ? diff.normalized : (Vector2)transform.up;
    }

    private void RotateTowardTarget(Vector3 targetPos, float maxDegPerSec)
    {
        Vector2 desiredUp = GetDirectionTo(targetPos);
        float targetAngle = Mathf.Atan2(desiredUp.y, desiredUp.x) * Mathf.Rad2Deg - 90f;
        float currentAngle = transform.eulerAngles.z;
        float nextAngle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, maxDegPerSec * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, 0f, nextAngle);
    }

    private void FaceMovementDirection()
    {
        Vector2 vel = agent.velocity;
        if (vel.sqrMagnitude > 0.01f)
        {
            RotateTowardTarget(transform.position + (Vector3)vel, chargeTurnSpeed);
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRadius);

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, minimumDistance);

        float coneHalf = currentState == State.Charging ? baseVisionAngle * chargingConeMultiplier : baseVisionAngle;
        Vector3 leftDir = Quaternion.Euler(0f, 0f, coneHalf) * transform.up;
        Vector3 rightDir = Quaternion.Euler(0f, 0f, -coneHalf) * transform.up;

        Gizmos.color = Color.cyan;
        Gizmos.DrawRay(transform.position, leftDir * attackRadius);
        Gizmos.DrawRay(transform.position, rightDir * attackRadius);
    }
}