using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// What Shipyard Expansion lets a Captain change on a sail beyond its size: its slant, turning a jib upside down, and
    /// its cloth. It keeps these by mast slot and only reads them as a ship loads, so we carry them with the sail.
    /// </summary>
    public class SailLook
    {
        public float Angle;
        public bool Flipped;
        public string Texture;

        /// <summary>Null without Shipyard Expansion.</summary>
        internal static SailLook Of(Sail sail)
        {
            Component scaler = Find(sail, "SailScaler"), cloth = Find(sail, "SailTextureChanger");
            if (!scaler || !cloth)
                return null;
            return new SailLook
            {
                Angle = (float)AccessTools.Property(scaler.GetType(), "Angle").GetValue(scaler, null),
                Flipped = (bool)AccessTools.Property(scaler.GetType(), "Flipped").GetValue(scaler, null),
                Texture = (string)AccessTools.Field(cloth.GetType(), "textureIndex").GetValue(cloth)
            };
        }

        internal void Apply(Sail sail)
        {
            Component scaler = Find(sail, "SailScaler"), cloth = Find(sail, "SailTextureChanger");
            if (!scaler || !cloth)
                return;
            SailLook now = Of(sail);
            if (!Mathf.Approximately(now.Angle, Angle))
                Call(scaler, "SetAngle", Angle);
            if (Flipped && !now.Flipped)
                Call(scaler, "FlipJib", true);
            if (!string.IsNullOrEmpty(Texture) && Texture != now.Texture)
                Call(cloth, "SetTexture", Texture);
        }

        private static Component Find(Sail sail, string type) =>
            sail.GetComponents<MonoBehaviour>().FirstOrDefault(c => c && c.GetType().Name == type);

        private static void Call(Component on, string name, object value)
        {
            MethodInfo method = AccessTools.Method(on.GetType(), name, new[] { value.GetType() });
            try
            {
                method?.Invoke(on, new[] { value });
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Ship Builder] Shipyard Expansion's {name} failed on {on.name}: {e.GetBaseException().Message}");
            }
        }
    }
}
