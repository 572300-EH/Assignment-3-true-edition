using UnityEngine;
using UnityEngine.SceneManagement;

public class RespawnSystem : MonoBehaviour
{
    public static RespawnSystem instance;
    
    public GameObject Container;

    private void Awake()
    {
        instance = this;
    }
    public void EnableDeath()
    {
        Container.SetActive(true);
    }
    public void RestartScene()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }
}
