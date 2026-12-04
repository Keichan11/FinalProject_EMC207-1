using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(Rigidbody2D))]
public class DroneBehaviour : MonoBehaviour
{
    private enum States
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

    [Header("State (for debug only!)")]
    [SerializeField] private States State = States.Patrol;

    [Header("Target & Damage")]
    [SerializeField] private Transform Player;
    [SerializeField] private PlayerHealth PlayerHealth;
    [SerializeField] private int ContactDamage = 15;
    [SerializeField] private float HitDistance = 0.8f;
    [SerializeField] private float KnockbackSpeed = 8f;
    [SerializeField] private float KnockbackDuration = 0.2f;
    private Vector2 knockbackVelocity;

    [Header("Patrol")]
    [SerializeField] private Transform[] PatrolPoints;
    [Tooltip("ON: loop back to first point. OFF: walk the points in reverse.")]
    [SerializeField] private bool LoopPatrol = true;
    [SerializeField] private float RandomPatrolRadius = 5f;
    [SerializeField] private float PatrolSpeed = 3.5f;
    [SerializeField] private float WaypointReachDistance = 0.35f;

    [Header("Vision")]
    [SerializeField] private LayerMask WallsLayer;
    [SerializeField] private float VisionRadius = 7f;
    [SerializeField, Range(1f, 360f)] private float VisionAngle = 90f;
    [SerializeField] private Vector2 FacingDirection = Vector2.up;

    [Header("Alert")]
    [SerializeField] private float AlertFreezeTime = 1f;
    [SerializeField] private float AlertSpeed = 4.2f;
    [SerializeField] private float AlertSearchTime = 4f;
    [SerializeField] private float LookSweepAngle = 45f;
    [SerializeField] private float LookSweepSpeed = 3f;
    [SerializeField] private float TimeSeenToAttack = 1.25f;

    [Header("Attack")]
    [SerializeField] private float AttackSpeed = 4.7f;
    [SerializeField] private float AttackVisionMultiplier = 2f;
    [SerializeField] private float LostSightTime = 2.5f;
    [SerializeField] private float AttackLookTime = 1f;

    private NavMeshAgent agent;
    private Rigidbody2D rb;
    private Vector2 lastKnownPlayerPos;
    private float timer;       // general purpose countdown
    private float seenTimer;
    private float lostTimer;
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

