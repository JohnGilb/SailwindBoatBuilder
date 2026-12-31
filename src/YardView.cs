using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// Takes the yard's camera to a view, in a short flight. The game's camera turns about a point near the ship: its root
    /// holds the heading, a child the pitch, and the eye hangs back from that.
    /// </summary>
    public static class YardView
    {
        /// <summary>Where the camera is. Heading and pitch in degrees; a positive pitch looks down.</summary>
        public struct Pose
        {
            public Vector3 Pivot;
            public float Heading, Pitch, Distance;
        }

        private const float FlightTime = 0.3f, Farthest = 40f, Steepest = 89f;

        private static readonly AccessTools.FieldRef<MouseLook, float> LookedUp = AccessTools.FieldRefAccess<MouseLook, float>("rotationY");

        private static Pose from, to, before, now;
        private static float flown;
        private static bool flying, known;
        /// <summary>The game's own limit and tilt, for the outside view at sea.</summary>
        private static MouseLook tipped;
        private static float lowest, lookedUp;
        /// <summary>The view last gone to, as long as one hasn't moved the camera since.</summary>
        private static string at;

        internal static void Stop()
        {
            if (tipped)
            {
                tipped.minimumY = lowest;
                LookedUp(tipped) = lookedUp;
                tipped = null;
            }
            flying = known = false;
            at = null;
        }

        /// <summary>Goes to a view. The same one again goes back to where the camera was before.</summary>
        public static void Go(string name, Pose view)
        {
            if (!known)
                return;
            bool back = at == name;
            if (!back && at == null)
                before = now;
            from = now;
            to = back ? before : view;
            at = back ? null : name;
            flown = 0f;
            flying = true;
        }

        /// <summary>One step of the flight. False if the Captain has the camera.</summary>
        internal static bool Fly(BoatCamera camera, Transform eye, ref float zoom, ref Vector3 offset)
        {
            Transform root = camera.transform, tilt = eye.parent;
            var look = tilt.GetComponent<MouseLook>();
            bool taken = GameInput.GetScrollAxis() != 0f && !EditorWindow.OverWindow
                         || !EditorWindow.HasMouse && (Input.GetMouseButton(0) || Input.GetMouseButton(1));
            if (taken)
            {
                flying = false;
                at = null;
            }
            if (!flying)
            {
                now = new Pose
                {
                    Pivot = GameState.currentBoat.position + offset, Heading = root.eulerAngles.y,
                    Pitch = Mathf.DeltaAngle(0f, tilt.localEulerAngles.x), Distance = -zoom
                };
                known = true;
                return false;
            }
            flown += Time.unscaledDeltaTime / FlightTime;
            now = Between(from, to, Mathf.SmoothStep(0f, 1f, flown));
            flying = flown < 1f;
            root.eulerAngles = new Vector3(0f, now.Heading, 0f);
            if (look)
            {
                if (!tipped)
                {
                    tipped = look;
                    lowest = look.minimumY;
                    lookedUp = LookedUp(look);
                }
                look.minimumY = Mathf.Min(look.minimumY, -Steepest); // or the first touch of the mouse would tip the view back up
                LookedUp(look) = -now.Pitch; // it goes on from there
            }
            tilt.localEulerAngles = new Vector3(now.Pitch, 0f, 0f);
            offset = CloserYardCamera.Within(now.Pivot - GameState.currentBoat.position);
            zoom = -now.Distance;
            root.position = GameState.currentBoat.position + offset;
            eye.localPosition = new Vector3(0f, CloserYardCamera.Height(now.Distance), -now.Distance);
            return true;
        }

        public static Pose Between(Pose a, Pose b, float share) => new Pose
        {
            Pivot = Vector3.Lerp(a.Pivot, b.Pivot, share), Heading = a.Heading + Mathf.DeltaAngle(a.Heading, b.Heading) * share,
            Pitch = Mathf.Lerp(a.Pitch, b.Pitch, share),
            // Evenly in proportion, or most of the way in would go by in the last moment.
            Distance = Mathf.Exp(Mathf.Lerp(Mathf.Log(a.Distance), Mathf.Log(b.Distance), share))
        };

        // ---- Which view ----

        /// <summary>From this side of the ship, all of a box (in the ship's frame) in sight.</summary>
        /// <param name="look">Which way to look, in the ship's frame. Straight down has the bow on top.</param>
        /// <param name="free">The part of the screen's width that our window leaves free. The box goes in the middle of that.</param>
        public static Pose Whole(Transform ship, Bounds box, Vector3 look, float free)
        {
            bool top = look.y < -0.9f;
            float heading = Heading(ship, top ? Vector3.forward : look), pitch = top ? Steepest : 0f;
            float paper = PaperEdge();
            // How far the box reaches sideways, up and towards us in that view.
            float wide = top ? box.extents.x : Mathf.Abs(look.x) * box.extents.z + Mathf.Abs(look.z) * box.extents.x;
            float high = top ? box.extents.z : box.extents.y;
            float deep = top ? box.extents.y : Mathf.Abs(look.x) * box.extents.x + Mathf.Abs(look.z) * box.extents.z;
            float distance = deep + Mathf.Max(high / (HalfHeight * AboveTheOrder), wide / (HalfHeight * Camera.main.aspect * (free - paper))) * 1.08f;
            distance = Mathf.Min(distance, Farthest);
            free += paper; // for the middle of what is free
            Vector3 center = ship.TransformPoint(box.center);
            if (top)
                return At(center, heading, pitch, distance, free, AboveTheOrder);
            // Straight on, unless houses stand in between: then a little higher or further round.
            const float enough = 0.12f;
            List<Vector3> points = Points(ship, box);
            var ways = (from turn in new[] { 0f, 12f, -12f, 25f, -25f }
                from down in new[] { 0f, 10f, 20f, 32f, 45f }
                orderby Mathf.Abs(turn) + down
                select At(center, heading + turn, down, distance, free, AboveTheOrder)).ToList();
            Pose best = ways[0];
            float least = float.MaxValue;
            foreach (Pose way in ways)
            {
                float hidden = Hidden(ship, points, Eye(way));
                if (hidden < least - 0.01f)
                {
                    least = hidden;
                    best = way;
                }
                if (least <= enough)
                    break;
            }
            return best;
        }

        private static Vector3 Eye(Pose view) => view.Pivot + Quaternion.Euler(0f, view.Heading, 0f) * Quaternion.Euler(view.Pitch, 0f, 0f)
            * new Vector3(0f, CloserYardCamera.Height(view.Distance), -view.Distance);

        private static List<Vector3> Points(Transform ship, Bounds box) =>
            (from x in new[] { -0.4f, 0.4f }
                from y in new[] { 1.5f, box.max.y * 0.45f, box.max.y * 0.85f }
                from z in new[] { -0.8f, -0.4f, 0f, 0.4f, 0.8f }
                select ship.TransformPoint(new Vector3(box.center.x + box.extents.x * x, y, box.center.z + box.extents.z * z))).ToList();

        /// <summary>The part of her that something else hides, from 0 to 1.</summary>
        private static float Hidden(Transform ship, List<Vector3> points, Vector3 eye)
        {
            int behind = points.Count(point => Physics.RaycastNonAlloc(point, (eye - point).normalized, Hits, (eye - point).magnitude, ~0, QueryTriggerInteraction.Ignore) is int count
                && Hits.Take(count).Any(h => !h.collider.transform.IsChildOf(ship)));
            return (float)behind / points.Count;
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[32];

        /// <summary>How far the yard's order reaches into the screen from the left, as a part of its width. Some mods move it.</summary>
        private static float PaperEdge()
        {
            Renderer paper = ShipyardUI.instance ? ShipyardUI.instance.shipyardOrderText.transform.parent.GetComponentsInChildren<Renderer>().OrderByDescending(r => r.bounds.size.sqrMagnitude).FirstOrDefault() : null;
            Camera draws = paper ? Camera.allCameras.FirstOrDefault(c => (c.cullingMask & 1 << paper.gameObject.layer) != 0) : null;
            if (!draws)
                return 0f;
            Bounds box = paper.bounds;
            float edge = new[] { -1f, 1f }.Max(x => new[] { -1f, 1f }.Max(z => draws.WorldToViewportPoint(box.center + new Vector3(box.extents.x * x, 0f, box.extents.z * z)).x));
            return Mathf.Clamp(edge, 0f, 0.4f);
        }

        /// <summary>The part of the screen's height above the yard's own papers.</summary>
        private const float AboveTheOrder = 0.78f;

        /// <summary>
        /// Close to a part, from where the camera looks now. If something solid hides it from there, from the side that is
        /// the least far round.
        /// </summary>
        /// <param name="center">In the world, as the radius.</param>
        public static Pose Close(Vector3 center, float radius, float free, Hull hull)
        {
            bool big = radius > 2.5f; // a mast, say
            float above = big ? AboveTheOrder : 1f, share = big ? 0.9f : 0.5f;
            float distance = Mathf.Clamp(radius / (share * HalfHeight * Mathf.Min(above, Camera.main.aspect * free)), 1.5f, Farthest);
            Pose start = flying ? to : now;
            IEnumerable<Pose> ways = from turn in new[] { 0f, 30f, -30f, 60f, -60f, 90f, -90f, 135f, -135f, 180f }
                from pitch in new[] { start.Pitch, 15f, 40f, 70f }
                orderby Mathf.Abs(turn) + Mathf.Abs(pitch - start.Pitch) * 1.2f
                select At(center, start.Heading + turn, pitch, distance, free, above);
            // A big part can't be hidden by much, and things of its own would be in the way.
            return big ? ways.First() : ways.Cast<Pose?>().FirstOrDefault(w => InSight(w.Value)) ?? ways.First();

            bool InSight(Pose view)
            {
                Vector3 eye = center - Quaternion.Euler(view.Pitch, view.Heading, 0f) * Vector3.forward * distance;
                return !(hull.Sight(new Ray(eye, (center - eye).normalized)) is float first) || first > distance - radius - 0.15f;
            }
        }

        /// <summary>The pose that has a point in the middle of what the window leaves free.</summary>
        private static Pose At(Vector3 center, float heading, float pitch, float distance, float free, float above = 1f) => new Pose
        {
            Heading = heading, Pitch = pitch, Distance = distance,
            Pivot = center + Quaternion.Euler(pitch, heading, 0f)
                * new Vector3((1f - free) * distance * HalfHeight * Camera.main.aspect, -CloserYardCamera.Height(distance) - (1f - above) * distance * HalfHeight, 0f)
        };

        /// <summary>Of the view, one metre away.</summary>
        private static float HalfHeight => Mathf.Tan(Camera.main.fieldOfView * Mathf.Deg2Rad / 2f);

        private static float Heading(Transform ship, Vector3 look)
        {
            Vector3 way = ship.TransformDirection(look);
            return Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg;
        }
    }

    /// <summary>The next look around on deck must not go on from a view of ours.</summary>
    [HarmonyPatch(typeof(BoatCamera), nameof(BoatCamera.SwitchOff))]
    internal static class ForgetTheView
    {
        private static void Postfix() => YardView.Stop();
    }
}
