using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

internal sealed partial class GameFlow
{
    // 首屏给可选英雄的立绘多留一行标题的高度，末屏可完整放下三组五条途径。
    private const int PathwayHeight = 92, PathwayHeader = 34, PathwayGap = 10;
    private const int FeaturedPathwayHeight = PathwayHeight + PathwayHeader;
    private readonly ScrollArea pathwayArea = new();
    private readonly List<(CombatUI.PathwayStrip Strip, string Name, float Top, float Height)> pathwayRows = new();
    private readonly List<(string Name, string Count, float Top)> pathwayHeaders = new();
    private float activePathwayTop;

    // 归属由途径决定，和场景中是否配置了美术资源无关。
    private static string OldOneKey(PathwayType path) => path switch
    {
        PathwayType.Fool or PathwayType.Error or PathwayType.Door => "oldOne.Mysteries",
        PathwayType.Visionary or PathwayType.Sun or PathwayType.Tyrant or
            PathwayType.WhiteTower or PathwayType.HangedMan => "oldOne.Almighty",
        PathwayType.Darkness or PathwayType.Death or PathwayType.TwilightGiant => "oldOne.Darkness",
        PathwayType.RedPriest or PathwayType.Demoness => "oldOne.Calamity",
        PathwayType.Mother or PathwayType.Moon => "oldOne.Origin",
        PathwayType.Hermit or PathwayType.Paragon => "oldOne.Knowledge",
        PathwayType.WheelOfFortune => "oldOne.Light",
        PathwayType.BlackEmperor or PathwayType.Justiciar => "oldOne.Anarchy",
        PathwayType.Abyss or PathwayType.Chained => "oldOne.Devils",
        _ => throw new ArgumentOutOfRangeException(nameof(path), path, "缺少对应旧日")
    };

    internal static IEnumerable<IGrouping<string, CombatUI.PathwayStrip>> GroupPathways(CombatUI.PathwayStrip[] configured)
    {
        var strips = new List<CombatUI.PathwayStrip>();
        var seen = new HashSet<PathwayType>();
        foreach (var strip in configured ?? Array.Empty<CombatUI.PathwayStrip>())
            if (strip != null && strip.pathway != PathwayType.None && seen.Add(strip.pathway)) strips.Add(strip);
        // 旧场景也补全各组。组内保留配置顺序，组间按途径目录排序。
        foreach (PathwayType path in Enum.GetValues(typeof(PathwayType)))
            if (path != PathwayType.None && seen.Add(path)) strips.Add(new CombatUI.PathwayStrip { pathway = path });
        return strips.GroupBy(strip => OldOneKey(strip.pathway)).OrderBy(group => group.Min(strip => (int)strip.pathway));
    }

