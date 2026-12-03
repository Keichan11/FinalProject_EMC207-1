using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(Rigidbody2D))]
public class Mob1Behavior : MonoBehaviour
{
    private enum State
    {
        Patrol,
        AlertFreeze,
        AlertChase,
        AlertSearch,
        AlertLook,
        AttackChase,
        AttackLook,
        Knockback
    }

    [Header("State (debug)")]
    [SerializeField] private State state = State.Patrol;

    [Header("Target & Damage")]
    [SerializeField] private Transform player;
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private int contactDamage = 15;
    [Tooltip("Center-to-center distance at which the mob counts as touching the player. Roughly the sum of both collider radii.")]
    [SerializeField] private float hitDistance = 0.8f;
    [SerializeField] private float knockbackSpeed = 8f;
    [SerializeField] private float knockbackDuration = 0.2f;
    private Vector2 knockbackVelocity;

    [Header("Patrol")]
    [SerializeField] private Transform[] patrolPoints;
    [Tooltip("ON: loop back to first point. OFF: walk the points in reverse.")]
    [SerializeField] private bool loopPatrol = true;
    [SerializeField] private float randomPatrolRadius = 5f;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float waypointReachDistance = 0.35f;

    [Header("Vision")]
    [SerializeField] private LayerMask wallsLayer;
    [SerializeField] private float visionRadius = 7f;
    [SerializeField, Range(1f, 360f)] private float visionAngle = 90f;
    [SerializeField] private Vector2 facingDirection = Vector2.up;

    [Header("Alert")]
    [SerializeField] private float alertFreezeTime = 1f;
    [SerializeField] private float alertSpeed = 4.2f;
    [SerializeField] private float alertSearchTime = 4f;   // look-around countdown at last known position
    [SerializeField] private float lookSweepAngle = 45f;
    [SerializeField] private float lookSweepSpeed = 3f;
    [SerializeField] private float timeSeenToAttack = 1.25f;

    [Header("Attack")]
    [SerializeField] private float attackSpeed = 4.7f;
    [SerializeField] private float attackVisionMultiplier = 2f;
    [SerializeField] private float lostSightTime = 2.5f;
    [SerializeField] private float attackLookTime = 1f;

    private NavMeshAgent agent;
    private Rigidbody2D rb;
    private Vector2 lastKnownPlayerPos;
    private float timer;       // general purpose countdown
    private float seenTimer;   // how long the player has been seen while alerted
    private float lostTimer;   // how long the player has been unseen while attacking
    private float lookBaseAngle;
    private int patrolIndex;
    private int patrolDir = 1;
    private float rotX, rotY;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = false;
        agent.updateUpAxis = false;

        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
        rb.linearDamping = 0f;
        rb.freezeRotation = true;
        rb.mass = 1000f; // the player's push becomes negligible

