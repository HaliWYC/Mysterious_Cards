using UnityEngine;
using UnityEngine.UI;

// 场景内的控件引用。每个分区都可以在 Hierarchy 中单独展开、定位和调整。
public class CombatHud : MonoBehaviour
{
    [Header("战场与浮层")]
    public RectTransform table;
    public RectTransform commands;
    public RectTransform targeting;
    public RectTransform debugPanel;
    public HudButton menu;
    public Texture2D cardBack;

    [Header("回合与双方资源")]
    public Text title;
    public Text turn;
    public PlayerHud[] players;
    public HudButton language;
    public HudButton reset;
    public HudButton quit;
    public HudButton endTurn;
    public Texture2D turnWatch;
    public Texture2D turnNeedle;
    public Shader turnDialShader;
    private Material dial;
    internal Material TurnDial
    {
        get
        {
            if (!dial && turnDialShader)
                dial = new Material(turnDialShader) { hideFlags = HideFlags.HideAndDontSave };
            return dial;
        }
    }

    private void OnDestroy()
    {
        if (dial)
            Destroy(dial);
    }

    [Header("单位详情与行动")]
    public Text unitName;
    public Text unitMeta;
    public Text health;
    public Text stats;
    public Text moves;
    public Text attacks;
    public Text range;
    public Text hint;
    public Text status;
    public HudButton move;
    public HudButton melee;
    public HudButton[] entries;
    public HudButton heroSwitch;
    public Text heroNote;

    [Header("目标选择")]
    public Text instruction;
    public Text detail;
    public HudButton cancel;
    public HudButton confirm;
    public HudButton review;

    [Header("结算与场景调试")]
    public Text logTitle;
    public Text execution;
    public Text[] logs;
    public Text mapName;
    public HudButton switchMap;
    public HudButton reloadUI;

    [Header("手牌与视图调试")]
    [InspectorName("当前手牌标题")] public Text sampleTitle;
    [InspectorName("扇形手牌槽")] public HudButton[] samples;
    public Text handEmpty;
    public HudButton rebind;
    public HudButton skip;

    public void SetFont(Font font)
    {
        if (!font)
            return;

        foreach (var label in GetComponentsInChildren<Text>(true))
            label.font = font;
    }
}
