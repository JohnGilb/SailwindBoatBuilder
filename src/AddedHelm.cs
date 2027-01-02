using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// A helm we put on a ship: a copy of one of her own or of another ship's, wheel and stand, at any place, angle and size. It turns the same rudder.
    /// </summary>
    internal class HelmBuilder
    {
        private readonly BoatRefs ship;
        private readonly Transform seen;
        /// <summary>Its shape in the copy that people walk on.</summary>
        public readonly Transform Solid;

        public IEnumerable<Renderer> Looks() => seen.GetComponentsInChildren<Renderer>().Where(r => r.enabled);

        private HelmBuilder(BoatRefs ship, string name)
        {
            this.ship = ship;
            seen = Holder(name, ship.boatModel); // behind her own wheels, as some mods take the first one they find
            Solid = Holder(name, Rig.WalkedCopy(ship));
        }

        /// <summary>Switched off, so that nothing in it wakes up before it is complete.</summary>
        private static Transform Holder(string name, Transform parent)
        {
            var made = new GameObject(name) { layer = parent.gameObject.layer };
            made.SetActive(false);
            made.transform.SetParent(parent, false);
            return made.transform;
        }

        /// <returns>Null if the helm that this one is made from is gone, or she has no rudder.</returns>
        public static HelmBuilder Build(BoatRefs ship, HelmSpec spec)
        {
            DeckFitting model = DeckFitting.ModelOf(ship, spec);
            GPButtonSteeringWheel wheel = model?.WheelNamed(spec.Wheel);
            HingeJoint rudder = spec.From == 0 ? (wheel ? wheel.attachedRudder : null) : AddedHelm.RudderOn(ship);
            if (!wheel || !rudder)
                return null;
            var helm = new HelmBuilder(ship, spec.Name);
            var shapes = new HashSet<string>(wheel.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh).Select(m => m.sharedMesh.name));
            foreach (MeshFilter part in model.StandShapes())
            {
                if (spec.From != 0 && helm.CutOff(model, part, spec.Home))
                    continue;
                Transform made = helm.Part(model, part.transform, spec.Home);
                made.gameObject.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                made.gameObject.AddComponent<MeshRenderer>().sharedMaterials = part.GetComponent<MeshRenderer>().sharedMaterials;
                shapes.Add(part.sharedMesh.name);
            }
            helm.AddWheel(model, wheel, rudder, spec);
            foreach (MeshCollider part in model.SolidShapes().Where(c => shapes.Contains(c.sharedMesh.name)))
            {
                model.HomeOfTwin(part.transform, out Vector3 at, out Quaternion facing);
                var col = Child(part.name, helm.Solid, at - spec.Home, facing, part.transform.lossyScale, part.gameObject.layer).gameObject.AddComponent<MeshCollider>();
                col.convex = part.convex;
                col.sharedMaterial = part.sharedMaterial;
                col.sharedMesh = part.sharedMesh;
            }
            if (helm.Solid.childCount == 0) // on some mods' ships one walks through it, or its shape there can't be told
                foreach (MeshFilter part in model.StandShapes())
                {
                    model.HomeOfPart(part.transform, out Vector3 at, out Quaternion facing);
                    var col = Child(part.name, helm.Solid, at - spec.Home, facing, part.transform.lossyScale, helm.Solid.gameObject.layer).gameObject.AddComponent<BoxCollider>();
                    col.center = part.sharedMesh.bounds.center;
                    col.size = part.sharedMesh.bounds.size;
                }
            helm.Stand(spec);
            helm.seen.gameObject.SetActive(true);
            helm.Solid.gameObject.SetActive(true);
            return helm;
        }

        /// <summary>Makes only what is above the deck of a part that goes on below it.</summary>
        /// <returns>False if it doesn't, or can't be cut.</returns>
        private bool CutOff(DeckFitting model, MeshFilter part, Vector3 home)
        {
            const float little = 0.3f, all = 100f;
            model.HomeOfPart(part.transform, out Vector3 at, out Quaternion facing);
            Quaternion upIsZ = Quaternion.FromToRotation(Vector3.up, Vector3.forward); // it is cut along z
            Matrix4x4 to = Matrix4x4.Rotate(upIsZ) * Matrix4x4.TRS(at - home, facing, part.transform.lossyScale);
            if (!part.sharedMesh.isReadable || part.sharedMesh.vertices.Min(v => to.MultiplyPoint3x4(v).z) > -little)
                return false;
            Mesh above = MeshParts.Between(part.sharedMesh, to, 0f, all, 0f, all);
            if (!above)
                return true; // all of it was below
            Transform made = Child(part.name, seen, Vector3.zero, Quaternion.Inverse(upIsZ), Vector3.one, part.gameObject.layer);
            made.gameObject.AddComponent<MeshFilter>().sharedMesh = above;
            made.gameObject.AddComponent<MeshRenderer>().sharedMaterials = part.GetComponent<MeshRenderer>().sharedMaterials;
            Child(part.name, Solid, Vector3.zero, Quaternion.Inverse(upIsZ), Vector3.one, Solid.gameObject.layer).gameObject.AddComponent<MeshCollider>().sharedMesh = above;
            return true;
        }

        private Transform Part(DeckFitting model, Transform part, Vector3 home)
        {
            model.HomeOfPart(part, out Vector3 at, out Quaternion facing);
            return Child(part.name, seen, at - home, facing, part.lossyScale, part.gameObject.layer);
        }

        private static Transform Child(string name, Transform holder, Vector3 at, Quaternion facing, Vector3 scale, int layer)
        {
            Transform made = new GameObject(name) { layer = layer }.transform;
            made.SetParent(holder, false);
            made.localPosition = at;
            made.localRotation = facing;
            made.localScale = scale;
            return made;
        }

        private void AddWheel(DeckFitting model, GPButtonSteeringWheel wheel, HingeJoint rudder, HelmSpec spec)
        {
            // A wheel sets its own local angles, so what it is in carries the way it faces.
            model.HomeOfPart(wheel.transform, out Vector3 at, out _);
            model.HomeOfPart(wheel.transform.parent, out _, out Quaternion facing);
            Transform axle = Child("axle", seen, at - spec.Home, facing, Vector3.one, wheel.gameObject.layer);
            GPButtonSteeringWheel made = Object.Instantiate(wheel, axle);
            made.name = "added " + wheel.name;
            made.transform.localPosition = Vector3.zero;
            made.transform.localRotation = Quaternion.identity;
            made.transform.localScale = wheel.transform.lossyScale;
            // The copy makes its own of all that a wheel adds to itself when it wakes up.
            foreach (Component extra in made.GetComponentsInChildren<Component>(true).Where(c => c is TouchRotateHandle || c is GoPointerMovement || c is AddedHelm || c is BoatPartOption
                || spec.From != 0 && IsOfAMod(c) // it would go on about the other ship
                || c.name == Outlines.MarkName || c.GetType().Name == "Outline").ToList())
                if (extra)
                    Object.DestroyImmediate(extra is TouchRotateHandle || extra.name == Outlines.MarkName ? (Object)extra.gameObject : extra);
            made.attachedRudder = rudder;
            made.enabled = true;
            made.gameObject.SetActive(true);
            made.gameObject.AddComponent<AddedHelm>().Ship = ship;
        }

        private static bool IsOfAMod(Component c) => c.GetType().Assembly != typeof(GPButtonSteeringWheel).Assembly && !c.GetType().Assembly.GetName().Name.StartsWith("UnityEngine");

        public void Stand(HelmSpec spec)
        {
            Quaternion facing = ship.transform.rotation * Quaternion.Euler(spec.Lean) * Quaternion.Euler(0f, spec.Turn, 0f);
            Vector3 at = ship.transform.TransformPoint(spec.At);
            seen.SetPositionAndRotation(at, facing);
            seen.localScale = Vector3.one * spec.Scale;
            Mast mast = Rig.Reference(ship);
            Solid.SetPositionAndRotation(mast.walkColMast.TransformPoint(mast.transform.InverseTransformPoint(at)),
                mast.walkColMast.rotation * Quaternion.Inverse(mast.transform.rotation) * facing);
            Solid.localScale = Vector3.one * spec.Scale;
        }

        public void Remove()
        {
            foreach (Transform part in new[] { seen, Solid }.Where(p => p))
            {
                part.gameObject.SetActive(false); // it is only gone at the end of the frame
                Object.Destroy(part.gameObject);
            }
        }
    }

    /// <summary>
    /// Keeps the wheels of a ship from working against each other. A locked wheel holds the rudder at its own angle in every
    /// frame, and one that is free follows the rudder. So while one is in someone's hands, the others are free. If a mod
    /// locks her own wheel, as Virtual Crew's pilot does to steer, ours is free.
    /// </summary>
    [DefaultExecutionOrder(-1000)] // before the wheels, and after whatever locks one in its Update
    internal class AddedHelm : MonoBehaviour
    {
        internal BoatRefs Ship;
        private GPButtonSteeringWheel own;
        private GPButtonSteeringWheel[] all = new GPButtonSteeringWheel[0];
        private float nextLook;

        private static readonly AccessTools.FieldRef<GPButtonSteeringWheel, bool> Locked = AccessTools.FieldRefAccess<GPButtonSteeringWheel, bool>("locked");
        private static readonly AccessTools.FieldRef<GPButtonSteeringWheel, Rudder> RudderOf = AccessTools.FieldRefAccess<GPButtonSteeringWheel, Rudder>("rudder");
        private static readonly AccessTools.FieldRef<GPButtonSteeringWheel, float> Limit = AccessTools.FieldRefAccess<GPButtonSteeringWheel, float>("rotationAngleLimit");

        private void Awake() => own = GetComponent<GPButtonSteeringWheel>();

        private void LateUpdate()
        {
            if (!Ship)
                return;
            if (Time.unscaledTime > nextLook) // the yard may fit another wheel or rudder
            {
                nextLook = Time.unscaledTime + 1f;
                all = Ship.GetComponentsInChildren<GPButtonSteeringWheel>();
                FollowRudder();
            }
            GPButtonSteeringWheel held = null;
            bool lockedElsewhere = false;
            foreach (GPButtonSteeringWheel wheel in all)
            {
                if (!wheel || !wheel.isActiveAndEnabled || wheel.attachedRudder != own.attachedRudder)
                    continue;
                if (wheel.IsCliked() || wheel.IsStickyClicked())
                    held = wheel;
                lockedElsewhere |= Locked(wheel) && !wheel.GetComponent<AddedHelm>();
            }
            if (!held)
            {
                if (lockedElsewhere)
                    Locked(own) = false;
                return;
            }
            foreach (GPButtonSteeringWheel wheel in all)
                if (wheel && wheel != held && wheel.attachedRudder == held.attachedRudder)
                    Locked(wheel) = false;
        }

        /// <summary>The rudder that her own helm turns, or else one that is on her, or that could be.</summary>
        internal static HingeJoint RudderOn(BoatRefs ship)
        {
            HingeJoint steered = ship.GetComponentsInChildren<GPButtonSteeringWheel>().Where(w => !w.GetComponent<AddedHelm>()).Select(w => w.attachedRudder)
                .FirstOrDefault(r => r && r.gameObject.activeInHierarchy && r.GetComponent<Rudder>());
            if (steered)
                return steered;
            Rudder rudder = ship.GetComponentsInChildren<Rudder>().FirstOrDefault() ?? ship.GetComponentsInChildren<Rudder>(true).FirstOrDefault();
            return rudder ? rudder.GetComponent<HingeJoint>() : null;
        }

        /// <summary>On some ships the rudder is a part one orders, and the one it was made for may be off her.</summary>
        private void FollowRudder()
        {
            if (own.attachedRudder && own.attachedRudder.gameObject.activeInHierarchy)
                return;
            HingeJoint hinge = RudderOn(Ship);
            if (!hinge)
                return;
            own.attachedRudder = hinge;
            RudderOf(own) = hinge.GetComponent<Rudder>();
            Limit(own) = hinge.limits.max * own.gearRatio;
        }
    }
}
