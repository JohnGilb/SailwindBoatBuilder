using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Fixed rigs for the kakam, to prove that a mast can stand anywhere.</summary>
    public static class Proof
    {
        public const string Ship = "BOAT junk small singleroof(90)";

        // Sail prefabs
        private const int Gaff = 16, Lateen = 2, LowSquare = 26, TopSquare = 3, Jib = 25;

        /// <param name="rig">gaff, lateen, squares, mixed (squares over a gaff) or jib (a gaff, and a jib on a stay to the stem)</param>
        public static Rig Build(BoatRefs ship, string rig, float scale = 1f, float rake = 0f, float forward = 2.3f, float turn = 0f, float behind = 0f, bool fittings = false)
        {
            Mast[] stock = ship.masts.Where(m => m).ToArray();
            var main = new MastRef(stock.First(m => m.name == "mast"));
            var mizzen = new MastRef(stock.First(m => m.name == "mast_001"));

            var mast = new MastSpec
            {
                Name = "built main", Template = main, Foot = new Vector3(0f, 1.09f, forward),
                Lean = new Vector3(rake, 0f, 0f), Turn = turn, Scale = scale, KeepFittings = fittings
            };
            WinchSpec Halyard(int step) => new WinchSpec { Mast = mizzen }.OnMast(mast, Rig.MastRadius(main.Find()) * scale + 0.08f, step * 45f, 1.1f);
            WinchSpec middle = WinchSpec.Facing(mizzen, WinchSpec.List.Middle, new Vector3(-1.3f, 2f, -0.6f), Vector3.up);
            WinchSpec starboard = WinchSpec.Facing(mizzen, WinchSpec.List.Starboard, new Vector3(1.5f, 2.1f, 0.6f), Vector3.right);
            WinchSpec port = starboard.Mirror();
            port.From = WinchSpec.List.Port;

            SailSpec Square(int prefab, float height, int step) => new SailSpec
                { Prefab = prefab, Height = height, Halyard = Halyard(step), Port = port, Starboard = starboard };

            switch (rig)
            {
                case "gaff":
                case "jib":
                    mast.Sails.Add(new SailSpec { Prefab = Gaff, Height = 7f, Halyard = Halyard(1), Middle = middle });
                    break;
                case "lateen":
                    mast.Sails.Add(new SailSpec { Prefab = Lateen, Height = 7f, Halyard = Halyard(1), Middle = middle });
                    break;
                case "squares":
                    // Upper one first: the lower must then take over the sheets, and neither may lose its halyard.
                    mast.Sails.Add(Square(TopSquare, 8.5f, 7));
                    mast.Sails.Add(Square(LowSquare, 5.4f, 1));
                    break;
                case "mixed":
                    mast.Sails.Add(Square(TopSquare, 9f, 7));
                    mast.Sails.Add(new SailSpec { Prefab = Gaff, Height = 6.2f, Halyard = Halyard(1), Middle = middle });
                    break;
            }
            var layout = new ShipLayout();
            layout.Masts.Add(mast);
            if (rig == "jib")
            {
                // A new stay: no stock one runs here, but the winches of one that ends at the stem will do.
                Mast low = stock.First(m => m.name == "forestay_002");
                var stay = new StaySpec
                {
                    Name = "built forestay",
                    From = Anchor.OnMast(mast, new Vector3(0f, 10.5f, 0f)), To = Anchor.Hull(new Vector3(0f, 3.86f, 6.69f))
                };
                StayMath.Ends(new ShipLayout { Masts = { mast } }, stay, out Vector3 upper, out Vector3 lower);
                stay.Sails.Add(new SailSpec
                {
                    Prefab = Jib, Height = (upper - lower).magnitude - StayMath.Fittings, Halyard = Halyard(7),
                    Port = StockRig.Winch(ship.transform, low, WinchSpec.List.Port, 0),
                    Starboard = StockRig.Winch(ship.transform, low, WinchSpec.List.Starboard, 0)
                });
                layout.Stays.Add(stay);
            }
            if (behind > 0f) // a bare mast in the sails' way
                layout.Masts.Add(new MastSpec { Name = "built second", Template = mizzen, Foot = mast.Foot + Vector3.back * behind });
            return Rig.Install(ship, layout);
        }

        public static string Describe(Rig rig)
        {
            var text = new System.Text.StringBuilder();
            foreach (Mast mast in rig.Masts)
            {
                text.AppendLine($"{mast.name}: slot {mast.orderIndex}, sail band {mast.mastHeight:0.00}, top {rig.transform.InverseTransformPoint(mast.transform.position)}");
                var built = mast.GetComponent<BuiltMast>();
                foreach (GameObject hung in mast.sails)
                {
                    Sail sail = hung.GetComponent<Sail>();
                    SailConnections lines = hung.GetComponent<SailConnections>();
                    BuiltMast.Lines own = built.BySail[hung];
                    bool Joined(GPButtonRopeWinch winch, RopeController rope) => winch ? rope && winch.rope == rope : !rope;
                    text.AppendLine($"  {sail.name} order {sail.mastOrder}: top {sail.GetCurrentInstallHeight():0.00}, height {sail.GetScaledHeight():0.00}, "
                        + $"swing {sail.minAngle}..{sail.maxAngle}, obstructed {lines.colChecker.collisionsWithOther}, "
                        + $"joined halyard {Joined(own.Halyard, lines.reefController)} middle {Joined(own.Middle, lines.angleControllerMid)} "
                        + $"port {Joined(own.Port, lines.angleControllerLeft)} starboard {Joined(own.Starboard, lines.angleControllerRight)} "
                        + $"follows below {(bool)hung.GetComponent<SquareTopsailAngleMirror>()}");
                }
                foreach (GPButtonRopeWinch winch in built.Winches)
                    text.AppendLine($"  {winch.name}: {(winch.rope ? "works " + winch.rope.name : "no rope")}, shown {winch.GetComponent<Renderer>().enabled}");
            }
            return text.ToString();
        }
    }
}
