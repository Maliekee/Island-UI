using HarmonyLib;

namespace IslandUI
{
    // WHERE THE ITEM IN HAND CAME FROM, in the game's own terms.
    //
    // The game keeps it in InventoryManager.originSlotID, an index into itemSlot[]:
    // SlotToSlot into the hand records the source's slotID. Only the game's own panel
    // cells carry a true one. A container's cells (a chest's, a bag's, the capsule's)
    // and a worn item all say 0, which the game reads as "the Shared Bag's first cell".
    //
    // ItemDrop trusts it for an EMPLOYED person: it puts them back into
    // itemSlot[origin] and uses them from there (UseItem -> SummonNPC). A person
    // lifted out of the capsule went "back" into the Shared Bag's first cell, onto a
    // machine lying there: the swap put the machine in the hand with the origin -1
    // (the swap's transit slot), and UseItem(-1) started the machine's build from
    // slot -1, which threw after BuildStart had set nowBuild - every action ignored.
    //
    // So the hand is told the truth on every grab (From), and the drop is checked at
    // the game's door (KeepOrigin) for whatever still gets past.
    [HarmonyPatch]
    internal static class HeldOrigin
    {
        // The game's own mark for "out of a container, not out of your Shared Bag": its
        // container panel is itemSlot[50..], and ItemDrop's rule for an employed person
        // from there is to lay them down at your feet (DropNPC).
        internal const int OutOfAContainer = 50;

        private static readonly AccessTools.FieldRef<InventoryManager, ManagersScript> InvMn =
            AccessTools.FieldRefAccess<InventoryManager, ManagersScript>("mn");

        // The hand now holds what came out of `source`.
        internal static void From(InventoryManager inv, ItemSlot source)
        {
            if (inv == null || inv.hoverSlot == null || !inv.hoverSlot.gameObject.activeSelf
                || string.IsNullOrEmpty(inv.hoverSlot.itemKey))
            {
                return;
            }
            inv.originSlotID = IndexOf(inv, source);
            _source = source;
            _sourceKey = inv.hoverSlot.itemKey;
            _sourceOrigin = inv.originSlotID;
        }

        private static ItemSlot _source;
        private static string _sourceKey;
        private static int _sourceOrigin;

        // The cell the hand's item came out of, when one of our grabs or trades put
        // it in hand (From); null when the game's own panel did since, which writes
        // its own originSlotID, or the hand holds something else now.
        internal static ItemSlot SourceOf(InventoryManager inv)
        {
            return _source != null && inv != null && inv.hoverSlot != null && inv.hoverSlot.gameObject.activeSelf
                && inv.hoverSlot.itemKey == _sourceKey && inv.originSlotID == _sourceOrigin ? _source : null;
        }

        // The held item put into `slot`. When that trades it for what was there, the
        // hand's new item came out of `slot` - the game's swap says the transit slot.
        internal static void Place(InventoryManager inv, ItemSlot slot)
        {
            ItemSlot hand = inv.hoverSlot;
            string key = hand.itemKey;
            CommonStates who = hand.common;
            inv.SlotToSlot(hand, slot);
            if (hand.gameObject.activeSelf && !string.IsNullOrEmpty(hand.itemKey)
                && (hand.itemKey != key || !ReferenceEquals(hand.common, who)))
            {
                From(inv, slot);
            }
        }

        // The source's index in itemSlot[] when it IS one of the game's slots, else
        // OutOfAContainer.
        private static int IndexOf(InventoryManager inv, ItemSlot source)
        {
            ItemSlot[] slots = inv.itemSlot;
            if (source == null || slots == null)
            {
                return OutOfAContainer;
            }
            int id = source.slotID;
            if (id >= 0 && id < slots.Length && ReferenceEquals(slots[id], source))
            {
                return id;
            }
            for (int i = 0; i < slots.Length; i++)
            {
                if (ReferenceEquals(slots[i], source))
                {
                    return i;
                }
            }
            return OutOfAContainer;
        }

        // ItemDrop's employed-person branch below 50 writes the hand into
        // itemSlot[origin] and uses that cell. It is only sound when origin is a cell
        // of the array that is still empty: the cell the person left. Anything else
        // would write the person over an unrelated item (or index outside the array).
        // A taken Shared Bag cell is traded for a free one, so the person is still
        // summoned as from your bag; with none free, or an origin that is no Shared
        // Bag cell at all, the drop takes the game's container rule instead.
        // Only the hand: that branch moves the hand whatever slot was asked to drop.
        [HarmonyPrefix]
        [HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.ItemDrop))]
        private static void KeepOrigin(InventoryManager __instance, ItemSlot tmpItem)
        {
            if (tmpItem == null || !ReferenceEquals(tmpItem, __instance.hoverSlot)
                || string.IsNullOrEmpty(tmpItem.itemKey) || tmpItem.common == null
                || !tmpItem.common.Employed())
            {
                return;
            }
            int origin = __instance.originSlotID;
            if (origin >= OutOfAContainer)
            {
                return;   // the game's own container branch: no index is read
            }
            ManagersScript mn = InvMn(__instance);
            ItemData data = mn != null && mn.itemMN != null ? mn.itemMN.FindItem(tmpItem.itemKey) : null;
            if (data == null || (data.itemType != ItemData.ItemType.NPC && data.itemType != ItemData.ItemType.Animal))
            {
                return;
            }
            ItemSlot[] slots = __instance.itemSlot;
            if (origin >= 0 && slots != null && origin < slots.Length && slots[origin] != null
                && string.IsNullOrEmpty(slots[origin].itemKey))
            {
                return;   // back into the cell they left, and summoned from it
            }
            int free = origin >= 0 && origin < __instance.baseCount ? __instance.EmptySlotCheck() : -1;
            int was = origin;
            __instance.originSlotID = free >= 0 && free < OutOfAContainer ? free : OutOfAContainer;
            Plugin.Log.LogWarning($"ItemDrop: {tmpItem.itemKey} held with origin {was}, which is not the cell "
                + $"they left; dropped as from {(free >= 0 ? "Shared Bag cell " + free : "a container")}");
        }
    }
}