        rotX = transform.eulerAngles.x;
        rotY = transform.eulerAngles.y;

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        if (playerHealth == null && player != null)
            playerHealth = player.GetComponentInParent<PlayerHealth>();
    }

    private void Start() => EnterPatrol(false);

    private void Update()
    {
        switch (state)
        {
            case State.Patrol:
                if (CanSee(visionRadius)) EnterAlert();
                else UpdatePatrol();
                break;

            case State.AlertFreeze:
            case State.AlertChase:
            case State.AlertSearch:
            case State.AlertLook:
                UpdateAlert();
                break;

            case State.AttackChase: UpdateAttackChase(); break;
            case State.AttackLook: UpdateAttackLook(); break;
            case State.Knockback: UpdateKnockback(); break;
        }

        UpdateFacing();
    }

    // ----------------------------------------------------------------- patrol

    private void EnterPatrol(bool goToNearestPoint)
    {
        state = State.Patrol;
        agent.speed = patrolSpeed;
        agent.stoppingDistance = waypointReachDistance;
        seenTimer = 0f;

        if (goToNearestPoint && patrolPoints.Length > 0)
            patrolIndex = FindNearestReachablePoint();

        GoToPatrolTarget();
    }

    private void UpdatePatrol()
    {
        if (Arrived())
        {
            AdvancePatrolPoint();
            GoToPatrolTarget();
        }
    }

    private void GoToPatrolTarget()
    {
        if (patrolPoints.Length > 0)
        {
            SetDestination(patrolPoints[patrolIndex].position);
            return;
        }

        // No patrol points: wander randomly within radius
        for (int i = 0; i < 10; i++)
        {
            Vector3 candidate = transform.position + (Vector3)(Random.insideUnitCircle * randomPatrolRadius);
            if (SetDestination(candidate)) return;
        }
    }

    private void AdvancePatrolPoint()
    {
        int count = patrolPoints.Length;
        if (count <= 1) { patrolIndex = 0; return; }

        if (loopPatrol)
        {
            patrolIndex = (patrolIndex + 1) % count;
        }
        else
        {
            if (patrolIndex + patrolDir < 0 || patrolIndex + patrolDir >= count)
                patrolDir = -patrolDir;
            patrolIndex += patrolDir;
        }
    }

    private int FindNearestReachablePoint()
    {
        int best = patrolIndex;
        float bestDist = float.MaxValue;
        NavMeshPath path = new NavMeshPath();

        for (int i = 0; i < patrolPoints.Length; i++)
        {
            float d = Vector2.Distance(transform.position, patrolPoints[i].position);
            if (d >= bestDist) continue;

            if (NavMesh.SamplePosition(patrolPoints[i].position, out NavMeshHit hit, 2f, NavMesh.AllAreas)
                && agent.CalculatePath(hit.position, path)
                && path.status == NavMeshPathStatus.PathComplete)
            {
                best = i;
                bestDist = d;
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ alert

    private void EnterAlert()
    {
        state = State.AlertFreeze;
        timer = alertFreezeTime;
        seenTimer = 0f;
        agent.ResetPath();
        agent.speed = alertSpeed;
        agent.stoppingDistance = hitDistance; // don't walk into the player
        lastKnownPlayerPos = player.position;
        facingDirection = ((Vector2)player.position - (Vector2)transform.position).normalized;
    }

    private void UpdateAlert()
    {
        bool sees = CanSee(visionRadius);

        if (sees)
        {
            lastKnownPlayerPos = player.position;
            seenTimer += Time.deltaTime;
            if (seenTimer >= timeSeenToAttack) { EnterAttack(); return; }
        }
        else
        {
            seenTimer = Mathf.Max(0f, seenTimer - Time.deltaTime * 0.5f);
        }

        switch (state)
        {
            case State.AlertFreeze:
                timer -= Time.deltaTime;
                if (timer <= 0f) state = State.AlertChase;
                break;

            case State.AlertChase:
                if (sees)
                {
                    SetDestination(player.position);
                }
                else
                {
                    SetDestination(lastKnownPlayerPos);
                    state = State.AlertSearch;
                }
                break;

            case State.AlertSearch:
                if (sees) state = State.AlertChase;
                else if (Arrived()) StartLooking(State.AlertLook, alertSearchTime);
                break;

            case State.AlertLook:
                if (sees) { state = State.AlertChase; break; }
                timer -= Time.deltaTime;
                Sweep(alertSearchTime - timer);
                if (timer <= 0f) EnterPatrol(true);
                break;
        }
    }

    // ----------------------------------------------------------------- attack

    private void EnterAttack()
    {
        state = State.AttackChase;
        lostTimer = 0f;
        agent.speed = attackSpeed;
        agent.stoppingDistance = hitDistance;
    }

    private void UpdateAttackChase()
    {
        bool sees = CanSee(visionRadius * attackVisionMultiplier);

        if (sees)
        {
            lostTimer = 0f;
            lastKnownPlayerPos = player.position;
            SetDestination(player.position);
        }
        else
        {
            lostTimer += Time.deltaTime;
            SetDestination(lastKnownPlayerPos);

            if (lostTimer >= lostSightTime)
            {
                StartLooking(State.AttackLook, attackLookTime);
                return;
            }
        }

        // Distance check instead of collision callbacks (kinematic bodies don't reliably fire them)
        if (Vector2.Distance(transform.position, player.position) <= hitDistance + 0.05f)
            HitPlayer();
    }

    private void UpdateAttackLook()
    {
        if (CanSee(visionRadius * attackVisionMultiplier))
        {
            lostTimer = 0f;
            state = State.AttackChase;
            return;
        }

        timer -= Time.deltaTime;
        Sweep(attackLookTime - timer);
        if (timer <= 0f) EnterPatrol(true);
    }

    private void HitPlayer()
    {
        if (playerHealth != null) playerHealth.TakeDamage(contactDamage);

        Vector2 away = ((Vector2)transform.position - (Vector2)player.position).normalized;
        if (away == Vector2.zero) away = -facingDirection;

        // Agent off, physics pushes the mob back
        state = State.Knockback;
        timer = knockbackDuration;
        agent.enabled = false;
        knockbackVelocity = away * knockbackSpeed;
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.linearVelocity = knockbackVelocity;
    }

    private void UpdateKnockback()
    {
        timer -= Time.deltaTime;
        if (timer > 0f)
        {
            rb.linearVelocity = knockbackVelocity; // overwrite any velocity the player added
            return;
        }

        rb.linearVelocity = Vector2.zero;
        rb.bodyType = RigidbodyType2D.Kinematic;

        // Put the mob back on the NavMesh in case the push moved it off
        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
            transform.position = new Vector3(hit.position.x, hit.position.y, transform.position.z);

        agent.enabled = true;
        EnterAttack();
    }

    // ---------------------------------------------------------------- helpers

    private void StartLooking(State lookState, float duration)
    {
        state = lookState;
        timer = duration;
        lookBaseAngle = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg;
        agent.ResetPath();
    }

    private void Sweep(float elapsed)
    {
        float angle = lookBaseAngle + Mathf.Sin(elapsed * lookSweepSpeed) * lookSweepAngle;
        float rad = angle * Mathf.Deg2Rad;
        facingDirection = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
    }

    private void UpdateFacing()
    {
        if (agent.enabled && agent.velocity.sqrMagnitude > 0.02f)
            facingDirection = ((Vector2)agent.velocity).normalized;

        float angle = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg - 90f;
        transform.eulerAngles = new Vector3(rotX, rotY, angle);
    }

    private bool SetDestination(Vector3 target)
    {
        if (!agent.enabled || !NavMesh.SamplePosition(target, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            return false;
        return agent.SetDestination(hit.position);
    }

    private bool Arrived()
    {
        return !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f;
    }

    private bool CanSee(float radius)
    {
        if (player == null) return false;

        Vector2 toPlayer = (Vector2)player.position - (Vector2)transform.position;
        float dist = toPlayer.magnitude;
        if (dist > radius || dist < 0.0001f) return false;

        Vector2 dir = toPlayer / dist;
        if (Vector2.Angle(facingDirection, dir) > visionAngle * 0.5f) return false;

        return !Physics2D.Raycast(transform.position, dir, dist, wallsLayer);
    }

    private void OnDrawGizmosSelected()
    {
        bool attacking = state == State.AttackChase || state == State.AttackLook || state == State.Knockback;
        float radius = attacking ? visionRadius * attackVisionMultiplier : visionRadius;
        Vector3 origin = transform.position;

        Gizmos.color = attacking ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(origin, radius);

        float facing = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float rad = (facing + sign * visionAngle * 0.5f) * Mathf.Deg2Rad;
            Gizmos.DrawLine(origin, origin + new Vector3(Mathf.Cos(rad), Mathf.Sin(rad)) * radius);
        }

        if (patrolPoints == null || patrolPoints.Length == 0)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(origin, randomPatrolRadius);
        }
    }
}