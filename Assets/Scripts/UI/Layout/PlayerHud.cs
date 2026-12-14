using UnityEngine;
using UnityEngine.UI;

public class PlayerHud : MonoBehaviour
{
    public Text playerName;
    public Text gold;
    public Text spirit;
    public Text handLabel;
    public Text deckLabel;

    [Header("场上英雄")]
    public Text heroLabel;
    public Text heroHealth;
    public Text heroArmor;
    public Image heroBar;
}
