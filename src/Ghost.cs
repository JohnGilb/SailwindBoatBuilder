using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A shape in half-transparent green, where a click would put what the mouse is on in a list. It is only there to be
    /// looked at: the layout and the ship don't change.
    /// </summary>
    internal class Ghost
    {
        private static Material inSight, behind;

        private object shown;
        private GameObject shape;

        /// <summary>What is shown, to be put in its place. May be null.</summary>
        public GameObject Shape => shape ? shape : null;

        private int made = -1; // in which frame

        /// <summary>Shows it for one thing. Again for the same thing in the same rig it stays as it is.</summary>
        /// <param name="what">The thing it is for. Compared with Equals.</param>
        public void Show(object what, System.Func<GameObject> make)
        {
            if (what.Equals(shown) || made == Time.frameCount)
                return;
            Clear();
            shown = what;
            made = Time.frameCount;
            shape = make();
        }

        public void Clear()
        {
            shown = null;
            if (shape)
                Object.Destroy(shape);
            shape = null;
        }

        /// <summary>Keeps what one can see of a copy of ours, in green. It must not have been switched on yet.</summary>
        public static void Paint(GameObject copy)
        {
            // Some parts need others, so those go in a later round.
            for (int round = 0; round < 4; round++)
                foreach (Component part in copy.GetComponentsInChildren<Component>(true).Reverse())
                    if (part && !(part is Transform || part is MeshFilter || part is MeshRenderer || part is SkinnedMeshRenderer))
                        Object.DestroyImmediate(part);
            foreach (Renderer looks in copy.GetComponentsInChildren<Renderer>(true))
            {
                Layer(looks);
                looks.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                looks.receiveShadows = false;
                looks.gameObject.layer = 0;
            }
        }

        /// <summary>
        /// Both greens on all of it. A renderer puts each material on one part of its mesh, and only what is left over on the last
        /// part again, so a mesh of several parts needs a second renderer.
        /// </summary>
        private static void Layer(Renderer looks)
        {
            var skinned = looks as SkinnedMeshRenderer;
            Mesh mesh = skinned ? skinned.sharedMesh : looks.GetComponent<MeshFilter>()?.sharedMesh;
            int parts = mesh ? mesh.subMeshCount : 1;
            if (parts < 2)
            {
                looks.sharedMaterials = Good;
                return;
            }
            looks.sharedMaterials = Enumerable.Repeat(InSight, parts).ToArray();
            var second = new GameObject("behind");
            second.transform.SetParent(looks.transform, false);
            Renderer faint;
            if (skinned)
            {
                var copy = second.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = mesh;
                copy.bones = skinned.bones;
                copy.rootBone = skinned.rootBone;
                copy.localBounds = skinned.localBounds;
                faint = copy;
            }
            else
            {
                second.AddComponent<MeshFilter>().sharedMesh = mesh;
                faint = second.AddComponent<MeshRenderer>();
            }
            faint.enabled = looks.enabled;
            faint.sharedMaterials = Enumerable.Repeat(Behind, parts).ToArray();
            faint.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            faint.receiveShadows = false;
        }

        /// <summary>Something with this mesh alone, in green. The mesh goes when it does.</summary>
        public static GameObject Of(Mesh mesh, Transform parent)
        {
            var made = new GameObject("ship builder preview");
            made.SetActive(false);
            made.transform.SetParent(parent, false);
            made.AddComponent<MeshFilter>().sharedMesh = mesh;
            made.AddComponent<MeshRenderer>();
            Paint(made);
            made.AddComponent<Owner>().Mesh = mesh;
            made.SetActive(true);
            return made;
        }

        private class Owner : MonoBehaviour
        {
            public Mesh Mesh;

            private void OnDestroy() => Destroy(Mesh);
        }

        /// <summary>A shape of a winch, at its size and as its mount has it. Not switched on yet.</summary>
        public static GameObject Of(GPButtonRopeWinch winch)
        {
            var holder = new GameObject("winch shape");
            holder.SetActive(false);
            GameObject copy = Object.Instantiate(winch.gameObject, holder.transform);
            copy.transform.localPosition = Vector3.zero;
            copy.transform.localRotation = Rig.WinchTilt;
            copy.transform.localScale = winch.transform.lossyScale;
            Paint(copy);
            return holder;
        }

        /// <summary>Green, or red for a place that won't do.</summary>
        public static void Dye(GameObject shape, bool good)
        {
            Material[] from = good ? Bad : Good, to = good ? Good : Bad;
            foreach (Renderer looks in shape.GetComponentsInChildren<Renderer>(true))
                if (from.Contains(looks.sharedMaterial))
                    looks.sharedMaterials = looks.sharedMaterials.Select(m => m == from[0] ? to[0] : to[1]).ToArray();
        }

        private static Material[] Good => new[] { Behind, InSight };

        private static Material[] Bad => new[]
        {
            redBehind ? redBehind : redBehind = Red(0.12f, UnityEngine.Rendering.CompareFunction.Greater),
            redInSight ? redInSight : redInSight = Red(0.4f, UnityEngine.Rendering.CompareFunction.LessEqual)
        };

        private static Material redInSight, redBehind;

        private static Material Red(float alpha, UnityEngine.Rendering.CompareFunction where)
        {
            Material red = Green(alpha, where);
            red.color = new Color(0.95f, 0.25f, 0.2f, alpha);
            return red;
        }

        private static Material InSight => inSight ? inSight : inSight = Green(0.4f, UnityEngine.Rendering.CompareFunction.LessEqual);

        /// <summary>Through the ship, faintly: a mast's foot is below deck.</summary>
        private static Material Behind => behind ? behind : behind = Green(0.12f, UnityEngine.Rendering.CompareFunction.Greater);

        private static Material Green(float alpha, UnityEngine.Rendering.CompareFunction where)
        {
            var green = new Material(Shader.Find("Hidden/Internal-Colored"))
                { hideFlags = HideFlags.HideAndDontSave, color = new Color(0.25f, 0.95f, 0.35f, alpha), renderQueue = 3100 };
            green.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            green.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            green.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            green.SetInt("_ZWrite", 0);
            green.SetInt("_ZTest", (int)where);
            return green;
        }
    }
}
