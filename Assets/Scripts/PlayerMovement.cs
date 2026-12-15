using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    public int Health;//hp
    public int MaxHealth;
    public float cooldowndmg = 1.5f;
    private bool CanTakeDamage = true;

    public float MoveSpeed = 5f;//Movement variables.
    public float JumpHeight = 5f;

    public Transform GroundCheck;//ground check stuff
    public float GroundDistance = 0.4f;
    public LayerMask GroundMask;

    private Rigidbody rb;//bools and components.
    private Vector2 moveInput;
    private bool IsGrounded;
    private PlayerInput playerinput;
    private PlayerLook playerlook;
    public PlayerHealthBar _healthBar;

    void Start()
    {
        Time.timeScale = 1;
        Health = MaxHealth;
        rb = GetComponent<Rigidbody>();
        playerlook = GetComponent<PlayerLook>();
        playerinput = new PlayerInput();
        if (_healthBar != null)
        {
            _healthBar.Initalize(Health, MaxHealth);
            _healthBar.SetHealth(Health, MaxHealth);
        }
    }
    private void Update()
    {
        if (Keyboard.current.eKey.wasPressedThisFrame)
        {
            AttemptDamage();
        }
    }
    private void FixedUpdate()
    {
        CheckGround();
        MovePlayer();

        void OnJump()//made using input managers from unity
        {
            if (IsGrounded)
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
    }
    private void AttemptDamage()
    {
        if(CanTakeDamage && Health >= 0)
        {
            StartCoroutine(TakeDamage(1));
        }
    }
    IEnumerator TakeDamage(int amount)
    {
        CanTakeDamage = false;
        Health = Mathf.Max(0, Health - amount);
        if (Health < 0) Health = 0;
        if (_healthBar != null)
        {
            _healthBar.SetHealth(Health, MaxHealth);
        }
        if(Health <= 0)
        {
            Die();
            yield break;
        }
        yield return new WaitForSeconds(cooldowndmg);
        CanTakeDamage = true;

    }
    private void Die()
    {
        Cursor.lockState = CursorLockMode.None;//makes mouse stay in the middle of the screen and be invisible.
        Cursor.visible = true;
        if(playerlook != null)
        {
            playerlook.Alive = false;
        }
        RespawnSystem.instance.EnableDeath();
    }
    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Enemy"))
        {AttemptDamage();
        }
    }

}

