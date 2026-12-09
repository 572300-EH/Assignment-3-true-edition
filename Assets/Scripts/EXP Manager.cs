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
   public float LerpSpeed = 0.05f;
    public Slider EXPSLIDER;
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
        //all the smoothing jazz used by the healthbars.
        if (!Mathf.Approximately(EXPSLIDER.value, CurrentEXP))
        {
            EXPSLIDER.value = Mathf.Lerp(EXPSLIDER.value, CurrentEXP, LerpSpeed);

            if (Mathf.Abs(EXPSLIDER.value - CurrentEXP) < 0.01f)
            {
                EXPSLIDER.value = CurrentEXP;
            }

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
        EXPSLIDER.maxValue = EXPToNextLevel;
        EXPTEXT.text = "Level: " + Level;
    }
}
