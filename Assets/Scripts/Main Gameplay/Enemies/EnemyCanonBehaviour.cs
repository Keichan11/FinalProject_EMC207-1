using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CannonHazard : MonoBehaviour
{
    [Header("Targets")]
    [Tooltip("Spots the cannon can fire at. Leave empty to use every child object (except the muzzle flash).")]
    [SerializeField] private Transform[] targets;

    [Header("Timing")]
    [Tooltip("Random time between shots, picked between these two values.")]
    [SerializeField] private float minInterval = 2f;
    [SerializeField] private float maxInterval = 5f;
    [Tooltip("How long the ground circle shows before the fireball launches.")]
    [SerializeField] private float warningTime = 1f;

    [Header("Fireball & Explosion")]
    [Tooltip("Visual only. Any colliders on it are switched off by the script.")]
    [SerializeField] private GameObject fireballPrefab;
    [SerializeField] private float fireballSpeed = 8f;
    [Tooltip("Spawned where the fireball lands. This is what damages the player.")]
    [SerializeField] private GameObject explosionPrefab;
    [Tooltip("Small circle spawned on the ground at the target. Removed when the explosion happens.")]
    [SerializeField] private GameObject indicatorPrefab;

    [Header("Muzzle Flash")]
    [Tooltip("A hidden child object that only shows at the moment of firing.")]
    [SerializeField] private GameObject muzzleFlash;
    [SerializeField] private float muzzleFlashDuration = 0.1f;
    [Tooltip("ON: the flash rotates to point at the target. OFF: it stays as placed.")]
    [SerializeField] private bool aimMuzzleFlash = true;

    // Indicators and fireballs currently on screen, so they can be cleaned up if the cannon is turned off
    private readonly List<GameObject> activeObjects = new List<GameObject>();

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        if (muzzleFlash != null) muzzleFlash.SetActive(false);

        if (targets == null || targets.Length == 0)
            targets = FindChildTargets();

        if (targets.Length == 0)
            Debug.LogWarning("CannonHazard: no targets. Add child objects or fill the Targets array.", this);
    }

    private void OnEnable()
    {
        StartCoroutine(FireLoop());
    }

    private void OnDisable()
    {
        // Coroutines stop on their own. Remove anything they left behind so nothing hangs frozen in the room.
        foreach (GameObject obj in activeObjects)
        {
            if (obj != null) Destroy(obj);
        }
        activeObjects.Clear();

        if (muzzleFlash != null) muzzleFlash.SetActive(false);
    }

    // Every direct child except the muzzle flash
    private Transform[] FindChildTargets()
    {
        List<Transform> found = new List<Transform>();
        foreach (Transform child in transform)
        {
            if (muzzleFlash != null && child == muzzleFlash.transform) continue;
            found.Add(child);
        }
        return found.ToArray();
    }

    // ------------------------------------------------------------------- loop

    private IEnumerator FireLoop()
    {
        while (targets.Length > 0)
        {
            yield return new WaitForSeconds(Random.Range(minInterval, maxInterval));

            Transform target = targets[Random.Range(0, targets.Length)];
            if (target != null)
                StartCoroutine(ShotRoutine(target.position));
        }
    }

    // One full shot: warning circle, launch, flight, explosion
    private IEnumerator ShotRoutine(Vector2 targetPos)
    {
        float z = transform.position.z;

        // 1) Warning circle on the ground
        GameObject indicator = null;
        if (indicatorPrefab != null)
        {
            indicator = Instantiate(indicatorPrefab, new Vector3(targetPos.x, targetPos.y, z), Quaternion.identity);
            activeObjects.Add(indicator);
        }

        yield return new WaitForSeconds(warningTime);

        // 2) Fire: muzzle flash and fireball
        Vector2 origin = transform.position;
        Quaternion aim = FacingRotation(targetPos - origin);

        StartCoroutine(MuzzleFlashRoutine(aim));

        if (fireballPrefab != null)
        {
            GameObject fireball = Instantiate(fireballPrefab, transform.position, aim);
            activeObjects.Add(fireball);

            // The player must never collide with the fireball itself
            foreach (Collider2D col in fireball.GetComponentsInChildren<Collider2D>())
                col.enabled = false;

            // Fly in a straight line until it reaches the target
            while (fireball != null && (Vector2)fireball.transform.position != targetPos)
            {
                Vector2 next = Vector2.MoveTowards(fireball.transform.position, targetPos, fireballSpeed * Time.deltaTime);
                fireball.transform.position = new Vector3(next.x, next.y, z);
                yield return null;
            }

            if (fireball != null) Destroy(fireball);
            activeObjects.Remove(fireball);
        }

        // 3) Explosion at the target, and the warning circle goes away
        if (explosionPrefab != null)
            Instantiate(explosionPrefab, new Vector3(targetPos.x, targetPos.y, z), Quaternion.identity);

        if (indicator != null) Destroy(indicator);
        activeObjects.Remove(indicator);
    }

    private IEnumerator MuzzleFlashRoutine(Quaternion aim)
    {
        if (muzzleFlash == null) yield break;

        if (aimMuzzleFlash) muzzleFlash.transform.rotation = aim;
        muzzleFlash.SetActive(true);
        yield return new WaitForSeconds(muzzleFlashDuration);
        muzzleFlash.SetActive(false);
    }

    // Rotation around Z only, with the object's "up" pointing along dir
    private static Quaternion FacingRotation(Vector2 dir)
    {
        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
        return Quaternion.Euler(0f, 0f, angle);
    }

    // ----------------------------------------------------------------- gizmos

    private void OnDrawGizmosSelected()
    {
        // Cannon (yellow)
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, 0.3f);

        // Targets (red) with a line from the cannon (orange)
        Transform[] list = (targets != null && targets.Length > 0) ? targets : FindChildTargets();
        foreach (Transform t in list)
        {
            if (t == null) continue;

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(t.position, 0.4f);

            Gizmos.color = new Color(1f, 0.5f, 0f, 0.5f);
            Gizmos.DrawLine(transform.position, t.position);
        }
    }
}