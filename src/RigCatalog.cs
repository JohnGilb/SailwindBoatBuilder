using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>What the rules need to know of a sail prefab.</summary>
    public class SailInfo
    {
        public string Name;
        public bool Halyard, Middle, Port, Starboard;
        public bool Square, Staysail, Gaff;
        /// <summary>Its sheet can go through a pulley on the way to the winch.</summary>
        public bool Pulley;
        /// <summary>On a stock mast it may hang below the bottom of the sail band, where the mast allows it.</summary>
        public bool Low;
        /// <summary>From its top to its bottom at scale 1.</summary>
        public float Height;
        /// <summary>The size it comes in.</summary>
        public float Scale = 1f;
        /// <summary>At that size.</summary>
        public float Price;

        public bool Has(WinchSpec.List line)
        {
            switch (line)
            {
                case WinchSpec.List.Halyard: return Halyard;
                case WinchSpec.List.Middle: return Middle;
                case WinchSpec.List.Port: return Port;
                default: return Starboard;
            }
        }
    }

    /// <summary>What the rules need to know of a stock mast, before scaling.</summary>
    public class MastInfo
    {
        /// <summary>From foot to head.</summary>
        public float Length;
        /// <summary>The height sails may use, and how far below it some may reach.</summary>
        public float Band, Below;
        /// <summary>
        /// How far below the band sails may hang on a mast of ours: to its foot. The band ends higher, above the deck and
        /// houses of the ship the mast was made for. What is in the way on this ship shows when the yard swings the sail.
        /// </summary>
        public float Reach => System.Math.Max(Below, Length - Band);
        public float Radius;
        /// <summary>The pole above what counts as its top, if it has one.</summary>
        public float Above;
        /// <summary>It has shrouds in the base game, whether they belong to it or to the hull.</summary>
        public bool Shrouds;
        /// <summary>The scale it has on its own ship.</summary>
        public float Scale = 1f;
        public string Name;
        /// <summary>Its fife rail, or null.</summary>
        public RailInfo Rail;
        /// <summary>At the size it has on its own ship: itself, and putting it up.</summary>
        public float Price, Labour;
    }

    /// <summary>Both give null for what isn't in the game, or no longer.</summary>
    public interface IRigCatalog
    {
        SailInfo Sail(int prefab);
        MastInfo Mast(MastRef template);

        /// <summary>From the axis of a stock mast to its surface, before scaling.</summary>
        /// <param name="degrees">Round it, from its own front, clockwise from above.</param>
        /// <param name="up">From its foot.</param>
        float Timber(MastRef template, float degrees, float up);

        /// <summary>From what a winch of this kind is mounted on to its origin.</summary>
        float Depth(WinchSpec winch);

        WinchKind KindOf(WinchSpec winch);

        /// <summary>A winch of this kind for such a line from any ship that has one, or null.</summary>
        WinchSpec Elsewhere(WinchKind kind, WinchSpec.List line);

        /// <summary>This stock mast has a crow's nest that the yard fitted.</summary>
        /// <param name="all">All of the ship's masts. The nest may be on one below.</param>
        bool HasNest(MastRef template, IEnumerable<MastRef> all);

        /// <summary>How a topmast stands on this mast on their own ship, or null. Without one: on the mast it was made for.</summary>
        Joint JointOf(MastRef upper, MastRef lower = null);
    }

    /// <summary>What the rules need to know of the ship. In her frame.</summary>
    public enum Hold
    {
        Firm,
        /// <summary>Nothing is here now, but a part that isn't fitted would reach it: a bowsprit, say.</summary>
        NotFitted,
        MidAir
    }

    public interface IHull
    {
        /// <summary>The heights of all surfaces at this place that one could stand on, in any order.</summary>
        List<float> Surfaces(float x, float z);

        /// <summary>As Surfaces, but without the fittings that can be moved: a cover may hang out over the rail.</summary>
        List<float> Bare(float x, float z);

        /// <summary>How far down her builders put a mast.</summary>
        float DeepestFoot { get; }

        /// <summary>Whether a stay can be made fast here.</summary>
        Hold HoldAt(Vector3 point);

        /// <summary>There is something here to mount a winch on, other than a mast.</summary>
        bool HoldsWinch(Vector3 point);

        /// <summary>Whether this part of hers is on her now.</summary>
        bool IsFitted(MastRef part);

        /// <summary>The winches her builders gave one mast, for one kind of line. All of them, wherever they are.</summary>
        List<WinchSpec> WinchesOf(MastRef mast, WinchSpec.List line);

        /// <summary>Her helms, pumps, cargo racks and covers that can be moved and are on her now.</summary>
        List<FittingInfo> Fittings();

        /// <summary>That mast as it was when she came into the yard, or null.</summary>
        MastSpec AsSheCame(string mast);

        /// <summary>As Surfaces, but without the fittings that can be moved, as they shouldn't stand on themselves.</summary>
        List<float> Floors(float x, float z);

        /// <summary>Her own winches of one kind, where her builders put them, as far as there is something there to hold them.</summary>
        List<WinchSpec> Winches(WinchSpec.List line);
    }

    /// <summary>What the rules need to know of a fitting that can be moved. In the ship's frame, as she was built.</summary>
    public class FittingInfo
    {
        public string Key, Name;
        /// <summary>One works it from any side. Else it is a helm, with its own side to stand at.</summary>
        public bool Pump;
        /// <summary>Cargo racks: nobody stands at them, and other things may stand between them.</summary>
        public bool Racks;
        /// <summary>A cover hangs over the deck, and other things may stand under it.</summary>
        public bool Cover;
        /// <summary>Of racks: the boards and legs they are made of. Empty if that can't be told.</summary>
        public Bounds[] Pieces = new Bounds[0];
        /// <summary>The middle of its foot.</summary>
        public Vector3 Home;
        public Bounds Box;
        /// <summary>The middle of what one takes hold of.</summary>
        public Vector3 Hub;
        /// <summary>The name of a helm's wheel.</summary>
        public string Wheel;
        /// <summary>Of a helm to copy: the scene index of the other ship it is on, and what that is called. 0: this ship's own.</summary>
        public int From;
        public string FromName;
        /// <summary>If that ship has several that look different: 2 for the second. Else 0.</summary>
        public int FromWhich;
        /// <summary>Of a helm to copy: the same for two that one can't tell apart.</summary>
        public string Look;
        /// <summary>A HelmSpec, and not her own.</summary>
        public bool Added;
        /// <summary>Degrees that a helm's wheel turns for each degree of the rudder. 0: unknown.</summary>
        public float Gear;
        public string Gearing => Gear > 0f ? Gear.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + ":1" : "";

        /// <summary>One works at it, so it needs room.</summary>
        public bool IsWorked => !Racks && !Cover;
    }

    public class GameCatalog : IRigCatalog
    {
        private readonly Dictionary<int, SailInfo> sails = new Dictionary<int, SailInfo>();
        private readonly Dictionary<Mast, Nests> nests = new Dictionary<Mast, Nests>();

        private class Nests
        {
            public bool Own;
            public List<Vector3> Round;
            public float Looked;
        }

        private static bool IsHiddenByUs(Mast mast)
        {
            Rig rig = mast.GetComponentInParent<BoatRefs>()?.GetComponent<Rig>();
            return rig && !rig.Layout.Masts.Any(m => m.KeepFittings && m.Template.Find() == mast);
        }

        /// <summary>What was there before its mast was moved counts. The yard's own menu may take a nest off, too.</summary>
        public bool HasNest(MastRef template, IEnumerable<MastRef> all)
        {
            const float again = 1f; // seconds
            Mast mast = template?.Find();
            if (!mast)
                return false;
            if (!nests.TryGetValue(mast, out Nests seen) || Time.unscaledTime > seen.Looked + again && !IsHiddenByUs(mast))
                nests[mast] = seen = new Nests { Round = StockNest.Round(mast, out bool own), Own = own, Looked = Time.unscaledTime };
            return seen.Own || seen.Round.Count > 0 && seen.Round.Any(n => StockNest.Holds(mast, n, all.Select(t => t?.Find())));
        }

        private readonly Dictionary<string, float> timber = new Dictionary<string, float>(), depths = new Dictionary<string, float>();

        private static string KeyOf(MastRef part) => part.Ship + "/" + part.Slot + "/" + part.Name;

        public float Timber(MastRef template, float degrees, float up)
        {
            // It is asked for every frame while the mouse is on a mast. A centimetre and a degree are close enough.
            int height = Mathf.RoundToInt(up * 100f), angle = Mathf.RoundToInt(Mathf.Repeat(degrees, 360f));
            string key = template == null ? "" : KeyOf(template) + "/" + height + "/" + angle;
            if (timber.TryGetValue(key, out float known))
                return known;
            Mast mast = template?.Find();
            if (!mast)
                return 0.1f;
            float radius = Rig.MastRadius(mast);
            return timber[key] = MastTimber.Measure(mast, radius, angle, height / 100f - Rig.MastLength(mast)) ?? radius;
        }

        public float Depth(WinchSpec winch)
        {
            const float usual = 0.08f;
            if (winch.Mast == null)
                return WinchSpots.Gap; // no real one: PulleySpots.AsWinch
            string key = KeyOf(winch);
            if (depths.TryGetValue(key, out float known))
                return known;
            GPButtonRopeWinch made = Find(winch);
            if (!made)
                return usual;
            Matrix4x4 to = Matrix4x4.TRS(made.transform.position, made.transform.rotation, Vector3.one).inverse; // as large as it is, as its copies are
            float? back = WinchSeat.BackOf(made.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh && f.GetComponent<MeshRenderer>())
                .Select(f => Reach(f.sharedMesh.bounds, to * f.transform.localToWorldMatrix)));
            return depths[key] = back == null ? usual : back.Value - WinchSeat.Bite;
        }

        private static string KeyOf(WinchSpec winch) => KeyOf(winch.Mast) + "/" + winch.From + "/" + winch.Index;

        private static GPButtonRopeWinch Find(WinchSpec winch)
        {
            Mast mast = winch.Mast.Find();
            GPButtonRopeWinch[] list = mast ? WinchSpec.ListOf(mast, winch.From) : null;
            return list != null && winch.Index >= 0 && winch.Index < list.Length ? list[winch.Index] : null;
        }

        private readonly Dictionary<string, WinchKind> kinds = new Dictionary<string, WinchKind>();

        public WinchKind KindOf(WinchSpec winch)
        {
            if (winch?.Mast == null)
                return WinchKind.Winch;
            string key = KeyOf(winch);
            if (kinds.TryGetValue(key, out WinchKind known))
                return known;
            GPButtonRopeWinch made = Find(winch);
            return !made ? WinchKind.Winch // its mod may be gone
                : kinds[key] = WinchKinds.Of(made.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh).Select(f => f.sharedMesh.name));
        }

        private readonly Dictionary<string, WinchSpec> elsewhere = new Dictionary<string, WinchSpec>();

        public WinchSpec Elsewhere(WinchKind kind, WinchSpec.List line)
        {
            string key = kind + "/" + line;
            if (elsewhere.TryGetValue(key, out WinchSpec known))
                return known;
            const int brig = 50; // in the game itself, so that it is always there
            IEnumerable<BoatRefs> ships = SaveLoadManager.instance.GetCurrentObjects().Where(s => s).Select(s => s.GetComponent<BoatRefs>()).Where(b => b && b.masts != null);
            List<Mast> masts = ships.OrderBy(b => b.GetComponent<SaveableObject>().sceneIndex == brig ? 0 : 1).SelectMany(b => b.masts).Where(m => m && !m.GetComponent<BuiltMast>()).Distinct().ToList();
            return elsewhere[key] = (kind == WinchKind.Loops ? masts.Select(m => RailParts.Of(m)?.Info).Where(r => r != null).SelectMany(r => r.Places) : new WinchSpec[0])
                .Concat(masts.SelectMany(m => All(m, line))).FirstOrDefault(w => KindOf(w) == kind);
        }

        private static IEnumerable<WinchSpec> All(Mast mast, WinchSpec.List line)
        {
            GPButtonRopeWinch[] list = WinchSpec.ListOf(mast, line) ?? new GPButtonRopeWinch[0];
            for (int i = 0; i < list.Length; i++)
                if (list[i])
                    yield return new WinchSpec { Mast = new MastRef(mast), From = line, Index = i };
        }

        /// <summary>From where to where a box goes along the z axis of another frame.</summary>
        private static Vector2 Reach(Bounds box, Matrix4x4 to)
        {
            Vector3 along = to.GetRow(2);
            float middle = to.MultiplyPoint3x4(box.center).z;
            float half = Mathf.Abs(along.x) * box.extents.x + Mathf.Abs(along.y) * box.extents.y + Mathf.Abs(along.z) * box.extents.z;
            return new Vector2(middle - half, middle + half);
        }

        private readonly Dictionary<string, Joint> joints = new Dictionary<string, Joint>();

        public Joint JointOf(MastRef upper, MastRef lower = null)
        {
            if (upper == null || lower != null && lower.Ship != upper.Ship)
                return null;
            string key = upper.Ship + "/" + upper.Slot + "/" + upper.Name + "/" + lower?.Slot + "/" + lower?.Name;
            if (joints.TryGetValue(key, out Joint joint))
                return joint;
            Mast top = upper.Find(), below = lower?.Find();
            return !top || lower != null && !below ? null : joints[key] = StockJoints.Of(top, below);
        }

        public SailInfo Sail(int prefab)
        {
            if (!sails.TryGetValue(prefab, out SailInfo info))
                sails[prefab] = info = Read(prefab);
            return info;
        }

        private static SailInfo Read(int prefab)
        {
            GameObject[] all = PrefabsDirectory.instance.sails;
            GameObject made = prefab >= 0 && prefab < all.Length ? all[prefab] : null;
            if (!made)
                return null;
            Sail sail = made.GetComponent<Sail>();
            SailConnections lines = made.GetComponent<SailConnections>();
            return new SailInfo
            {
                Name = sail.sailName, Square = sail.squareSail, Low = sail.UseExtendedMastHeight(),
                Staysail = sail.category == SailCategory.staysail, Gaff = sail.category == SailCategory.gaff,
                Halyard = lines.reefController, Middle = lines.angleControllerMid,
                Port = lines.angleControllerLeft, Starboard = lines.angleControllerRight,
                Pulley = lines.angleControllerMid && lines.midRopeAttachment,
                Scale = sail.GetScaleY(), Height = sail.installHeight / sail.GetScaleY(), Price = sail.GetSailPrice()
            };
        }

        public MastInfo Mast(MastRef template)
        {
            Mast mast = template?.Find();
            if (!mast)
                return null;
            var part = mast.GetComponent<BoatPartOption>();
            float size = Rig.MastLength(mast) * mast.transform.lossyScale.z;
            // Some masts can't be ordered in the base game and have no price. This is about what the others cost.
            float price = part && part.basePrice > 0 ? part.basePrice : 8f * size * size;
            return new MastInfo { Name = MastTemplate.NameOf(mast), Price = price, Labour = part && part.installCost > 0 ? part.installCost : price * 0.4f, Length = Rig.MastLength(mast), Band = mast.mastHeight, Below = mast.extraBottomHeight, Radius = Rig.MastRadius(mast),
                Above = SparShape.Read(mast.gameObject, out SparShape shape) ? Mathf.Max(0f, shape.Above) : 0f,
                Scale = mast.transform.lossyScale.z, Rail = RailParts.Of(mast)?.Info, Shrouds = MastTemplate.IsModded(mast) ? Rig.HasRopesToTheSide(mast) : StockShrouds.Has(template.Ship, mast.name) };
        }
    }
}
