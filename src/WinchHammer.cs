using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// With a hammer in hand, a right click on a winch takes it up and one on the ship puts it down there, flat against
    /// whatever is there. A green shape shows where; it is red where there is no room. A key moves a sheet's winch opposite
    /// the one on the other side. The pulleys that sheets go through are moved in the same way.
    /// </summary>
    public class WinchHammer : MonoBehaviour
    {
        /// <summary>From the eye. The game's own is 1.8 m to what one takes hold of.</summary>
        private const float Reach = 2f;

        private static WinchHammer instance;
        private ConfigEntry<bool> allowed;
        private ConfigEntry<KeyCode> mirrorKey;

        private GPButtonRopeWinch carried;
        private ShipItemHammer hammer;
        private BoatRefs ship;
        private WinchSpots.Mounts mounts;
        private WinchSpec was, spot;
        private PulleyOnShip pulley, near; // the one taken up, and the one looked at
        private PointSpec turning; // where it would go
        private bool blocked;
        private readonly Ghost ghost = new Ghost();
        private GameObject shape;
        private int seen; // the frame in which the game last asked what the player points at

        private ShipItemHammer swung;
        private float swinging, rest;

        public static void Install(GameObject on, ConfigFile config)
        {
            instance = on.AddComponent<WinchHammer>();
            instance.allowed = config.Bind("Hammer", "Move winches", true,
                "With a hammer in hand, right click a winch of your ship or the pulley of a sheet, then where it should go. Not in a shipyard, where the editor does it.");
            instance.mirrorKey = config.Bind("Hammer", "Move to mirror", KeyCode.Period,
                "With a hammer in hand and looking at the winch of a sheet that comes in pairs: moves it right opposite the one on the other side.");
        }

        // ---- What the player does ----

        private static bool Busy => !GameState.playing || GameState.currentlyLoading || GameState.currentShipyard || GameState.sleeping || GameState.inBed
            || GameState.recovering || GameState.inCursorMenu || BoatCamera.on || Time.timeScale == 0f;

        /// <summary>A right click. True if it was for us.</summary>
        internal static bool Use(ShipItemHammer hammer, GoPointerButton pointed)
        {
            WinchHammer me = instance;
            if (!me || !me.allowed.Value || !hammer.sold || Busy)
                return false;
            if (pointed is GPButtonRopeWinch winch)
            {
                if (winch == me.carried)
                    me.LetGo();
                else if (!winch.IsStickyClicked() && !winch.IsCliked())
                    me.Take(winch, hammer);
                return true;
            }
            if (me.near != null)
            {
                if (me.near.Is(me.pulley))
                    me.LetGo();
                else
                    me.Take(me.near, hammer);
                return true;
            }
            if (InTheWay(pointed))
                return false;
            if (me.pulley != null)
            {
                if (me.turning != null && !me.blocked)
                    me.Place(me.pulley, me.turning, hammer);
                return true;
            }
            if (!me.carried)
                return false;
            if (me.spot != null && !me.blocked)
                me.Place(me.carried, me.spot, hammer);
            return true;
        }

        private void Take(GPButtonRopeWinch winch, ShipItemHammer with)
        {
            LetGo();
            var on = winch.GetComponentInParent<BoatRefs>();
            string why = WhyNot(on, winch, out WinchSpec spec);
            if (why != null)
            {
                NotificationUi.instance.ShowNotification(why);
                return;
            }
            carried = winch;
            hammer = with;
            ship = on;
            was = spec;
            mounts = new WinchSpots.Mounts(on);
            UISoundPlayer.instance.PlayUISound(UISounds.winchUnclick, 1f, 0.7f);
        }

        private void Take(PulleyOnShip point, ShipItemHammer with)
        {
            LetGo();
            var on = point.Mast.GetComponentInParent<BoatRefs>();
            string why = WhyNot(on, "This pulley can't be moved.");
            if (why != null)
            {
                NotificationUi.instance.ShowNotification(why);
                return;
            }
            pulley = point;
            hammer = with;
            ship = on;
            mounts = new WinchSpots.Mounts(on);
            UISoundPlayer.instance.PlayUISound(UISounds.winchUnclick, 1f, 0.7f);
        }

        private static string WhyNot(BoatRefs ship, string never) => !ship || !Rig.CanHave(ship) ? never
            : !ship.GetComponent<PurchasableBoat>() || !ship.GetComponent<PurchasableBoat>().isPurchased() ? "She isn't your ship." : null;

        private static string WhyNot(BoatRefs ship, GPButtonRopeWinch winch, out WinchSpec spec)
        {
            spec = null;
            string why = WhyNot(ship, "This winch can't be moved.");
            if (why != null)
                return why;
            spec = MovedWinches.SpecOf(ship, winch);
            return spec == null ? "Only the winches of sails can be moved." : null;
        }

        private void LetGo()
        {
            carried = null;
            hammer = null;
            ship = null;
            mounts = null;
            was = spot = null;
            pulley = null;
            turning = null;
            ghost.Clear();
            shape = null;
        }

        private void Place(GPButtonRopeWinch winch, WinchSpec place, ShipItemHammer with)
        {
            var on = winch.GetComponentInParent<BoatRefs>();
            Place("winch", $"{on.name}: {winch.name} moved with the hammer to {place.Position}", () => MovedWinches.Put(on, winch, place), with);
        }

        private void Place(PulleyOnShip point, PointSpec place, ShipItemHammer with)
        {
            var on = point.Mast.GetComponentInParent<BoatRefs>();
            Place("pulley", $"{on.name}: pulley {point.Index} of {point.Mast.name} moved with the hammer to {place.At}", () => MovedWinches.Put(on, point, place), with);
            pulleys = null;
        }

        private void Place(string what, string note, Action put, ShipItemHammer with)
        {
            LetGo();
            try
            {
                put();
                RigReport.Note(note);
            }
            catch (Exception e)
            {
                Debug.LogError($"[Ship Builder] can't move the {what}: {e}");
                RigReport.Note($"FAILED to move a {what}: {e.Message}");
                NotificationUi.instance.ShowNotification($"The {what} couldn't be moved.");
                return;
            }
            if (swung)
                swung.heldRotationOffset = rest;
            swung = with;
            rest = with.heldRotationOffset;
            swinging = 0f;
        }

        // ---- The other side ----

        private GPButtonRopeWinch asked;
        private float askAgain;
        private WinchSpec mirror;
        private bool movable;

        /// <summary>Where the winch would be opposite the other sheet's, or null if there is none or it is there. Looked up twice a second.</summary>
        private WinchSpec MirrorOf(GPButtonRopeWinch winch)
        {
            if (winch == asked && Time.unscaledTime < askAgain)
                return mirror;
            asked = winch;
            askAgain = Time.unscaledTime + 0.5f;
            mirror = null;
            var on = winch.GetComponentInParent<BoatRefs>();
            movable = WhyNot(on, winch, out WinchSpec spec) == null;
            if (!movable)
                return null;
            GPButtonRopeWinch other = MovedWinches.Counterpart(on, winch);
            WinchSpec opposite = other ? MovedWinches.SpecOf(on, other) : null;
            return mirror = opposite == null || WinchSpots.AreMirrored(spec, opposite) ? null : WinchSpots.Opposite(spec, opposite);
        }

        private void MoveToMirror(GPButtonRopeWinch winch, WinchSpec place, ShipItemHammer with)
        {
            var on = winch.GetComponentInParent<BoatRefs>();
            GPButtonRopeWinch other = MovedWinches.Counterpart(on, winch);
            var places = new WinchSpots.Mounts(on);
            // Her builders hung some winches on things without a collider. Then the other side has none either.
            string why = !places.Hold(place.Position) && places.Hold(MovedWinches.SpecOf(on, other).Position) ? "There is nothing to mount it on over there."
                : IsTaken(on, winch, place) ? "There is another winch over there." : null;
            if (why != null)
            {
                NotificationUi.instance.ShowNotification(why);
                return;
            }
            askAgain = 0f;
            Place(winch, place, with);
        }

        // ---- Pulleys ----

        /// <summary>How far off the middle of a pulley one may look. They can't be pointed at as winches can, so we work it out.</summary>
        private const float PulleySize = 0.13f;

        private List<PulleyOnShip> pulleys;
        private BoatRefs pulleysOf;
        private float listAgain;
        private readonly Ghost mark = new Ghost();

        /// <summary>The pulley on the player's ship that they look at, or null.</summary>
        /// <param name="pointed">What the game says they point at. It may lie behind the pulley, as a hatch does that it stands on.</param>
        private PulleyOnShip PulleyAt(Transform eye, GoPointerButton pointed)
        {
            BoatRefs on = GameState.currentBoat ? GameState.currentBoat.GetComponentInParent<BoatRefs>() : null;
            if (!on)
                return null;
            if (pulleys == null || on != pulleysOf || Time.unscaledTime > listAgain)
            {
                pulleys = MovedWinches.PulleysOf(on);
                pulleysOf = on;
                listAgain = Time.unscaledTime + 0.5f;
            }
            PulleyOnShip best = null;
            float nearest = PulleySize;
            foreach (PulleyOnShip each in pulleys.Where(p => p.Point))
            {
                Vector3 to = each.Point.position - eye.position;
                float ahead = Vector3.Dot(to, eye.forward), beside = (to - eye.forward * ahead).magnitude;
                if (ahead <= 0f || ahead > Reach || beside >= nearest)
                    continue;
                best = each;
                nearest = beside;
            }
            if (best == null || !InTheWay(pointed))
                return best;
            float before = Vector3.Dot(best.Point.position - eye.position, eye.forward) - PulleySize;
            return pointed.GetComponentsInChildren<Collider>().Any(c => c.Raycast(new Ray(eye.position, eye.forward), out _, before)) ? null : best;
        }

        /// <summary>A pulley has no outline to flash, so a green one lies over it.</summary>
        private void Mark(PulleyOnShip point)
        {
            if (point == null || !point.Point)
            {
                mark.Clear();
                return;
            }
            var on = point.Mast.GetComponentInParent<BoatRefs>();
            mark.Show(point.Point, () => Pulley.Shape(on.transform));
            if (!mark.Shape)
                return;
            PointSpec at = MovedWinches.SpecOf(on, point);
            Pulley.Stand(mark.Shape.transform, on.transform, at.Placed ? at : new PointSpec(at.At) { Angles = LayoutEdits.Facing(Vector3.up) });
            mark.Shape.transform.localScale = Vector3.one * 1.1f;
            mark.Shape.SetActive(true);
        }

        // ---- Every frame ----

        /// <summary>After the game has worked out what the player points at and holds, dealt with clicks and written its hints.</summary>
        internal static void Look(GoPointer pointer, PickupableItem held, GoPointerButton pointed)
        {
            WinchHammer me = instance;
            if (!me || !(held is ShipItemHammer hammer))
                return;
            me.seen = Time.frameCount;
            if (!me.allowed.Value || !hammer.sold || Busy)
            {
                me.LetGo();
                me.near = null;
                me.Mark(null);
                return;
            }
            if (me.hammer && me.hammer != hammer || me.pulley != null && !me.pulley.Point)
                me.LetGo();
            var winch = pointed as GPButtonRopeWinch;
            bool used = winch && (winch.IsStickyClicked() || winch.IsCliked());
            WinchSpec opposite = winch && !used ? me.MirrorOf(winch) : null;
            if (opposite != null && Input.GetKeyDown(me.mirrorKey.Value))
            {
                me.MoveToMirror(winch, opposite, hammer);
                opposite = me.MirrorOf(winch);
            }
            if (me.carried)
            {
                me.carried.FlashOutline(0.1f);
                me.Aim(InTheWay(pointed) ? null : pointer.transform);
            }
            // While a winch is being put somewhere, pulleys are only things on the deck.
            me.near = me.carried || winch ? null : me.PulleyAt(pointer.transform, pointed);
            if (me.pulley != null && !me.pulley.Is(me.near))
                me.near = null;
            me.Mark(me.pulley ?? me.near);
            if (me.pulley != null)
                me.AimPulley(me.near != null || winch || InTheWay(pointed) ? null : pointer.transform);
            if (!pointer.lookUI || !Settings.controlsTextEnabled || used)
                return;
            if (winch && !me.movable)
                return;
            if (winch)
                Hints.OnWinch(pointer.lookUI, winch == me.carried ? "leave it here" : "move", opposite == null ? null : $"[{(me.mirrorKey.Value == KeyCode.Period ? "." : me.mirrorKey.Value.ToString())}] move to mirror");
            else if (me.near != null)
                Hints.OnSpot(pointer.lookUI, me.pulley != null ? "leave it here" : "move the pulley", null);
            else if (me.turning != null)
                Hints.OnSpot(pointer.lookUI, me.blocked ? null : "put the pulley here", "no room here");
            else if (me.spot != null)
                Hints.OnSpot(pointer.lookUI, me.blocked ? null : "put the winch here", "no room here");
        }

        /// <summary>Things one could click lie before the ship. The boxes for pushing off are all round her and don't count.</summary>
        private static bool InTheWay(GoPointerButton pointed) => pointed && !(pointed is GPButtonBoatPushCol) && !(pointed is DockPushCol);

        private void Aim(Transform eye)
        {
            spot = null;
            if (eye && ship)
            {
                Vector3 from = ship.transform.InverseTransformPoint(eye.position), way = ship.transform.InverseTransformDirection(eye.forward);
                spot = mounts.Pick(from, way, was);
                if (spot != null && (spot.Position - from).magnitude > Reach)
                    spot = null;
            }
            if (spot == null)
            {
                if (shape)
                    shape.SetActive(false);
                return;
            }
            blocked = IsTaken(ship, carried, spot);
            ghost.Show(carried, () => shape = Ghost.Of(carried));
            if (!shape)
                return;
            shape.transform.SetPositionAndRotation(ship.transform.TransformPoint(spot.Position), ship.transform.rotation * Quaternion.Euler(spot.Angles));
            Ghost.Dye(shape, !blocked);
            shape.SetActive(true);
        }

        private void AimPulley(Transform eye)
        {
            turning = null;
            if (eye && ship)
            {
                Vector3 from = ship.transform.InverseTransformPoint(eye.position), way = ship.transform.InverseTransformDirection(eye.forward);
                turning = PulleySpots.At(mounts.Pick(from, way, PulleySpots.AsWinch(MovedWinches.SpecOf(ship, pulley))));
                if (turning != null && (turning.At - from).magnitude > Reach)
                    turning = null;
            }
            if (turning == null)
            {
                if (shape)
                    shape.SetActive(false);
                return;
            }
            blocked = IsTaken(ship, null, PulleySpots.AsWinch(turning));
            ghost.Show(pulley, () => shape = Pulley.Shape(ship.transform));
            if (!shape)
                return;
            Pulley.Stand(shape.transform, ship.transform, turning);
            Ghost.Dye(shape, !blocked);
            shape.SetActive(true);
        }

        private static bool IsTaken(BoatRefs ship, GPButtonRopeWinch moving, WinchSpec place)
        {
            Vector3 at = ship.transform.TransformPoint(place.Position);
            return ship.GetComponentsInChildren<GPButtonRopeWinch>().Any(w => w != moving && w.GetComponent<Collider>().enabled
                && (w.transform.position - at).magnitude < WinchPlacer.Room);
        }

        private void LateUpdate()
        {
            // The hammer was put away, or the player is asleep or in a menu.
            if (hammer && (!hammer.held || Time.frameCount - seen > 2) || carried is object && !carried)
                LetGo();
            if (Time.frameCount - seen > 2)
            {
                near = null;
                mark.Clear();
            }
            Swing();
        }

        /// <summary>Three blows.</summary>
        private void Swing()
        {
            const float blow = 0.28f, far = 60f;
            const int blows = 3;
            if (!swung)
                return;
            float before = swinging;
            swinging += Time.deltaTime;
            for (int i = 0; i < blows; i++)
                if (before < (i + 0.5f) * blow && swinging >= (i + 0.5f) * blow)
                    UISoundPlayer.instance.PlayUISound(i < blows - 1 ? UISounds.winchClick : UISounds.winchUnclick, 1f, i < blows - 1 ? 0.7f : 0.6f);
            bool over = swinging >= blow * blows || !swung.held;
            swung.heldRotationOffset = over ? rest : rest - far * Mathf.Abs(Mathf.Sin(swinging / blow * Mathf.PI));
            if (over)
                swung = null;
        }

        private void OnDestroy()
        {
            LetGo();
            mark.Clear();
        }

        /// <summary>The game's own hints at what is pointed at: the last two lines belong to the left and right button.</summary>
        private static class Hints
        {
            private static readonly AccessTools.FieldRef<LookUI, TextMesh> Text = AccessTools.FieldRefAccess<LookUI, TextMesh>("controlsText");
            private static readonly Action<LookUI> RightIcon = AccessTools.MethodDelegate<Action<LookUI>>(AccessTools.Method(typeof(LookUI), "ShowRicon"));

            public static void OnWinch(LookUI ui, string click, string key)
            {
                Text(ui).text = (key == null ? "" : key + "\n") + "use\n" + click;
                RightIcon(ui);
            }

            public static void OnSpot(LookUI ui, string click, string otherwise)
            {
                string left = Text(ui).text.Split('\n')[0]; // "push", or nothing
                Text(ui).text = left + "\n" + (click ?? otherwise);
                if (click != null)
                    RightIcon(ui);
            }
        }
    }

    [HarmonyPatch(typeof(ShipItemHammer), nameof(ShipItemHammer.OnAltActivate), new Type[0])]
    internal static class HammerOnWinch
    {
        private static readonly AccessTools.FieldRef<GoPointer, GoPointerButton> Pointed = AccessTools.FieldRefAccess<GoPointer, GoPointerButton>("pointedAtButton");

        private static bool Prefix(ShipItemHammer __instance)
        {
            HammerShop shop = BigHammerReturns.ShopOf(__instance);
            if (!shop)
                return !(__instance.held && WinchHammer.Use(__instance, Pointed(__instance.held)));
            shop.Sell(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(GoPointer), "LateUpdate")]
    internal static class HammerInHand
    {
        private static void Postfix(GoPointer __instance, PickupableItem ___heldItem, GoPointerButton ___pointedAtButton) =>
            WinchHammer.Look(__instance, ___heldItem, ___pointedAtButton);
    }
}
