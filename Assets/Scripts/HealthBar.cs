using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class HealthBar : MonoBehaviour
{
    public Slider HealthSlider;
    public Slider EaseHealthSlider;
    public float Health;
    public float LerpSpeed = 0.05f;

    private float Targethealth;

    private EnemyScript _enemy;

    
    public void SetHealth(float CurrentHealth, float MaxHealth)
    {
        HealthSlider.maxValue = _enemy.MAXHealth;
        EaseHealthSlider.maxValue = _enemy.MAXHealth;

        Targethealth = CurrentHealth;
        HealthSlider.value = CurrentHealth;
    }
     public void Initalize(float Maxhealth)
    {
        HealthSlider.maxValue = Maxhealth;
        EaseHealthSlider.maxValue = Maxhealth;

        Targethealth = Maxhealth;
        EaseHealthSlider.value = Maxhealth;
        HealthSlider.value = Maxhealth;
    }
    void Update()
    {
       if (!Mathf.Approximately(EaseHealthSlider.value, Targethealth))
        {
            EaseHealthSlider.value = Mathf.Lerp(EaseHealthSlider.value, Targethealth, LerpSpeed * Time.deltaTime);

            if(Mathf.Abs(EaseHealthSlider.value - Targethealth)< 0.01f)
            {
                EaseHealthSlider.value = Targethealth;
            }

        }

    }
}
