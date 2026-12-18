using TMPro;
using UnityEngine;

public class Card : MonoBehaviour
{
    [SerializeField] SpriteRenderer CardImageRenderer;
    [SerializeField] TextMeshPro CardTitle;
    [SerializeField] TextMeshPro CardDesc;

    private CARDSO CardInfo;

    public void Setup(CARDSO card)
    {
        CardInfo = card;
        CardImageRenderer.sprite = card.CardSprite;
        CardTitle.text = card.CardTitle.text;
        CardDesc.text = card.CardDescription.text;
    }
}
