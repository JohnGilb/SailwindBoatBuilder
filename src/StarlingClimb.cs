using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// The Starling has a climb of her own: one is held on her ratlines, and led onto her tops. Her mod finds them through lists and
    /// fields that a copied mast doesn't get, so this fills them in for the copy. It only works where her own mast stood, as the
    /// mod measured her ratlines there. All of it is private to her mod: if that has changed, nothing is touched, and the copy has
    /// the game's own climb.
    /// </summary>
    internal static class StarlingClimb
    {
        private const string Mod = "DispatchCutter.";
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private static bool warned;

        /// <param name="copies">Each part of the stock mast, and of what one walks into of it, with its copy.</param>
        internal static void Link(Dictionary<Transform, Transform> copies)
        {
            try
            {
                List<MonoBehaviour> scripts = copies.Where(c => c.Key && c.Value).SelectMany(c => c.Key.GetComponents<MonoBehaviour>())
                    .Where(s => s && s.GetType().FullName.StartsWith(Mod)).ToList();
                MonoBehaviour button = scripts.FirstOrDefault(s => s.GetType().FullName == Mod + "ShroudButton");
                if (!button)
                    return;

                // All of it is looked up before anything is changed.
                Assembly mod = button.GetType().Assembly;
                var buttons = (IList)Field(mod.GetType(Mod + "ClimbRail", true), "buttons").GetValue(null);
                var strips = (IList)Field(mod.GetType(Mod + "ClimbKeep", true), "strips").GetValue(null);
                FieldInfo face = Field(mod.GetType(Mod + "ClimbKeep+Strip", true), "c");
                FieldInfo pieces = Field(mod.GetType(Mod + "TopClimb", true), "pieces"), under = Field(pieces.DeclaringType, "under");
                FieldInfo own = Field(button.GetType(), "own"), kind = Field(mod.GetType(Mod + "NoSailCheck", true), "kind");
                var ratlines = (GameObject)Field(mod.GetType(Mod + "StarlingParts", true), "ratlines").GetValue(null);

                // Those of a rig that is gone.
                DropDead(buttons, b => b);
                DropDead(strips, face.GetValue);

                foreach (MonoBehaviour script in scripts)
                {
                    Component copy = copies[script.transform].GetComponent(script.GetType());
                    if (!copy)
                        continue;
                    if (script.GetType() == own.DeclaringType)
                    {
                        foreach (FieldInfo field in own.DeclaringType.GetFields(Any).Where(f => !f.IsStatic))
                            field.SetValue(copy, field.GetValue(script));
                        own.SetValue(copy, copy.GetComponent<Collider>());
                        buttons.Add(copy);
                    }
                    else if (script.GetType() == kind.DeclaringType) // which sails pass through it
                        kind.SetValue(copy, kind.GetValue(script));
                    else if (script.GetType() == pieces.DeclaringType) // a top's ratlines are only there above those of the mast
                    {
                        var lower = (GameObject)under.GetValue(script);
                        under.SetValue(copy, Copy(lower ? lower : ratlines, copies));
                        var ours = (List<GameObject>)pieces.GetValue(copy);
                        ours.Clear();
                        ours.AddRange(((List<GameObject>)pieces.GetValue(script)).Select(p => Copy(p, copies)).Where(p => p));
                    }
                }

                // Her mod takes the first one of a name that is there, and the stock mast's are hidden.
                MethodInfo clone = AccessTools.Method(typeof(object), "MemberwiseClone");
                foreach (object strip in strips.Cast<object>().ToList())
                    if (face.GetValue(strip) is Collider stock && stock && copies.TryGetValue(stock.transform, out Transform twin) && twin)
                    {
                        object made = clone.Invoke(strip, null);
                        face.SetValue(made, twin.GetComponent<Collider>());
                        strips.Add(made);
                    }
            }
            catch (Exception e)
            {
                if (!warned)
                    Debug.LogWarning("[Ship Builder] The Starling's own way of climbing doesn't work on this rig, the game's does: " + e.GetBaseException().Message);
                warned = true;
            }
        }

        private static GameObject Copy(GameObject part, Dictionary<Transform, Transform> copies) =>
            part && copies.TryGetValue(part.transform, out Transform copy) && copy ? copy.gameObject : null;

        private static void DropDead(IList list, Func<object, object> part)
        {
            for (int i = list.Count - 1; i >= 0; i--)
                if (!(part(list[i]) as UnityEngine.Object))
                    list.RemoveAt(i);
        }

        private static FieldInfo Field(Type type, string name) => type.GetField(name, Any) ?? throw new MissingFieldException(type.FullName, name);
    }
}
