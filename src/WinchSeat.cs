using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// How far from a mast's axis a winch sits. Masts are thinner at chest height than at their thickest, and some winches are deeper
    /// behind than others, so one distance for all would leave air between them.
    /// </summary>
    public static class WinchSeat
    {
        /// <summary>A flat back on round timber touches it only in the middle, so it goes in a little, as on the stock ships.</summary>
        internal const float Bite = 0.015f;

        /// <summary>The closest to the axis of a mast. At the axis itself it would have no side to face.</summary>
        private const float Closest = 0.02f;

        /// <summary>From the axis to the timber's surface.</summary>
        /// <param name="degrees">Round the mast, from 0 at the bow, clockwise from above.</param>
        /// <param name="up">Metres up the mast from its foot.</param>
        public static float Timber(MastSpec mast, IRigCatalog catalog, float degrees, float up) =>
            catalog.Timber(mast.Template, degrees - mast.Turn, up / mast.Scale) * mast.Scale; // the model turns, and its flats with it

        /// <summary>This winch on a mast.</summary>
        /// <param name="off">Further out than where it touches, or further in if negative.</param>
        public static WinchSpec On(MastSpec mast, IRigCatalog catalog, WinchSpec winch, float degrees, float up, float off = 0f, bool keepTurn = false) =>
            winch.OnMast(mast, Mathf.Max(Closest, Timber(mast, catalog, degrees, up) + catalog.Depth(winch) + off), degrees, up, keepTurn);

        /// <summary>How much further out a winch is than where it touches its mast.</summary>
        public static float Off(MastSpec mast, IRigCatalog catalog, WinchSpec winch)
        {
            WinchSpots.Around(mast, winch, out float degrees, out float up);
            Vector3 at = StayMath.OnMast(mast, winch.Position) * mast.Scale;
            return new Vector2(at.x, at.z).magnitude - Timber(mast, catalog, degrees, up) - catalog.Depth(winch);
        }

        /// <summary>From a winch's origin to its back, by its parts.</summary>
        /// <param name="parts">How far each reaches along the way the winch faces: x behind (negative), y in front.</param>
        /// <returns>Null if none of them tells.</returns>
        public static float? BackOf(IEnumerable<Vector2> parts)
        {
            // A shaft or a rope that leads off behind isn't what it is mounted by. A winch sticks out more than it sinks in.
            List<Vector2> body = parts.Where(p => p.y > 0f && -p.x <= p.y).ToList();
            return body.Count == 0 ? (float?)null : Mathf.Max(0f, -body.Min(p => p.x));
        }
    }

    /// <summary>
    /// Measures a stock mast where a winch goes, with the physics engine: many of the game's meshes can't be read, but most of those are
    /// colliders too, and may be used as such.
    /// </summary>
    internal static class MastTimber
    {
        /// <summary>What sticks out further than this many times the mast's own thickness isn't its pole.</summary>
        internal const float Swell = 1.5f;

        // One per mast, in its own frame, switched off but for the moment of measuring. Null: can't be measured.
        private static readonly Dictionary<Mast, MeshCollider> Shapes = new Dictionary<Mast, MeshCollider>();

        /// <summary>From the mast's axis to its surface, before scaling.</summary>
        /// <param name="degrees">From its own x axis towards its y axis.</param>
        /// <param name="z">In its own frame.</param>
        public static float? Measure(Mast mast, float radius, float degrees, float z)
        {
            if (!Shapes.TryGetValue(mast, out MeshCollider shape) || shape is object && !shape)
                Shapes[mast] = shape = Make(mast);
            if (!shape)
                return null;
            const float beside = 0.05f; // a winch is this high either way, and mustn't sink into a band
            var outward = new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad), Mathf.Sin(degrees * Mathf.Deg2Rad), 0f);
            float from = radius * Swell;
            float? most = null;
            shape.gameObject.SetActive(true);
            try
            {
                foreach (float height in new[] { z - beside, z, z + beside })
                    if (shape.Raycast(new Ray(shape.transform.parent.position + outward * from + Vector3.forward * height, -outward), out RaycastHit hit, from))
                        most = Mathf.Max(most ?? 0f, from - hit.distance);
            }
            finally
            {
                shape.gameObject.SetActive(false);
            }
            return most;
        }

        private static MeshCollider Make(Mast mast)
        {
            foreach (Mast gone in Shapes.Keys.Where(m => !m).ToList())
            {
                if (Shapes[gone])
                    Object.Destroy(Shapes[gone].transform.parent.gameObject);
                Shapes.Remove(gone);
            }
            MeshFilter pole = SparShape.SeenPole(mast);
            if (!pole)
                pole = SparShape.Model(mast.gameObject);
            if (!pole || !pole.sharedMesh)
                return null;
            Mesh mesh = pole.sharedMesh;
            MeshCollider walked = null;
            if (!mesh.isReadable)
            {
                // It can't be made a collider now, but the same mesh may have come as one.
                walked = !mast.walkColMast ? null : mast.walkColMast.GetComponents<MeshCollider>()
                    .FirstOrDefault(c => c.sharedMesh && Alike(c.sharedMesh.bounds, mesh.bounds));
                if (!walked)
                    return null;
                mesh = walked.sharedMesh;
            }
            var frame = new GameObject("Ship Builder mast gauge") { hideFlags = HideFlags.HideAndDontSave };
            frame.transform.position = new Vector3(0f, -1000f, 0f); // out of everyone's way
            var made = new GameObject("shape") { hideFlags = HideFlags.HideAndDontSave };
            made.SetActive(false);
            made.transform.SetParent(frame.transform, false);
            Transform from = pole.transform, to = mast.transform;
            made.transform.localPosition = to.InverseTransformPoint(from.position);
            made.transform.localRotation = Quaternion.Inverse(to.rotation) * from.rotation;
            made.transform.localScale = from == to ? Vector3.one : from.lossyScale / to.lossyScale.z;
            var shape = made.AddComponent<MeshCollider>();
            if (walked)
            {
                shape.cookingOptions = walked.cookingOptions;
                shape.convex = walked.convex;
            }
            shape.sharedMesh = mesh;
            return shape;
        }

        private static bool Alike(Bounds one, Bounds other)
        {
            const float near = 0.01f;
            return (one.center - other.center).magnitude < near && (one.extents - other.extents).magnitude < near;
        }
    }
}
