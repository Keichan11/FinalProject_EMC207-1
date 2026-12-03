using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D), typeof(BossHealth))]
public class BossBehavior : MonoBehaviour
{
    public enum State
    { Idle, Patrol, MultiCharge, Summon, BulletRain, Dying, Dead }

    [System.Serializable]
    public class EnemySet // For summon attack, tracks if there are enemies alive before spawning. Avoids spam.
    {
        public GameObject[] enemies;
    }

    /// Fires on every state change. Hook sounds, effects, or UI here.
    public event System.Action<State> StateChanged;

    [Header("State (debug)")]
    [SerializeField] private State state = State.Idle;
    [Tooltip("ON: starts fighting immediately. OFF: waits until Wake() is called.")]
    [SerializeField] private bool startActive = true;
    [Tooltip("For testing: set to MultiCharge, Summon or BulletRain to always start with that attack. Leave on Patrol for the normal random choice.")]
    [SerializeField] private State forceAttack = State.Patrol;
    [Tooltip("Enemies the boss has summoned that are still alive (filled automatically).")]
    [SerializeField] private List<GameObject> activeSummons = new List<GameObject>();

    [Header("Target & Damage")]
    [SerializeField] private Transform player;
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private int chargeDamage = 25;
    [Tooltip("Backup distance check for hitting the player. The boss now collides with the player, so keep this a bit ABOVE the sum of both collider radii.")]
    [SerializeField] private float hitDistance = 2f;
    [Tooltip("Damage the boss takes when a charge ends at a wall without having hit the player.")]
    [SerializeField] private int wallHitDamage = 10;
    [Tooltip("Damage the boss takes when it explodes (end of Multi Charge) without having hit the player.")]
    [SerializeField] private int explosionMissDamage = 10;
    [SerializeField] private LayerMask wallsLayer;
    [SerializeField] private LayerMask playerLayer;

    [Header("Arena")]
    [SerializeField] private Transform arenaCenter;
    [SerializeField] private GameObject explosionPrefab;

    [Header("Boosters & Muzzles")]
    [Tooltip("Booster objects in the boss's own local directions, in this order: Up, Right, Down, Left.")]
    [SerializeField] private GameObject[] boosters = new GameObject[4];
    [Tooltip("The active booster is scaled by this much during charges, then returns to normal.")]
    [SerializeField] private float boosterChargeScale = 1.5f;
    [Tooltip("Every muzzle fires along its own up direction.")]
    [SerializeField] private Transform[] muzzles;
    [SerializeField] private LaserBullet bulletPrefab;
    [SerializeField] private float bulletSpeed = 8f;
    [Tooltip("Degrees per second when turning to a new cardinal direction.")]
    [SerializeField] private float turnSpeed = 120f;

    [Header("Patrol")]
    [Tooltip("Place these in a rectangle so every leg is a straight cardinal line.")]
    [SerializeField] private Transform[] patrolPoints;
    [SerializeField] private float patrolSpeed = 4f;
    [SerializeField] private float minTimeBetweenAttacks = 4f;
    [SerializeField] private float maxTimeBetweenAttacks = 7f;

    [Header("Desperate Patrol")]
    [Range(0f, 1f)]
    [SerializeField] private float desperateHealth = 0.2f;
    [SerializeField] private int desperateBurstSize = 3;
    [SerializeField] private float desperateShotDelay = 0.15f;
    [Tooltip("Seconds between the end of one burst and the start of the next.")]
    [SerializeField] private float desperateBurstInterval = 2.5f;

    [Header("Charges (shared)")]
    [SerializeField] private float chargeStartSpeed = 2f;
    [SerializeField] private float chargeMaxSpeed = 20f;
    [Tooltip("Seconds to go from start speed to max speed (ease-in).")]
    [SerializeField] private float chargeAccelTime = 0.7f;
    [Tooltip("Safety: a charge that hasn't hit a wall after this long just ends.")]
    [SerializeField] private float maxChargeTime = 4f;
    [Tooltip("If the boss is blocked by something that isn't a wall (like the player pinned against one) for this long, the charge ends.")]
    [SerializeField] private float stallTime = 0.15f;

