using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public class ENEMYManager : MonoBehaviour
{
    [SerializeField] GameObject Enemy;
    [SerializeField] GameObject Player;
    [SerializeField] Transform PlayerPos;
    [SerializeField] Transform EnemiesParent;
    [SerializeField] float TimeBetweenSpawns = 0.5f;
    public int EnemyCurrentlyAlive;


    [SerializeField] private float CurrentTimeBetweenSpawns;
    [SerializeField] private float spawnrange = 24f;
    [SerializeField] private float MinDistance = 8f;
    [SerializeField] private float NavMeshSearchRadius = 3f;
    [SerializeField] private LayerMask GroundLayer;
    [SerializeField] private LayerMask ObsticleLayer;


    public static ENEMYManager Instance;

    private void Awake()
    {
        //to call from other scripts
        if (Instance == null) Instance = this;
    }
    private void Start()
    {
        if(Player == null)Player = GameObject.FindWithTag("Player");
        if(Player != null) PlayerPos = Player.transform;


        if (EnemiesParent == null) EnemiesParent = GameObject.Find("EnemyContainer").transform;
    }
    private void Update()
    {
        CurrentTimeBetweenSpawns -= Time.deltaTime;
        if (Keyboard.current.zKey.wasPressedThisFrame)
        {
            NukeEnemies();
        }

        if (CurrentTimeBetweenSpawns <= 0)
        {
            if (EnemyCurrentlyAlive < 100)
            {
                SpawnEnemy();
                EnemyCurrentlyAlive++;
            }
            CurrentTimeBetweenSpawns = TimeBetweenSpawns;
        }
    }
    bool RandomPosition()
    {
        for (int i = 0; i < 10; i++)
        {
            float Angle = Random.Range(0f, Mathf.PI * 2f);
            float Distance = Random.Range(MinDistance, spawnrange);

            Vector3 offset = new Vector3((Mathf.Cos(Angle) * Distance), 0f, Mathf.Sin(Angle) * Distance);
            Vector3 Candidate = PlayerPos.position + offset; //anchor to player before sampling

            if(NavMesh.SamplePosition(offset,out NavMeshHit NavHit, NavMeshSearchRadius, NavMesh.AllAreas))
            {
                if(Vector3.Distance(NavHit.position,PlayerPos.position) >= MinDistance)
                {
                    spawnPos = NavHit.position;
                    return true;
                }
            }
        }
        
    }
    void SpawnEnemy()
    {
        
            var e = Instantiate(Enemy, RandomPosition(), Quaternion.identity, EnemiesParent);
        
    }
    public void NukeEnemies()
    {
        EnemyCurrentlyAlive = 0;
        foreach(Transform e in EnemiesParent)
        {
            Destroy(e.gameObject);
        }
    }
}
