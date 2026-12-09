using UnityEngine;

public class ENEMYManager : MonoBehaviour
{
    [SerializeField] GameObject Enemy;
    [SerializeField] float TimeBetweenSpawns;
    private float CurrentTimeBetweenSpawns;

    Transform EnemiesParent;

    public static ENEMYManager Instance;

    private void Awake()
    {
        //to call from other scripts
        if (Instance == null) Instance = this;
        

        
    }

}
