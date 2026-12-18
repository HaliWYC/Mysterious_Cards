using System;
using System.Collections.Generic;
using Mysterious_Cards.Cards;
using UnityEngine;
using UnityEngine.Sprites;

internal sealed partial class CardManager
{
    internal const float PortraitAspect = 7f / 10f;
    internal const float PathwayFrameAspect = 2f / 3f;
    private const string FoolFrameResource = "CardFrames/FoolTwist";

    // 7∶10 的立绘占专属框高度约九成。单独展示时向外扩框，角标仍按最终框定位。
    internal static Rect PathwayAround(Rect portrait)
    {
        var center = portrait.center;
        portrait.height *= 1.1f;
        portrait.width = portrait.height * PathwayFrameAspect;
        portrait.center = center;
        return portrait;
    }

    internal static Rect PathwayBounds(Rect bounds)
    {
        var center = bounds.center;
        bounds.height = Mathf.Min(bounds.height, bounds.width / PathwayFrameAspect);
        bounds.width = bounds.height * PathwayFrameAspect;
        bounds.center = center;
        return bounds;
    }

    // 顶部为徽记留白，底部两角避开触手的高弧。构筑和战斗使用同一组相对位置。
    internal static Vector2 PathwayCost(Rect face, bool spirit) =>
        Rect.NormalizedToPoint(PathwayBounds(face), new Vector2(spirit ? .766f : .234f, .2065f));

    internal static Vector2 PathwayStat(Rect face, bool health) =>
        Rect.NormalizedToPoint(PathwayBounds(face), new Vector2(health ? .7915f : .2085f, .798f));

    // 对应 PathwayFrame.shader 中的立绘开窗，文稿落点和显色位置共用这块区域。
    internal static Rect PathwayPortrait(Rect frame)
    {
        var border = PathwayBounds(frame);
        return new Rect(border.x+.0344f*border.width, border.y+.1007f*border.height,
            .934f*border.width, .89f*border.height);
    }

