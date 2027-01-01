using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>A pulley that was put somewhere, with the game's own block to see. The sheet turns at its origin.</summary>
    public class Pulley : MonoBehaviour
    {
        private const string Model = "rope_holder"; // the mesh, on most of the game's ships
        private const float Reach = 0.6f; // a block is no larger
        private const float Same = 0.05f; // places come out a centimetre apart when she is far from the middle of the world

        /// <summary>The model's foot is at its y axis, and its axle along z. Ours then lies across the ship when it stands on deck.</summary>
        private static readonly Quaternion Tilt = Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(-90f, 0f, 0f);

        public PointSpec Spec { get; private set; }

        /// <summary>Makes a pulley of this point, or moves the one it is.</summary>
        /// <param name="ship">In whose frame the place is.</param>
        public static Pulley On(Transform point, Transform ship, PointSpec place)
        {
            var pulley = point.GetComponent<Pulley>();
            if (!pulley)
            {
                pulley = point.gameObject.AddComponent<Pulley>();
                GameObject block = Block(ship);
                block.transform.SetParent(point, false);
                block.transform.localRotation = Tilt;
                block.transform.localScale = Vector3.one / point.lossyScale.z;
            }
            pulley.Spec = place;
            Stand(point, ship, place);
            return pulley;
        }

        public static void Stand(Transform point, Transform ship, PointSpec place) =>
            point.SetPositionAndRotation(ship.TransformPoint(place.At), ship.rotation * Quaternion.Euler(place.Angles));

        /// <summary>In green, not switched on yet.</summary>
        internal static GameObject Shape(Transform ship)
        {
            var holder = new GameObject("pulley shape");
            holder.SetActive(false);
            GameObject block = Block(ship);
            block.transform.SetParent(holder.transform, false);
            block.transform.localRotation = Tilt;
            Ghost.Paint(holder);
            return holder;
        }

        private static GameObject Block(Transform ship)
        {
            var made = new GameObject("pulley block");
            Find(ship, out Mesh mesh, out Material[] looks);
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            made.AddComponent<MeshRenderer>().sharedMaterials = looks;
            return made;
        }

        private static Mesh shape;

        private static void Find(Transform ship, out Mesh mesh, out Material[] looks)
        {
            // Those of this ship first, for their colour.
            MeshRenderer[] hers = ship.GetComponentsInChildren<MeshRenderer>(true);
            MeshRenderer like = hers.FirstOrDefault(IsBlock);
            if (!shape || !like)
            {
                MeshRenderer any = Resources.FindObjectsOfTypeAll<MeshRenderer>().FirstOrDefault(r => IsBlock(r) && r.GetComponent<MeshFilter>().sharedMesh.name == Model);
                if (any)
                    shape = any.GetComponent<MeshFilter>().sharedMesh;
                like = like ? like : any;
            }
            if (!shape)
                shape = Resources.FindObjectsOfTypeAll<Mesh>().FirstOrDefault(m => m.name == Model);
            if (!shape)
                Debug.LogWarning("[Ship Builder] the game's model of a pulley isn't there, so ours can't be seen");
            mesh = shape;
            looks = like ? like.sharedMaterials : hers.Where(r => r.sharedMaterial).Take(1).SelectMany(r => r.sharedMaterials).ToArray();
        }

        private static bool IsBlock(MeshRenderer looks)
        {
            Mesh mesh = looks.GetComponent<MeshFilter>()?.sharedMesh;
            return mesh && mesh.name.StartsWith(Model, StringComparison.Ordinal) && looks.sharedMaterial && !looks.GetComponentInParent<Pulley>();
        }

        // ---- The blocks that the builders put there ----

        /// <summary>The block that a stock mast's sheet point is on, or null if it has none of its own.</summary>
        private static MeshRenderer BuildersBlock(Mast mast, Transform point) => new[] { point, point.parent }
            .Where(t => t && t != mast.transform && !t.GetComponent<Pulley>()).Select(t => t.GetComponent<MeshRenderer>())
            .FirstOrDefault(r => r && r.GetComponent<MeshFilter>()?.sharedMesh is Mesh mesh
                && Vector3.Scale(mesh.bounds.size, r.transform.lossyScale).magnitude < Reach);

        /// <summary>Nothing goes through a block any more once its sheet was led elsewhere, unless another mast of hers uses it.</summary>
        internal static void HideBlock(BoatRefs ship, Mast mast, Transform point)
        {
            MeshRenderer block = BuildersBlock(mast, point);
            if (block && !ship.GetComponentsInChildren<Mast>(true).Any(m => m.midRopeAtt != null && m.midRopeAtt.Contains(point)))
                block.enabled = false;
        }

        /// <summary>
        /// A mast of ours that stands where the stock one did has a copy of the block. It is there as long as a sheet goes through
        /// it, also if the stock one was hidden for want of a sail.
        /// </summary>
        internal static void ShowBlocks(Mast built, SparSpec spec)
        {
            Mast stock = spec.Template?.Find();
            Transform model = built.transform.Find("model");
            List<PointSpec> pulleys = spec.Sails.Select(s => s.SheetPoint).Where(p => p != null).ToList();
            if (!stock || !model || stock.midRopeAtt == null || pulleys.Count == 0)
                return;
            foreach (MeshRenderer block in stock.midRopeAtt.Where(p => p && p.IsChildOf(stock.transform)).Distinct().Select(p => BuildersBlock(stock, p)).Where(b => b))
            {
                Vector3 at = stock.transform.InverseTransformPoint(block.transform.position);
                foreach (MeshRenderer copy in model.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name == block.name
                             && (model.InverseTransformPoint(r.transform.position) - at).magnitude < Same))
                    copy.enabled = pulleys.Any(p => !p.Placed);
            }
        }
    }
}
