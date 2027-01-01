using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Shrouds on the ship: ropes from the masthead to the rails, and rungs between them if one is to climb them. The ropes are
    /// only to look at. What is climbed is solid, on the copy that people walk on, so it also stops sails from swinging through.
    /// </summary>
    internal static class ShroudBuilder
    {
        private const float RungsApart = 0.42f, FirstRung = 0.7f, Narrowest = 0.35f;

        /// <summary>All coordinates in the meshes are the ship's.</summary>
        /// <param name="walked">Where the mast's shape is in the walked copy.</param>
        public static void Build(BoatRefs ship, MastSpec mast, Transform spar, Transform walked, Vector3 shipInWalk, Quaternion turnInWalk, IRigCatalog catalog, List<Mesh> made)
        {
            ShroudSpec spec = mast.Shrouds;
            Material rope = Rope(ship);
            Place(NewObject("shrouds", spar, Ropes(mast, catalog).Make("shrouds", made), rope), ship);
            if (spec.Ratlines)
                foreach (List<Vector3> feet in Sides(spec).Where(f => f.Count > 1))
                    Ratlines(ship, Head(mast, feet, catalog), feet, Mathf.Sign(feet[0].x), spar, walked, shipInWalk, turnInWalk, rope, spec.Radius, Limit(mast, catalog), made);
        }

        /// <summary>What there is to see of a mast's shrouds, as a shape in green.</summary>
        public static GameObject Shape(BoatRefs ship, MastSpec mast, IRigCatalog catalog)
        {
            Tubes all = Ropes(mast, catalog);
            if (mast.Shrouds.Ratlines)
                foreach (List<Vector3> feet in Sides(mast.Shrouds).Where(f => f.Count > 1))
                    Rungs(all, Head(mast, feet, catalog), feet, mast.Shrouds.Radius, Limit(mast, catalog), out _, out _);
            return Ghost.Of(all.Make("shrouds", new List<Mesh>()), ship.transform);
        }

        private static IEnumerable<List<Vector3>> Sides(ShroudSpec spec) => new[] { spec.Port, spec.Starboard }.Where(f => f != null && f.Count > 0);

        private static float Radius(MastSpec mast, IRigCatalog catalog) => (catalog.Mast(mast.Template)?.Radius ?? 0.1f) * mast.Scale;

        /// <summary>Where the ropes of one side begin.</summary>
        private static Vector3 Head(MastSpec mast, List<Vector3> feet, IRigCatalog catalog) =>
            ShroudEdits.Top(mast, mast.Shrouds, catalog) + Vector3.right * Mathf.Sign(feet[0].x) * Radius(mast, catalog) * 0.6f;

        /// <summary>How high the rungs go: up to where one can take hold of the nest.</summary>
        private static float Limit(MastSpec mast, IRigCatalog catalog) => Mathf.Min(ShroudEdits.Top(mast, mast.Shrouds, catalog).y,
            mast.Nest == null ? float.MaxValue : ShroudEdits.Top(mast, new ShroudSpec { Down = mast.Nest.Down }, catalog).y - 0.4f);

        private static Tubes Ropes(MastSpec mast, IRigCatalog catalog)
        {
            ShroudSpec spec = mast.Shrouds;
            Vector3 top = ShroudEdits.Top(mast, spec, catalog);
            var ropes = new Tubes();
            foreach (List<Vector3> feet in Sides(spec))
            {
                Vector3 head = Head(mast, feet, catalog);
                foreach (Vector3 foot in feet)
                {
                    Vector3 up = (head - foot).normalized;
                    ropes.Add(head, foot, spec.Radius);
                    ropes.Add(foot + up * 0.12f, foot + up * 0.32f, spec.Radius * 3f); // the deadeyes
                    ropes.Add(foot + up * 0.42f, foot + up * 0.58f, spec.Radius * 3f);
                }
            }
            // A collar where they hold on to the mast.
            Vector3 along = StayMath.Turned(mast.Lean, Vector3.up);
            ropes.Add(top + along * 0.08f, top - along * 0.08f, Radius(mast, catalog) * 0.75f + spec.Radius);
            return ropes;
        }

        /// <summary>The rungs between the ropes of one side, and the heights of the lowest and the highest.</summary>
        private static void Rungs(Tubes rungs, Vector3 head, List<Vector3> feet, float thick, float limit, out float bottom, out float highest)
        {
            Vector3 fore = feet.First(), aft = feet.Last();
            highest = bottom = Mathf.Max(fore.y, aft.y) + FirstRung;
            for (float y = bottom; y < limit && (Along(fore, head, y) - Along(aft, head, y)).magnitude > Narrowest; y += RungsApart)
            {
                rungs.Add(Along(fore, head, y), Along(aft, head, y), Mathf.Max(0.012f, thick * 0.6f));
                highest = y;
            }
        }

        private static Vector3 Along(Vector3 foot, Vector3 head, float y) => Vector3.Lerp(foot, head, (y - foot.y) / (head.y - foot.y));

        private static void Ratlines(BoatRefs ship, Vector3 head, List<Vector3> feet, float side, Transform spar, Transform walked, Vector3 shipInWalk, Quaternion turnInWalk, Material rope, float thick, float limit, List<Mesh> made)
        {
            Vector3 fore = feet.First(), aft = feet.Last();
            var rungs = new Tubes();
            Rungs(rungs, head, feet, thick, limit, out float bottom, out float highest);
            Vector3 At(Vector3 foot, float y) => Along(foot, head, y);
            if (highest - bottom < 1f)
                return;
            // Climbing needs a convex shape: a thin slab, a little outside the rungs' middle.
            const float half = 0.03f;
            Vector3 normal = Vector3.Cross(fore - aft, head - aft).normalized * half;
            var corners = new[] { At(fore, bottom - 0.4f), At(aft, bottom - 0.4f), At(aft, highest), At(fore, highest) };
            var slab = new Mesh { name = "ratlines" };
            slab.vertices = corners.Select(c => c + normal).Concat(corners.Select(c => c - normal)).ToArray();
            slab.triangles = new[] { 0, 1, 2, 0, 2, 3, 6, 5, 4, 7, 6, 4, 0, 4, 5, 0, 5, 1, 1, 5, 6, 1, 6, 2, 2, 6, 7, 2, 7, 3, 3, 7, 4, 3, 4, 0 };
            slab.RecalculateBounds();
            slab.RecalculateNormals();
            made.Add(slab);

            string name = side < 0f ? "ratlines port" : "ratlines starboard";
            GameObject seen = NewObject(name, spar, rungs.Make(name, made), rope);
            Place(seen, ship);
            seen.layer = 0;
            var hit = seen.AddComponent<MeshCollider>();
            hit.convex = true;
            hit.sharedMesh = slab;
            hit.isTrigger = true;
            seen.AddComponent<GPButtonRatlines>();

            var solid = new GameObject(name) { layer = walked.gameObject.layer, tag = "Ratlines" };
            solid.transform.SetParent(walked, false);
            solid.transform.SetPositionAndRotation(shipInWalk, turnInWalk);
            var climbed = solid.AddComponent<MeshCollider>();
            climbed.convex = true;
            climbed.sharedMesh = slab;
        }

        private static GameObject NewObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var made = new GameObject(name) { layer = parent.gameObject.layer };
            made.transform.SetParent(parent, false);
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            made.AddComponent<MeshRenderer>().sharedMaterial = material;
            return made;
        }

        private static void Place(GameObject part, BoatRefs ship) => part.transform.SetPositionAndRotation(ship.transform.position, ship.transform.rotation);

        // ---- Rope ----

        private static Material plain;

        /// <summary>The ship's own rope, or the game's. By name, as many stays are painted like the hull.</summary>
        public static Material Rope(BoatRefs ship)
        {
            bool IsRope(Material m) => m && m.name.StartsWith("rope static");
            Material own = ship.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(IsRope);
            if (own)
                return own;
            if (!plain)
                plain = Resources.FindObjectsOfTypeAll<Material>().Where(IsRope).OrderBy(m => m.name.Length).FirstOrDefault();
            return plain ? plain : ship.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.sharedMaterial).FirstOrDefault(m => m);
        }

        /// <summary>Many round bars in one mesh.</summary>
        private class Tubes
        {
            private const int Sides = 6;
            private readonly List<Vector3> vertices = new List<Vector3>(), normals = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int> triangles = new List<int>();

            public void Add(Vector3 a, Vector3 b, float radius)
            {
                Quaternion along = Quaternion.LookRotation(b - a);
                int first = vertices.Count;
                foreach (Vector3 end in new[] { a, b })
                    for (int side = 0; side <= Sides; side++)
                    {
                        float angle = side * 2f * Mathf.PI / Sides;
                        Vector3 out_ = along * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                        vertices.Add(end + out_ * radius);
                        normals.Add(out_);
                        uvs.Add(new Vector2((float)side / Sides, end == a ? 0f : (b - a).magnitude));
                    }
                for (int side = 0; side < Sides; side++)
                {
                    int at = first + side, far = at + Sides + 1;
                    triangles.AddRange(new[] { at, at + 1, far, at + 1, far + 1, far });
                }
                // Ends, or short thick ones would be seen through.
                foreach (int ring in new[] { first, first + Sides + 1 })
                    for (int side = 1; side < Sides - 1; side++)
                        triangles.AddRange(ring == first ? new[] { ring, ring + side + 1, ring + side } : new[] { ring, ring + side, ring + side + 1 });
            }

            public Mesh Make(string name, List<Mesh> made)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetUVs(0, uvs);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                made.Add(mesh);
                return mesh;
            }
        }
    }
}
