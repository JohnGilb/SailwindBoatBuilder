using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Adding helms to a ship. In her frame. Moving one goes through FittingEdits, as with her own.</summary>
    public static class HelmEdits
    {
        public const float Smallest = 0.4f, Largest = 2f, MostLean = 90f;

        /// <summary>One like this one, at the nearest good place to it. Or to her own helm if it is another ship's.</summary>
        /// <param name="tiller">The room that it takes.</param>
        /// <param name="beside">Her own wheel, for another ship's to stand by. Null if she has none.</param>
        public static HelmSpec Add(ShipLayout layout, FittingInfo model, IHull hull, IRigCatalog catalog, Bounds? tiller = null, FittingInfo beside = null)
        {
            FittingInfo near = model.From == 0 ? model : beside;
            Vector3 at = near != null ? FittingEdits.At(layout, near) : tiller?.center ?? Vector3.zero;
            var helm = new HelmSpec
            {
                Name = Enumerable.Range(1, layout.Helms.Count + 1).Select(i => "added helm " + i).First(n => layout.Helms.All(h => h.Name != n)),
                What = model.Key, From = model.From, Wheel = model.Wheel, Home = model.Home, Hub = model.Hub, Low = model.Box.min, High = model.Box.max,
                Turn = near != null ? FittingEdits.Turn(layout, near) : 0f
            };
            layout.Helms.Add(helm);
            FittingInfo info = helm.Info(layout);
            var places = new List<Vector3>();
            for (float x = -4f; x <= 4f; x += 0.5f)
                for (float z = -8f; z <= 8f; z += 0.5f)
                    places.Add(new Vector3(x, 0f, z));
            places = places.OrderBy(p => p.sqrMagnitude).ToList();
            if (near == null) // a tiller may reach out over the stern, and isn't on the deck
                at.y = places.Select(off => FittingEdits.OnDeck(hull, at, at.x + off.x, at.z + off.z)).FirstOrDefault(d => d != null)?.y ?? at.y;
            foreach (bool level in model.From == 0 ? new[] { false } : new[] { true, false }) // if there is no such place, one that will do
            foreach (Vector3 off in places)
            {
                if (!(FittingEdits.OnDeck(hull, at, at.x + off.x, at.z + off.z) is Vector3 deck) || Mathf.Abs(deck.y - at.y) > 1f)
                    continue;
                helm.At = deck;
                if (HasRoom(helm, hull, true) && (!level || IsLevelBehind(helm, hull)) && !(tiller is Bounds taken && Box(helm).Intersects(taken)) && FittingEdits.InTheWay(layout, helm, info, FittingEdits.All(layout, hull)) == null
                    && !layout.Masts.Any(m => catalog.Mast(m.Template) is MastInfo stock && Hits(helm, m, stock)))
                    return helm;
            }
            helm.At = at + Vector3.forward; // the rules say what is wrong with it
            return helm;
        }

        /// <summary>One can stand behind it on the deck it is on, and not just on a higher one or a cabin's roof.</summary>
        private static bool IsLevelBehind(HelmSpec helm, IHull hull)
        {
            const float step = 0.3f;
            return new[] { 0.6f, 0.9f }.All(away =>
            {
                Vector3 at = helm.Point(helm.Hub) + helm.Facing(Vector3.back) * away;
                return hull.Floors(at.x, at.z).Any(y => Mathf.Abs(y - helm.At.y) < step);
            });
        }

        /// <summary>
        /// Where the deck was that a helm stood on. The sanbuq's post goes on down through hers, and could come out of another ship's
        /// bottom, so a copy is cut off there.
        /// </summary>
        public static float Foot(float lowest, float hub)
        {
            const float most = 1.9f, usual = 1.35f;
            return hub - lowest > most ? hub - usual : lowest;
        }

        /// <summary>A wheel of this size, which turns about its x. A tiller is long and thin.</summary>
        public static bool IsRound(Vector3 size)
        {
            float y = Mathf.Abs(size.y), z = Mathf.Abs(size.z);
            return Mathf.Min(y, z) > 0.3f && Mathf.Max(y, z) < 1.4f * Mathf.Min(y, z);
        }

        private static Bounds Box(HelmSpec helm)
        {
            var box = new Bounds(helm.Point(helm.Low), Vector3.zero);
            for (int corner = 1; corner < 8; corner++)
                box.Encapsulate(helm.Point(new Vector3((corner & 1) == 0 ? helm.Low.x : helm.High.x, (corner & 2) == 0 ? helm.Low.y : helm.High.y, (corner & 4) == 0 ? helm.Low.z : helm.High.z)));
            return box;
        }

        /// <summary>Somewhere to stand from where one can take hold of the wheel.</summary>
        /// <param name="behind">Only where one looks over it. Else at any side.</param>
        public static bool HasRoom(HelmSpec helm, IHull hull, bool behind)
        {
            const float highest = 2f, lowest = 0.2f, headroom = 1.6f;
            Vector3 hub = helm.Point(helm.Hub), back = helm.Facing(Vector3.back);
            back.y = 0f;
            bool flat = back.magnitude < 0.3f; // it lies on its back: all sides are alike
            float ahead = flat ? 0f : Mathf.Atan2(back.x, back.z);
            IEnumerable<float> sides = behind && !flat ? new[] { ahead } : Enumerable.Range(0, 8).Select(i => ahead + i * Mathf.PI / 4f);
            return sides.Any(side => new[] { 0.6f, 0.9f, 1.2f }.Any(away =>
            {
                List<float> floors = hull.Floors(hub.x + Mathf.Sin(side) * away, hub.z + Mathf.Cos(side) * away);
                return floors.Any(y => y < hub.y - lowest && y > hub.y - highest && !floors.Any(o => o > y + 0.5f && o < y + headroom));
            }));
        }

        public static bool Hits(HelmSpec helm, MastSpec mast, MastInfo stock)
        {
            const float step = 0.1f;
            Vector3 axis = StayMath.Turned(mast.Lean, Vector3.up), half = (helm.High - helm.Low) / 2f, middle = (helm.High + helm.Low) / 2f;
            float nearest = Vector3.Dot(helm.Point(middle) - mast.Foot, axis), reach = half.magnitude * helm.Scale;
            for (float along = Mathf.Max(0f, nearest - reach); along <= Mathf.Min(stock.Length * mast.Scale, nearest + reach); along += step)
            {
                Vector3 off = helm.ToHome(mast.Foot + axis * along) - middle;
                var gap = new Vector3(Mathf.Max(0f, Mathf.Abs(off.x) - half.x), Mathf.Max(0f, Mathf.Abs(off.y) - half.y), Mathf.Max(0f, Mathf.Abs(off.z) - half.z));
                if (gap.magnitude * helm.Scale < stock.Radius * mast.Scale)
                    return true;
            }
            return false;
        }
    }
}
