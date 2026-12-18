using UnityEngine;

internal sealed partial class GameFlow
{
    private Material manuscriptArt;
    private Mesh manuscriptScraps;
    private bool manuscriptLoaded;
    private static readonly int ManuscriptCrop = Shader.PropertyToID("_Crop");
    private static readonly int ManuscriptState = Shader.PropertyToID("_Manuscript");

    private bool PrepareManuscript(bool grey, int action, float progress)
    {
        if (!manuscriptLoaded)
        {
            manuscriptLoaded = true;
            var shader = Resources.Load<Shader>("CardFrames/Manuscript");
            if (shader && shader.isSupported)
                manuscriptArt = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }
        if (!manuscriptArt) return false;
        manuscriptArt.SetVector(ManuscriptState, new Vector4(grey ? 1 : 0, action, progress, 0));
        return true;
    }

    private bool DrawManuscriptPortrait(Rect face, Sprite sprite, bool grey, int action, float progress)
    {
        if (!painting || !sprite || Event.current.type != EventType.Repaint) return false;
        var crop = CardManager.PortraitCrop(sprite, face.width / face.height);
        var uv = FullUv;
        if (!CardManager.FrameSet.ClipPage(ref face, ref uv, pageHeight)) return true;
        if (!PrepareManuscript(grey, action, progress)) return false;
        manuscriptArt.SetVector(ManuscriptCrop, new Vector4(crop.x, crop.y, crop.width, crop.height));
        Graphics.DrawTexture(face, sprite.texture, uv, 0, 0, 0, 0, Color.white, manuscriptArt, 0);
        return true;
    }

    private void DrawPaperFragments(Rect face, int action, float progress)
    {
        if (!painting || action == 0 || progress >= 1 || Event.current.type != EventType.Repaint ||
            !PrepareManuscript(false, action, progress)) return;
        if (!manuscriptScraps) manuscriptScraps = MakeManuscriptScraps();
        var transform = Matrix4x4.TRS(face.position, Quaternion.identity, new Vector3(face.width, face.height, 1));
        if (manuscriptArt.SetPass(1)) Graphics.DrawMeshNow(manuscriptScraps, transform);
    }

    // 每张纸片只存四角和编号。与 Manuscript.hlsl 的 ScrapGrid 一致，整批一次绘制。
    private static Mesh MakeManuscriptScraps()
    {
        const int count = 10 * 14;
        var vertices = new Vector3[count * 4];
        var indices = new int[vertices.Length];
        for (int i = 0; i < count; ++i)
        {
            vertices[4*i]     = new Vector3(-.5f, -.5f, i);
            vertices[4*i + 1] = new Vector3( .5f, -.5f, i);
            vertices[4*i + 2] = new Vector3( .5f,  .5f, i);
            vertices[4*i + 3] = new Vector3(-.5f,  .5f, i);
        }
        for (int i = 0; i < indices.Length; ++i) indices[i] = i;
        var mesh = new Mesh { name = "文稿碎片", hideFlags = HideFlags.HideAndDontSave, vertices = vertices };
        mesh.SetIndices(indices, MeshTopology.Quads, 0);
        mesh.UploadMeshData(true);
        return mesh;
    }

    private void DisposeManuscriptArt()
    {
        if (manuscriptArt) Object.Destroy(manuscriptArt);
        if (manuscriptScraps) Object.Destroy(manuscriptScraps);
        manuscriptLoaded = false;
    }
}
