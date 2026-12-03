using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent), typeof(Rigidbody2D))]
public class Mob2Shooter : MonoBehaviour
{
    private enum State
    { Patrol, Attack }

    [Header("State (debug)")]
    [SerializeField] private State state = State.Patrol;

    [Header("Target")]
    [SerializeField] private Transform player;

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
    [SerializeField] private float turnSpeed = 360f; // degrees per second

    [Header("Attack")]
    [Tooltip("Player must be inside this circle (center to center, world units) AND the vision cone to be shot at. Keep it <= Vision Radius x Attack Vision Multiplier.")]
    [SerializeField] private float attackRadius = 7f;
    [SerializeField] private float attackVisionMultiplier = 2f;
    [SerializeField] private float attackSpeed = 4f;
    [Tooltip("Inside this distance the mob stops moving and fires a bigger burst (focused attack). Roughly the sum of both collider radii plus a little extra.")]
    [SerializeField] private float minDistance = 1.5f;
    [Tooltip("Seconds outside the attack circle before giving up and returning to patrol.")]
    [SerializeField] private float outOfRangeTime = 3f;

    [Header("Shooting")]
    [SerializeField] private LaserBullet bulletPrefab;
    [SerializeField] private float bulletSpeed = 4f;
    [SerializeField] private int burstSize = 3;
    [Tooltip("Burst size is multiplied by this while the player is inside Min Distance (focused attack).")]
    [SerializeField] private float focusedBurstMultiplier = 2f;
    [SerializeField] private float shotDelay = 0.15f;   // between bullets in a burst
    [SerializeField] private float burstDelay = 1.2f;   // between bursts
    [Tooltip("How far in front of the mob bullets spawn (put it just past the mob's collider).")]
    [SerializeField] private float muzzleDistance = 0.6f;
    [Tooltip("Bullets spawn from. Leave empty to use Muzzle Distance in front of the mob.")]
    [SerializeField] private Transform[] muzzles;

    private const float FocusTolerance = 0.15f; // the agent stops about at minDistance, not exactly

    private NavMeshAgent agent;
    private Rigidbody2D rb;
    private int patrolIndex;
    private int patrolDir = 1;
    private float rotX, rotY;
    private float lostTimer;     // time spent outside the attack circle
    private float shootTimer;    // countdown to the next bullet
    private int shotsLeft;       // bullets remaining in the current burst
    private bool aimAtPlayer;    // true when this frame's facing is steered toward the player

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.updateRotation = false;
        agent.updateUpAxis = false;

        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic; // stays kinematic forever: nothing can push it
        rb.gravityScale = 0f;
        rb.linearDamping = 0f;
        rb.freezeRotation = true;

        rotX = transform.eulerAngles.x;
        rotY = transform.eulerAngles.y;

        if (player == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
    }

    private void Start() => EnterPatrol(false);

    private void Update()
    {
        aimAtPlayer = false;

        if (state == State.Patrol)
        {
            if (CanSee(visionRadius)) EnterAttack();
            else UpdatePatrol();
        }
        else
        {
            UpdateAttack();
        }

        UpdateFacing();
    }

    // ----------------------------------------------------------------- patrol

