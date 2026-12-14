using TMPro;
using UnityEngine;

public class EnemyDieCount : MonoBehaviour
{
    public static EnemyDieCount Instance;
    
    public int Count;
    public TMP_Text CountTEXT;

    public void Start()
    {
        CountTEXT.text = "Enemies Killed: " + Count;
    }
    public void UICountCheck()
    {
        Count++;
        CountTEXT.text = "Enemies Killed: " + Count;
    }

}
