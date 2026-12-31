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
                looks.sharedMaterials = new[] { Behind, InSight };
                looks.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                looks.receiveShadows = false;
                looks.gameObject.layer = 0;
            }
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
