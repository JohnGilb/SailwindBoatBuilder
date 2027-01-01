using System;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// With a hammer in hand, a right click on a winch takes it up and one on the ship puts it down there, flat against
    /// whatever is there. A green shape shows where; it is red where there is no room. A key moves a sheet's winch opposite
    /// the one on the other side.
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
                "With a hammer in hand, right click a winch of your ship, then where it should go. Not in a shipyard, where the editor does it.");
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
            if (!me.carried || InTheWay(pointed))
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

        private static string WhyNot(BoatRefs ship, GPButtonRopeWinch winch, out WinchSpec spec)
        {
            spec = null;
            if (!ship || !Rig.CanHave(ship))
                return "This winch can't be moved.";
            if (!ship.GetComponent<PurchasableBoat>() || !ship.GetComponent<PurchasableBoat>().isPurchased())
                return "She isn't your ship.";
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
            ghost.Clear();
            shape = null;
        }

        private void Place(GPButtonRopeWinch winch, WinchSpec place, ShipItemHammer with)
        {
            var on = winch.GetComponentInParent<BoatRefs>();
            LetGo();
            try
            {
                MovedWinches.Put(on, winch, place);
                RigReport.Note($"{on.name}: {winch.name} moved with the hammer to {place.Position}");
            }
            catch (Exception e)
            {
                Debug.LogError("[Ship Builder] can't move the winch: " + e);
                RigReport.Note("FAILED to move a winch: " + e.Message);
                NotificationUi.instance.ShowNotification("The winch couldn't be moved.");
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
                return;
            }
            if (me.carried && me.hammer != hammer)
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
            if (!pointer.lookUI || !Settings.controlsTextEnabled || used)
                return;
            if (winch && !me.movable)
                return;
            if (winch)
                Hints.OnWinch(pointer.lookUI, winch == me.carried ? "leave it here" : "move", opposite == null ? null : $"[{(me.mirrorKey.Value == KeyCode.Period ? "." : me.mirrorKey.Value.ToString())}] move to mirror");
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

        private void OnDestroy() => LetGo();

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
