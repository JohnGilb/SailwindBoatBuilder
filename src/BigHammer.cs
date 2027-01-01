using System;
using HarmonyLib;
using UnityEngine;

namespace ShipBuilder
{
    /// <summary>
    /// On a shipbuilder's hammer: half as large again as the game's. To the game and its saves it is a common hammer whose
    /// amount, which means nothing for a hammer, has a value of ours. So a save still loads without the mod, and she is a
    /// common hammer then.
    /// </summary>
    [DefaultExecutionOrder(1000)] // after ItemRigidbody, which sets every item back to size 1 each frame
    public class BigHammer : MonoBehaviour
    {
        internal const int Prefab = 159;
        private const float Mark = 7159f, Size = 1.5f;
        /// <summary>In the game's base money. A common hammer is 80.</summary>
        private const int Value = 200;

        private ShipItem item;
        private BoxCollider body;

        /// <summary>The yard that has it for sale; null once sold.</summary>
        internal HammerShop Shop;

        internal static bool IsMarked(ShipItem item) => item is ShipItemHammer && Mathf.Abs(item.amount - Mark) < 0.5f;

        /// <summary>Makes one of a common hammer.</summary>
        internal static BigHammer Make(ShipItem hammer)
        {
            var big = hammer.GetComponent<BigHammer>();
            if (big)
                return big;
            hammer.amount = Mark;
            hammer.name = "shipbuilder's hammer";
            hammer.description = "used for moving winches and locking furniture in place";
            hammer.value = Value;
            big = hammer.gameObject.AddComponent<BigHammer>();
            big.item = hammer;
            return big;
        }

        private void LateUpdate()
        {
            // In the inventory, a crate or a cargo carrier it has the size it is given there.
            if (transform.localScale == Vector3.one)
                transform.localScale = Vector3.one * Size;
            if (body || !item || !item.itemRigidbodyC)
                return;
            // What it lies on the deck with. The game copies it from the item some frames after it was made, without its size.
            body = item.itemRigidbodyC.GetComponent<BoxCollider>();
            if (!body)
                return;
            body.center *= Size;
            body.size *= Size;
        }
    }

    [HarmonyPatch(typeof(SaveablePrefab), nameof(SaveablePrefab.Load))]
    internal static class BigHammerLoaded
    {
        private static void Postfix(SaveablePrefab __instance)
        {
            if (__instance.prefabIndex != BigHammer.Prefab)
                return;
            var item = __instance.GetComponent<ShipItem>();
            if (BigHammer.IsMarked(item))
                BigHammer.Make(item);
        }
    }
}
