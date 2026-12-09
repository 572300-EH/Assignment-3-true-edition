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
        //navmesh can do the work for me.
        Enemy.SetDestination(Player.position);
        //makes the enemy Lookat the player, i know shocking.
        transform.LookAt(Player.position);
    }
}