    private void LoadPathwayStrips()
    {
        pathwayRows.Clear();
        pathwayHeaders.Clear();
        pathwayArea.Offset = 0;
        float top = 0;
        foreach (var group in GroupPathways(deckUI.hall.pathwayStrips))
        {
            pathwayHeaders.Add((collection.Terms.Text(group.Key), group.Count().ToString(), top));
            top += PathwayHeader;
            foreach (var strip in group)
            {
                bool available = strip.pathway == PathwayType.Fool;
                if (available) activePathwayTop = top;
                string name = strip.displayName;
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = collection.Terms.Text("pathway." + strip.pathway);
                    if (name.StartsWith("[",StringComparison.Ordinal)) name = strip.pathway.ToString();
                }
                float height = available ? FeaturedPathwayHeight : PathwayHeight;
                pathwayRows.Add((strip,name,top,height));
                top += height + PathwayGap;
            }
        }
        LayoutPathways();
    }

    private void LayoutPathways()
    {
        float extra = Mathf.Clamp((Screen.width/UiScale-1440)*.5f,0,112);
        pathwayArea.Place(Rect.MinMaxRect(25-extra,190,248,792),262);
        var last = pathwayRows[^1];
        pathwayArea.Resize(last.Top + last.Height);
    }

    // 滚轮每次对齐一条途径。拖动滑块仍可停在任意位置。
    private void ScrollPathways(bool up)
    {
        float target = up ? 0 : pathwayArea.Max;
        foreach (var row in pathwayRows)
        {
            float stop = row.Top - PathwayHeader;
            if (up && stop < pathwayArea.Offset - .5f) target = stop;
            if (!up && stop > pathwayArea.Offset + .5f) { target = stop; break; }
        }
        pathwayArea.Offset = Mathf.Clamp(target,0,pathwayArea.Max);
    }

    private bool DrawPathwayList()
    {
        LayoutPathways();
        var view = pathwayArea.View;
        var choosing = ScreenPage == Page.DeckPath;
        Fill(Rect.MinMaxRect(view.x-9,122,273,806),SoftShade);
        Caption(Center(view.center.x,154,view.width,42),"低序列   ·   9 — 7",20,Gold);
        Rule(view.center.x,178,view.width-12,Rim);
        DrawRail(pathwayArea);
        if (painting) BeginPage(pathwayArea);
        foreach (var (strip,name,top,height) in pathwayRows)
        {
            var row = new Rect(view.x,view.y+top-pathwayArea.Offset,view.width,height);
            if (row.y >= view.yMax) break;
            if (row.yMax <= view.y + PathwayHeader) continue;
            bool available = strip.pathway == PathwayType.Fool;
            bool inside = cursor.y >= view.y + PathwayHeader && view.Contains(cursor) && row.Contains(cursor);
            if (!painting)
            {
                if (choosing && available && inside && Clicked(row))
                {
                    OpenAbilities(Page.DeckAbility);
                    return true;
                }
                continue;
            }

            bool highlight = available && (!choosing || (inside && DeckHot(row)));
            row.position -= view.position;
            DrawPathwayRow(row,strip,name,available,highlight);
        }
        if (painting)
        {
            DrawOldOneHeaders(view);
            EndPage();
        }
        return false;
    }

    // 当前旧日停在可视区顶部，下一组的标题向上将它推走。
    private void DrawOldOneHeaders(Rect view)
    {
        for (int i = 0; i < pathwayHeaders.Count; i++)
        {
            var (name,count,top) = pathwayHeaders[i];
            float y = Mathf.Max(0,top-pathwayArea.Offset);
            if (y >= view.height) break;
            if (i+1 < pathwayHeaders.Count)
                y = Mathf.Min(y,pathwayHeaders[i+1].Top-pathwayArea.Offset-PathwayHeader);
            if (y <= -PathwayHeader) continue;

            Fill(new Rect(0,y,view.width,PathwayHeader),Ink);
            float center = y + PathwayHeader*.5f;
            text.alignment = TextAnchor.MiddleLeft;
            Caption(new Rect(14,y,view.width-68,PathwayHeader),name,18,Gold);
            text.alignment = TextAnchor.MiddleCenter;
            Caption(Center(view.width-35,center,38,PathwayHeader),count,17,Gold);
            float left = 26 + name.Length*18, right = view.width-56;
            if (right > left) Rule((left+right)*.5f,center,right-left,Rim);
        }
    }

    private void DrawPathwayRow(Rect row, CombatUI.PathwayStrip strip, string name, bool available, bool highlight)
    {
        Color ground = new Color32(31,22,50,255);
        Frame(row,highlight ? Mint : available ? Brass : Rim,ground,2);
        var art = strip.artwork ? strip.artwork : available ? deckSetup.heroArtwork : null;
        if (art)
        {
            // 裁取眼睛附近的横幅。两侧渐隐，中央保留立绘本色。
            var image = Rect.MinMaxRect(row.x+row.width*.19f,row.y+3,row.xMax-3,row.yMax-3);
            Portrait(image,art,strip.fromTop);
            DrawStripFade(new Rect(image.x,image.y,image.width*.43f,image.height),ground);
            DrawStripFade(new Rect(image.x+image.width*.55f,image.y,image.width*.45f,image.height),ground,true);
        }
        if (!available) Fill(row,SoftShade);
        // 徽记统一靠右。窄屏中锁稍向右让位，给六字途径名称留足空间。
        var symbol = Center(row.xMax-35,row.center.y,53,61);
        var padlock = Center(Mathf.Max(row.center.x,row.x+136),row.center.y,31,36);
        if (strip.symbol) DrawPathwaySymbol(symbol,strip.symbol,deckUI.hall.pathwayInk);
        else if (strip.pathway == PathwayType.Fool) DrawFoolEmblem(symbol,1,Glow);
        text.alignment = TextAnchor.MiddleLeft;
        var label = Rect.MinMaxRect(row.x+14,row.y,(available ? symbol.xMin : padlock.xMin)-4,row.yMax);
        float width = art ? Mathf.Min(label.width,row.width*.39f) : label.width;
        int size = Mathf.Clamp(Mathf.FloorToInt(width/Mathf.Max(1,name.Length)),15,22);
        Caption(label,name,size,highlight ? Glow : available ? Paper : Muted);
        text.alignment = TextAnchor.MiddleCenter;
        if (!available)
        {
            Fill(row,SoftShade);
            Seal(padlock,1);
        }
    }

    private void DrawPathwaySymbol(Rect slot, Sprite icon, Material ink)
    {
        var r = FitArt(slot,icon);
        if (!ink || icon.texture != ink.mainTexture)
        {
            Portrait(r,icon);
            return;
        }
        var uv = CardManager.PortraitCrop(icon,r.width/r.height);
        if (CardManager.FrameSet.ClipPage(ref r,ref uv,pageHeight))
            Graphics.DrawTexture(r,icon.texture,uv,0,0,0,0,Color.white,ink);
    }
}
