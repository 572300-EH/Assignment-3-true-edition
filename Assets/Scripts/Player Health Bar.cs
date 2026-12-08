using TMPro;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UI;

public class PlayerHealthBar : MonoBehaviour
{
    public Slider HealthSlider;
    public float Health;
    public float MaxHealth;
    public float LerpSpeed = 0.05f;

    private float Targethealth;

    public TMP_Text HPTEXT;

    public void SetHealth(float CurrentHealth, float MaxHealth)
    {
        HealthSlider.maxValue = MaxHealth;
        Targethealth = CurrentHealth;
        Health = CurrentHealth;

        UpdateHealthText(CurrentHealth,MaxHealth);
    }
    public void Initalize(float CurrentHealth, float Maxhealth)
    {
        HealthSlider.maxValue = Maxhealth;
        Health = CurrentHealth;
        HPTEXT.text = "HP: " + CurrentHealth + "/" + Maxhealth;
        Targethealth = Maxhealth;
 
        HealthSlider.value = Maxhealth;
    }
    public void UpdateHealthText(float CurrentHealth,float Maxhealth)
    {
        HPTEXT.text = "HP: " + CurrentHealth + "/" + Maxhealth;
    }
    void Update()
    {
        if (!Mathf.Approximately(HealthSlider.value, Health))
        {
            HealthSlider.value = Mathf.Lerp(HealthSlider.value, Health, LerpSpeed);

            if (Mathf.Abs(HealthSlider.value - Health) < 0.01f)
            {
                HealthSlider.value = Health;
            }

        }

    }
}
