using UnityEngine;
using UnityEngine.AI;

public class EnemyNAV : MonoBehaviour
{
    public NavMeshAgent Enemy;
    public Transform Player;
    public float speed;
    void Start()
    {
        Player = GameObject.FindWithTag("Player").GetComponent<Transform>();
        Enemy = GetComponent<NavMeshAgent>();
    }
    void Update()
    {
        Enemy.SetDestination(Player.position);
    }
}
