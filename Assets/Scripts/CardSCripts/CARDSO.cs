using UnityEngine;
using UnityEngine.UI;


[CreateAssetMenu(fileName = "New Card", menuName = "Card")]
public class CARDSO : ScriptableObject 
{
    public Sprite CardSprite; //art for the card

    public Text CardTitle;//Name of Card
    public Text CardDescription;//Small explination of Card

    public CardEffect EffectType;//the effect

    public float EffectValue;//The Value of The Effect

    public bool isUnique;//Cmon mane.

    public int unlockLevel;

    public enum CardEffect
    {
        DamageIncrease
    }
}
