using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class EXPManager : MonoBehaviour
{
    public static EXPManager Instance { get; private set; }

   public int Level;
   public int CurrentEXP = 0;
   public int EXPToNextLevel= 10;
   public float EXPGROWTHRATE = 1.5f;//times EXP requirement
   public Slider EXPBAR;
   public TMP_Text EXPTEXT;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void Start()
    {
        
        UpdateUI();
    }
    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Z))
        {
            GainEXP(2);
        }
    }
    public void GainEXP(int amount)
    {

        CurrentEXP += amount;
        while (CurrentEXP >= EXPToNextLevel)
        {
            LevelUp();
        }
        UpdateUI();
    }
    public void LevelUp()
    {
        Level++;
        CurrentEXP -= EXPToNextLevel;
        UpdateEXPToNextLevel();
    }

    public void UpdateEXPToNextLevel()
    {
        EXPToNextLevel = Mathf.RoundToInt(EXPToNextLevel * EXPGROWTHRATE);
    }
    public void UpdateUI()
    {
        EXPBAR.maxValue = EXPToNextLevel;
        EXPBAR.value = CurrentEXP;
        EXPTEXT.text = "Level: " + Level;
    }
}
