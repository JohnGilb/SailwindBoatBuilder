using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using UnityEngine;

namespace ShipBuilder
{
    // Everything needed to build a rig again, saved as JSON. Positions are metres in the ship's own frame (x to starboard,
    // y up, z forward) unless said otherwise.
    //
    // Not Unity's JsonUtility: it silently leaves out the types of a mod loaded at run time. And no [Serializable]: with it,
    // .NET's serializer skips the constructors, so that a value missing from an older save would be zero, not its default.

    public class ShipLayout
    {
        public const int CurrentVersion = 3; // see LayoutUpgrade

        public int Version = CurrentVersion;
        /// <summary>Copied from the ship's stock rig: each mast and stay stands for the stock one it is made from.</summary>
        public bool FromStock;
        public List<MastSpec> Masts = new List<MastSpec>();
        public List<StaySpec> Stays = new List<StaySpec>();
        /// <summary>Those that are fitted and can carry a sail, with or without one.</summary>
        public List<SpritSpec> Bowsprits = new List<SpritSpec>();

        /// <summary>The ship's own fittings that stand elsewhere than they came. The others aren't listed.</summary>
        public List<FittingSpec> Fittings = new List<FittingSpec>();

        /// <summary>Helms she didn't come with.</summary>
        public List<HelmSpec> Helms = new List<HelmSpec>();

        /// <summary>Her tiller is off. Only asked for: it stays while there is no added helm to steer her with.</summary>
        public bool NoTiller;

        public bool IsTillerOff => NoTiller && Helms.Count > 0;

        /// <summary>Everything that carries sails.</summary>
        public IEnumerable<SparSpec> Spars() => Masts.Cast<SparSpec>().Concat(Stays.Cast<SparSpec>()).Concat(Bowsprits.Cast<SparSpec>());

        /// <summary>
        /// What goes along with a part that is being dragged: what was on it at first, not what it passes on the way. Not saved.
        /// </summary>
        internal readonly Dictionary<string, object> Carried = new Dictionary<string, object>();

        internal List<T> CarriedBy<T>(string part, Func<IEnumerable<T>> find)
        {
            if (!Carried.TryGetValue(part, out object found))
                Carried[part] = found = find().ToList();
            return (List<T>)found;
        }

        /// <summary>
        /// Where a part stood when the drag began. Its deck is looked for from there: from step to step, it could end up on
        /// another one after crossing a break in the deck, also when it is brought back.
        /// </summary>
        public Vector3 StoodAt(string part, Vector3 now) => CarriedBy(part + " stood", () => new[] { now })[0];

        public string ToJson()
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(ShipLayout)).WriteObject(stream, this);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static ShipLayout FromJson(string json)
        {
            ShipLayout layout;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                layout = (ShipLayout)new DataContractJsonSerializer(typeof(ShipLayout)).ReadObject(stream);
            if (layout == null || layout.Version < 1 || layout.Version > CurrentVersion)
                throw new FormatException("unknown layout version " + layout?.Version);
            foreach (SparSpec spar in layout.Spars())
            {
                spar.Label = CleanLabel(spar.Label);
                foreach (SailSpec sail in spar.Sails.Concat(spar.Stowed))
                    sail.Label = CleanLabel(sail.Label);
            }
            return layout;
        }

        public const int LongestLabel = 32;

        /// <summary>A name the player gave, fit to show: a design may come from anyone, and the game's text takes tags. Null for none.</summary>
        public static string CleanLabel(string label)
        {
            if (label == null)
                return null;
            string clean = new string(label.Where(c => c != '<' && c != '>' && !char.IsControl(c)).ToArray()).Trim();
            return clean.Length == 0 ? null : clean.Length > LongestLabel ? clean.Substring(0, LongestLabel).Trim() : clean;
        }

