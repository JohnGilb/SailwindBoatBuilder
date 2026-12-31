using System.Collections.Generic;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A stay's looks: a rope with a seized eye at each end. Made to length, as a stretched stock stay would have thicker
    /// rope and longer fittings. Its origin is at the top, and it hangs down its own z axis, like the stock ones.
    /// </summary>
    internal static class StayMesh
    {
        private const int Sides = 8;

        public static Mesh Make(float length, float radius)
        {
            float thick = radius * 1.8f, seizing = StayMath.Fittings / 2f;
            // Distance from the top, and radius there.
            var profile = new[]
            {
                new Vector2(0f, 0f), new Vector2(0f, thick), new Vector2(seizing - 0.03f, thick), new Vector2(seizing, radius),
                new Vector2(length - seizing, radius), new Vector2(length - seizing + 0.03f, thick), new Vector2(length, thick), new Vector2(length, 0f)
            };
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            foreach (Vector2 ring in profile)
                for (int side = 0; side <= Sides; side++)
                {
                    float angle = side * 2f * Mathf.PI / Sides;
                    vertices.Add(new Vector3(Mathf.Cos(angle) * ring.y, Mathf.Sin(angle) * ring.y, -ring.x));
                    uvs.Add(new Vector2((float)side / Sides, ring.x));
                }
            for (int ring = 0; ring < profile.Length - 1; ring++)
                for (int side = 0; side < Sides; side++)
                {
                    int at = ring * (Sides + 1) + side, below = at + Sides + 1;
                    triangles.AddRange(new[] { at, below, at + 1, at + 1, below, below + 1 });
                }
            var mesh = new Mesh { name = "stay" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
