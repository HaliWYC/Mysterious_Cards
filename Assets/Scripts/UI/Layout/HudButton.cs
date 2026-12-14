using System;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class HudButton : MonoBehaviour
{
    public Button button;
    public Text title;
    public Text subtitle;

    [Header("选中样式")]
    [SerializeField] private Color selectedBackground = new Color32(234, 191, 120, 255);
    [SerializeField] private Color selectedText = new Color32(12, 21, 31, 255);
    [SerializeField] private Color disabledText = new Color32(161, 183, 197, 255);

    private bool initialized;
    private Color background;
    private Color titleColor;
    private Color subtitleColor;
    private Action onPress;

    private void CacheColors()
    {
        if (initialized)
            return;

        background = button.image.color;
        titleColor = title.color;
        if (subtitle)
            subtitleColor = subtitle.color;
        initialized = true;
    }

    private void OnEnable()
    {
        button.onClick.AddListener(OnClick);
    }

    private void OnDisable()
    {
        button.onClick.RemoveListener(OnClick);
    }

    private void OnClick() => onPress?.Invoke();

    // 刷新选择、语言和费用时只替换本次操作，不累加点击事件。
    public void Show(string caption, Action action, bool highlight = false, string description = null, bool draggable = false)
    {
        CacheColors();
        onPress = action;
        // 拖拽手牌只提供按压反馈，不响应按钮的单击或键盘提交。
        button.interactable = draggable || action != null;
        button.image.color = highlight ? selectedBackground : background;
        title.text = caption;
        title.color = highlight ? selectedText : button.interactable ? titleColor : disabledText;
        if (subtitle)
        {
            subtitle.text = description ?? string.Empty;
            subtitle.color = highlight ? selectedText : subtitleColor;
        }
    }
}
