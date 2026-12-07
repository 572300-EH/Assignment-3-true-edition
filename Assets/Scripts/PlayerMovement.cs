using UnityEngine;
using UnityEngine.InputSystem;

public class NewMonoBehaviourScript : MonoBehaviour
{
    public int Health;//hp
    public int MaxHealth;

    public float MoveSpeed = 5f;//Movement variables.
    public float JumpHeight = 5f;

    public Transform GroundCheck;//ground check stuff
    public float GroundDistance = 0.4f;
    public LayerMask GroundMask;

    private Rigidbody rb;//bools and components.
    private Vector2 moveInput;
    private bool IsGrounded;
    private PlayerInput playerinput;

     void Start()
    {
        rb = GetComponent<Rigidbody>();
        playerinput = new PlayerInput();
    }
    private void Update()
    {
        CheckGround();
    }
    private void FixedUpdate()
    {
        MovePlayer();
    }
    void OnJump()//made using input managers from unity
    {
        if(IsGrounded)
        rb.AddForce(new Vector3(0, JumpHeight, 0), ForceMode.Impulse);
    }
    void CheckGround()//using position from ground check the radius is the distance and the layer its checking is the mask.
    {
        IsGrounded = Physics.CheckSphere(GroundCheck.position, GroundDistance, GroundMask);
    }

    void OnMovement(InputValue value)
    {
        moveInput = value.Get<Vector2>();

    }
    void MovePlayer()
    {
        Vector3 direction = transform.right * moveInput.x + transform.forward * moveInput.y;
        direction.Normalize();
        rb.linearVelocity = new Vector3(direction.x * MoveSpeed, rb.linearVelocity.y, direction.z * MoveSpeed);
    }
    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Enemy"))
        {
            Health -= 1;
            if (Health <= 0)
            {
                // Handle player death here
                Debug.Log("Player has died.");
            }
        }
    }
}

