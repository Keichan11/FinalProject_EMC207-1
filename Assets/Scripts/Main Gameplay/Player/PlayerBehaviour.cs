using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using TMPro;

public class PlayerBehaviour : MonoBehaviour //, IPlayerDamageable
{
    [Header("Player Visuals and Explosion")]
    [SerializeField] private GameObject PlayerVisuals; // spaceship visuals
    [SerializeField] private GameObject PlayerExplosion; // explosion visual

    [Header("Shooting & Bullets Configuration")]
    [SerializeField] private GameObject BulletPrefab; // bullet prefab
    [SerializeField] private Transform BulletSpawner; // bullet spawner
    private float FireRate = 0.18f; // seconds between shots when held

    [Header("Movement & Bullet Settings")]
    private float moveSpeed = 4f; // player movement speed
    private float bulletSpeed = 7f; // player bullet speed

    [Header("Collectibles & Door")]
    private string collectibleTag = "Collectibles";
    [SerializeField] private TMP_Text CollectiblesText;
    [SerializeField] private DoorController DoorControllerScript;

    [Header("Player Combat Stats")]
    private bool isDeadPlayer;

    [Header("Player Death Settings")]
    private float explosionDuration = 0.6f; // duration in seconds before destroying player

    private Rigidbody2D rb;
    private Vector2 inputVector;
    private float facingDirection = 1f; // 1 = right, -1 = left
    private float nextFireTime;

    private string playerLayerName = "Player";
    private string bulletLayerName = "Bullet";

    private readonly List<GameObject> collectedItems = new List<GameObject>();
    private int totalCollectibles;

    private void Awake()
    {
        rb = GetComponentInChildren<Rigidbody2D>();

        if (PlayerExplosion != null)
        {
            PlayerExplosion.SetActive(false);
        }

        IgnoreLayer();
        InitializeCollectibles();
        UpdateCollectiblesUI();
    }

    private void InitializeCollectibles()
    {
        GameObject[] foundCollectibles = GameObject.FindGameObjectsWithTag(collectibleTag);
        totalCollectibles = foundCollectibles.Length;
        UpdateCollectiblesUI();

        if (totalCollectibles == 0 && DoorControllerScript != null)
        {
            DoorControllerScript.OpenDoor();
        }
    }

    private void UpdateCollectiblesUI()
    {
        if (CollectiblesText != null)
        {
            CollectiblesText.text = $"{collectedItems.Count} / {totalCollectibles}";
        }
    }

    private void CollectItem(GameObject item)
    {
        if (isDeadPlayer || item == null) return;
        if (collectedItems.Contains(item)) return;

        collectedItems.Add(item);
        UpdateCollectiblesUI();
        Destroy(item);

        if (collectedItems.Count >= totalCollectibles && DoorControllerScript != null)
        {
            DoorControllerScript.OpenDoor();
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag(collectibleTag))
        {
            CollectItem(other.gameObject);
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.CompareTag(collectibleTag))
        {
            CollectItem(collision.gameObject);
        }
    }

    private void Update()
    {
        HandlePlayerInput();
        HandlePlayerShooting();
        UpdateFacingDirection();
        HandleWinLose();
    }

    private void FixedUpdate()
    {
        MovePlayer();
    }

    private void SetFacingDirection(float direction)
    {
        if (Mathf.Approximately(direction, 0f)) return;

        facingDirection = direction > 0f ? 1f : -1f;

        Transform targetTransform = PlayerVisuals != null ? PlayerVisuals.transform : transform;
        Vector3 scale = targetTransform.localScale;
        scale.x = Mathf.Abs(scale.x) * facingDirection;
        targetTransform.localScale = scale;
    }

    private void HandlePlayerInput()
    {
        if (Keyboard.current == null || isDeadPlayer)
        {
            inputVector = Vector2.zero;
            return;
        }

        inputVector = Vector2.zero;

        // A/D or Left/Right arrows
        if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) inputVector.x += 1f;
        if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) inputVector.x -= 1f;

        // W/S or Up/Down arrows
        if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) inputVector.y += 1f;
        if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) inputVector.y -= 1f;
    }

    private void UpdateFacingDirection()
    {
        if (Keyboard.current == null || isDeadPlayer) return;

        bool holdingLeftShot = Keyboard.current.jKey.isPressed;
        bool holdingRightShot = Keyboard.current.kKey.isPressed;

        // shooting direction while J or K is held
        if (holdingLeftShot && !holdingRightShot)
        {
            SetFacingDirection(-1f);
            return;
        }

        if (holdingRightShot && !holdingLeftShot)
        {
            SetFacingDirection(1f);
            return;
        }

        if (inputVector.x > 0.01f)
        {
            SetFacingDirection(1f);
        }
        else if (inputVector.x < -0.01f)
        {
            SetFacingDirection(-1f);
        }
    }

    private void MovePlayer()
    {
        if (rb == null || isDeadPlayer)
        {
            if (rb != null) rb.linearVelocity = Vector2.zero;
            return;
        }

        Vector2 moveDir = inputVector.normalized;
        rb.linearVelocity = moveDir * moveSpeed;
    }

    private void HandlePlayerShooting()
    {
        if (Keyboard.current == null || isDeadPlayer) return;

        bool holdingLeftShot = Keyboard.current.jKey.isPressed;
        bool holdingRightShot = Keyboard.current.kKey.isPressed;

        Vector2 shootDir = Vector2.zero;
        if (holdingLeftShot && !holdingRightShot)
        {
            shootDir = Vector2.left;
        }
        else if (holdingRightShot && !holdingLeftShot)
        {
            shootDir = Vector2.right;
        }

        if (shootDir != Vector2.zero && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + FireRate;
            ShootBullet(shootDir);
        }
    }

    private void ShootBullet(Vector2 direction)
    {
        if (BulletPrefab == null) return;

        Vector3 spawnPosition = BulletSpawner != null ? BulletSpawner.position : transform.position;
        GameObject bullet = Instantiate(BulletPrefab, spawnPosition, BulletPrefab.transform.rotation);

        Rigidbody2D bulletRb = bullet.GetComponent<Rigidbody2D>();
        if (bulletRb != null)
        {
            bulletRb.linearVelocity = direction.normalized * bulletSpeed;
        }
    }

    private void PlayerDeath()
    {
        if (isDeadPlayer) return;
        isDeadPlayer = true;

        StopAllCoroutines();

        if (PlayerVisuals != null) PlayerVisuals.SetActive(false);
        if (PlayerExplosion != null) PlayerExplosion.SetActive(true);

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.simulated = false;
        }

        foreach (var col in GetComponentsInChildren<Collider2D>())
        {
            col.enabled = false;
        }

        StartCoroutine(DestroySequence());
    }

    private IEnumerator DestroySequence()
    {
        yield return new WaitForSeconds(explosionDuration);
        Destroy(gameObject);
    }

    private void IgnoreLayer()
    {
        int playerLayer = LayerMask.NameToLayer(playerLayerName);
        int bulletLayer = LayerMask.NameToLayer(bulletLayerName);

        if (playerLayer == -1 || bulletLayer == -1)
        {
            Debug.LogWarning($"Layer not found. Check '{playerLayerName}' and '{bulletLayerName}' in Tags and Layers.");
            return;
        }

        Physics2D.IgnoreLayerCollision(playerLayer, bulletLayer, true);
    }

    private void HandleWinLose()
    {
    }
}