using UnityEngine;
using UnityEngine.UI;


[CreateAssetMenu(fileName = "New Card", menuName = "Card")]
public class CARDSO : ScriptableObject 
{
    public Sprite CardSprite;

    public Text CardTitle;
    public Text CardDescription;

    public CardEffect EffectType;    
}
