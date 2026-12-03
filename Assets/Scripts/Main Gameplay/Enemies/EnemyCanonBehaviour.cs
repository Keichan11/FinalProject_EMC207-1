using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class EnemyCanonBehaviour : MonoBehaviour
{
    public enum DirectionMode
    {
        AngleDegrees,   // 0 = Right, 90 = Up, 180 = Left, 270 = Down
        CustomVector,   // Custom X/Y direction in Inspector
        SpawnerRight    // Uses the spawner Transform's local right (X) axis
    }

    [Serializable]
    public struct BulletSpawnerConfig
    {
        public string label;
        public Transform spawnerPoint;
        public DirectionMode directionMode;

        [Tooltip("Used when Direction Mode is AngleDegrees")]
        public float angleDegrees;

        [Tooltip("Used when Direction Mode is CustomVector")]
        public Vector2 customDirection;

        public Vector2 GetShootDirection()
        {
            if (spawnerPoint == null)
                return Vector2.right;

            switch (directionMode)
            {
                case DirectionMode.CustomVector:
                    return customDirection.sqrMagnitude > 0.0001f
                        ? customDirection.normalized
                        : Vector2.right;

                case DirectionMode.SpawnerRight:
                    return ((Vector2)spawnerPoint.right).normalized;

                case DirectionMode.AngleDegrees:
                default:
                    float rad = angleDegrees * Mathf.Deg2Rad;
                    return new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;
            }
        }
    }

    [Header("Bullet & Spawners")]
    [SerializeField] private GameObject bulletPrefab;
    [SerializeField] private float bulletSpeed = 10f;
    [SerializeField] private List<BulletSpawnerConfig> bulletSpawners = new List<BulletSpawnerConfig>();

    [Header("Detection Zone (Separate Square)")]
    [Tooltip("Separate square GameObject representing the trigger space")]
    [SerializeField] private BoxCollider2D detectionSquare;
    [SerializeField] private string playerTag = "Player";

    [Header("Firing Routine (in seconds)")]
    [SerializeField] private float pauseBetweenShots = 0.5f;
    [SerializeField] private float loopCooldown = 0.5f;

    private Coroutine fireRoutine;

    private void OnEnable()
    {
        fireRoutine = StartCoroutine(CanonRoutine());
    }

    private void OnDisable()
    {
        if (fireRoutine != null)
        {
            StopCoroutine(fireRoutine);
            fireRoutine = null;
        }
    }

    private IEnumerator CanonRoutine()
    {
        while (true)
        {
            if (IsPlayerInSquare())
            {
                // Shot 1
                FireAllSpawners();

                // Pause
                yield return new WaitForSeconds(pauseBetweenShots);

                // Shot 2 (if still inside before firing second shot)
                if (IsPlayerInSquare())
                {
                    FireAllSpawners();
                }

                // Pause before repeating the cycle while player remains inside
                yield return new WaitForSeconds(loopCooldown);
            }
            else
            {
                // Check again next frame without busy-waiting
                yield return null;
            }
        }
    }

    private bool IsPlayerInSquare()
    {
        if (detectionSquare == null)
            return false;

        Bounds bounds = detectionSquare.bounds;
        Collider2D[] hits = Physics2D.OverlapBoxAll(bounds.center, bounds.size, 0f);

        for (int i = 0; i < hits.Length; i++)
        {
            if (hits[i] != null && hits[i].CompareTag(playerTag))
            {
                return true;
            }
        }

        return false;
    }

    private void FireAllSpawners()
    {
        if (bulletPrefab == null)
            return;

        for (int i = 0; i < bulletSpawners.Count; i++)
        {
            BulletSpawnerConfig spawner = bulletSpawners[i];
            if (spawner.spawnerPoint == null)
                continue;

            Vector2 dir = spawner.GetShootDirection();
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            Quaternion rot = Quaternion.Euler(0f, 0f, angle);

            GameObject bullet = Instantiate(bulletPrefab, spawner.spawnerPoint.position, rot);

            Rigidbody2D rb = bullet.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.linearVelocity = dir * bulletSpeed; // Unity 6+; use rb.velocity in older Unity versions
            }
        }
    }
}
