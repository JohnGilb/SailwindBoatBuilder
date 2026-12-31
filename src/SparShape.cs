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
                return false;
            var renderer = spar.GetComponent<Renderer>();
            var col = spar.GetComponent<CapsuleCollider>();
            if (col && col.direction == 2 && UseCollider(!renderer || renderer.enabled, shape.Length, col.height / 2f - col.center.z))
                shape = new SparShape { Length = col.height / 2f - col.center.z, Above = col.height / 2f + col.center.z, Radius = col.radius, Center = col.center };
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
