using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>A stock mast's fife rail in its model, to take it off a copy or to put it elsewhere on one.</summary>
    internal class RailParts
    {
        private class Part
        {
            public MeshFilter Of;
            /// <summary>The pieces of its mesh that are the rail's, and the others. None of either if the mesh is the rail's as a whole.</summary>
            public List<int> Rail = new List<int>(), Others = new List<int>();
        }

        public const string Name = "fife rail";

        private static readonly Dictionary<Mast, RailParts> Known = new Dictionary<Mast, RailParts>();
        private readonly Mast mast;
        private readonly List<Part> parts = new List<Part>();
        private Bounds bar; // in the mast's frame
        public RailInfo Info { get; private set; }

        private RailParts(Mast mast) { this.mast = mast; }

        /// <summary>Null if it has none.</summary>
        public static RailParts Of(Mast mast)
        {
            if (!mast)
                return null;
            if (!Known.TryGetValue(mast, out RailParts known))
            {
                foreach (Mast gone in Known.Keys.Where(m => !m).ToList())
                    Known.Remove(gone);
                Known[mast] = known = Find(mast);
                if (known != null && known.Info.Places.Count == 0)
                    known.AsOnOtherMasts();
            }
            return known;
        }

        private static IEnumerable<KeyValuePair<GPButtonRopeWinch, WinchSpec>> WinchesOf(Mast mast)
        {
            foreach (WinchSpec.List list in new[] { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Port, WinchSpec.List.Starboard })
            {
                GPButtonRopeWinch[] winches = WinchSpec.ListOf(mast, list) ?? new GPButtonRopeWinch[0];
                for (int i = 0; i < winches.Length; i++)
                    if (winches[i] && !winches[i].transform.parent.name.StartsWith(MovedWinches.Mount))
                        yield return new KeyValuePair<GPButtonRopeWinch, WinchSpec>(winches[i], new WinchSpec { Mast = new MastRef(mast), From = list, Index = i });
            }
        }

        private static RailParts Find(Mast mast)
        {
            if (mast.GetComponent<BuiltMast>() || !Rig.IsUpright(mast) || StockJoints.Of(mast) != null)
                return null;
            float length = Rig.MastLength(mast), radius = Rig.MastRadius(mast);
            var pieces = new List<DeckGear.Piece>();
            var from = new List<KeyValuePair<Part, int>>();
            foreach (MeshFilter filter in mast.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!SparShape.IsSeen(filter) || filter.GetComponentsInParent<Component>(true).Any(c => c is Sail || c is GPButtonRopeWinch || c is RopeController || c is Pulley))
                    continue;
                var part = new Part { Of = filter };
                Matrix4x4 to = mast.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (KeyValuePair<int, Bounds> piece in MeshParts.Boxes(filter.sharedMesh, to) ?? new Dictionary<int, Bounds> { { -1, SparShape.In(mast.transform, filter) } })
                {
                    pieces.Add(new DeckGear.Piece { Box = piece.Value, Name = filter.name });
                    from.Add(new KeyValuePair<Part, int>(part, piece.Key));
                }
            }
            List<KeyValuePair<GPButtonRopeWinch, WinchSpec>> winches = WinchesOf(mast).ToList();
            HashSet<int> rail = RailFinder.Find(pieces, winches.Select(w => mast.transform.InverseTransformPoint(w.Key.transform.position)), length, radius, out int bar);
            if (rail.Count == 0)
                return null;
            var found = new RailParts(mast);
            foreach (IGrouping<Part, int> part in Enumerable.Range(0, pieces.Count).GroupBy(i => from[i].Key).Where(p => p.Any(rail.Contains)))
            {
                if (part.Any(i => !rail.Contains(i)))
                {
                    part.Key.Rail = part.Where(rail.Contains).Select(i => from[i].Value).ToList();
                    part.Key.Others = part.Where(i => !rail.Contains(i)).Select(i => from[i].Value).ToList();
                }
                found.parts.Add(part.Key);
            }
            // The mast's z is up, its x forward and its y to starboard, from the top.
            Vector3 Turn(Vector3 v) => new Vector3(v.y, v.z, v.x);
            Vector3 Place(Vector3 v) => Turn(v) + Vector3.up * length;
            const float thick = 0.1f; // the bar of a rail that is all one piece: where its winches are
            Bounds box = pieces[bar].Box;
            if (box.size.z > thick * 2f)
                box.SetMinMax(new Vector3(box.min.x, box.min.y, box.max.z - thick), box.max);
            found.bar = pieces[bar].Box;
            found.Info = new RailInfo { Bar = new Bounds(Place(box.center), Turn(box.size)), Low = rail.Min(i => pieces[i].Box.min.z) + length };
            var frame = RailFrame.Of(new MastSpec { KeepFittings = true }, new MastInfo { Rail = found.Info, Length = length });
            Quaternion back = Quaternion.Inverse(mast.transform.rotation);
            foreach (KeyValuePair<GPButtonRopeWinch, WinchSpec> winch in winches)
            {
                Vector3 at = Place(mast.transform.InverseTransformPoint(winch.Key.transform.position));
                Quaternion faces = back * winch.Key.transform.rotation * Quaternion.Inverse(Rig.WinchTilt);
                if (frame.Holds(at) && found.Info.Places.All(p => (p.Position - at).magnitude > 0.05f))
                    found.Info.Places.Add(winch.Value.At(at, RailFrame.Angles(Turn(faces * Vector3.forward), Turn(faces * Vector3.right))));
            }
            return found;
        }

        /// <summary>A rail without winches of its own gets those of another mast of the same ship.</summary>
        private void AsOnOtherMasts()
        {
            var ship = mast.GetComponentsInParent<BoatRefs>(true).FirstOrDefault();
            if (!ship)
                return;
            RailInfo like = ship.GetComponentsInChildren<Mast>(true).Where(m => m != mast).Select(Find).Where(f => f != null).Select(f => f.Info)
                .FirstOrDefault(i => i.Places.Count > 0 && i.Along == Info.Along);
            if (like != null)
                Info.Places = like.Places.Where(p => Mathf.Abs(Vector3.Dot(p.Position - like.Bar.center, like.Along)) < Info.HalfLength)
                    .Select(p => p.At(p.Position - like.Bar.center + Info.Bar.center, p.Angles)).ToList();
        }

        /// <summary>Takes it off a copy of its mast.</summary>
        /// <param name="copies">Which part of the copy is which of the mast's. Not by number: sails and winches on the mast come and go.</param>
        public void TakeOff(IDictionary<Transform, Transform> copies)
        {
            foreach (Part part in parts.Where(p => p.Of))
                if (!copies.TryGetValue(part.Of.transform, out Transform copy) || !copy)
                    Debug.LogWarning($"[Ship Builder] {mast.name}: its fife rail has no {part.Of.name} in the copy");
                else if (part.Rail.Count > 0)
                    copy.GetComponent<MeshFilter>().sharedMesh = MeshParts.Without(part.Of.sharedMesh, part.Rail);
                else
                    copy.GetComponent<MeshRenderer>().enabled = false;
        }

        /// <summary>A part of the stock mast's walked shape that is this rail's.</summary>
        public bool IsWalked(Transform fitting) => parts.Any(p => p.Rail.Count == 0 && Same(fitting, p.Of));

        /// <summary>The shape that people walk into, without the rail where it was.</summary>
        public Mesh WithoutRail(Mesh walked)
        {
            Dictionary<int, Bounds> pieces = MeshParts.Boxes(walked, Matrix4x4.identity);
            List<int> gone = pieces?.Where(p => DeckGear.IsAside(p.Value, Rig.MastRadius(mast)) && RailFinder.Belongs(bar, p.Value)).Select(p => p.Key).ToList();
            return gone == null || gone.Count == 0 || gone.Count == pieces.Count ? walked : MeshParts.Without(walked, gone);
        }

        private static bool Same(Transform walked, MeshFilter seen) =>
            walked.GetComponent<MeshCollider>() is MeshCollider shape && shape && shape.sharedMesh && (shape.sharedMesh == seen.sharedMesh || walked.name == seen.name);

        /// <summary>Puts it on a mast of ours, and on the shape that people walk into.</summary>
        public void Build(MastSpec spec, Transform made, Transform twin)
        {
            if (!(RailSpec.On(spec, new MastInfo { Rail = Info }) is RailSpec rail))
                return;
            var seen = new GameObject(Name) { layer = made.gameObject.layer };
            seen.transform.SetParent(made, false);
            var walked = new GameObject(Name) { layer = twin.gameObject.layer };
            walked.transform.SetParent(twin, false);
            foreach (Part part in parts)
            {
                Mesh mesh = part.Others.Count > 0 ? MeshParts.Without(part.Of.sharedMesh, part.Others) : part.Of.sharedMesh;
                Transform look = Place(part, seen);
                look.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var of = part.Of.GetComponent<MeshRenderer>();
                var looks = look.gameObject.AddComponent<MeshRenderer>();
                looks.sharedMaterials = of.sharedMaterials;
                looks.shadowCastingMode = of.shadowCastingMode;
                looks.receiveShadows = of.receiveShadows;
                if (mesh.isReadable)
                    Place(part, walked).gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            if (walked.transform.childCount == 0)
            {
                // No shape can be made of a mesh that can't be read. The whole of it is close to a box.
                var box = walked.AddComponent<BoxCollider>();
                float low = Info.Low - Rig.MastLength(mast), high = Info.Bar.max.y - Rig.MastLength(mast);
                box.center = new Vector3(Info.Bar.center.z, Info.Bar.center.x, (low + high) / 2f);
                box.size = new Vector3(Info.Bar.size.z, Info.Bar.size.x, high - low);
            }
            Pose(made, spec, rail);
            Pose(twin, spec, rail);
        }

        internal static bool IsHitBy(ShipyardSailColChecker checker) => NameObstructions.HitBy(checker).Any(h => h && h.GetComponentsInParent<Transform>(true).Any(t => t.name == Name));

        private Transform Place(Part part, GameObject under)
        {
            Transform made = new GameObject(part.Of.name) { layer = under.layer }.transform;
            made.SetParent(under.transform, false);
            made.localPosition = mast.transform.InverseTransformPoint(part.Of.transform.position);
            made.localRotation = Quaternion.Inverse(mast.transform.rotation) * part.Of.transform.rotation;
            made.localScale = part.Of.transform.lossyScale / mast.transform.lossyScale.z;
            return made;
        }

        private void Pose(Transform on, MastSpec spec, RailSpec rail)
        {
            Transform made = on.Find(Name);
            if (!made)
                return;
            Vector3 shift = RailFrame.Shift(Info, rail, spec.Scale);
            Quaternion turn = Quaternion.Euler(0f, 0f, spec.Turn);
            made.localPosition = turn * new Vector3(shift.z, shift.x, shift.y);
            made.localRotation = turn;
            made.localScale = Vector3.one * spec.Scale;
        }

        /// <summary>While it is dragged.</summary>
        public static void Preview(Mast made, MastSpec spec)
        {
            RailParts parts = made.transform.Find(Name) ? Of(spec.Template.Find()) : null;
            if (parts != null && RailSpec.On(spec, new MastInfo { Rail = parts.Info }) is RailSpec rail)
                parts.Pose(made.transform, spec, rail);
        }
    }
}
