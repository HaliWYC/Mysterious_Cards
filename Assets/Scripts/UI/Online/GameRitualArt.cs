using UnityEngine;

internal sealed partial class GameFlow
{
    private Texture2D shopArt, deskArt, candleArt, quillArt, spentArt, wickFlame;
    private static readonly Rect FullUv = new(0,0,1,1);

    private void DrawRitualBackground(Rect bounds, bool shop)
    {
        if (shop && !shopArt) shopArt = Resources.Load<Texture2D>("Prayer/CandleShop");
        if (!shop && !deskArt) deskArt = Resources.Load<Texture2D>("Prayer/RitualDesk");
        var background = shop ? shopArt : deskArt;
        Fill(bounds, Navy);
        if (!background) return;
        var scene = RitualSurface;
        Artwork(scene,background,FullUv);
        // 书架与四角退暗，将亮度集中在商品与书写区域。
        float side = scene.width * (shop ? .35f : .19f);
        if (!stripFade) stripFade = MakeFade(true);
        var shade = new Color(.045f,.034f,.10f,shop ? .52f : .16f);
        GUI.color = QualitySettings.activeColorSpace == ColorSpace.Linear ? shade.linear : shade;
        GUI.DrawTextureWithTexCoords(new Rect(scene.x,scene.y,side,scene.height),stripFade,FullUv);
        GUI.DrawTextureWithTexCoords(new Rect(scene.xMax-side,scene.y,side,scene.height),stripFade,new Rect(1,0,-1,1));
        GUI.color = Color.white;
        Gradient(Rect.MinMaxRect(scene.x,scene.y,scene.xMax,172),.54f,true);
        Gradient(Rect.MinMaxRect(scene.x,shop ? 707 : 660,scene.xMax,scene.yMax),.78f);
    }

    private void DrawCandle(Rect r)
    {
        if (!candleArt) candleArt = Resources.Load<Texture2D>("Prayer/PrayerCandle");
        if (candleArt) Artwork(r,candleArt,FullUv);
    }

    private void DrawSpentCandle()
    {
        if (!spentArt) spentArt = Resources.Load<Texture2D>("Prayer/SpentCandle");
        if (spentArt) Artwork(Wick,spentArt,FullUv);
    }

    private void DrawQuill()
    {
        if (!quillArt) quillArt = Resources.Load<Texture2D>("Prayer/Quill");
        if (quillArt) Artwork(new Rect(cursor.x-1,cursor.y-87,88,88),quillArt,FullUv);
    }

    private void DrawLitCandle()
    {
        DrawCandle(Wick);
        if (!wickFlame) wickFlame = MakeWickFlame();
        float time = (float)(Now-litAt);
        float rise = Mathf.SmoothStep(0,1,Mathf.Clamp01(time/.25f));
        float sway = motion ? Mathf.Sin(time*6f)+.35f*Mathf.Sin(time*11.5f) : 0;
        float size = (90+3*sway)*rise;
        float x = Wick.xMin+Wick.width*.456f+sway;
        float y = Wick.yMin+6-size*.28f;
        Artwork(Center(x,y,size,size),wickFlame,FullUv);
    }

    // 一个尖顶的明亮焰芯和一圈淡金火光。只在第一次点灯时生成。
    private static Texture2D MakeWickFlame()
    {
        const int n = 128;
        var texture = new Texture2D(n,n,TextureFormat.RGBA32,false)
            { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
        for (int i=0;i<n;i++)
        for (int j=0;j<n;j++)
        {
            float x = (i+.5f)/n - .5f, y = (j+.5f)/n - .5f;
            float t = (y+.31f)/.69f;
            float alpha = .58f*Mathf.Pow(Mathf.Max(0,1-4*(x*x+y*y)),3);
            var pixel = new Color(1,.47f,.1f,alpha);
            if (t>0 && t<1)
            {
                float w = .36f*Mathf.Sqrt(t)*(1-t);
                float d = Mathf.Abs(x-.027f*Mathf.Sin(6*t)*t)/w;
                var flame = Color.Lerp(new Color(1,.5f,.04f), new Color(1,1,.83f),
                    Mathf.Clamp01(1.7f - d - 1.2f*t));
                pixel = Color.Lerp(pixel,flame,Mathf.Clamp01((1.04f-d)*13));
            }
            texture.SetPixel(i,j,pixel);
        }
        texture.Apply(false,true);
        return texture;
    }

    private static void InkSegment(Vector2 a, Vector2 b, float width, Color color)
    {
        var delta = b-a;
        var matrix = GUI.matrix;
        GUI.matrix = matrix * Matrix4x4.TRS(a,Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg),Vector3.one);
        Outline(new Rect(-width/2,-width/2,delta.magnitude+width,width),color,0,width/2);
        GUI.matrix = matrix;
    }

    private static void DrawRitualCheck(float x, float y)
    {
        var turn = new Vector2(x-2,y+5);
        InkSegment(new Vector2(x-7,y),turn,3,Glow);
        InkSegment(turn,new Vector2(x+7,y-6),3,Glow);
    }

    private void DrawInk(float elapsed)
    {
        if (strokes.Count == 0 || elapsed >= 1.65f) return;
        float lift = Mathf.SmoothStep(0,1,Mathf.InverseLerp(.18f,1.65f,elapsed));
        var ink = Color.Lerp(new Color32(40,27,56,255),new Color32(154,98,212,255),
            Mathf.InverseLerp(0,.53f,elapsed));
        ink.a = 1-lift;
        Vector2 last = default;
        for (int i=0; i<strokes.Count; i++)
        {
            var point = strokes[i];
            float wave = point.x*.017f + point.y*.013f + elapsed*4;
            point.x += lift*37*Mathf.Sin(wave);
            point.y -= lift*(190+57*Mathf.Cos(wave));
            if (i == 0) last = point;
            float width = Mathf.Lerp(i==0 ? 8 : Mathf.Clamp(6-(point-last).magnitude*.06f,3,6),1,lift);
            InkSegment(last,point,width,ink);
            if (elapsed > .12f && i%7 == 0)
                Diamond(point.x,point.y,4+2*Mathf.Sin(wave),new Color(1,.97f,1,ink.a));
            last = point;
        }
    }

    private void DisposePrayerArt()
    {
        SetQuill(false);
        if (wickFlame) Object.Destroy(wickFlame);
    }
}
