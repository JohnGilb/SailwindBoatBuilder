using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// The game's yard camera stops 8 m from the ship's middle and only moves sideways. Ours comes right up to a winch:
    /// scrolling goes towards what the mouse is on, and the right button moves the view up and down as well.
    /// Beyond 8 m the game, or a mod that changes it, still says how far one can go.
    /// </summary>
    [HarmonyPatch(typeof(BoatCamera), "Update")]
    public static class CloserYardCamera
    {
        /// <summary>Where the game stops, and where we do.</summary>
        public const float GameClosest = 8f, Closest = 0.4f;
        private const float Aside = 35f, Lowest = -5f, Highest = 45f;

        public struct View
        {
            public float Zoom;
            public Vector3 Offset;
        }

        [HarmonyPriority(Priority.First)]
        private static void Prefix(float ___zoomLevel, Vector3 ___currentPosOffset, out View __state) =>
            __state = new View { Zoom = ___zoomLevel, Offset = ___currentPosOffset };

        /// <summary>Last, so that what other mods did to the view is replaced and not added to.</summary>
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(BoatCamera __instance, ref float ___zoomLevel, ref Vector3 ___currentPosOffset, Transform ___centerEye,
            float ___camHeight, float ___zoomSpeed, View __state)
        {
            Shipyard yard = GameState.currentShipyard;
            if (!yard || !BoatCamera.on || !GameState.currentBoat)
            {
                YardView.Stop();
                return;
            }
            height = ___camHeight;
            if (YardView.Fly(__instance, ___centerEye, ref ___zoomLevel, ref ___currentPosOffset))
                return;
            float was = -__state.Zoom;
            // Not by a hook on UpdateZoom: that is small enough to end up inside Update, where the hook isn't called.
            float now = EditorWindow.OverWindow ? was : Distance(was, GameInput.GetScrollAxis() * ___zoomSpeed, -___zoomLevel);
            Vector3 offset = __state.Offset;
            Transform eye = ___centerEye;
            if (now < was)
                offset += Approach(yard, eye, eye.parent.position, was, now, ___camHeight);
            if (Input.GetMouseButton(1))
                offset += (__instance.transform.right * Input.GetAxis("Mouse X") * 3f + __instance.transform.up * Input.GetAxis("Mouse Y") * 2f) * Nearness(now);
            offset = Within(offset);

            ___zoomLevel = -now;
            ___currentPosOffset = offset;
            __instance.transform.position = GameState.currentBoat.position + offset;
            eye.localPosition = new Vector3(0f, Height(now, ___camHeight), -now);
        }

        /// <summary>Everything slows down as one gets close.</summary>
        private static float Nearness(float distance) => Mathf.Min(1f, distance / GameClosest);

        private static float Height(float distance, float height) => height * Nearness(distance);

        private static float height = 2f;

        /// <summary>How far above the point it turns about the eye is, at this distance.</summary>
        internal static float Height(float distance) => Height(distance, height);

        internal static Vector3 Within(Vector3 offset) => new Vector3(
            Mathf.Clamp(offset.x, -Aside, Aside), Mathf.Clamp(offset.y, Lowest, Highest), Mathf.Clamp(offset.z, -Aside, Aside));

        /// <param name="scroll">How far the game would go, in metres; more is closer.</param>
        /// <param name="others">What the game and other mods made of it.</param>
        public static float Distance(float was, float scroll, float others)
        {
            float wish = was - scroll * Nearness(was);
            return wish < GameClosest ? Mathf.Max(wish, Closest) : others;
        }

        /// <summary>How to move the point the camera turns about, so that what the mouse is on stays under it.</summary>
        private static Vector3 Approach(Shipyard yard, Transform eye, Vector3 pivot, float was, float now, float height)
        {
            Vector3 from = pivot + eye.rotation * new Vector3(0f, Height(was, height), -was);
            Vector3 way = Camera.main.ScreenPointToRay(Input.mousePosition).direction;
            BoatRefs ship = yard.GetCurrentBoat().GetComponent<BoatRefs>();
            Vector3 target;
            if (EditorWindow.PointedAt is Vector3 at)
                target = ship.transform.TransformPoint(at);
            else
                target = from + way * ((Rig.CanHave(ship) ? new Hull(ship).Sight(new Ray(from, way)) : null) ?? was / Mathf.Max(0.1f, Vector3.Dot(way, eye.forward)));
            return Shift(pivot, target, eye.up, was, now, height);
        }

        /// <summary>The eye goes straight at the target, by the same share of the way as the distance shrinks.</summary>
        public static Vector3 Shift(Vector3 pivot, Vector3 target, Vector3 up, float was, float now, float height)
        {
            float share = now / was;
            return (target - pivot) * (1f - share) + up * (Height(was, height) * share - Height(now, height));
        }
    }

    /// <summary>One comes into a yard at the game's distance, however close one was the last time.</summary>
    [HarmonyPatch(typeof(BoatCamera), nameof(BoatCamera.SwitchOn))]
    internal static class ArriveAtAnOrdinaryDistance
    {
        private static void Postfix(ref float ___zoomLevel) => ___zoomLevel = Mathf.Min(___zoomLevel, -CloserYardCamera.GameClosest);
    }
}
