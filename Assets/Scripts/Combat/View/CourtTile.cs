using System.Collections.Generic;
using UnityEngine;

namespace Mysterious_Cards.Combat
{
    // 所有格子共享一个带切角、倒角和侧壁的模型。原点在顶面中心，XZ 范围各为一格。
    internal static class CourtTile
    {
        internal static Mesh Create()
        {
            var points = new List<Vector3>();
            var indices = new List<int>();

            Vector3[] Ring(float x, float z, float y) => new[]
            {
                new Vector3(-x + 0.046f, y, z), new Vector3(x - 0.046f, y, z),
                new Vector3(x, y, z - 0.033f), new Vector3(x, y, -z + 0.033f),
                new Vector3(x - 0.046f, y, -z), new Vector3(-x + 0.046f, y, -z),
                new Vector3(-x, y, -z + 0.033f), new Vector3(-x, y, z - 0.033f)
            };

            // 每个切面独用顶点，窄倒角和石面之间保留硬边法线。
            void Join(Vector3[] inner, Vector3[] outer)
            {
                for (int i = 0; i < inner.Length; i++)
                {
                    int next = (i + 1) % inner.Length;
                    int n = points.Count;
                    points.Add(inner[i]);
                    points.Add(outer[i]);
                    points.Add(outer[next]);
                    points.Add(inner[next]);
                    indices.AddRange(new[] { n, n + 1, n + 2, n, n + 2, n + 3 });
                }
            }

            var face = Ring(0.49f, 0.491f, 0);
            var lip = Ring(0.5f, 0.5f, -0.2f);
            points.AddRange(face);
            for (int i = 1; i < face.Length - 1; i++)
                indices.AddRange(new[] { 0, i, i + 1 });
            Join(face, lip);
            Join(lip, Ring(0.5f, 0.5f, -1));

            var mesh = new Mesh { name = "Court Tile" };
            mesh.SetVertices(points);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
