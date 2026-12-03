using UnityEngine;

public class DoorController : MonoBehaviour
{
    [Header("Door & Finish Trigger")]
    [SerializeField] private GameObject FinishTriggerObject;
    private Animator doorAnimator;
    private string isDoorOpenParam = "isDoorOpen";
    

    private bool isOpened;

    private void Awake()
    { 
        doorAnimator = GetComponent<Animator>();
        
        if (FinishTriggerObject != null)
        {
            FinishTriggerObject.SetActive(false);
        }

        if (doorAnimator != null)
        {
            doorAnimator.SetBool(isDoorOpenParam, false);
        }
    }

    public void OpenDoor()
    {
        if (isOpened) return;
        isOpened = true;

        if (doorAnimator != null)
        {
            doorAnimator.SetBool(isDoorOpenParam, true);
        }

        if (FinishTriggerObject != null)
        {
            FinishTriggerObject.SetActive(true);
        }
    }
}
