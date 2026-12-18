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

    // 只在战局刷新时生成数字串。换边时与对应英雄一同移动。
    internal Resource Digestion, Gold, Spirit;
    internal (string amount, string hint, bool pending) GoldBonus;

    internal readonly struct Resource
    {
        internal readonly string Name, Value;
        internal readonly float Fraction;

        internal Resource(string name, int current, int maximum)
        {
            Name = name;
            Value = $"{current}/{maximum}";
            Fraction = maximum > 0 ? Mathf.Clamp01((float)current / maximum) : 0;
        }
    }
}
