using System.Collections.Generic;
using System.Linq;
using cakeslice;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// The shipyard's red outline, around whatever keeps the rig from being finished. The yard only shows it on the sail
    /// that is picked in its own menu, and only on what the sail hits.
    /// </summary>
    internal class Outlines
    {
        internal const string MarkName = "conflict outline";

        private readonly Dictionary<Object, GameObject> marks = new Dictionary<Object, GameObject>();

        /// <param name="parts">Renderers, and objects of the copy of the ship that people walk on.</param>
        public void Show(BoatRefs ship, ICollection<Object> parts)
        {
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
            foreach (GameObject mark in marks.Values.Where(m => m))
                Object.Destroy(mark);
            marks.Clear();
        }

        private static GameObject Make(Transform parent)
        {
            GameObject mark = Object.Instantiate(ShipyardUI.instance.obstructionOutlinePrefab, parent, false);
            mark.name = MarkName;
            Object.DestroyImmediate(mark.GetComponent<ObstructionOutline>()); // it takes the outline away at once
            return mark;
        }

        /// <summary>
        /// The effect draws any renderer it is told to. Its own stays empty: the effect trips over materials without a
        /// texture on the renderer that the outline is on.
        /// </summary>
        private static GameObject Around(Renderer part)
        {
            GameObject mark = Make(part.transform);
            var outline = mark.GetComponent<Outline>();
            outline.meshRenderer = part;
            outline.meshFilter = part.GetComponent<MeshFilter>();
            mark.GetComponent<MeshRenderer>().enabled = false;
            return mark;
        }

        /// <summary>A thing on the walked copy has no looks of its own, so its shape is drawn where it is on the ship.</summary>
        private static GameObject Shape(BoatRefs ship, GameObject part)
        {
            Transform copy = part.GetComponentsInParent<Transform>(true).Last(t => t.parent != null || t == part.transform);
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
                mark.transform.localPosition = copy.InverseTransformPoint(part.transform.TransformPoint(center));
                mark.transform.localRotation = Quaternion.Inverse(copy.rotation) * part.transform.rotation;
                mark.transform.localScale = Vector3.Scale(part.transform.lossyScale, size);
            }
        }
    }
}
