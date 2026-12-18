using System.Collections;
using UnityEngine;

public class EnemyScript : MonoBehaviour,IDamageable
{
 

    public float Health;
    public float MAXHealth = 3;
    [SerializeField] private ParticleSystem ImpactParticles;
    [SerializeField] private Material HitMaterial;
    [SerializeField] private int EnemyType;
    private PlayerLook playerlook;
    private ENEMYManager EM;
    private EXPManager EXP;
    private Rigidbody RB;
    private ENEMYHealthBar _healthBar;
    private Material NormMaterial;

    private ParticleSystem ImpactInstance;
    private void Awake()
    {
        
        NormMaterial = GetComponent<Renderer>().material;
        playerlook = GameObject.FindWithTag("Player").GetComponent<PlayerLook>();
        _healthBar = GetComponentInChildren<ENEMYHealthBar>();
        EM = GameObject.Find("ENEMYManagers").GetComponent<ENEMYManager>();
        EXP = GameObject.Find("EXPPARENT").GetComponent<EXPManager>();
        RB = GetComponent<Rigidbody>();
       
        
        if(EXP.Level > 1) MAXHealth = MAXHealth * (EXP.Level - 1);
        else 
        { MAXHealth = 2; }
        Health = MAXHealth;
        if (_healthBar != null)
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
            if(EnemyDieCount.Instance != null)
            {
                EnemyDieCount.Instance.UICountCheck();
            }
            if (EXPManager.Instance != null)
            {
                EXPManager.Instance.GainEXP(2);
            }
            EM.EnemyCurrentlyAlive--;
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