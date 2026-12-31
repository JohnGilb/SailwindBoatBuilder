using System;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Writes a ship's stock rig down as a layout, so that building it gives the same ship.</summary>
    public static class StockRig
    {
        /// <summary>Why this ship can't be converted yet, or null.</summary>
        public static string Obstacle(BoatRefs ship)
        {
            Mast held = ship.masts.FirstOrDefault(m => m && m.gameObject.activeSelf && m.onlySquareSails && m.sails.Count > 0);
            return held ? "there is a sail on " + held.name + "; sails on bowsprits can't be converted yet" : null;
        }

        public static ShipLayout Capture(BoatRefs ship)
        {
            string obstacle = Obstacle(ship);
            if (obstacle != null)
                throw new InvalidOperationException(obstacle);
            var layout = new ShipLayout { FromStock = true };
            foreach (Mast mast in ship.masts.Where(m => m && m.gameObject.activeSelf && Rig.IsUpright(m)))
                layout.Masts.Add(CaptureMast(ship.transform, mast));
            foreach (Mast stay in ship.masts.Where(m => m && m.gameObject.activeSelf && m.onlyStaysails))
                layout.Stays.Add(CaptureStay(ship.transform, stay, layout));
            return layout;
        }

        private static MastSpec CaptureMast(Transform ship, Mast mast)
        {
            Quaternion toShip = Quaternion.Inverse(ship.rotation);
            Quaternion lean = toShip * mast.transform.rotation * Quaternion.Inverse(Rig.Upright);
            float scale = mast.transform.lossyScale.z;
            var spec = new MastSpec
            {
                Name = NameFor(mast), Template = new MastRef(mast), Lean = lean.eulerAngles, Scale = scale, KeepFittings = true,
                Foot = ship.InverseTransformPoint(mast.transform.position) - lean * Vector3.up * Rig.MastLength(mast) * scale
            };
            CaptureSails(ship, mast, spec, scale);
            return spec;
        }

        private static string NameFor(Mast mast) => "built " + mast.name + " " + mast.orderIndex; // names repeat on some ships

        /// <summary>How far from a mast's axis a stay's end may be and still count as made fast to it.</summary>
        private const float HoldingReach = 1.2f;

        private static StaySpec CaptureStay(Transform ship, Mast stay, ShipLayout layout)
        {
            StayMath.EndsOf(ship, stay, out Vector3 upper, out Vector3 lower);
            var spec = new StaySpec
            {
                Name = NameFor(stay), Template = new MastRef(stay), AsCame = true,
                From = Hold(upper, layout), To = Hold(lower, layout)
            };
            CaptureSails(ship, stay, spec, stay.transform.lossyScale.z);
            return spec;
        }

        private static Anchor Hold(Vector3 end, ShipLayout layout)
        {
            MastSpec nearest = layout.Masts.OrderBy(m => Distance(m, end)).FirstOrDefault();
            return nearest != null && Distance(nearest, end) < HoldingReach
                ? Anchor.OnMast(nearest, StayMath.OnMast(nearest, end)) : Anchor.Hull(end);
        }

        private static float Distance(MastSpec mast, Vector3 point)
        {
            Mast stock = mast.Template.Find();
            return StayMath.DistanceToMast(mast, Rig.MastLength(stock), point);
        }

        private static void CaptureSails(Transform ship, Mast mast, SparSpec spec, float scale)
        {
            foreach (Sail sail in mast.sails.Select(s => s.GetComponent<Sail>()))
            {
                SailConnections lines = sail.GetComponent<SailConnections>();
                Vector3 OnMast(Transform point) => Quaternion.Inverse(mast.transform.rotation) * (point.position - mast.transform.position);
                int order = sail.mastOrder;
                spec.Sails.Add(new SailSpec
                {
                    Prefab = sail.prefabIndex, Color = sail.activeColor, ScaleY = sail.GetScaleY(), ScaleZ = sail.GetScaleZ(),
                    // A stock mast that is scaled measures heights in its own units; ours use metres.
                    Height = sail.GetCurrentInstallHeight() * scale,
                    AsCame = true, Look = SailLook.Of(sail), Measured = true, MinAngle = sail.minAngle, MaxAngle = sail.maxAngle,
                    Halyard = Capture(ship, mast, WinchSpec.List.Halyard, lines.reefController),
                    Middle = Capture(ship, mast, WinchSpec.List.Middle, lines.angleControllerMid),
                    Port = Capture(ship, mast, WinchSpec.List.Port, lines.angleControllerLeft),
                    Starboard = Capture(ship, mast, WinchSpec.List.Starboard, lines.angleControllerRight),
                    HalyardPoint = new PointSpec(OnMast(mast.mastReefAtt[order])),
                    HalyardPoint2 = mast.mastReefAttExtension != null && mast.mastReefAttExtension.Length > order && mast.mastReefAttExtension[order]
                        ? new PointSpec(OnMast(mast.mastReefAttExtension[order])) : null,
                    SheetPoint = lines.angleControllerMid && mast.midRopeAtt.Length > order && mast.midRopeAtt[order]
                        ? new PointSpec(ship.InverseTransformPoint(mast.midRopeAtt[order].position)) : null
                });
            }
        }

        private static WinchSpec Capture(Transform ship, Mast mast, WinchSpec.List list, RopeController rope)
        {
            int index = rope ? Array.FindIndex(WinchSpec.ListOf(mast, list), w => w && w.rope == rope) : -1;
            return index < 0 ? null : Winch(ship, mast, list, index);
        }

        /// <summary>A stock winch, where it is.</summary>
        public static WinchSpec Winch(Transform ship, Mast mast, WinchSpec.List list, int index)
        {
            Transform winch = WinchSpec.ListOf(mast, list)[index].transform;
            return new WinchSpec
            {
                Mast = new MastRef(mast), From = list, Index = index, Position = ship.InverseTransformPoint(winch.position),
                Angles = (Quaternion.Inverse(ship.rotation) * winch.rotation * Quaternion.Inverse(Rig.WinchTilt)).eulerAngles
            };
        }
    }
}
