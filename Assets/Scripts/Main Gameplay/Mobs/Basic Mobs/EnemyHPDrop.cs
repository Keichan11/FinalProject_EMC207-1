using UnityEngine;

public class EnemyHealthOrbDrop : MonoBehaviour
{
    [Header("Drop Settings")]
    [SerializeField] private GameObject healthOrbPrefab;
    [SerializeField] private int dropChanceDenominator = 5; // 1 in 5 chance. can be edited

    private bool hasRolledDrop;

    private void OnDestroy()
    {
        if (hasRolledDrop || healthOrbPrefab == null) return;
        if (!gameObject.scene.isLoaded) return;

        hasRolledDrop = true;

        int roll = Random.Range(0, dropChanceDenominator);
        if (roll == 0)
        {
            Instantiate(healthOrbPrefab, transform.position, Quaternion.identity);
        }
    }
}