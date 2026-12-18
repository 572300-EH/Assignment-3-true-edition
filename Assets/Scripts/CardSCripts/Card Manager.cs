using NUnit.Framework;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;

public class CardManager : MonoBehaviour
{
    [SerializeField] GameObject CardSelectionUI;
    [SerializeField] GameObject CardPrefab;

    [SerializeField] Transform cardPositionOne;
    [SerializeField] Transform cardPositionTwo;
    [SerializeField] Transform cardPositionThree;

    [SerializeField] List<CARDSO> deck;

    [SerializeField] EXPManager EXP;

    public void Start()
    {
        EXP = GameObject.Find("EXPPARENT").GetComponent<EXPManager>();
    }
    List<CARDSO> AlreadySelectedCards = new List<CARDSO>();
    //Current Cards
    GameObject CardOne, CardTwo, CardThree;
    void RandomizeCards()
    {
        if (CardOne != null) Destroy(CardOne);
        if (CardTwo != null) Destroy(CardTwo);
        if (CardThree != null) Destroy(CardThree);

        List<CARDSO> RandomizedCards = new List<CARDSO>();

        List<CARDSO> AvailableCards = new List<CARDSO>();
        AvailableCards.RemoveAll(Card => Card.isUnique && AlreadySelectedCards.Contains(Card));//|| Card.unlockLevel > EXP.Level);
        
        if(AvailableCards.Count < 3)
        {
            Debug.Log("Less than 3 cards in Deck");
            return;
        }
        while(RandomizedCards.Count < 3)
        {
            CARDSO RandomCard = AvailableCards[Random.Range(0, AvailableCards.Count)];
            if (!AlreadySelectedCards.Contains(RandomCard))
            {
                RandomizedCards.Add(RandomCard);
            }
        }

        CardOne = InstantiateCard(RandomizedCards[0],cardPositionOne);
        CardTwo = InstantiateCard(RandomizedCards[1], cardPositionTwo);
        CardThree = InstantiateCard(RandomizedCards[2], cardPositionThree);
    }
    GameObject InstantiateCard(CARDSO cardSO,Transform Position)
    {
        GameObject cardGO = Instantiate(CardPrefab, Position.position, Quaternion.identity, Position);
        Card card = cardGO.GetComponent<Card>();
        card.Setup(cardSO);
        return cardGO;
    }
}