    // 裁切只改变采样区域，原图、图集中的其他精灵和 Inspector 配置都不受影响。
    internal static Rect PortraitCrop(Sprite sprite, float aspect, float fromTop = .5f)
    {
        var uv = DataUtility.GetOuterUV(sprite);
        var source = Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w);
        float ratio = aspect * sprite.rect.height / sprite.rect.width;
        float w = source.width * Mathf.Min(1, ratio);
        float h = source.height * Mathf.Min(1, 1 / ratio);
        float y = Mathf.Clamp(source.yMax - fromTop * source.height - h/2, source.yMin, source.yMax - h);
        return new Rect(source.center.x - w/2, y, w, h);
    }

    internal static bool UsesFoolFrame(CardData_SO card) =>
        card && UsesFoolFrame(card.CardAffiliation, card.CardRarity);

    internal static bool UsesFoolFrame(CardDefinition card) =>
        card != null && UsesFoolFrame(card.CardAffiliation, card.CardRarity);

    private static bool UsesFoolFrame(CardAffiliation affiliation, CardRarity rarity) =>
        affiliation.Type == CardAffiliationType.Pathway && affiliation.Pathway == PathwayType.Fool &&
        rarity is CardRarity.Grade1 or CardRarity.Grade0;

    // 筛选色与无途径专属框时的基础配色。
    internal static Color FrameColor(CardRarity rarity) => rarity switch
    {
        CardRarity.Standard => new Color32(204, 215, 224, 255),
        CardRarity.Grade3 => new Color32(67, 215, 130, 255),
        CardRarity.Grade2 => new Color32(64, 158, 249, 255),
        CardRarity.Grade1 => new Color32(190, 126, 246, 255),
        CardRarity.Grade0 => new Color32(245, 184, 76, 255),
        _ => throw new ArgumentOutOfRangeException(nameof(rarity))
    };

    internal static string GradeName(CardRarity rarity) => $"{4 - (int)rarity} 级";

    // 每个界面只持有一组共享框。跨牌、跨套牌复用，改变档案等级时直接取另一张纹理。
    internal sealed class FrameSet : IDisposable
    {
        internal const int ArtHeight = 220, ArtWidth = (int)(ArtHeight * PortraitAspect), Edge = 7;
        private readonly Dictionary<CardRarity, Texture2D> frames = new();
        private Material twist;
        private bool loaded;
        private static readonly int CropId = Shader.PropertyToID("_Crop");
        private static readonly int StyleId = Shader.PropertyToID("_FrameStyle");
        private static readonly int TearId = Shader.PropertyToID("_Tear");
        private static readonly int ManuscriptId = Shader.PropertyToID("_Manuscript");

        // 只实例化一份材质。两档共用原图和开窗，稀有度仅改变金属与触手的着色。
        internal bool CanDrawPathway(CardDefinition card, Sprite portrait)
        {
            if (!portrait || !UsesFoolFrame(card)) return false;
            if (!loaded)
            {
                loaded = true;
                var template = Resources.Load<Material>(FoolFrameResource);
                if (template && template.shader && template.shader.isSupported)
                    twist = new Material(template) { hideFlags = HideFlags.HideAndDontSave };
            }
            return twist;
        }

        internal bool TryDrawPathway(Rect rect, CardDefinition card, Sprite portrait,
            bool hot = false, float dim = 0, float pageHeight = 0, Vector2 tear = default,
            bool grey = false, int action = 0, float progress = 1)
        {
            if (!CanDrawPathway(card, portrait)) return false;
            if (Event.current.type != EventType.Repaint) return true;

            rect = PathwayBounds(rect);
            var uv = new Rect(0,0,1,1);
            if (!ClipPage(ref rect, ref uv, pageHeight)) return true;

            Rect art = PortraitCrop(portrait, PortraitAspect);
            twist.SetVector(CropId, new Vector4(art.x, art.y, art.width, art.height));
            twist.SetVector(StyleId, new Vector4(card.CardRarity == CardRarity.Grade1 ? 1 : 0,
                hot ? 1 : 0, Mathf.Clamp01(dim), GUI.color.a));
            twist.SetVector(TearId, new Vector4(tear.x, tear.y, 0, 0));
            twist.SetVector(ManuscriptId, new Vector4(grey ? 1 : 0, action, progress, 0));
            Graphics.DrawTexture(rect, portrait.texture, uv, 0,0,0,0, Color.white, twist);
            return true;
        }

        // Graphics.DrawTexture 不自动裁掉 GUI 分组边缘，框和卡面必须同时裁切。
        internal static bool ClipPage(ref Rect rect, ref Rect uv, float pageHeight)
        {
            if (pageHeight <= 0) return true;
            if (rect.y >= pageHeight || rect.yMax <= 0) return false;
            float v = uv.height / rect.height;
            if (rect.y < 0) { uv.yMax += rect.y * v; rect.yMin = 0; }
            if (rect.yMax > pageHeight) { uv.yMin += (rect.yMax - pageHeight) * v; rect.yMax = pageHeight; }
            return true;
        }

        internal Texture2D For(CardData_SO card)
        {
            var rarity = card.CardRarity;
            if (!frames.TryGetValue(rarity, out var texture) || !texture)
                frames[rarity] = texture = MakeFrame(rarity);
            return texture;
        }

        public void Dispose()
        {
            if (twist) UnityEngine.Object.Destroy(twist);
            twist = null;
            loaded = false;
            foreach (var frame in frames.Values) UnityEngine.Object.Destroy(frame);
            frames.Clear();
        }

        // 用双倍分辨率绘制金属斜面、折角和铆钉，中心透明。只在该等级第一次可见时生成。
        private static Texture2D MakeFrame(CardRarity rarity)
        {
            const int w = (ArtWidth + 2 * Edge) * 2, h = (ArtHeight + 2 * Edge) * 2;
            var texture = new Texture2D(w,h,TextureFormat.RGBA32,true)
            {
                name = "档案框 " + GradeName(rarity), wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Trilinear
            };
            var color = FrameColor(rarity);
            var pixels = new Color32[w*h];
            for (int j = 0; j < h; j++)
            for (int i = 0; i < w; i++)
            {
                float x = (Math.Min(i, w-1-i) + .5f)/2;
                float y = (Math.Min(j, h-1-j) + .5f)/2;
                float edge = Mathf.Min(x, y);
                if (edge > Edge + 1 || x+y < 4) continue;
                float dist = Mathf.Min(edge, (x+y-4)*.7071f);
                bool topLeft = x < y ? i < w/2 : j >= h/2;
                float along = x < y ? (float)j/h : (float)i/w;
                float shine = Mathf.Clamp01(1 - Mathf.Abs(along - .72f)*7);
                var surface = Color.Lerp(color, Color.white, shine*.35f);
                Color metal;
                if (dist < .9f || edge > Edge-.25f) metal = color * .19f;
                else if (dist < 2) metal = topLeft ? Color.Lerp(color, Color.white, .63f) : color*.72f;
                else if (dist < 4.7f) metal = surface * (topLeft ? 1f : .87f);
                else if (dist < 5.7f) metal = color * .38f;
                else metal = surface;
                if (Mathf.Abs(x+y-16) < .65f && edge > 1 && edge < 6) metal = color*.42f;
                float pin = (x-4.5f)*(x-4.5f) + (y-4.5f)*(y-4.5f);
                if (pin < 3.3f) metal = pin > 1.6f ? color*.3f : Color.Lerp(color, Color.white, .7f);
                metal.a = 1;
                pixels[j*w+i] = metal;
            }
            texture.SetPixels32(pixels);
            texture.Apply(true,true);
            return texture;
        }
    }
}
