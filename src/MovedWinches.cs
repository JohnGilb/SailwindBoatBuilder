using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>Which of a ship's own winches were moved, and where to. As it is saved.</summary>
    public class WinchMoves
    {
        public const int CurrentVersion = 1;

        public int Version = CurrentVersion;
        /// <summary>Mast, From and Index say which winch it is; the rest where it is now.</summary>
        public List<WinchSpec> Moved = new List<WinchSpec>();
        /// <summary>The same for the pulleys of her sheets.</summary>
        public List<PulleyMove> Pulleys = new List<PulleyMove>();

        public string ToJson()
        {
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(WinchMoves)).WriteObject(stream, this);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static WinchMoves FromJson(string json)
        {
            WinchMoves moves;
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                moves = (WinchMoves)new DataContractJsonSerializer(typeof(WinchMoves)).ReadObject(stream);
            if (moves == null || moves.Version < 1 || moves.Version > CurrentVersion || moves.Moved == null)
                throw new FormatException("unknown version " + moves?.Version);
            moves.Pulleys = moves.Pulleys ?? new List<PulleyMove>(); // there were none at first
            return moves;
        }
    }

    public class PulleyMove
    {
        public MastRef Mast;
        /// <summary>A sail's place on the mast. Sails that had the same pulley still have.</summary>
        public int Index;
        public PointSpec To;
    }

    /// <summary>The pulley of a sail's sheet, on a stock mast or on one of ours.</summary>
    public class PulleyOnShip
    {
        public Mast Mast;
        public int Index;
        public Transform Point;
        /// <summary>Of a sail of ours, else null.</summary>
        internal BuiltMast.Lines Lines;

        public bool Is(PulleyOnShip other) => other != null && other.Mast == Mast && other.Index == Index;
    }

    /// <summary>
    /// On a ship some of whose own winches were moved with the hammer. She keeps her stock rig: the winches themselves are
    /// moved, and the game doesn't save where they are, so we do. On a rig of ours the layout is changed instead.
    /// </summary>
    public class MovedWinches : MonoBehaviour
    {
        private const string Key = "com.zorkinian.shipbuilder.winches.";
        internal const string Mount = "moved winch mount";
        private static readonly WinchSpec.List[] Lists =
            { WinchSpec.List.Halyard, WinchSpec.List.Middle, WinchSpec.List.Port, WinchSpec.List.Starboard };
        private static readonly AccessTools.FieldRef<GPButtonRopeWinch, float> LastAngle =
            AccessTools.FieldRefAccess<GPButtonRopeWinch, float>("lastAngle");

        // From the save being loaded, by ship. What is never read, as its ship is gone, is written back as it was.
        private static readonly Dictionary<int, string> Saved = new Dictionary<int, string>();

        /// <summary>Null on a copy that a mod made of the ship.</summary>
        private WinchMoves moves;

        // ---- Which winch is which ----

        /// <summary>A winch as it is now, or null if it isn't one for a sail's line (the anchor's).</summary>
        public static WinchSpec SpecOf(BoatRefs ship, GPButtonRopeWinch winch)
        {
            if (LinesOf(winch, out BuiltMast.Lines lines, out WinchSpec.List line))
                return lines.Spec.Winch(line);
            foreach (Mast mast in ship.GetComponentsInChildren<Mast>(true).Where(m => !m.GetComponent<BuiltMast>()))
                foreach (WinchSpec.List list in Lists)
                {
                    int index = Array.IndexOf(WinchSpec.ListOf(mast, list) ?? new GPButtonRopeWinch[0], winch);
                    if (index >= 0)
                        return StockRig.Winch(ship.transform, mast, list, index);
                }
            return null;
        }

        /// <summary>The sail of ours whose line it works.</summary>
        private static bool LinesOf(GPButtonRopeWinch winch, out BuiltMast.Lines lines, out WinchSpec.List line)
        {
            var rig = winch.GetComponentInParent<Rig>();
            lines = !rig ? null : rig.Masts.Where(m => m).SelectMany(m => m.GetComponent<BuiltMast>().BySail.Values)
                .FirstOrDefault(l => l.Spec != null && (l.Halyard == winch || l.Middle == winch || l.Port == winch || l.Starboard == winch));
            line = lines == null || lines.Halyard == winch ? WinchSpec.List.Halyard : lines.Middle == winch ? WinchSpec.List.Middle
                : lines.Port == winch ? WinchSpec.List.Port : WinchSpec.List.Starboard;
            return lines != null && lines.Spec.Winch(line) != null;
        }

        /// <summary>Of a sheet that comes in pairs: the winch of the sheet on the other side, or null.</summary>
        public static GPButtonRopeWinch Counterpart(BoatRefs ship, GPButtonRopeWinch winch)
        {
            if (!winch.rope)
                return null;
            foreach (SailConnections lines in ship.GetComponentsInChildren<SailConnections>())
            {
                RopeController other = lines.angleControllerLeft == winch.rope ? lines.angleControllerRight
                    : lines.angleControllerRight == winch.rope ? lines.angleControllerLeft : null;
                if (other)
                    return ship.GetComponentsInChildren<GPButtonRopeWinch>().FirstOrDefault(w => w != winch && w.rope == other);
            }
            return null;
        }

        // ---- Moving ----

        /// <summary>Puts a winch elsewhere on its ship, for good.</summary>
        public static void Put(BoatRefs ship, GPButtonRopeWinch winch, WinchSpec place)
        {
            Move(ship, winch, place);
            TellCrew();
        }

        /// <summary>The pulleys of her sails that the sheets go through now.</summary>
        public static List<PulleyOnShip> PulleysOf(BoatRefs ship)
        {
            var found = new List<PulleyOnShip>();
            foreach (Mast mast in ship.GetComponentsInChildren<Mast>().Where(m => m.sails != null && m.midRopeAtt != null))
            {
                var built = mast.GetComponent<BuiltMast>();
                foreach (GameObject sail in mast.sails.Where(s => s))
                {
                    int index = sail.GetComponent<Sail>().mastOrder;
                    BuiltMast.Lines lines = null;
                    if (!sail.GetComponent<SailConnections>().midRopeAttachment || index < 0 || index >= mast.midRopeAtt.Length || !mast.midRopeAtt[index]
                        || built && (!built.BySail.TryGetValue(sail, out lines) || lines.Spec == null))
                        continue;
                    found.Add(new PulleyOnShip { Mast = mast, Index = index, Point = mast.midRopeAtt[index], Lines = lines });
                }
            }
            return found;
        }

        /// <summary>A pulley as it is now.</summary>
        public static PointSpec SpecOf(BoatRefs ship, PulleyOnShip pulley)
        {
            var moved = pulley.Point.GetComponent<Pulley>();
            return moved ? moved.Spec : new PointSpec(ship.transform.InverseTransformPoint(pulley.Point.position));
        }

        /// <summary>Puts a pulley elsewhere on its ship, for good.</summary>
        public static void Put(BoatRefs ship, PulleyOnShip pulley, PointSpec place)
        {
            if (pulley.Lines != null)
            {
                pulley.Lines.Spec.SheetPoint = place;
                Pulley.On(pulley.Point, ship.transform, place);
                Pulley.ShowBlocks(pulley.Mast, pulley.Mast.GetComponent<BuiltMast>().Spec);
                return;
            }
            var moved = ship.GetComponent<MovedWinches>();
            if (!moved)
                moved = ship.gameObject.AddComponent<MovedWinches>();
            if (moved.moves == null)
                moved.moves = new WinchMoves();
            moved.moves.Pulleys.RemoveAll(m => m.Mast.Find() is Mast mast && mast == pulley.Mast && m.Index < mast.midRopeAtt.Length && mast.midRopeAtt[m.Index] == pulley.Point);
            moved.moves.Pulleys.Add(new PulleyMove { Mast = new MastRef(pulley.Mast), Index = pulley.Index, To = place });
            MoveStock(ship, pulley.Mast, pulley.Point, place);
        }

        private static void MoveStock(BoatRefs ship, Mast mast, Transform point, PointSpec place)
        {
            if (!point.GetComponent<Pulley>())
            {
                // A new one below its mast, so that it is hidden with it. The old point may have a block, and other masts may use it.
                Transform old = point;
                point = new GameObject("moved sheet pulley").transform;
                point.SetParent(mast.transform, false);
                mast.midRopeAtt = mast.midRopeAtt.Select(p => p == old ? point : p).ToArray();
                Pulley.HideBlock(ship, mast, old);
            }
            Pulley.On(point, ship.transform, place);
            // As the game does when it joins a rope.
            foreach (GameObject sail in (mast.sails ?? new List<GameObject>()).Where(s => s))
            {
                Transform rope = sail.GetComponent<SailConnections>().midRopeAttachment;
                int index = sail.GetComponent<Sail>().mastOrder;
                if (!rope || index < 0 || index >= mast.midRopeAtt.Length || mast.midRopeAtt[index] != point)
                    continue;
                rope.position = point.position;
                rope.SetParent(point, true);
            }
        }

        /// <summary>Virtual Crew keeps where its hands stand to work each winch. In a yard it notices changes by itself.</summary>
        private static void TellCrew()
        {
            try
            {
                Type stations = AccessTools.TypeByName("SailwindVirtualCrew.Api.CrewStations");
                stations?.GetMethod("Invalidate", Type.EmptyTypes)?.Invoke(null, null);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ship Builder] Virtual Crew wasn't told that a winch has moved: " + e.GetBaseException().Message);
            }
        }

        private static void Move(BoatRefs ship, GPButtonRopeWinch winch, WinchSpec place)
        {
            if (LinesOf(winch, out BuiltMast.Lines lines, out WinchSpec.List line))
            {
                lines.Spec.SetWinch(line, place);
                Stand(ship, winch.transform.parent, place);
                return;
            }
            var moved = ship.GetComponent<MovedWinches>();
            if (!moved)
                moved = ship.gameObject.AddComponent<MovedWinches>();
            if (moved.moves == null)
                moved.moves = new WinchMoves();
            moved.moves.Moved.RemoveAll(m => Find(m) == winch);
            moved.moves.Moved.Add(place);
            MoveStock(ship, winch, place);
        }

        private static GPButtonRopeWinch Find(WinchSpec spec)
        {
            Mast mast = spec.Mast?.Find();
            GPButtonRopeWinch[] list = mast ? WinchSpec.ListOf(mast, spec.From) : null;
            return list != null && spec.Index >= 0 && spec.Index < list.Length ? list[spec.Index] : null;
        }

        /// <summary>A winch turns by its own local angles, so a mount between it and the ship carries the way it faces.</summary>
        private static void MoveStock(BoatRefs ship, GPButtonRopeWinch winch, WinchSpec place)
        {
            Transform mount = winch.transform.parent;
            if (mount.name != Mount)
            {
                mount = new GameObject(Mount).transform;
                mount.SetParent(winch.transform.parent, false);
                Stand(ship, mount, place);
                winch.transform.SetParent(mount, true); // as large as it was
            }
            Stand(ship, mount, place);
            winch.transform.localPosition = Vector3.zero;
            winch.transform.localRotation = Rig.WinchTilt;
            LastAngle(winch) = winch.transform.localEulerAngles.z; // or the rope would run by as much as it was turned here
            if (!winch.rope)
                return;
            // As the game does when it joins a rope. But not by its own method, which also takes the sail's swing at that
            // moment for amidships.
            winch.rope.transform.position = winch.transform.position + winch.transform.right * 0.06f;
            winch.rope.transform.SetParent(mount, true);
        }

        private static void Stand(BoatRefs ship, Transform mount, WinchSpec place) => mount.SetPositionAndRotation(
            ship.transform.TransformPoint(place.Position), ship.transform.rotation * Quaternion.Euler(place.Angles));

        // ---- Saving ----

        public static void ReadSave(SaveContainer save)
        {
            Saved.Clear();
            if (save.modData == null)
                return;
            foreach (KeyValuePair<string, string> entry in save.modData)
                if (entry.Key.StartsWith(Key, StringComparison.Ordinal) && int.TryParse(entry.Key.Substring(Key.Length), out int ship))
                    Saved[ship] = entry.Value;
        }

        public static void WriteSave()
        {
            foreach (string old in GameState.modData.Keys.Where(k => k.StartsWith(Key, StringComparison.Ordinal)).ToList())
                GameState.modData.Remove(old);
            foreach (KeyValuePair<int, string> entry in Saved)
                GameState.modData[Key + entry.Key] = entry.Value;
            foreach (MovedWinches ship in Resources.FindObjectsOfTypeAll<MovedWinches>().Where(s => s.moves != null))
                GameState.modData[Key + ship.GetComponent<SaveableObject>().sceneIndex] = ship.moves.ToJson();
        }

        /// <summary>After the game has loaded a ship. The ships after her must still load, whatever is wrong with this one.</summary>
        public static void Apply(BoatRefs ship)
        {
            int index = ship.GetComponent<SaveableObject>().sceneIndex;
            if (!Saved.TryGetValue(index, out string json))
                return;
            SaveableObject real = MastRef.Registered(index);
            if (real && real.gameObject != ship.gameObject)
                return; // a copy that a mod keeps; it is for the ship herself
            try
            {
                WinchMoves moves = WinchMoves.FromJson(json);
                var moved = ship.GetComponent<MovedWinches>();
                if (!moved)
                    moved = ship.gameObject.AddComponent<MovedWinches>();
                moved.moves = moves; // also those that aren't there now, as their mod may come back
                Saved.Remove(index);
                int put = 0;
                foreach (WinchSpec place in moves.Moved)
                {
                    GPButtonRopeWinch winch = Find(place);
                    if (!winch || !winch.transform.IsChildOf(ship.transform))
                        continue;
                    MoveStock(ship, winch, place);
                    put++;
                }
                int pulleys = 0;
                foreach (PulleyMove move in moves.Pulleys)
                {
                    Mast mast = move.Mast?.Find();
                    if (!mast || move.To == null || !mast.transform.IsChildOf(ship.transform) || mast.midRopeAtt == null
                        || move.Index < 0 || move.Index >= mast.midRopeAtt.Length || !mast.midRopeAtt[move.Index])
                        continue;
                    MoveStock(ship, mast, mast.midRopeAtt[move.Index], move.To);
                    pulleys++;
                }
                if (moves.Pulleys.Count > 0)
                    RigReport.Note($"{ship.name}: {pulleys} of {moves.Pulleys.Count} moved pulleys put back");
                RigReport.Note($"{ship.name}: {put} of {moves.Moved.Count} moved winches put back");
            }
            catch (Exception e)
            {
                Debug.LogError($"[Ship Builder] {ship.name}: can't put her moved winches back: {e}");
                RigReport.Note(ship.name + ": moved winches failed: " + e.Message);
            }
        }
    }
}
