using System.Collections;
using UnityEngine;

public class EnemyScipt : MonoBehaviour,IDamageable
{
    public float Health;
    [SerializeField] private ParticleSystem ImpactParticles;
    [SerializeField] private Material HitMaterial;
    private Material NormMaterial;

    private ParticleSystem ImpactInstance;
    private void Awake()
    {
        NormMaterial = GetComponent<Renderer>().material;
    }

    public void TakeDamage(float amount)
    {
        Health -= amount;
        spawnImpactParticles();
        if (Health <= 0)
        {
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