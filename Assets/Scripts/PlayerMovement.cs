using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Health Settings")]
    public int Health;
    public int MaxHealth = 100;
    public float cooldowndmg = 0.6f;
    private bool CanTakeDamage = true;

    [Header("Movement Settings")]
    public float MoveSpeed = 5f;
    public float JumpHeight = 5f;

    [Header("Ground Check")]
    public Transform GroundCheck;
    public float GroundDistance = 0.4f;
    public LayerMask GroundMask;

    private Rigidbody rb;
    private Vector2 moveInput;
    private bool IsGrounded;
    private PlayerLook playerlook;
    [SerializeField]private EnemyScript enemyScript;
    public PlayerHealthBar _healthBar;
    public EXPManager EXP;

    void Start()
    {
        Time.timeScale = 1f;
        Health = MaxHealth;
        rb = GetComponent<Rigidbody>();
        playerlook = GetComponent<PlayerLook>();
        EXP = GameObject.Find("EXPPARENT").GetComponent<EXPManager>();

        if (_healthBar != null)
        {
            _healthBar.Initalize(Health, MaxHealth);
            _healthBar.SetHealth(Health, MaxHealth);
        }
    }

    private void Update()
    {
    }

    private void FixedUpdate()
    {
        CheckGround();
        MovePlayer();
    }

    // --- Input System Callbacks (Must be at class level, not inside FixedUpdate) ---

    public void OnJump(InputValue value)
    {
        if (value.isPressed && IsGrounded)
        {
            rb.AddForce(new Vector3(0f, JumpHeight, 0f), ForceMode.Impulse);
        }
    }

    public void OnMovement(InputValue value)
    {
        moveInput = value.Get<Vector2>();
    }

    // --- Physics & Movement ---

    private void CheckGround()
    {
        if (GroundCheck != null)
        {
            IsGrounded = Physics.CheckSphere(GroundCheck.position, GroundDistance, GroundMask);
        }
    }

    private void MovePlayer()
    {
        Vector3 direction = transform.right * moveInput.x + transform.forward * moveInput.y;

        if (direction.sqrMagnitude > 1f)
        {
            direction.Normalize();
        }

        rb.linearVelocity = new Vector3(direction.x * MoveSpeed, rb.linearVelocity.y, direction.z * MoveSpeed);
    }

    // --- Health & Damage ---

    private void AttemptDamage()
    {
        if (CanTakeDamage && Health > 0)
        {
            StartCoroutine(TakeDamage(1));
        }
    }

    private IEnumerator TakeDamage(int amount)
    {
        CanTakeDamage = false;
        Health = Mathf.Max(0, Health - amount);

        if (_healthBar != null)
        {
            _healthBar.SetHealth(Health, MaxHealth);
        }

        if (Health <= 0)
        {
            Die();
            yield break;
        }

        yield return new WaitForSeconds(cooldowndmg);
        CanTakeDamage = true;
    }

    private void Die()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (playerlook != null)
        {
            playerlook.Alive = false;
        }

        if (RespawnSystem.instance != null)
        {
            RespawnSystem.instance.EnableDeath();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Enemy"))
        {
            AttemptDamage();
        }
    }
}