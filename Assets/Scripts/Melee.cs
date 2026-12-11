using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public interface IDamageable
{
    void TakeDamage(float amount);
}
public class Melee : MonoBehaviour
{
private Animator animator;
private bool canAttack = true;

    public float WindTime = 0.1f; // Time before the attack hits
    public float AttackCooldown = 0.5f; // Time between attacks 

    [SerializeField]Slash SlashSCript;

    public Transform attackpoint;
    public float attackrange;
    public LayerMask EnemyLayer;
    private PlayerLook playerlook;
    public float Damage;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        playerlook = GameObject.FindWithTag("Player").GetComponent<PlayerLook>();
    }

    private void Update()
    {
        if (Mouse.current.leftButton.wasPressedThisFrame && canAttack)
        {
            if(playerlook.Alive == true)
            {
                StartCoroutine(Attack());
            }
        }
        
    }
    IEnumerator Attack()
    {
        canAttack = false;
        animator.Play("Dagger Swing");
        yield return new WaitForSeconds(WindTime);

        SlashSCript.Animate();
        Collider[] hits = Physics.OverlapSphere(attackpoint.position, attackrange,EnemyLayer);
        foreach (Collider hit in hits)
        {
            if(hit.TryGetComponent(out IDamageable target))
            {
                target.TakeDamage(Damage);
            }
        }
        yield return new WaitForSeconds(AttackCooldown - WindTime);
        animator.Play("Dagger Idle");
        canAttack = true;
    }
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(attackpoint.position, attackrange);
    }
}


