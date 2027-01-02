using System.Collections.Generic;
using System.Linq;
using cakeslice;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// The shipyard's outline: in red around whatever keeps the rig from being finished, and in a light colour around what is
    /// picked in our window. The yard only shows its own on the sail that is picked in its menu, and only on what the sail hits.
    /// </summary>
    internal class Outlines
    {
        internal const string MarkName = "conflict outline";

        /// <summary>The game has three colours. The second is the one it has round a thing that one points at.</summary>
        public const int Picked = 1, Wrong = 2;

        private static readonly Color Strong = new Color(0.1f, 1f, 0.9f, 1f);

        private readonly int color;
        public Outlines(int color) => this.color = color;

        private OutlineEffect lit;
        private Color was;

        /// <summary>The game's own colour for it is hardly seen on a whole mast in daylight, so that is another while ours is shown.</summary>
        private void Light(bool on)
        {
            if (color != Picked || on == lit)
                return;
            if (!on)
            {
                lit.lineColor1 = was;
                lit = null;
                return;
            }
            lit = Camera.main ? Camera.main.GetComponent<OutlineEffect>() : null;
            if (!lit)
                return;
            was = lit.lineColor1;
            lit.lineColor1 = Strong;
        }

        /// <summary>Those with something to show, and the effect that draws both sides for them.</summary>
        private static readonly HashSet<Outlines> shown = new HashSet<Outlines>();
        private static OutlineEffect twoSided;

        /// <summary>The effect leaves out what faces away, and a sail is a sheet with one front: from behind it had no outline.</summary>
        private void BothSides(bool on)
        {
            if (on)
                shown.Add(this);
            else
                shown.Remove(this);
            if (shown.Count > 0 == twoSided)
                return;
            if (twoSided)
            {
                twoSided.backfaceCulling = true;
                twoSided = null;
                return;
            }
            OutlineEffect effect = Camera.main ? Camera.main.GetComponent<OutlineEffect>() : null;
            if (!effect || !effect.backfaceCulling)
                return;
            twoSided = effect;
            effect.backfaceCulling = false;
        }

        private readonly Dictionary<Object, GameObject> marks = new Dictionary<Object, GameObject>();

        /// <param name="parts">Renderers, and objects of the copy of the ship that people walk on.</param>
        public void Show(BoatRefs ship, ICollection<Object> parts)
        {
            Light(parts.Count > 0);
            BothSides(parts.Count > 0);
            // A mark goes with the part it is on.
            foreach (Object gone in marks.Where(m => !m.Value || !parts.Contains(m.Key)).Select(m => m.Key).ToList())
            {
                if (marks[gone])
                    Object.Destroy(marks[gone]);
                marks.Remove(gone);
            }
            foreach (Object part in parts.Where(p => p && !marks.ContainsKey(p)))
            {
                GameObject mark = part is Renderer renderer ? Around(renderer) : Shape(ship, (GameObject)part);
                if (mark)
                    marks[part] = mark;
            }
        }

        public void Clear()
        {
            Light(false);
            BothSides(false);
            foreach (GameObject mark in marks.Values.Where(m => m))
                Object.Destroy(mark);
            marks.Clear();
        }

        private GameObject Make(Transform parent)
        {
            GameObject mark = Object.Instantiate(ShipyardUI.instance.obstructionOutlinePrefab, parent, false);
            mark.name = MarkName;
            mark.GetComponent<Outline>().color = color;
            Object.DestroyImmediate(mark.GetComponent<ObstructionOutline>()); // it takes the outline away at once
            return mark;
        }

        /// <summary>
        /// The effect draws any renderer it is told to. Its own stays empty: the effect trips over materials without a
        /// texture on the renderer that the outline is on.
        /// </summary>
        private GameObject Around(Renderer part)
        {
            GameObject mark = Make(part.transform);
            var outline = mark.GetComponent<Outline>();
            outline.meshRenderer = part;
            outline.meshFilter = part.GetComponent<MeshFilter>();
            mark.GetComponent<MeshRenderer>().enabled = false;
            return mark;
        }

        /// <summary>A thing on the walked copy has no looks of its own, so its shape is drawn where it is on the ship.</summary>
        private GameObject Shape(BoatRefs ship, GameObject part)
        {
            // The copy has the frame of the ship's model, which on the Starling is turned against the ship. A mast is in both.
            Mast mast = Rig.Reference(ship);
            Collider shape = part.GetComponent<Collider>();
            GameObject mark = null;
            if (shape is MeshCollider mesh && mesh.sharedMesh)
            {
                mark = Make(ship.transform);
                mark.GetComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
                Put(Vector3.zero, Vector3.one);
            }
            else if (shape is BoxCollider box)
            {
                mark = Make(ship.transform);
                mark.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                Put(box.center, box.size);
            }
            return mark;

            void Put(Vector3 center, Vector3 size)
            {
                mark.transform.SetPositionAndRotation(
                    mast.transform.TransformPoint(mast.walkColMast.InverseTransformPoint(part.transform.TransformPoint(center))),
                    mast.transform.rotation * Quaternion.Inverse(mast.walkColMast.rotation) * part.transform.rotation);
                mark.transform.localScale = Vector3.Scale(part.transform.lossyScale, size);
            }
        }
    }
}
