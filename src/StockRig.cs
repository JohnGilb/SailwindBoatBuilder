using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Writes a ship's stock rig down as a layout, so that building it gives the same ship.</summary>
    public static class StockRig
    {
        /// <summary>Why this ship's rig can't be copied, or null. With a whole rig she can still be started from a bare hull.</summary>
        public static string Obstacle(BoatRefs ship) => WholeRig.Of(ship).Count > 0 ? "her rig is made in one piece, so its masts can't be copied one by one"
            : HasMastsInHull(ship) ? "her masts are made as part of her hull, so they can't be taken off or copied" : null;

        /// <summary>Why nothing can be built on this ship, or null.</summary>
        public static string BareObstacle(BoatRefs ship) => WholeRig.Of(ship).Count > 0 ? null : Obstacle(ship);

        private static bool HasMastsInHull(BoatRefs ship) =>
            ship.masts.Any(m => m && m.gameObject.activeSelf && !m.onlySquareSails && !m.GetComponent<BuiltMast>() && !HasMesh(m));

        private static bool HasMesh(Mast mast) => SparShape.Model(mast.gameObject);

        /// <param name="paid">Leave out sails that have just been ordered.</param>
        public static ShipLayout Capture(BoatRefs ship, bool paid = false)
        {
            string obstacle = Obstacle(ship);
            if (obstacle != null)
                throw new InvalidOperationException(obstacle);
            var layout = new ShipLayout { FromStock = true };
            foreach (Mast mast in ship.masts.Where(m => m && m.gameObject.activeSelf && Rig.IsUpright(m)))
                layout.Masts.Add(CaptureMast(ship.transform, mast));
            foreach (Mast stay in ship.masts.Where(m => m && m.gameObject.activeSelf && m.onlyStaysails))
                layout.Stays.Add(CaptureStay(ship.transform, stay, layout));
            layout.Bowsprits.AddRange(Bowsprits(ship).Select(b => CaptureBowsprit(ship, b)));
            if (paid)
                foreach (SparSpec spar in layout.Spars())
                {
                    GameObject[] sails = spar.Template.Find().sails.ToArray();
                    if (sails.Length == spar.Sails.Count) // they are in the same order
                        spar.Sails = spar.Sails.Where((s, i) => sails[i].GetComponent<Sail>().IsInstalled()).ToList();
                }
            return layout;
        }

        /// <summary>The fitted bowsprits that take a sail. With a whole rig there is none left, as it belongs to that.</summary>
        public static IEnumerable<Mast> Bowsprits(BoatRefs ship) => WholeRig.Of(ship).Count > 0 ? new Mast[0] : ship.GetComponentsInChildren<Mast>(true).Where(m =>
            m.onlySquareSails && !m.GetComponent<BuiltMast>() && m.mastReefAtt != null && m.mastReefAtt.Length > 0 && m.mastReefAtt[0]
            && m.reefWinch != null && m.reefWinch.Length > 0 && IsFitted(ship, m));

        /// <summary>The part one orders to have this bowsprit: itself, what it is in, or what brings it along. Or null.</summary>
        public static BoatPartOption PartOf(Mast sprit)
        {
            BoatPartOption around = sprit.GetComponentsInParent<BoatPartOption>(true).FirstOrDefault();
            return around ? around : sprit.GetComponentsInParent<BoatRefs>(true)[0].GetComponentsInChildren<BoatPartOption>(true).FirstOrDefault(o =>
                o.childMast == sprit || o.childOptions != null && o.childOptions.Contains(sprit.gameObject));
        }

        /// <summary>Whether a part is on the ship now. She may herself be switched off, as ships far away are.</summary>
        public static bool IsFitted(BoatRefs ship, Mast part)
        {
            for (Transform at = part.transform; at && at != ship.transform; at = at.parent)
                if (!at.gameObject.activeSelf)
                    return false;
            return true;
        }

        public static SpritSpec CaptureBowsprit(BoatRefs ship, Mast sprit)
        {
            var spec = new SpritSpec
            {
                Name = NameFor(sprit), Template = new MastRef(sprit), Scale = sprit.transform.lossyScale.z,
                At = ship.transform.InverseTransformPoint(sprit.transform.position)
            };
            if (sprit.sails != null)
                CaptureSails(ship.transform, sprit, spec, spec.Scale);
            return spec;
        }

        private static MastSpec CaptureMast(Transform ship, Mast mast)
        {
            MastSpec spec = Stand(ship, mast);
            CaptureSails(ship, mast, spec, spec.Scale);
            return spec;
        }

        /// <summary>Where a stock mast stands, without its sails.</summary>
        public static MastSpec Stand(Transform ship, Mast mast)
        {
            Quaternion toShip = Quaternion.Inverse(ship.rotation);
            Quaternion lean = toShip * mast.transform.rotation * Quaternion.Inverse(Rig.Upright);
            float scale = mast.transform.lossyScale.z;
            return new MastSpec
            {
                Name = NameFor(mast), Template = new MastRef(mast), Lean = lean.eulerAngles, Scale = scale, KeepFittings = true,
                Foot = ship.InverseTransformPoint(mast.transform.position) - lean * Vector3.up * Rig.MastLength(mast) * scale
            };
        }

        private static string NameFor(Mast mast) => "built " + mast.name + " " + mast.orderIndex; // names repeat on some ships

        /// <summary>How far from a mast's axis a stay's end may be and still count as made fast to it.</summary>
        private const float HoldingReach = 1.2f;

        private static StaySpec CaptureStay(Transform ship, Mast stay, ShipLayout layout)
        {
            var spec = new StaySpec { Name = NameFor(stay), Template = new MastRef(stay), AsCame = true };
            Fasten(ship, stay, spec, layout);
            CaptureSails(ship, stay, spec, stay.transform.lossyScale.z);
            return spec;
        }

        /// <summary>Its ends go where those of the stock stay are.</summary>
        internal static void Fasten(Transform ship, Mast stay, StaySpec spec, ShipLayout layout)
        {
            StayMath.EndsOf(ship, stay, out Vector3 upper, out Vector3 lower);
            spec.From = Hold(upper, layout);
            spec.To = Hold(lower, layout);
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
            if (!stock)
                return float.MaxValue; // its ship is missing
            // Some have a pole above what counts as their top, and stays are made fast to that.
            float pole = SparShape.Read(stock.gameObject, out SparShape shape) ? Mathf.Max(0f, shape.Above) : 0f;
            return StayMath.DistanceToMast(mast, Rig.MastLength(stock) + pole, point);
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
                        ? SheetPoint(ship, mast.midRopeAtt[order]) : null
                });
            }
        }

        private static PointSpec SheetPoint(Transform ship, Transform point) => point.GetComponent<Pulley>() is Pulley moved && moved
            ? new PointSpec(moved.Spec.At) { Angles = moved.Spec.Angles, Placed = true } : new PointSpec(ship.InverseTransformPoint(point.position));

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
