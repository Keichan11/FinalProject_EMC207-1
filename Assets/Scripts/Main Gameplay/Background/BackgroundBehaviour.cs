using UnityEngine;

public class BackgroundBehaviour : MonoBehaviour
{
    [SerializeField] private float PlaybackSpeed = 0.5f;
    private Animator animator;
    

    private void Awake()
    {
        animator = GetComponent<Animator>();
    }

    private void Start()
    {
        SetAnimationSpeed(PlaybackSpeed);
    }

    public void SetAnimationSpeed(float speed)
    {
        animator.speed = speed; // 1f = normal, 0.5f = half speed
    }
}
