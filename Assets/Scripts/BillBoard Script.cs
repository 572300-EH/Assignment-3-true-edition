using UnityEngine;

public class BillBoardScript : MonoBehaviour
{
    public Transform Cam;

    private void Start()
    {
       GameObject Camera = GameObject.Find("Main Camera");
        Cam = Camera.transform;
    }
    void LateUpdate()
    {
        transform.LookAt(transform.position + Cam.forward);   
    }
}