    private void EnterPatrol(bool goToNearestPoint)
    {
        state = State.Patrol;
        agent.speed = patrolSpeed;
        agent.stoppingDistance = waypointReachDistance;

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

    // ----------------------------------------------------------------- attack

    private void EnterAttack()
    {
        state = State.Attack;
        lostTimer = 0f;
        shotsLeft = 0;
        shootTimer = 0f; // first burst starts immediately
        agent.speed = attackSpeed;
        agent.stoppingDistance = minDistance; // agent stops on its own at minDistance, never walks into the player
    }

    private void UpdateAttack()
    {
        if (player == null) { EnterPatrol(true); return; }

        Vector2 toPlayer = (Vector2)player.position - (Vector2)transform.position;
        float dist = toPlayer.magnitude;
        bool inCircle = dist <= attackRadius;
        bool sees = CanSee(visionRadius * attackVisionMultiplier);

        // 1) Too far: walk closer. Give up after a while.
        if (!inCircle)
        {
            lostTimer += Time.deltaTime;
            if (lostTimer >= outOfRangeTime) { EnterPatrol(true); return; }

            SetDestination(player.position);
            return;
        }

        lostTimer = 0f;

        // 2) In range and in the cone: shoot.
        if (sees)
        {
            bool focused = dist <= minDistance + FocusTolerance;

            if (focused)
                agent.ResetPath();             // too close: stand still, fire bigger bursts
            else
                SetDestination(player.position); // keep closing in (stops by itself at minDistance) while shooting

            aimAtPlayer = true;
            FaceToward(toPlayer);
            UpdateShooting(focused);
        }
        // 3) In range but a wall blocks the view: repath around it.
        else if (WallBetweenPlayer())
        {
            SetDestination(player.position);
        }
        // 4) In range, nothing blocking, just not facing them: rotate.
        else
        {
            agent.ResetPath();
            aimAtPlayer = true;
            FaceToward(toPlayer);
        }
    }

    // --------------------------------------------------------------- shooting

    private void UpdateShooting(bool focused)
    {
        shootTimer -= Time.deltaTime;
        if (shootTimer > 0f) return;

        if (shotsLeft <= 0) // starting a new burst: size is decided here
            shotsLeft = Mathf.Max(1, Mathf.RoundToInt(burstSize * (focused ? focusedBurstMultiplier : 1f)));

        SpawnBullet();
        shotsLeft--;
        shootTimer = shotsLeft > 0 ? shotDelay : burstDelay;
    }

    private void SpawnBullet()
    {
        if (bulletPrefab == null) return;

        // No muzzles assigned: fire from in front of the mob along its facing direction
        if (muzzles == null || muzzles.Length == 0)
        {
            Vector2 dir = facingDirection.normalized;
            SpawnBulletAt((Vector2)transform.position + dir * muzzleDistance, dir);
            return;
        }

        // Each muzzle fires along its own up direction
        foreach (Transform muzzle in muzzles)
        {
            if (muzzle != null) SpawnBulletAt(muzzle.position, muzzle.up);
        }
    }

    private void SpawnBulletAt(Vector2 spawn, Vector2 dir)
    {
        // If a wall sits between the mob and the muzzle, spawn at the mob instead of inside the wall
        Vector2 origin = transform.position;
        if (Physics2D.Linecast(origin, spawn, wallsLayer))
            spawn = origin;

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f; // bullet's "up" points along the shot
        LaserBullet bullet = Instantiate(bulletPrefab, new Vector3(spawn.x, spawn.y, transform.position.z), Quaternion.Euler(0f, 0f, angle));
        bullet.Launch(bulletSpeed);
    }

    // ---------------------------------------------------------------- helpers

    // Smoothly rotates facingDirection toward dir.
    private void FaceToward(Vector2 dir)
    {
        if (dir.sqrMagnitude < 0.0001f) return;

        float current = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg;
        float target = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        float next = Mathf.MoveTowardsAngle(current, target, turnSpeed * Time.deltaTime) * Mathf.Deg2Rad;
        facingDirection = new Vector2(Mathf.Cos(next), Mathf.Sin(next));
    }

    private void UpdateFacing()
    {
        // When walking, face the walking direction. Otherwise the state already steered facing toward the player.
        if (!aimAtPlayer && agent.velocity.sqrMagnitude > 0.02f)
            FaceToward(agent.velocity);

        float angle = Mathf.Atan2(facingDirection.y, facingDirection.x) * Mathf.Rad2Deg - 90f;
        transform.eulerAngles = new Vector3(rotX, rotY, angle);
    }

    private bool SetDestination(Vector3 target)
    {
        if (!NavMesh.SamplePosition(target, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            return false;
        return agent.SetDestination(hit.position);
    }

    private bool Arrived()
    {
        return !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.1f;
    }

    private bool WallBetweenPlayer()
    {
        return Physics2D.Linecast(transform.position, player.position, wallsLayer);
    }

    private bool CanSee(float radius)
    {
        if (player == null) return false;

        Vector2 toPlayer = (Vector2)player.position - (Vector2)transform.position;
        float dist = toPlayer.magnitude;
        if (dist > radius || dist < 0.0001f) return false;

        if (Vector2.Angle(facingDirection, toPlayer / dist) > visionAngle * 0.5f) return false;

        return !WallBetweenPlayer();
    }

    // ----------------------------------------------------------------- gizmos

    private void OnDrawGizmosSelected()
    {
        bool attacking = state == State.Attack;
        float radius = attacking ? visionRadius * attackVisionMultiplier : visionRadius;
        Vector3 origin = transform.position;
        Vector2 forward = facingDirection.normalized;

        // Vision radius + cone (yellow normally, red while attacking)
        Gizmos.color = attacking ? Color.red : Color.yellow;
        Gizmos.DrawWireSphere(origin, radius);

        float facing = Mathf.Atan2(forward.y, forward.x) * Mathf.Rad2Deg;
        for (int sign = -1; sign <= 1; sign += 2)
        {
            float rad = (facing + sign * visionAngle * 0.5f) * Mathf.Deg2Rad;
            Gizmos.DrawLine(origin, origin + new Vector3(Mathf.Cos(rad), Mathf.Sin(rad)) * radius);
        }

        // Attack circle (orange)
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(origin, attackRadius);

        // Min distance / focused attack zone (magenta)
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(origin, minDistance);

        // Bullet spawn point (white)
        Gizmos.color = Color.white;
        Gizmos.DrawWireSphere(origin + (Vector3)(forward * muzzleDistance), 0.1f);

        // Random patrol radius (cyan)
        if (patrolPoints == null || patrolPoints.Length == 0)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(origin, randomPatrolRadius);
        }
    }
}