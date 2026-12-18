using System.Collections.Generic;
using TMPro;
using UnityEngine;

// 档案的底图、按钮和输入仍由 IMGUI 管理。用 TMP 排版并按原有绘制顺序提交文字网格，
// 这样文字也会被后画的弹窗遮住，关闭档案时不会在屏幕上多留一帧。
internal sealed class ArchiveTypography
{
    private readonly GameObject root;
    private readonly TMP_FontAsset font;
    private readonly List<TextMeshProUGUI> labels = new();
    private readonly Dictionary<Material, Material> materials = new();
    private int next;
    private float scale;
    internal Rect Page;
    internal bool Active { get; private set; }

    internal ArchiveTypography()
    {
        // 与战场一样使用本机中文字体。DynamicOS 能正确定位 .ttc 中的简体中文字体。
        foreach (string family in new[] { "Arial Unicode MS", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Source Han Sans SC", "SimHei" })
        {
            font = TMP_FontAsset.CreateFontAsset(family, "Regular", 48);
            if (font) break;
        }
        if (!font) return;
        // 中文笔画较密，减小 TMP 默认的粗体膨胀量，避免小号文字糊成一团。
        font.boldSpacing = 3;
        font.boldStyle = .48f;
        font.material.SetFloat(ShaderUtilities.ID_WeightBold, font.boldStyle);
        root = new GameObject("Archive typography", typeof(Canvas), typeof(CanvasGroup))
            { hideFlags = HideFlags.HideAndDontSave };
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var group = root.GetComponent<CanvasGroup>();
        group.alpha = 0;
        group.blocksRaycasts = false;
    }

    internal void Begin()
    {
        next = 0;
        scale = Mathf.Max(1, GUI.matrix.m00);
        Page = default;
        Active = root;
    }

    internal void End() => Active = false;

    internal void Dispose()
    {
        if (root) Object.Destroy(root);
        foreach (var material in materials.Values) Object.Destroy(material);
        if (font) Object.Destroy(font);
    }

    private TextMeshProUGUI MakeLabel()
    {
        var child = new GameObject("Archive text", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
        child.transform.SetParent(root.transform, false);
        var label = child.AddComponent<TextMeshProUGUI>();
        label.rectTransform.pivot = new Vector2(0, 1);
        label.raycastTarget = false;
        label.font = font;
        label.overflowMode = TextOverflowModes.Overflow;
        labels.Add(label);
        return label;
    }

    // 高度为零时自动换行，返回实际段落高度，滚动条与可见内容使用同一份排版。
    internal float Draw(Rect box, string value, int size, Color color, bool bold, bool rich = false, bool centered = false)
    {
        if (string.IsNullOrEmpty(value)) return 0;
        var label = next < labels.Count ? labels[next] : MakeLabel();
        next++;
        bool wrap = box.height <= 0;
        label.fontSize = size;
        label.color = color;
        label.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
        label.richText = rich;
        label.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        label.alignment = wrap ? (centered ? TextAlignmentOptions.Top : TextAlignmentOptions.TopLeft) :
            TextAlignmentOptions.MidlineGeoAligned;
        label.lineSpacing = wrap ? 6 : 0;
        label.text = value;
        if (label.rectTransform.sizeDelta.x != box.width)
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, box.width);
        if (wrap) box.height = Mathf.Ceil(label.preferredHeight) + 4;
        if (label.rectTransform.sizeDelta.y != box.height)
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, box.height);
        if (Page.height > 0 && (box.yMax <= 0 || box.yMin >= Page.height)) return box.height;
        if (label.havePropertiesChanged) label.ForceMeshUpdate(true);
        if (rich && label.textInfo.linkCount > 0) DrawReferenceBackgrounds(box, label.textInfo);

        // IMGUI 已应用屏幕缩放和 BeginGroup 的局部原点。TMP 的字形坐标向上。
        var transform = Matrix4x4.TRS(box.position, Quaternion.identity, new Vector3(1, -1, 1));
        var clip = Page.height > 0 ? new Vector4(-box.x, box.y - Page.height, Page.width - box.x, box.y) :
            new Vector4(-10000, -10000, 10000, 10000);
        for (int i = 0; i < label.textInfo.materialCount; i++)
        {
            var part = label.textInfo.meshInfo[i];
            if (part.vertexCount == 0) continue;
            if (!materials.TryGetValue(part.material, out var ink))
            {
                ink = new Material(part.material) { hideFlags = HideFlags.HideAndDontSave };
                ink.EnableKeyword("UNITY_UI_CLIP_RECT");
                materials.Add(part.material, ink);
            }
            ink.SetVector(ShaderUtilities.ID_ClipRect, clip);
            ink.SetFloat(ShaderUtilities.ID_ScaleX, scale);
            ink.SetFloat(ShaderUtilities.ID_ScaleY, scale);
            if (ink.SetPass(0)) Graphics.DrawMeshNow(part.mesh, transform);
        }
        return box.height;
    }

    // 依照 TMP 换行后的实际字形范围先铺深色底。直接使用 mark 会在字形上方叠色。
    private static void DrawReferenceBackgrounds(Rect box, TMP_TextInfo info)
    {
        for (int i = 0; i < info.linkCount; i++)
        {
            var link = info.linkInfo[i];
            int start = link.linkTextfirstCharacterIndex;
            int end = start + link.linkTextLength;
            while (start < end)
            {
                var first = info.characterInfo[start];
                int last = start;
                while (last + 1 < end && info.characterInfo[last + 1].lineNumber == first.lineNumber) last++;
                var area = Rect.MinMaxRect(box.x + first.origin - 1, box.y - first.ascender + 1,
                    box.x + info.characterInfo[last].xAdvance + 1, box.y - first.descender);
                GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                    new Color32(16, 22, 29, 248), 0, 3);
                start = last + 1;
            }
        }
    }
}