        /// <summary>
        /// What the player calls this sail, by its own name or that of what it hangs on. Null if they named neither.
        /// </summary>
        /// <param name="kind">What the game calls such a sail.</param>
        public static string LabelOf(SparSpec spar, SailSpec sail, string kind)
        {
            if (sail.Label != null || spar.Label == null)
                return sail.Label;
            List<SailSpec> same = spar.Sails.Where(s => s.Label == null && s.Prefab == sail.Prefab).ToList();
            return spar.Label + " " + kind + (same.Count > 1 ? " (" + (same.IndexOf(sail) + 1) + ")" : "");
        }

        /// <summary>
        /// What is in it, without the measures. For comparing: the text of a layout changes when it is read back, as a
        /// negative zero (the same angle) loses its sign.
        /// </summary>
        public string Outline() => string.Join("\n", Spars().Select(m => $"{m.Slot} {m.Name} {m.Template?.Name}: " + string.Join(", ",
            m.Sails.Select(s => $"{s.Prefab} " + (s.Halyard != null ? "H" : "-") + (s.Middle != null ? "M" : "-") + (s.Port != null ? "P" : "-") + (s.Starboard != null ? "S" : "-")).ToArray()))
            .Concat((Fittings ?? new List<FittingSpec>()).Select(f => "moved " + f.What)).Concat(Helms.Select(h => h.Name + " " + h.What + (h.From == 0 ? "" : " of " + h.From))).Concat(IsTillerOff ? new[] { "no tiller" } : new string[0]).ToArray());
    }

    /// <summary>A helm, pump, set of cargo racks or cover of the ship's own that was moved.</summary>
    public class FittingSpec
    {
        /// <summary>Which one: the path of its first part below the ship's model.</summary>
        public string What;
        /// <summary>Where its foot stood as the ship came, and where it stands now.</summary>
        public Vector3 Home, At;
        /// <summary>Degrees, clockwise from above, from how it came.</summary>
        public float Turn;
    }

    /// <summary>
    /// A helm added to the ship, a copy of one of her own, or of another ship's if she has a tiller. What and Home are those of the one it is made from.
    /// </summary>
    public class HelmSpec : FittingSpec
    {
        /// <summary>Unique among the helms that were added.</summary>
        public string Name;
        /// <summary>The scene index of the ship whose helm it is made from. 0: her own.</summary>
        public int From;
        /// <summary>Which wheel, as a ship may come with a choice of them for one stand.</summary>
        public string Wheel;
        /// <summary>Of the one it is made from, as that came: the middle of the wheel, and the corners of the box round it all.</summary>
        public Vector3 Hub, Low, High;
        /// <summary>Degrees, after its turn. x: positive leans its top forward. z: positive leans it to port.</summary>
        public Vector3 Lean;
        public float Scale = 1f;

        private const float PriceOfOne = 500f, MassOfOne = 40f;
        internal float Price => PriceOfOne * Scale * Scale;
        internal float Mass => MassOfOne * Scale * Scale * Scale;

        public Vector3 Facing(Vector3 way) => StayMath.Turned(Lean, StayMath.Turned(new Vector3(0f, Turn, 0f), way));

        /// <summary>Where a point of the one it is made from is on this one.</summary>
        public Vector3 Point(Vector3 atHome) => At + Facing(atHome - Home) * Scale;

        /// <summary>The other way round.</summary>
        public Vector3 ToHome(Vector3 point)
        {
            Vector3 off = (point - At) / Scale;
            return Home + new Vector3(Vector3.Dot(off, Facing(Vector3.right)), Vector3.Dot(off, Facing(Vector3.up)), Vector3.Dot(off, Facing(Vector3.forward)));
        }

        public FittingInfo Info(ShipLayout layout)
        {
            var box = new Bounds();
            box.SetMinMax(Low, High);
            return new FittingInfo { Key = Name, Name = layout.Helms.Count > 1 ? $"Added helm {layout.Helms.IndexOf(this) + 1}" : "Added helm", Added = true, Home = Home, Hub = Hub, Wheel = Wheel, Box = box };
        }
    }

    /// <summary>A stock mast to copy, on any ship.</summary>
    public class MastRef
    {
        public int Ship;
        public int Slot;
        public string Name;

        public MastRef() { }

        public MastRef(Mast mast)
        {
            // Masts that aren't fitted are switched off, and only this way of asking reaches past them.
            Ship = mast.GetComponentsInParent<SaveableObject>(true)[0].sceneIndex;
            Slot = mast.orderIndex;
            Name = mast.name;
        }

        public bool Is(MastRef other) => other != null && Ship == other.Ship && Slot == other.Slot && Name == other.Name;

        private static readonly Dictionary<string, Mast> Found = new Dictionary<string, Mast>();
        /// <summary>Those that aren't there, as a search goes through everything in the game, and when to look again.</summary>
        private static readonly Dictionary<string, float> Missing = new Dictionary<string, float>();

        public Mast Find()
        {
            string key = Ship + "/" + Slot + "/" + Name;
            if (Found.TryGetValue(key, out Mast mast) && mast)
                return mast;
            if (Missing.TryGetValue(key, out float again) && Time.unscaledTime < again)
                return null;
            mast = Search();
            if (mast)
            {
                Found[key] = mast;
                Missing.Remove(key);
            }
            else
                Missing[key] = Time.unscaledTime + 1f;
            return mast;
        }

        /// <summary>The ship with this number that the game itself saves and loads, or null.</summary>
        internal static SaveableObject Registered(int ship)
        {
            SaveableObject[] all = SaveLoadManager.instance ? SaveLoadManager.instance.GetCurrentObjects() : null;
            return all != null && ship >= 0 && ship < all.Length ? all[ship] : null;
        }

        private Mast Search()
        {
            // Ships that are far away are switched off, so ask for those too. Names repeat on some ships, and slots may
            // change when a mod is updated.
            SaveableObject real = Registered(Ship);
            Mast[] named = Resources.FindObjectsOfTypeAll<BoatRefs>()
                .Where(b => b.gameObject.scene.IsValid() && b.GetComponent<SaveableObject>() && b.GetComponent<SaveableObject>().sceneIndex == Ship)
                // The ship herself, and not one of the hidden copies that some mods keep (Shipwright and Transport), with the same number.
                .OrderBy(b => real && b.gameObject == real.gameObject ? 0 : 1)
                .ThenBy(b => b.masts != null && b.masts.Any(m => m) ? 0 : 1) // there is a second brig, never used, with the same number
                .SelectMany(b => b.GetComponentsInChildren<Mast>(true))
                .Where(m => m.name == Name && !m.GetComponent<BuiltMast>()).ToArray();
            return named.FirstOrDefault(m => m.orderIndex == Slot) ?? named.FirstOrDefault();
        }
    }

    /// <summary>A mast, a stay or a bowsprit. The game treats all of them as masts.</summary>
    public abstract class SparSpec
    {
        /// <summary>Unique on the ship, and never changed: Virtual Crew knows sails by it, and stays hold on to it.</summary>
        public string Name;
        /// <summary>What the player calls it, only to be shown. Null: by what it is made from.</summary>
        public string Label;
        /// <summary>
        /// Its place in the game's list of masts. Must never change once given: other mods keep sail data by it. -1: none yet.
        /// </summary>
        public int Slot = -1;
        public MastRef Template;
        /// <summary>Still as this version of the layout measured it, because the ship its template comes from was missing. 0: as we do now.</summary>
        public int MeasuredAs;
        /// <summary>How version 2 said that it was still as version 1 measured it.</summary>
        public bool OldMeasure;
        public List<SailSpec> Sails = new List<SailSpec>();
        /// <summary>
        /// Taken off at sea by another mod, as Virtual Crew stows staysails. Their winches wait for them.
        /// </summary>
        public List<SailSpec> Stowed = new List<SailSpec>();

        /// <summary>
        /// The stowed sail that is being hung again, by its kind and then its height, which is now one of the spar's sails
        /// again. Null if none of them is of that kind.
        /// </summary>
        public SailSpec Unstow(int prefab, float height)
        {
            SailSpec sail = Stowed.Where(s => s.Prefab == prefab).OrderBy(s => Mathf.Abs(s.Height - height)).FirstOrDefault();
            if (sail == null)
                return null;
            Stowed.Remove(sail);
            Sails.Add(sail);
            return sail;
        }
    }

    public class MastSpec : SparSpec
    {
        /// <summary>Where the bottom of the mast stands.</summary>
        public Vector3 Foot;
        /// <summary>Degrees. x: rake, positive leans the top forward. z: sideways, positive leans it to port.</summary>
        public Vector3 Lean;
        /// <summary>Degrees about the mast's own axis. Turns the model only, never the sails.</summary>
        public float Turn;
        public float Scale = 1f;
        /// <summary>Keep the shrouds and deck blocks that were shaped for the stock mast's place.</summary>
        public bool KeepFittings;
        /// <summary>Shrouds made for it, if any.</summary>
        public ShroudSpec Shrouds;
        /// <summary>One made for it, if any.</summary>
        public NestSpec Nest;
        /// <summary>Its fife rail, if it has one that isn't where her builders had it. Null on a mast that keeps its fittings: as they had it.</summary>
        public RailSpec Rail;
    }

    /// <summary>The ropes that hold a mast up sideways, the same on both sides.</summary>
    public class ShroudSpec
    {
        /// <summary>On each side.</summary>
        public int Ropes = 2;
        /// <summary>From the masthead down to where they are made fast, from the mast aft to the foot of the first, and between feet.</summary>
        public float Down = 0.3f, Aft = 0.5f, Apart = 0.6f;
        /// <summary>From the rail, where the feet go by themselves: outboard and up. Negative is inboard and down.</summary>
        public float Out, Up;
        public float Radius = 0.025f;
        /// <summary>With rungs, to climb them.</summary>
        public bool Ratlines;
        /// <summary>Where they end on the ship, the foremost first. Found again whenever the rig changes.</summary>
        public List<Vector3> Port = new List<Vector3>(), Starboard = new List<Vector3>();
    }

    /// <summary>
    /// A stay between two points. Its template is a stock stay that fits there; without one, or once it no longer fits, a
    /// new one is made.
    /// </summary>
    public class StaySpec : SparSpec
    {
        /// <summary>Which is the higher end doesn't matter.</summary>
        public Anchor From, To;
        /// <summary>Of the rope, in metres, for a stay that is made.</summary>
        public float Radius = 0.03f;
        /// <summary>Runs as it did on her stock rig, so it may go on touching what it touched there.</summary>
        public bool AsCame;
    }

    /// <summary>
    /// A bowsprit that takes a square sail. It is a fitting of the hull, chosen in the yard's own menu, so it stays where it
    /// is; only its sails and their winches are ours. Its template is the ship's own bowsprit.
    /// </summary>
    public class SpritSpec : SparSpec
    {
        /// <summary>Where it holds its sails, to find winches near it.</summary>
        public Vector3 At;
        public float Scale = 1f;
    }

    /// <summary>A point that moves with what it is on.</summary>
    public class Anchor
    {
        /// <summary>The name of a mast of ours, or nothing for the hull and what is fixed to it.</summary>
        public string On;
        /// <summary>
        /// On the hull: in the ship's frame. On a mast: from its foot, y up the mast, before the mast is leaned and scaled.
        /// </summary>
        public Vector3 At;

        public static Anchor Hull(Vector3 at) => new Anchor { At = at };
        public static Anchor OnMast(MastSpec mast, Vector3 at) => new Anchor { On = mast.Name, At = at };
    }

    public class SailSpec
    {
        public int Prefab;
        /// <summary>What the player calls it, only to be shown. Null: by its kind.</summary>
        public string Label;
        /// <summary>Metres from the bottom of the mast's sail band to the top of the sail.</summary>
        public float Height;
        public float ScaleY = 1f, ScaleZ = 1f;
        public int Color;
        /// <summary>The swing limits below are known. If not, they are measured once the ship is in play.</summary>
        public bool Measured;
        public float MinAngle = -89f, MaxAngle = 89f;
        public WinchSpec Halyard, Middle, Port, Starboard;
        /// <summary>Where the halyard passes the mast, from the masthead in the mast's frame. Default: as on the stock mast.</summary>
        public PointSpec HalyardPoint, HalyardPoint2;
        /// <summary>The pulley in the ship's frame, where the middle sheet turns. Default: none, so that it runs to its winch.</summary>
        public PointSpec SheetPoint;
        public SailLook Look;
        /// <summary>
        /// Hangs as it did on her stock rig. Shipyards never check a fitted sail again, so some of those touch the roof.
        /// </summary>
        public bool AsCame;

        public WinchSpec Winch(WinchSpec.List line)
        {
            switch (line)
            {
                case WinchSpec.List.Halyard: return Halyard;
                case WinchSpec.List.Middle: return Middle;
                case WinchSpec.List.Port: return Port;
                default: return Starboard;
            }
        }

        public void SetWinch(WinchSpec.List line, WinchSpec winch)
        {
            switch (line)
            {
                case WinchSpec.List.Halyard: Halyard = winch; break;
                case WinchSpec.List.Middle: Middle = winch; break;
                case WinchSpec.List.Port: Port = winch; break;
                default: Starboard = winch; break;
            }
        }
    }

    public class PointSpec
    {
        public Vector3 At;
        /// <summary>Of a pulley: as a winch's. Its z axis points away from what it is mounted on.</summary>
        public Vector3 Angles;
        /// <summary>A pulley that was put here, so it needs a block of ours. Else it is where the ship's builders had it, with theirs.</summary>
        public bool Placed;

        public PointSpec() { }
        public PointSpec(Vector3 at) { At = at; }
    }

    public class WinchSpec
    {
        public enum List { Halyard, Middle, Port, Starboard }

        // The stock winch to copy: a mast, and a place in one of its lists.
        public MastRef Mast;
        public List From;
        public int Index;
        public Vector3 Position;
        /// <summary>Degrees in the ship's frame. Its z axis points away from what the winch is mounted on.</summary>
        public Vector3 Angles;

        public static GPButtonRopeWinch[] ListOf(Mast mast, List list)
        {
            switch (list)
            {
                case List.Halyard: return mast.reefWinch;
                case List.Middle: return mast.midAngleWinch;
                case List.Port: return mast.leftAngleWinch;
                default: return mast.rightAngleWinch;
            }
        }

        public static WinchSpec Facing(MastRef mast, List from, Vector3 position, Vector3 outward) =>
            new WinchSpec { Mast = mast, From = from, Position = position, Angles = LayoutEdits.Facing(outward) };

        /// <summary>The same winch model somewhere else.</summary>
        public WinchSpec At(Vector3 position, Vector3 angles) =>
            new WinchSpec { Mast = Mast, From = From, Index = Index, Position = position, Angles = angles };

        /// <summary>The same winch on the other side of the centreline.</summary>
        public WinchSpec Mirror() => At(new Vector3(-Position.x, Position.y, Position.z), new Vector3(Angles.x, -Angles.y, -Angles.z));

        /// <summary>This winch on a mast.</summary>
        /// <param name="degrees">Round the mast, from 0 at the bow, clockwise from above.</param>
        /// <param name="along">Metres up the mast from its foot.</param>
        /// <param name="away">From the mast's axis to the winch's origin: see WinchSeat.</param>
        /// <param name="keepTurn">Its own turn stays, as far as it can. Else it is upright.</param>
        public WinchSpec OnMast(MastSpec mast, float away, float degrees, float along, bool keepTurn = false)
        {
            float angle = degrees * Mathf.Deg2Rad;
            var outward = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Vector3 faces = StayMath.Turned(mast.Lean, outward);
            return At(mast.Foot + StayMath.Turned(mast.Lean, Vector3.up * along + outward * away),
                keepTurn ? LayoutEdits.Facing(faces, Angles) : LayoutEdits.Facing(faces));
        }
    }
}