    [Header("Attack 1: Multi Charge")]
    [SerializeField] private float castPause = 0.5f;
    [Tooltip("Each lane box is this many times the boss's size.")]
    [SerializeField] private float castBoxScale = 2f;
    [Tooltip("How far each lane box reaches.")]
    [SerializeField] private float castRange = 20f;
    [Tooltip("Two lanes within this distance of each other count as hitting at the same time.")]
    [SerializeField] private float castTieTolerance = 0.5f;
    [Tooltip("Pause (with the booster flaring toward the player) before charges 2 and 3.")]
    [SerializeField] private float aimTime = 0.6f;
    [Tooltip("ON: charges 2 and 3 snap to up/down/left/right. OFF: they aim straight at the player.")]
    [SerializeField] private bool cardinalAimedCharges = true;
    [SerializeField] private float postExplosionDelay = 2f;

    [Header("Attack 2: Summon")]
    [Tooltip("Each element is one fixed set of enemies. One set is picked each time.")]
    [SerializeField] private EnemySet[] enemySets;
    [SerializeField] private Transform[] spawnPoints;
    [SerializeField] private float spawnInterval = 0.6f;
    [Tooltip("Spawned alongside each enemy. The boss destroys it after Spawn Effect Lifetime.")]
    [SerializeField] private GameObject spawnEffectPrefab;
    [SerializeField] private float spawnEffectLifetime = 0.5f;
    [Tooltip("The boss spins 360 degrees once while summoning. The spin lasts at least this long, and until the last enemy is out.")]
    [SerializeField] private float summonSpinTime = 1.5f;

    [Header("Attack 3: Bullet Rain")]
    [Tooltip("Exactly two waypoints, one on each side of the arena, at the same height.")]
    [SerializeField] private Transform[] rainPoints;
    [SerializeField] private float repositionSpeed = 7f;
    [SerializeField] private float rainDuration = 4f;
    [Tooltip("The boss sweeps this many degrees to each side of straight ahead.")]
    [SerializeField] private float rainSweepAngle = 20f;
    [SerializeField] private float rainFireInterval = 0.15f;
    [SerializeField] private float rainChargePause = 0.5f;

    [Header("Death")]
    [SerializeField] private float deathMoveSpeed = 5f;
    [SerializeField] private float deathDelay = 3f;

    public State CurrentState => state;

    private static readonly Vector2[] CardinalDirs = { Vector2.up, Vector2.right, Vector2.down, Vector2.left };
    private const float ArriveEpsilon = 0.02f;

    private Rigidbody2D rb;
    private CircleCollider2D bossCollider;
    private BossHealth health;
    private readonly WaitForFixedUpdate fixedWait = new WaitForFixedUpdate();

    private float bossRadius;
    private bool woken;
    private Vector2 moveDir;           // cardinal direction of the current kinematic move (zero when still)
    private float facingZ;             // current boss rotation in degrees
    private float defaultFacingZ;      // the boss's rotation at scene start (a multiple of 90)
    private int patrolIndex;

    // Booster tracking
    private Vector3[] boosterBaseScales;
    private bool boostersEnlarged;     // true during charges

    // Charge tracking
    private bool charging;             // Dynamic charge in progress (wall detection active)
    private bool dealingDamage;        // any charge in progress (touching the player hurts them)
    private bool wallHit;
    private bool hitPlayerThisCharge;
    private Vector2 chargeDir;

    // Desperate patrol tracking
    private int burstShotsLeft;
    private float burstShotTimer;
    private float burstTimer;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        bossCollider = GetComponent<CircleCollider2D>();
        health = GetComponent<BossHealth>();

        rb.bodyType = RigidbodyType2D.Kinematic; // Must only become Dynamic during a CHARGE ATTACK
        rb.gravityScale = 0f;
        rb.mass = 1000f;                         // Big Mass so while Dynamic, nothing can push it
        rb.linearDamping = 0f;
        rb.freezeRotation = true;                // only code can rotate boss
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        bossRadius = bossCollider.bounds.extents.x; // For the charged Boxcasts

