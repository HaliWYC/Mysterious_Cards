using UnityEngine;

internal sealed partial class GameFlow
{
    private static readonly GUIContent[][] Invocation =
    {
        InvocationLine("不属于这个时代的愚者"),
        InvocationLine("灰雾之上的神秘主宰"),
        InvocationLine("执掌好运的黄黑之王")
    };
    private static GUIContent[] InvocationLine(string line) =>
        System.Array.ConvertAll(line.ToCharArray(), c => new GUIContent(c.ToString()));

    private static readonly int MistPhase = Shader.PropertyToID("_Ritual");
    private static readonly int InkOpacity = Shader.PropertyToID("_InkOpacity");
    private static readonly int EmblemInk = Shader.PropertyToID("_Ink");
    private Color paperInk;
    private Material ritualMist;
    private Material prayerInk;
    private Texture prayerRim;
    private bool inkLoaded;
    private Font invocationFont;
    private GUIStyle invocationStyle;

    private void DrawFoolEmblem(Rect r, float opacity, Color? tint = null)
    {
        if (!painting || opacity <= 0) return;
        if (!inkLoaded)
        {
            inkLoaded = true;
            var frame = Resources.Load<Material>("CardFrames/FoolTwist");
            var ink = Resources.Load<Material>("RitualMist/PrayerInk");
            if (frame) prayerRim = frame.GetTexture("_RimTex");
            if (prayerRim && ink && ink.shader && ink.shader.isSupported)
            {
                prayerInk = new Material(ink) { hideFlags = HideFlags.HideAndDontSave };
                paperInk = ink.GetColor(EmblemInk);
            }
        }
        if (!prayerInk || !prayerRim) return;

        // 1024×1536 卡框原图左上角起算，取完整的浅色徽记和四周抗锯齿余量。
        var uv = new Rect(426f/1024, 1-213f/1536, 174f/1024, 204f/1536);
        r = FitAspect(r, 174f/204);
        if (!CardManager.FrameSet.ClipPage(ref r, ref uv, pageHeight)) return;
        prayerInk.SetColor(EmblemInk, tint ?? paperInk);
        prayerInk.SetFloat(InkOpacity, Mathf.Clamp01(opacity));
        Graphics.DrawTexture(r, prayerRim, uv, 0,0,0,0, Color.white, prayerInk);
    }

    private void PrepareRitualMist()
    {
        var source = Resources.Load<Material>("RitualMist/GreyMist");
        if (source && source.shader && source.shader.isSupported)
            ritualMist = new Material(source) { hideFlags = HideFlags.HideAndDontSave };

        var installed = Font.GetOSInstalledFontNames();
        foreach (string family in new[] { "Songti SC", "SimSun", "Noto Serif CJK SC", "Source Han Serif SC" })
        {
            if (System.Array.IndexOf(installed, family) < 0) continue;
            invocationFont = Font.CreateDynamicFontFromOSFont(family, 46);
            if (invocationFont) break;
        }
        invocationStyle = new GUIStyle
        {
            font = invocationFont ? invocationFont : text.font,
            fontSize = 46,
            alignment = TextAnchor.MiddleCenter
        };
    }

    // 每隔 0.1 秒开始下一个字，三个字的淡入相互重叠。前一个字亮满时，后两个约为 49%、9%。
    internal static float InvocationOpacity(float seconds, int line, int glyph)
    {
        float progress = Mathf.Clamp01((seconds - 2 - line - glyph * .1f) / .3f);
        float fadeOut = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(6, 6.42f, seconds));
        return progress * Mathf.SmoothStep(0, 1, progress) * fadeOut;
    }

    // 以本次抬笔为时间原点，不依赖战斗时钟。2 到 6 秒全屏不透明，可在雾后换牌。
    private void DrawRitualMist(Rect bounds, float seconds)
    {
        if (seconds < .8f || seconds >= 7.5f) return;
        if (invocationStyle == null) PrepareRitualMist();

        float rise = Mathf.InverseLerp(.8f, 2, seconds);
        float clear = Mathf.InverseLerp(6, 7.5f, seconds);
        if (ritualMist)
        {
            ritualMist.SetVector(MistPhase, new Vector4(bounds.width, bounds.height, seconds, rise - clear));
            Graphics.DrawTexture(bounds, Texture2D.whiteTexture, new Rect(0,0,1,1),
                0,0,0,0, Color.white, ritualMist);
        }
        else
            Fill(bounds, new Color(.16f, .16f, .23f, Mathf.SmoothStep(0, 1, rise - clear)));

        if (seconds <= 2 || seconds >= 6.42f) return;
        var normal = invocationStyle.normal;
        for (int i = 0; i < Invocation.Length; i++)
        {
            var line = Invocation[i];
            float y = 450 + (i - 1) * 92 + Mathf.SmoothStep(12, 0, seconds - 2 - i);
            // 按整行汉字预留字位，后续文字浮现时已显示的字不会横向移动。
            for (int j = 0; j < line.Length; j++)
            {
                float opacity = InvocationOpacity(seconds, i, j);
                if (opacity <= 0) break;
                float x = 720 + (j - (line.Length - 1) * .5f) * invocationStyle.fontSize;
                var rect = Center(x, y + 3, 82, 82);
                normal.textColor = new Color(.055f, .043f, .11f, opacity * .78f);
                GUI.Label(rect, line[j], invocationStyle);
                rect.y -= 3;
                normal.textColor = new Color(.985f, .964f, 1, opacity);
                GUI.Label(rect, line[j], invocationStyle);
            }
        }
    }

    private void DisposeRitualMist()
    {
        if (ritualMist) Object.Destroy(ritualMist);
        if (prayerInk) Object.Destroy(prayerInk);
        prayerRim = null;
        inkLoaded = false;
        if (invocationFont) Object.Destroy(invocationFont);
        invocationStyle = null;
    }
}
