using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// How long and thick a stock mast or stay is, in its own units: its origin is near the top, and it hangs down its z axis.
    /// </summary>
    public struct SparShape
    {
        /// <summary>From its origin down to its foot.</summary>
        public float Length;
        /// <summary>From its origin up to the very top: some have a pole there. Negative if it begins lower.</summary>
        public float Above;
        public float Radius;
        public Vector3 Center;

        /// <summary>Colliders of the game's own masts are up to 25% shorter than what one sees of them.</summary>
        private const float Alike = 0.3f;

        /// <summary>
        /// Usually its model tells. But a ship mod may build on another ship's mast, hide the model that came with it, and hang
        /// its own below (the Starling is made from the cutter). The game itself needs the collider, so that one was fitted.
        /// </summary>
        public static bool UseCollider(bool modelShown, float model, float collider) =>
            !modelShown && collider > 0f && Mathf.Abs(collider - model) > Alike * model;

        /// <summary>False if it has no model of its own.</summary>
        public static bool Read(GameObject spar, out SparShape shape)
        {
            if (!ReadModel(spar, out shape))
                return ReadChild(spar, out shape);
            var renderer = spar.GetComponent<Renderer>();
            var col = spar.GetComponent<CapsuleCollider>();
            if (col && col.direction == 2 && UseCollider(!renderer || renderer.enabled, shape.Length, col.height / 2f - col.center.z))
                shape = new SparShape { Length = col.height / 2f - col.center.z, Above = col.height / 2f + col.center.z, Radius = col.radius, Center = col.center };
            return true;
        }

        /// <summary>
        /// The model of a mast. Some ship mods hang it below the mast, among its shrouds and blocks (the Starling's topmast and
        /// brig masts). Null if she has none, being drawn as part of the hull.
        /// </summary>
        public static MeshFilter Model(GameObject spar)
        {
            var own = spar.GetComponent<MeshFilter>();
            if (own && own.sharedMesh)
                return own;
            var mast = spar.GetComponent<Mast>();
            if (!mast || mast.onlyStaysails)
                return null;
            var col = spar.GetComponent<CapsuleCollider>();
            Vector2 ends = col && col.direction == 2 ? new Vector2(col.center.z - col.height / 2f, col.center.z + col.height / 2f) : Vector2.zero;
            return spar.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh && f.GetComponent<MeshRenderer>() is MeshRenderer r && r && r.enabled
                    && f.GetComponentsInParent<Sail>(true).Length == 0 && (IsAlong(In(spar.transform, f), mast.mastHeight) || HasEnds(In(spar.transform, f), ends)))
                .OrderByDescending(f => In(spar.transform, f).size.z).FirstOrDefault();
        }

        /// <summary>As long as what sails hang on, slim, and round the mast's own axis.</summary>
        public static bool IsAlong(Bounds model, float band) =>
            band > 0f && model.size.z >= band * 0.8f && Mathf.Max(model.extents.x, model.extents.y) < 1f
            && new Vector2(model.center.x, model.center.y).magnitude < 0.5f;

        /// <summary>It ends where the mast's collider does. Then it may have crosstrees, too.</summary>
        /// <param name="ends">Foot and top.</param>
        public static bool HasEnds(Bounds model, Vector2 ends)
        {
            const float near = 0.8f;
            return ends.y > ends.x && Mathf.Abs(model.min.z - ends.x) < near && Mathf.Abs(model.max.z - ends.y) < near
                && model.min.x < 0f && model.max.x > 0f && model.min.y < 0f && model.max.y > 0f;
        }

        private static Bounds In(Transform spar, MeshFilter part)
        {
            Bounds box = part.sharedMesh.bounds;
            Bounds? all = null;
            for (int corner = 0; corner < 8; corner++)
            {
                var side = new Vector3((corner & 1) * 2 - 1, (corner & 2) - 1, (corner & 4) / 2 - 1);
                Vector3 at = spar.InverseTransformPoint(part.transform.TransformPoint(box.center + Vector3.Scale(box.extents, side)));
                if (all == null)
                    all = new Bounds(at, Vector3.zero);
                Bounds grown = all.Value;
                grown.Encapsulate(at);
                all = grown;
            }
            return all.Value;
        }

        /// <summary>Its collider tells the thickness, if it has one: the model may have a cap or a hoop on it.</summary>
        private static bool ReadChild(GameObject spar, out SparShape shape)
        {
            shape = new SparShape();
            MeshFilter model = Model(spar);
            if (!model)
                return false;
            Bounds bounds = In(spar.transform, model);
            var col = spar.GetComponent<CapsuleCollider>();
            float radius = col && col.direction == 2 ? col.radius : Mathf.Min(bounds.extents.x, bounds.extents.y, bounds.size.z * 0.015f);
            shape = new SparShape { Length = -bounds.min.z, Above = bounds.max.z, Radius = radius, Center = bounds.center };
            return true;
        }

        /// <summary>By the model alone, as versions before 0.2 did.</summary>
        public static bool ReadModel(GameObject spar, out SparShape shape)
        {
            shape = new SparShape();
            var filter = spar.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh)
                return false;
            Bounds bounds = filter.sharedMesh.bounds;
            shape = new SparShape { Length = -bounds.min.z, Above = bounds.max.z, Radius = Mathf.Min(bounds.extents.x, bounds.extents.y), Center = bounds.center };
            return true;
        }
    }
}