        // Always start facing exactly one of the four cardinal directions. This is the default facing.
        facingZ = Mathf.Round(rb.rotation / 90f) * 90f;
        defaultFacingZ = facingZ;
        rb.rotation = facingZ;

        // Remember each booster's normal size so it can return to it after a charge attack
        boosterBaseScales = new Vector3[boosters.Length];
        for (int i = 0; i < boosters.Length; i++)
        {
            if (boosters[i] != null) boosterBaseScales[i] = boosters[i].transform.localScale;
        }

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        if (playerHealth == null && player != null)
            playerHealth = player.GetComponentInParent<PlayerHealth>();

        activeSummons.Clear();
        burstTimer = desperateBurstInterval;
        woken = startActive;

        //DEBUGGING
        if (!IsReady(State.MultiCharge))
            Debug.LogWarning("BossBehavior: Arena Center is not assigned, so ATTACK: MULTICHARGE can't run.", this);
        if (!IsReady(State.Summon))
            Debug.LogWarning("BossBehavior: ATTACK: SUMMON is disabled (needs at least one Enemy Set and one Spawn Point).", this);
        if (!IsReady(State.BulletRain))
            Debug.LogWarning("BossBehavior: ATTACK: BULLET RAIN is disabled (needs two Rain Points).", this);
    }

    private void OnEnable()
    {
        health.Died += OnDied;
    }

    private void OnDisable()
    {
        health.Died -= OnDied;
    }

    private void Start() => StartCoroutine(MainRoutine());

    /// Starts the fight if Start Active is off (call it from an arena trigger).
    public void Wake() => woken = true;

    private void SetState(State next)
    {
        state = next;
        StateChanged?.Invoke(next);
    }

    // ------------------------------------------------------------ main routine

    private IEnumerator MainRoutine()
    {
        SetState(State.Idle);
        int idleIndex = 0;
        while (!woken)
        {
            if (rainPoints != null && rainPoints.Length >= 2 && rainPoints[0] != null && rainPoints[1] != null)
            {
                if (StepToward(rainPoints[idleIndex].position, patrolSpeed))
                    idleIndex = (idleIndex + 1) % 2;

                SetBoosters(moveDir);
                TurnToAngle(defaultFacingZ);
            }

            yield return fixedWait;
        }

        State previous = State.Patrol; // "no attack yet"

        while (true)
        {
            SetState(State.Patrol);
            yield return StartCoroutine(PatrolRoutine());

            State attack = (forceAttack != State.Patrol && IsReady(forceAttack))
                ? forceAttack
                : PickAttack(previous);

            while (true)
            {
                previous = attack;
                SetState(attack);
                yield return StartCoroutine(RunAttack(attack));

                // Summon never returns to patrol: it flows straight into another attack
                // (this also happens when a Summon is skipped because enemies are still alive)
                if (attack != State.Summon) break;
                attack = PickAttack(State.Summon);
            }
        }
    }

    private IEnumerator RunAttack(State attack)
    {
        switch (attack)
        {
            case State.MultiCharge: return MultiChargeRoutine();
            case State.Summon: return SummonRoutine();
            default: return BulletRainRoutine();
        }
    }

    // An attack is only available if everything it needs is assigned in the inspector
    private bool IsReady(State attack)
    {
        switch (attack)
        {
            case State.MultiCharge:
                return arenaCenter != null;

            case State.Summon:
                return enemySets != null && enemySets.Length > 0 && spawnPoints != null && spawnPoints.Length > 0;

            case State.BulletRain:
                return rainPoints != null && rainPoints.Length >= 2 && rainPoints[0] != null && rainPoints[1] != null;

            default:
                return false;
        }
    }

    // Random attack, never the same one twice in a row. Summon is only offered when none of its enemies are alive.
    private State PickAttack(State exclude)
    {
        List<State> options = new List<State>();
        if (exclude != State.MultiCharge && IsReady(State.MultiCharge)) options.Add(State.MultiCharge);
        if (exclude != State.Summon && IsReady(State.Summon) && !SummonsAlive()) options.Add(State.Summon);
        if (exclude != State.BulletRain && IsReady(State.BulletRain)) options.Add(State.BulletRain);

        if (options.Count == 0) options.Add(State.MultiCharge);
        return options[Random.Range(0, options.Count)];
    }

    // Removes dead summons from the list, then reports whether any are still alive.
    // A summon counts as dead once its object is destroyed or deactivated.
    private bool SummonsAlive()
    {
        activeSummons.RemoveAll(e => e == null || !e.activeInHierarchy);
        return activeSummons.Count > 0;
    }

    // ----------------------------------------------------------------- patrol

    private IEnumerator PatrolRoutine()
    {
        if (patrolPoints.Length > 0) patrolIndex = NearestPatrolIndex();
        float timeLeft = Random.Range(minTimeBetweenAttacks, maxTimeBetweenAttacks);

        while (timeLeft > 0f)
        {
            if (patrolPoints.Length > 0 && StepToward(patrolPoints[patrolIndex].position, patrolSpeed))
                patrolIndex = (patrolIndex + 1) % patrolPoints.Length;

            SetBoosters(moveDir);

            if (health.Fraction <= desperateHealth)
            {
                // Desperate Patrol: always face the player and fire fixed bursts
                TurnToward((Vector2)player.position - rb.position);
                UpdateDesperateFire();
            }
            else
            {
                // Normal patrol: stay at (or ease back to) the default direction
                TurnToAngle(defaultFacingZ);
            }

            timeLeft -= Time.fixedDeltaTime;
            yield return fixedWait;
        }

        // Always back to the default cardinal direction before an attack starts
        StopMoving();
        while (!TurnToAngle(defaultFacingZ))
            yield return fixedWait;
    }

    private int NearestPatrolIndex()
    {
        int best = 0;
        float bestDist = float.MaxValue;
        for (int i = 0; i < patrolPoints.Length; i++)
        {
            float d = Vector2.Distance(rb.position, patrolPoints[i].position);
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    private void UpdateDesperateFire()
    {
        if (burstShotsLeft > 0)
        {
            burstShotTimer -= Time.fixedDeltaTime;
            if (burstShotTimer <= 0f)
            {
                FireAllMuzzles();
                burstShotsLeft--;
                burstShotTimer = desperateShotDelay;
                if (burstShotsLeft == 0) burstTimer = desperateBurstInterval;
            }
        }
        else
        {
            burstTimer -= Time.fixedDeltaTime;
            if (burstTimer <= 0f)
            {
                burstShotsLeft = desperateBurstSize;
                burstShotTimer = 0f;
            }
        }
    }

    // ---------------------------------------------------- attack 1: multi charge

    private IEnumerator MultiChargeRoutine()
    {
        StopMoving();
        yield return new WaitForSeconds(castPause);

        // Charge 1: toward whichever lane the player is in
        yield return StartCoroutine(ChargeRoutine(ChooseCastDirection()));

        // Charges 2 and 3: aimed at where the player is when the boss launches
        for (int i = 0; i < 2; i++)
            yield return StartCoroutine(AimedChargeRoutine());

        // Final charge: back to the middle of the arena, then explode
        yield return new WaitForSeconds(aimTime);
        yield return StartCoroutine(CenterChargeRoutine());

        Explode();
        if (!hitPlayerThisCharge && DamageBoss(explosionMissDamage)) yield break;

        yield return new WaitForSeconds(postExplosionDelay);
    }

    // Four lane boxes (up, right, down, left). The lane that reaches the player first wins.
    private Vector2 ChooseCastDirection()
    {
        float side = bossRadius * 2f * castBoxScale;
        Vector2 boxSize = new Vector2(side, side);
        int mask = playerLayer.value | wallsLayer.value;

        float bestDist = float.MaxValue;
        List<Vector2> best = new List<Vector2>();

        foreach (Vector2 dir in CardinalDirs)
        {
            RaycastHit2D hit = Physics2D.BoxCast(rb.position, boxSize, 0f, dir, castRange, mask);
            if (hit.collider == null) continue;
            if (hit.collider.GetComponentInParent<PlayerHealth>() == null) continue; // a wall is in the way first

            if (hit.distance < bestDist - castTieTolerance)
            {
                bestDist = hit.distance;
                best.Clear();
                best.Add(dir);
            }
            else if (hit.distance <= bestDist + castTieTolerance)
            {
                best.Add(dir); // tie: picked randomly below
            }
        }

        if (best.Count > 0) return best[Random.Range(0, best.Count)];

        // Player isn't in any lane: use the axis they're farthest along
        return Cardinal((Vector2)player.position - rb.position);
    }

    private IEnumerator AimedChargeRoutine()
    {
        Vector2 dir = DirectionToPlayer();

        // Booster flares toward the player until the moment of launch (normal size)
        for (float t = 0f; t < aimTime; t += Time.deltaTime)
        {
            dir = DirectionToPlayer();
            SetBoosters(dir);
            yield return null;
        }

        yield return StartCoroutine(ChargeRoutine(dir));
    }

    private Vector2 DirectionToPlayer()
    {
        Vector2 delta = (Vector2)player.position - rb.position;
        return cardinalAimedCharges ? Cardinal(delta) : delta.normalized;
    }

    // The charge itself: Dynamic body, accelerating velocity, physics stops it at the wall.
    private IEnumerator ChargeRoutine(Vector2 dir)
    {
        chargeDir = dir;
        hitPlayerThisCharge = false;
        wallHit = false;
        charging = true;
        dealingDamage = true;
        boostersEnlarged = true;   // the active booster grows for the duration of the charge
        SetBoosters(dir);

        rb.bodyType = RigidbodyType2D.Dynamic;

        float t = 0f;
        float stalled = 0f;
        float lastSpeed = 0f;
        Vector2 lastPos = rb.position;

        while (!wallHit && t < maxChargeTime)
        {
            // Blocked by something that isn't a wall (e.g. the player pinned against one) Then the charge is over.
            if (t > 0f)
            {
                float moved = Vector2.Dot(rb.position - lastPos, dir);
                bool blocked = moved < lastSpeed * Time.fixedDeltaTime * 0.3f;
                stalled = blocked ? stalled + Time.fixedDeltaTime : 0f;
                if (stalled >= stallTime) break;
            }

            lastPos = rb.position;
            lastSpeed = ChargeSpeed(t);
            rb.linearVelocity = dir * lastSpeed;
            t += Time.fixedDeltaTime;
            CheckPlayerContact();
            yield return fixedWait;
        }

        charging = false;
        dealingDamage = false;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
        rb.bodyType = RigidbodyType2D.Kinematic;
        boostersEnlarged = false;  // booster returns to normal size
        StopMoving();

        // Slamming into a wall hurts the boss, unless this charge hit the player first
        if (wallHit && !hitPlayerThisCharge && DamageBoss(wallHitDamage)) yield break;
    }

    // Final charge of Multi Charge: accelerates in straight paths to the arena center
    private IEnumerator CenterChargeRoutine()
    {
        hitPlayerThisCharge = false;
        dealingDamage = true;
        boostersEnlarged = true;

        float t = 0f;
        while (!StepToward(arenaCenter.position, ChargeSpeed(t)))
        {
            t += Time.fixedDeltaTime;
            SetBoosters(moveDir);
            CheckPlayerContact();
            yield return fixedWait;
        }

        dealingDamage = false;
        boostersEnlarged = false;
        StopMoving();
    }

    private float ChargeSpeed(float t)
    {
        float k = Mathf.Clamp01(t / chargeAccelTime);
        return Mathf.Lerp(chargeStartSpeed, chargeMaxSpeed, k * k); // slow at first, then quickly fast
    }

    // Backup for the collision check below (e.g. when both bodies are kinematic and no collision events fire)
    private void CheckPlayerContact()
    {
        if (Vector2.Distance(rb.position, player.position) <= hitDistance)
            DamagePlayer();
    }

    // The player is damaged at most once per charge
    private void DamagePlayer()
    {
        if (hitPlayerThisCharge || playerHealth == null) return;

        hitPlayerThisCharge = true;
        playerHealth.TakeDamage(chargeDamage);
    }

    // Called by Unity when the boss touches something
    private void OnCollisionEnter2D(Collision2D collision) => HandleContact(collision);

    private void OnCollisionStay2D(Collision2D collision) => HandleContact(collision);

    private void HandleContact(Collision2D collision)
    {
        // Touching the player during a charge hurts them
        if (dealingDamage && collision.collider.GetComponentInParent<PlayerHealth>() != null)
            DamagePlayer();

        CheckWallContact(collision);
    }

    private void CheckWallContact(Collision2D collision)
    {
        if (!charging || wallHit) return;
        if ((wallsLayer.value & (1 << collision.gameObject.layer)) == 0) return;

        // Only count a hit that is in FRONT of the boss (not behind it at launch, not scraping along its side)
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector2 toContact = collision.GetContact(i).point - rb.position;
            if (Vector2.Dot(toContact, chargeDir) > bossRadius * 0.5f)
            {
                wallHit = true;
                return;
            }
        }
    }

    // ------------------------------------------------------- attack 2: summon

    private IEnumerator SummonRoutine()
    {
        // Enemies from the last summon are still alive: skip everything (no spin, no boosters)
        // and let the main routine go straight to a follow-up attack.
        if (SummonsAlive()) yield break;

        EnemySet set = enemySets[Random.Range(0, enemySets.Length)];
        if (set.enemies == null || set.enemies.Length == 0) yield break;

        // Stop, light every booster, and spin 360 degrees once while the enemies appear
        StopMoving();
        SetAllBoosters(true);

        int count = set.enemies.Length;
        float spinTime = Mathf.Max(summonSpinTime, count * spawnInterval); // done when the last enemy is out
        float startZ = facingZ;
        float t = 0f;
        int spawned = 0;

        while (t < spinTime)
        {
            t += Time.fixedDeltaTime;
            rb.rotation = startZ + 360f * Mathf.Clamp01(t / spinTime);

            // One enemy every spawnInterval, the first one right away
            while (spawned < count && t >= spawned * spawnInterval)
            {
                SpawnEnemy(set.enemies[spawned], spawned);
                spawned++;
            }

            yield return fixedWait;
        }

        rb.rotation = facingZ;
        SetAllBoosters(false);
    }

    private void SpawnEnemy(GameObject prefab, int index)
    {
        if (prefab == null) return;

        Transform point = spawnPoints[index % spawnPoints.Length]; // cycles through the spawn points
        GameObject enemy = Instantiate(prefab, point.position, Quaternion.identity);
        IgnoreCollisionsWith(enemy); // so a charge can't be blocked by its own summons
        activeSummons.Add(enemy);

        if (spawnEffectPrefab != null)
        {
            GameObject effect = Instantiate(spawnEffectPrefab, point.position, Quaternion.identity);
            Destroy(effect, spawnEffectLifetime);
        }
    }

    // --------------------------------------------------- attack 3: bullet rain

    private IEnumerator BulletRainRoutine()
    {
        // 1) Go to one of the two side waypoints
        int pick = Random.Range(0, 2);
        Vector2 spot = rainPoints[pick].position;
        Vector2 other = rainPoints[1 - pick].position;

        while (!StepToward(spot, repositionSpeed))
        {
            SetBoosters(moveDir);
            yield return fixedWait;
        }
        StopMoving();

        // 2) Turn to face the other waypoint
        Vector2 toOther = other - spot;
        while (!TurnToward(toOther))
            yield return fixedWait;

        // 3) All boosters on, all muzzles firing, sweeping a small arc: center, one side, center, other side
        SetAllBoosters(true);
        float t = 0f;
        float fireTimer = 0f;
        while (t < rainDuration)
        {
            t += Time.fixedDeltaTime;
            rb.rotation = facingZ + rainSweepAngle * Mathf.Sin(2f * Mathf.PI * t / rainDuration);

            fireTimer -= Time.fixedDeltaTime;
            if (fireTimer <= 0f)
            {
                FireAllMuzzles();
                fireTimer = rainFireInterval;
            }
            yield return fixedWait;
        }
        rb.rotation = facingZ;

        // 4) Only the exhaust booster stays lit, then charge across the arena
        Vector2 dir = Cardinal(toOther);
        SetBoosters(dir);
        yield return new WaitForSeconds(rainChargePause);
        yield return StartCoroutine(ChargeRoutine(dir));

        // 5) Explosion at the wall, whether or not the charge hit the player
        Explode();
    }

    private void FireAllMuzzles()
    {
        if (bulletPrefab == null) return;

        foreach (Transform muzzle in muzzles)
        {
            if (muzzle == null) continue;

            Vector2 dir = muzzle.up;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f; // bullet's "up" points along the shot
            LaserBullet bullet = Instantiate(bulletPrefab, muzzle.position, Quaternion.Euler(0f, 0f, angle));
            bullet.Launch(bulletSpeed);
        }
    }

    // ------------------------------------------------------------------ death

    private void OnDied()
    {
        SetState(State.Dying);
        StopAllCoroutines();
        StartCoroutine(DeathRoutine());
    }

    private IEnumerator DeathRoutine()
    {
        charging = false;
        dealingDamage = false;
        boostersEnlarged = false;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.rotation = facingZ; // undo any spin or sweep that was interrupted

        // Go to the middle of the arena
        while (!StepToward(arenaCenter.position, deathMoveSpeed))
        {
            SetBoosters(moveDir);
            yield return fixedWait;
        }
        StopMoving();

        yield return new WaitForSeconds(deathDelay);

        Explode();
        SetState(State.Dead);
        Destroy(gameObject);
        yield return new WaitForSeconds(1);
    }

    // ---------------------------------------------------------------- helpers

    // Returns true if that damage killed the boss (callers should stop their routine)
    private bool DamageBoss(int amount)
    {
        health.TakeDamage(amount);
        return state == State.Dying;
    }

    private void Explode()
    {
        if (explosionPrefab != null)
            Instantiate(explosionPrefab, transform.position, Quaternion.identity);
        Instantiate(explosionPrefab, transform.position + new Vector3(1f, 1f, 0f), Quaternion.identity);
        Instantiate(explosionPrefab, transform.position + new Vector3(-1f, 1f, 0f), Quaternion.identity);
        Instantiate(explosionPrefab, transform.position + new Vector3(0f, -1f, 0f), Quaternion.identity);
    }

    // One kinematic step toward a point, in straight cardinal legs (horizontal first, then vertical).
    // Returns true once it has arrived.
    private bool StepToward(Vector2 target, float speed)
    {
        Vector2 delta = target - rb.position;
        Vector2 dir;
        float remaining;

        if (Mathf.Abs(delta.x) > ArriveEpsilon)
        {
            dir = new Vector2(Mathf.Sign(delta.x), 0f);
            remaining = Mathf.Abs(delta.x);
        }
        else if (Mathf.Abs(delta.y) > ArriveEpsilon)
        {
            dir = new Vector2(0f, Mathf.Sign(delta.y));
            remaining = Mathf.Abs(delta.y);
        }
        else
        {
            moveDir = Vector2.zero;
            return true;
        }

        rb.MovePosition(rb.position + dir * Mathf.Min(speed * Time.fixedDeltaTime, remaining));
        moveDir = dir;
        return false;
    }

    private void StopMoving()
    {
        moveDir = Vector2.zero;
        SetBoosters(Vector2.zero);
    }

    // Rotates at turnSpeed toward an angle. Returns true once there.
    private bool TurnToAngle(float target)
    {
        facingZ = Mathf.MoveTowardsAngle(facingZ, target, turnSpeed * Time.fixedDeltaTime);
        rb.rotation = facingZ;
        return Mathf.Abs(Mathf.DeltaAngle(facingZ, target)) < 0.01f;
    }

    // Rotates toward the cardinal direction closest to dir. Returns true once there.
    private bool TurnToward(Vector2 dir)
    {
        Vector2 c = Cardinal(dir);
        return TurnToAngle(Mathf.Atan2(c.y, c.x) * Mathf.Rad2Deg - 90f); // the boss's front is its up axis
    }

    private static Vector2 Cardinal(Vector2 v)
    {
        return Mathf.Abs(v.x) >= Mathf.Abs(v.y)
            ? new Vector2(Mathf.Sign(v.x), 0f)
            : new Vector2(0f, Mathf.Sign(v.y));
    }

    // Lights the booster on the side opposite to the travel direction.
    // Pass zero to turn all of them off. The lit booster is enlarged while a charge is running.
    private void SetBoosters(Vector2 travelDir)
    {
        int active = -1;
        if (travelDir != Vector2.zero)
        {
            Vector2 local = transform.InverseTransformDirection(-travelDir); // measured in the boss's own rotated space to get back booster.
            active = Mathf.Abs(local.x) > Mathf.Abs(local.y)
                ? (local.x > 0f ? 1 : 3)   // Right : Left
                : (local.y > 0f ? 0 : 2);  // Up : Down
        }

        for (int i = 0; i < boosters.Length; i++)
        {
            if (boosters[i] == null) continue;

            bool isOn = i == active;
            boosters[i].SetActive(isOn);
            boosters[i].transform.localScale = (isOn && boostersEnlarged)
                ? boosterBaseScales[i] * boosterChargeScale
                : boosterBaseScales[i];
        }
    }

    private void SetAllBoosters(bool on)
    {
        for (int i = 0; i < boosters.Length; i++)
        {
            if (boosters[i] == null) continue;

            boosters[i].SetActive(on);
            boosters[i].transform.localScale = boosterBaseScales[i];
        }
    }

    private void IgnoreCollisionsWith(GameObject other)
    {
        Collider2D[] theirs = other.GetComponentsInChildren<Collider2D>();
        foreach (Collider2D mine in GetComponentsInChildren<Collider2D>())
        {
            foreach (Collider2D their in theirs)
                Physics2D.IgnoreCollision(mine, their);
        }
    }

    // ----------------------------------------------------------------- gizmos

    private void OnDrawGizmosSelected()
    {
        Vector3 pos = transform.position;
        Collider2D col = GetComponent<Collider2D>();
        float size = col != null ? col.bounds.size.x : 1f;

        // Charge hit range (red)
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(pos, hitDistance);

        // Multi Charge lane boxes (orange)
        Gizmos.color = new Color(1f, 0.5f, 0f);
        float side = size * castBoxScale;
        foreach (Vector2 dir in CardinalDirs)
        {
            Vector3 center = pos + (Vector3)(dir * (castRange * 0.5f));
            Vector3 box = Mathf.Abs(dir.x) > 0f
                ? new Vector3(castRange + side, side, 0f)
                : new Vector3(side, castRange + side, 0f);
            Gizmos.DrawWireCube(center, box);
        }

        // Patrol loop (cyan)
        Gizmos.color = Color.cyan;
        if (patrolPoints != null)
        {
            for (int i = 0; i < patrolPoints.Length; i++)
            {
                if (patrolPoints[i] == null) continue;
                Gizmos.DrawWireSphere(patrolPoints[i].position, 0.3f);

                Transform next = patrolPoints[(i + 1) % patrolPoints.Length];
                if (next != null) Gizmos.DrawLine(patrolPoints[i].position, next.position);
            }
        }

        // Bullet Rain waypoints (yellow)
        Gizmos.color = Color.yellow;
        if (rainPoints != null)
        {
            foreach (Transform p in rainPoints)
            {
                if (p != null) Gizmos.DrawWireSphere(p.position, 0.4f);
            }
            if (rainPoints.Length >= 2 && rainPoints[0] != null && rainPoints[1] != null)
                Gizmos.DrawLine(rainPoints[0].position, rainPoints[1].position);
        }

        // Summon spawn points (magenta)
        Gizmos.color = Color.magenta;
        if (spawnPoints != null)
        {
            foreach (Transform s in spawnPoints)
            {
                if (s != null) Gizmos.DrawWireSphere(s.position, 0.4f);
            }
        }

        // Arena center (green)
        if (arenaCenter != null)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(arenaCenter.position, 0.5f);
        }

        // Muzzles (white, with shot direction)
        Gizmos.color = Color.white;
        if (muzzles != null)
        {
            foreach (Transform m in muzzles)
            {
                if (m == null) continue;
                Gizmos.DrawWireSphere(m.position, 0.1f);
                Gizmos.DrawLine(m.position, m.position + m.up * 0.8f);
            }
        }
    }
}