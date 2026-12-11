using System.Collections;
using UnityEngine;

public class EnemyScript : MonoBehaviour,IDamageable
{
 

    public float Health;
    public float MAXHealth;
    [SerializeField] private ParticleSystem ImpactParticles;
    [SerializeField] private Material HitMaterial;
    private PlayerLook playerlook;
    private Rigidbody RB;
    private ENEMYHealthBar _healthBar;
    private EnemyDieCount DIECOUNTER;
    private GameObject DCOUNTUI;
    private Material NormMaterial;

    private ParticleSystem ImpactInstance;
    private void Awake()
    {
        Health = MAXHealth;
        NormMaterial = GetComponent<Renderer>().material;
        playerlook = GameObject.FindWithTag("Player").GetComponent<PlayerLook>();
        _healthBar = GetComponentInChildren<ENEMYHealthBar>();
        DCOUNTUI = GameObject.FindWithTag("DIECOUNTER");
        RB = GetComponent<Rigidbody>();
        DIECOUNTER = DCOUNTUI.GetComponent<EnemyDieCount>();
        if(_healthBar != null)
        {
            _healthBar.Initalize(MAXHealth);
        }
}
    private void Update()
    {
        if (playerlook.Alive == false)
        {
            RB.linearVelocity = Vector3.zero;
        }
    }
    public void TakeDamage(float amount)
    {
        Health -= amount;
        if(_healthBar != null)
        {
            _healthBar.SetHealth(Health, MAXHealth);
        }
        spawnImpactParticles();
        if (Health <= 0)
        {
            if (DIECOUNTER != null)
            {
                DIECOUNTER.UICountCheck();
            }
            if (EXPManager.Instance != null)
            {
                EXPManager.Instance.GainEXP(2);
            }
            Destroy(gameObject);
        }
        StartCoroutine(FlashHitMaterial());
    }

    IEnumerator FlashHitMaterial()
    {
        GetComponent<Renderer>().material = HitMaterial;
        yield return new WaitForSeconds(0.1f);
        GetComponent<Renderer>().material = NormMaterial;
    }

    private void spawnImpactParticles()
    {
        ImpactInstance = Instantiate(ImpactParticles, transform.position, Quaternion.identity);
    }
}