        if (Player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) Player = p.transform;
        }
        if (PlayerHealth == null && Player != null)
            PlayerHealth = Player.GetComponentInParent<PlayerHealth>();
    }

    private void Start() => EnterPatrol(false);

    private void Update()
    {
        switch (State)
        {
            case States.Patrol:
                if (CanSee(VisionRadius)) EnterAlert();
                else UpdatePatrol();
                break;

            case States.AlertFreeze:
            case States.AlertChase:
            case States.AlertSearch:
            case States.AlertLook:
                UpdateAlert();
                break;

            case States.AttackChase: UpdateAttackChase(); break;
            case States.AttackLook: UpdateAttackLook(); break;
            case States.Knockback: UpdateKnockback(); break;
        }

        UpdateFacing();
    }

    // ----------------------------------------------------------------- patrol

    private void EnterPatrol(bool goToNearestPoint)
    {
        State = States.Patrol;
        agent.speed = PatrolSpeed;
        agent.stoppingDistance = WaypointReachDistance;
        seenTimer = 0f;

        if (goToNearestPoint && PatrolPoints.Length > 0)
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
        if (PatrolPoints.Length > 0)
        {
            SetDestination(PatrolPoints[patrolIndex].position);
            return;
        }

        // No patrol points: wander randomly within radius
        for (int i = 0; i < 10; i++)
        {
            Vector3 candidate = transform.position + (Vector3)(Random.insideUnitCircle * RandomPatrolRadius);
            if (SetDestination(candidate)) return;
        }
    }

    private void AdvancePatrolPoint()
    {
        int count = PatrolPoints.Length;
        if (count <= 1) { patrolIndex = 0; return; }

        if (LoopPatrol)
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

        for (int i = 0; i < PatrolPoints.Length; i++)
        {
            float d = Vector2.Distance(transform.position, PatrolPoints[i].position);
            if (d >= bestDist) continue;

            if (NavMesh.SamplePosition(PatrolPoints[i].position, out NavMeshHit hit, 2f, NavMesh.AllAreas)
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
        State = States.AlertFreeze;
        timer = AlertFreezeTime;
        seenTimer = 0f;
        agent.ResetPath();
        agent.speed = AlertSpeed;
        agent.stoppingDistance = HitDistance; // don't walk into the player
        lastKnownPlayerPos = Player.position;
        FacingDirection = ((Vector2)Player.position - (Vector2)transform.position).normalized;
    }

    private void UpdateAlert()
    {
        bool sees = CanSee(VisionRadius);

        if (sees)
        {
            lastKnownPlayerPos = Player.position;
            seenTimer += Time.deltaTime;
            if (seenTimer >= TimeSeenToAttack) { EnterAttack(); return; }
        }
        else
        {
            seenTimer = Mathf.Max(0f, seenTimer - Time.deltaTime * 0.5f);
        }

        switch (State)
        {
            case States.AlertFreeze:
                timer -= Time.deltaTime;
                if (timer <= 0f) State = States.AlertChase;
                break;

            case States.AlertChase:
                if (sees)
                {
                    SetDestination(Player.position);
                }
                else
                {
                    SetDestination(lastKnownPlayerPos);
                    State = States.AlertSearch;
                }
                break;

            case States.AlertSearch:
                if (sees) State = States.AlertChase;
                else if (Arrived()) StartLooking(States.AlertLook, AlertSearchTime);
                break;

            case States.AlertLook:
                if (sees) { State = States.AlertChase; break; }
                timer -= Time.deltaTime;
                Sweep(AlertSearchTime - timer);
                if (timer <= 0f) EnterPatrol(true);
                break;
        }
    }

    // ----------------------------------------------------------------- attack

    private void EnterAttack()
    {
        State = States.AttackChase;
        lostTimer = 0f;
        agent.speed = AttackSpeed;
        agent.stoppingDistance = HitDistance;
    }

    private void UpdateAttackChase()
    {
        bool sees = CanSee(VisionRadius * AttackVisionMultiplier);

        if (sees)
        {
            lostTimer = 0f;
            lastKnownPlayerPos = Player.position;
            SetDestination(Player.position);
        }
        else
        {
            lostTimer += Time.deltaTime;
            SetDestination(lastKnownPlayerPos);

            if (lostTimer >= LostSightTime)
            {
                StartLooking(States.AttackLook, AttackLookTime);
                return;
            }
        }

        // Distance check instead of collision callbacks to prevent weird clipping.
        if (Vector2.Distance(transform.position, Player.position) <= HitDistance + 0.05f)
            HitPlayer();
    }

    private void UpdateAttackLook()
    {
        if (CanSee(VisionRadius * AttackVisionMultiplier))
        {
            lostTimer = 0f;
            State = States.AttackChase;
            return;
        }

        timer -= Time.deltaTime;
        Sweep(AttackLookTime - timer);
        if (timer <= 0f) EnterPatrol(true);
    }

    private void HitPlayer()
    {
        if (PlayerHealth != null) PlayerHealth.TakeDamage(ContactDamage);

        Vector2 away = ((Vector2)transform.position - (Vector2)Player.position).normalized;
        if (away == Vector2.zero) away = -FacingDirection;

        // Agent off, physics pushes the mob back
        State = States.Knockback;
        timer = KnockbackDuration;
        agent.enabled = false;
        knockbackVelocity = away * KnockbackSpeed;
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.linearVelocity = knockbackVelocity;
    }

    private void UpdateKnockback()
    {
        timer -= Time.deltaTime;
        if (timer > 0f)
        {
            rb.linearVelocity = knockbackVelocity; // overwrites any velocity the player added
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

    private void StartLooking(States lookState, float duration)
    {
        State = lookState;
        timer = duration;
        lookBaseAngle = Mathf.Atan2(FacingDirection.y, FacingDirection.x) * Mathf.Rad2Deg;
        agent.ResetPath();
    }

    private void Sweep(float elapsed)
    {
        float angle = lookBaseAngle + Mathf.Sin(elapsed * LookSweepSpeed) * LookSweepAngle;
        float rad = angle * Mathf.Deg2Rad;
        FacingDirection = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
    }

    private void UpdateFacing()
    {
        if (agent.enabled && agent.velocity.sqrMagnitude > 0.02f)
            FacingDirection = ((Vector2)agent.velocity).normalized;

        float angle = Mathf.Atan2(FacingDirection.y, FacingDirection.x) * Mathf.Rad2Deg - 90f;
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
        if (Player == null) return false;

        Vector2 toPlayer = (Vector2)Player.position - (Vector2)transform.position;
        float dist = toPlayer.magnitude;
        if (dist > radius || dist < 0.0001f) return false;

        Vector2 dir = toPlayer / dist;
        if (Vector2.Angle(FacingDirection, dir) > VisionAngle * 0.5f) return false;

        return !Physics2D.Raycast(transform.position, dir, dist, WallsLayer);
    }

    private void OnDrawGizmosSelected()
    {
        bool attacking = State == States.AttackChase || State == States.AttackLook || State == States.Knockback;
        float radius = attacking ? VisionRadius * AttackVisionMultiplier : VisionRadius;
        Vector3 origin = transform.position;

        Gizmos.color = attacking ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(origin, radius);

        float facing = Mathf.Atan2(FacingDirection.y, FacingDirection.x) * Mathf.Rad2Deg;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float rad = (facing + sign * VisionAngle * 0.5f) * Mathf.Deg2Rad;
            Gizmos.DrawLine(origin, origin + new Vector3(Mathf.Cos(rad), Mathf.Sin(rad)) * radius);
        }

        if (PatrolPoints == null || PatrolPoints.Length == 0)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(origin, RandomPatrolRadius);
        }
    }
}