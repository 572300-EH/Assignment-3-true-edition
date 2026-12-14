using UnityEngine;
using UnityEngine.AI;

public class EnemyNAV : MonoBehaviour
{
    public NavMeshAgent Enemy;
    private PlayerLook playerlook;
    public Transform Player;
    public float speed;
    void Start()
    {
        Player = GameObject.FindWithTag("Player").GetComponent<Transform>();
        playerlook = GameObject.FindWithTag("Player").GetComponent<PlayerLook>();
        Enemy = GetComponent<NavMeshAgent>();
    }
    void Update()
    {
        if (playerlook.Alive == true)
        {
            //navmesh can do the work for me.
            Enemy.SetDestination(Player.position);
            //makes the enemy Lookat the player, i know shocking.
            transform.LookAt(Player.position);
        }
        else
        {
            Destroy(gameObject);
        }

    }
}
