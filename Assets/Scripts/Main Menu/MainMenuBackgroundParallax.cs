using UnityEngine;
using UnityEngine.InputSystem; // required for the new Input System

public class MainMenuBackgroundParallax : MonoBehaviour
{
    [SerializeField] private float OffsetMultiplier;
    [SerializeField] private float SmoothTime;

    private Vector2 startPosition;
    private Vector3 velocity;

    private void Start()
    {
        startPosition = transform.position;
    }

    private void Update()
    {
        if (Mouse.current == null) return;

        Vector2 mousePos = Mouse.current.position.ReadValue();
        Vector2 offset = new Vector2(
            mousePos.x / Screen.width,
            mousePos.y / Screen.height
        );

        transform.position = Vector3.SmoothDamp(
            transform.position, 
            startPosition + (offset * OffsetMultiplier), 
            ref velocity, 
            SmoothTime
        );
    }
}
