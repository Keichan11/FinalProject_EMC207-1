using System.Collections;
using UnityEngine;

public class EnemyExhaustBehaviour : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject ExhaustParticleSystem;
    [SerializeField] private GameObject SquareCollider;

    private float activeDuration = 2.0f;
    private float inactiveDuration = 1.0f;

    private void Start()
    {
        if (ExhaustParticleSystem != null) ExhaustParticleSystem.SetActive(false);
        if (SquareCollider != null) SquareCollider.SetActive(false);

        StartCoroutine(ExhaustCycleRoutine());
    }

    private IEnumerator ExhaustCycleRoutine()
    {
        while (true)
        {
            // enable ExhaustParticleSystem
            if (ExhaustParticleSystem != null)
                ExhaustParticleSystem.SetActive(true);

            // enable SquareCollider
            if (SquareCollider != null)
                SquareCollider.SetActive(true);

            // both active 
            yield return new WaitForSeconds(activeDuration);

            // both disable
            if (ExhaustParticleSystem != null)
                ExhaustParticleSystem.SetActive(false);
            if (SquareCollider != null)
                SquareCollider.SetActive(false);

            // repeat cycle
            yield return new WaitForSeconds(inactiveDuration);
        }
    }
}
