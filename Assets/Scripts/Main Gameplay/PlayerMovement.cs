using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private float sprintMultiplier = 2f;

    [Header("Rotation Settings")]
    [SerializeField] private float rotationSpeed = 12f;

    [SerializeField] private Camera targetCamera;

    [Header("Level World Edges (Not Camera Center)")]
    [SerializeField] private float leftEdge = -8.84f;
    [SerializeField] private float rightEdge = 20f;
    [SerializeField] private float bottomEdge = -10f;
    [SerializeField] private float topEdge = 10f;

    [Header("Jet Sprint Settings")]
    [SerializeField] private float sprintBurstSpeed = 4f;
    [SerializeField] private float sprintCruiseSpeed = 3f;
    [SerializeField] private float burstDecayRate = 0.5f;

    private float sprintTimer;
    private bool wasSprinting;

    private PlayerControl controls;
    private Rigidbody2D rb;
    private Vector2 moveInput;
    private bool isSprinting;
    private readonly List<Collider2D> overlappingEnemies = new List<Collider2D>();

    private void Awake()
    {
        controls = new PlayerControl();
        rb = GetComponent<Rigidbody2D>();

        if (targetCamera == null)
            targetCamera = Camera.main;
    }

    private void OnEnable()
    {
        controls.Player.Enable();
    }

    private void OnDisable()
    {
        controls.Player.Disable();
    }

    private void Update()
    {
        moveInput = controls.Player.Move.ReadValue<Vector2>();
        isSprinting = controls.Player.Jump.IsPressed();
    }

    private void FixedUpdate()
    {
        bool hasMoveInput = moveInput.sqrMagnitude > 0.0001f;

        if (isSprinting && !wasSprinting)
        {
            sprintTimer = 0f;
        }
        wasSprinting = isSprinting;

        float targetSpeed;
        if (isSprinting)
        {
            sprintTimer += Time.fixedDeltaTime;
            // Decays exponentially from burst speed toward cruise speed
            float decayFactor = 1f - Mathf.Exp(-burstDecayRate * sprintTimer);
            targetSpeed = Mathf.Lerp(sprintBurstSpeed, sprintCruiseSpeed, decayFactor);
        }
        else
        {
            sprintTimer = 0f;
            targetSpeed = hasMoveInput ? moveSpeed : 0.2f;
        }

        Vector2 moveDir = hasMoveInput
        ? moveInput.normalized
        : ((Vector2)transform.up).normalized;
        rb.linearVelocity = moveDir * targetSpeed;

        if (hasMoveInput)
        {
            // Assumes character's local +Y ("up") points forward; change Vector2.up to Vector2.right if +X is forward
            float targetAngle = Mathf.Atan2(moveInput.y, moveInput.x) * Mathf.Rad2Deg - 90f;
            float newAngle = Mathf.LerpAngle(rb.rotation, targetAngle, rotationSpeed * Time.fixedDeltaTime);
            rb.MoveRotation(newAngle);
        }

        // PreventSolidOverlap();
    }

    private void LateUpdate()
    {
        if (targetCamera != null)
        {
            CameraFollow();
        }
    }

    private void CameraFollow()
    {
        //CLAMPER
        float halfHeight = targetCamera.orthographicSize;
        float halfWidth = halfHeight * targetCamera.aspect;

        float minCenterX = leftEdge + halfWidth;
        float maxCenterX = rightEdge - halfWidth;
        float minCenterY = bottomEdge + halfHeight;
        float maxCenterY = topEdge - halfHeight;

        float camX = Mathf.Clamp(transform.position.x, minCenterX, maxCenterX);
        float camY = Mathf.Clamp(transform.position.y, minCenterY, maxCenterY);

        targetCamera.transform.position = new Vector3(
            camX,
            camY,
            targetCamera.transform.position.z
        );
    }

    #region == CLIPPING PREVENTION ==

    [Header("Solid Overlap Prevention")]
    [SerializeField] private Collider2D bodyCollider;
    [SerializeField] private float solidCheckRadius = 0.25f;
    [SerializeField] private float depenetratePadding = 0.03f;

    private readonly Collider2D[] overlapBuffer = new Collider2D[16];
    private Vector2 lastSafePosition;
    private bool hasSafePosition;

    private void PreventSolidOverlap()
    {
        if (bodyCollider == null)
        {
            bodyCollider = GetComponent<Collider2D>();
            if (bodyCollider == null)
                return;
        }

        Vector2 currentPos = rb.position;

        // 1. Push out of any overlapping non-trigger collider along the separation normal
        ContactFilter2D filter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int hitCount = bodyCollider.Overlap(filter, overlapBuffer);

        for (int i = 0; i < hitCount; i++)
        {
            Collider2D otherCol = overlapBuffer[i];
            overlapBuffer[i] = null;

            if (otherCol == null || otherCol == bodyCollider || otherCol.isTrigger)
                continue;

            if (otherCol.transform.IsChildOf(transform) || transform.IsChildOf(otherCol.transform))
                continue;

            ColliderDistance2D dist = bodyCollider.Distance(otherCol);
            if (dist.isOverlapped)
            {
                // dist.normal points from bodyCollider toward otherCol, so push opposite
                Vector2 pushOut = -dist.normal * (Mathf.Abs(dist.distance) + depenetratePadding);
                currentPos += pushOut;
                rb.position = currentPos;
            }
        }

        // 2. Fallback to last known safe position if still overlapping any solid collider
        ContactFilter2D circleFilter = new ContactFilter2D
        {
            useLayerMask = false,
            useTriggers = false
        };

        int circleHits = Physics2D.OverlapCircle(currentPos, solidCheckRadius, circleFilter, overlapBuffer);
        bool stillOverlapping = false;

        for (int i = 0; i < circleHits; i++)
        {
            Collider2D col = overlapBuffer[i];
            overlapBuffer[i] = null;

            if (col == null || col == bodyCollider || col.isTrigger)
                continue;

            if (col.transform.IsChildOf(transform) || transform.IsChildOf(col.transform))
                continue;

            stillOverlapping = true;
        }

        if (stillOverlapping)
        {
            if (hasSafePosition)
            {
                rb.position = lastSafePosition;
                rb.linearVelocity = Vector2.zero;
            }
        }
        else
        {
            lastSafePosition = currentPos;
            hasSafePosition = true;
        }
    }

    #endregion == CLIPPING PREVENTION ==
}