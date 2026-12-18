using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public class ENEMYManager : MonoBehaviour
{
    [SerializeField] GameObject EnemyFaceless;
    [SerializeField] GameObject Player;
    [SerializeField] PlayerLook PL;
    [SerializeField] EXPManager EXP;
    [SerializeField] Transform PlayerPos;
    [SerializeField] Transform EnemiesParent;
    [SerializeField] float TimeBetweenSpawns = 1f;
    public int EnemyCurrentlyAlive;


    [SerializeField] private float CurrentTimeBetweenSpawns;
    [SerializeField] private float spawnrange = 60f;
    [SerializeField] private float MinDistance = 24f;
    [SerializeField] private float NavMeshSearchRadius = 3f;
    [SerializeField] private LayerMask GroundLayer;


    public static ENEMYManager Instance;

    private void Awake()
    {
        //to call from other scripts
        if (Instance == null) Instance = this;
    }
    private void Start()
    {
        if(Player == null)Player = GameObject.FindWithTag("Player");
        if(Player != null) PL = Player.GetComponent<PlayerLook>();
        if(EXP == null) EXP = GameObject.Find("EXPPARENT").GetComponent<EXPManager>();
        if (Player != null) PlayerPos = Player.transform;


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
            if (EnemyCurrentlyAlive < 100 && PlayerPos != null)
            {
                if (RandomPosition(out Vector3 spawnPos))
                {
                    if (PL != null && PL.Alive)
                    {
                        SpawnEnemy(spawnPos);
                        EnemyCurrentlyAlive++;
                    }
                }
            }
            CurrentTimeBetweenSpawns = TimeBetweenSpawns;
        }
    }
    bool RandomPosition(out Vector3 ValidPos)
    {
        for (int i = 0; i < 10; i++)
        {
            
            float Angle = Random.Range(0f, Mathf.PI * 2f);
            float Distance = Random.Range(MinDistance, spawnrange);

            Vector3 offset = new Vector3((Mathf.Cos(Angle) * Distance), 0f, Mathf.Sin(Angle) * Distance);
            Vector3 Candidate = PlayerPos.position + offset; //anchor to player before sampling

            //all these if statements are to check if the enemy is spawning with ground under it or if its in a wall.
            if(NavMesh.SamplePosition(Candidate,out NavMeshHit NavHit, NavMeshSearchRadius, NavMesh.AllAreas))
            {
                if(Vector3.Distance(NavHit.position,PlayerPos.position) >= MinDistance)
                {
                    ValidPos = NavHit.position;
                    return true;
                }
            }
            else if(Physics.Raycast(Candidate + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 25f, GroundLayer))
            {
             Vector3 GroundPos = hit.point;
                bool hitsWall = Physics.CheckSphere(GroundPos + Vector3.up * 1f, 0.6f, GroundLayer);
                
                if(!hitsWall && Vector3.Distance(GroundPos,PlayerPos.position) >= MinDistance)
                {
                    ValidPos = GroundPos;
                    return true;
                }
            }
        }
        ValidPos = Vector3.zero;
        return false;

    }
    void SpawnEnemy(Vector3 SpawnPos)
    {
        
            var e = Instantiate(EnemyChoice(), SpawnPos, Quaternion.identity, EnemiesParent);
        
        if(e.TryGetComponent(out NavMeshAgent agent))
        {
            agent.Warp(SpawnPos);
        }
    }
    public void NukeEnemies()
    {
        EnemyCurrentlyAlive = 0;
        foreach(Transform e in EnemiesParent)
        {
            Destroy(e.gameObject);
        }
    }
    public GameObject EnemyChoice()
    {
         // Placeholder for enemy selection logic
        // Currently returns the Faceless enemy prefab
        return EnemyFaceless;
    }
}
