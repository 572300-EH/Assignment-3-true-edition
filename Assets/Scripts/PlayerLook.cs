using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
public class PlayerLook : MonoBehaviour
{
    public float Mouse_sensitivity = 400f;
    public Transform Cam;

    public bool Alive = true;
    float xRotation = 0f;
    private Vector2 lookInput;

    void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;//makes mouse stay in the middle of the screen and be invisible.
        Cursor.visible = false;
    }
    void Update()
    {
        if(Alive == true)
        {
            HandleMouseLook();
        }

        lookInput = Vector3.zero; // Reset look input after handling it
    }
    public void OnLook(InputValue Value)
    {
        lookInput = Value.Get<Vector2>();
    }

    void HandleMouseLook()
    {
        if (lookInput.sqrMagnitude < 0.001f)
        {
            return;
        }

        float mouseX = lookInput.x * Mouse_sensitivity * Time.deltaTime;
        float mouseY = lookInput.y * Mouse_sensitivity * Time.deltaTime;

        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -90, 90);//stops player from looking too far down or up

        Cam.localRotation = Quaternion.Euler(xRotation, 0f, 0f);

        transform.Rotate(Vector3.up * mouseX);
    }
}
