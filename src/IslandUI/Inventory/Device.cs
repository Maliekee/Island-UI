namespace IslandUI
{
    // A DEVICE: a THIRD KIND OF TARGET, beside the container and the character
    // (GitHub #34). A container is a grid of what it holds; a
    // character is a sheet of who they are; a device is a machine you ASSEMBLE in,
    // whose cells mean something by where they are, so its window draws them where
    // they mean it (InventoryWindow.Device.cs). It is still the game's container
    // underneath: the panel arranges the game's own cells and calls the game's own
    // checks and acts, and stores nothing of its own, so a save is the game's.
    //
    // Only the android capsule is one so far. The recycling machine stays a container.
    internal static class Device
    {
        internal enum Kind { None, Capsule }

        internal static Kind Of(object target)
        {
            var slot = target as InventorySlot;
            if (slot == null || slot.slots == null)
            {
                return Kind.None;
            }
            return slot.type == InventorySlot.Type.Capsule && slot.slots.Length == Capsule.Cells
                ? Kind.Capsule : Kind.None;
        }

        internal static bool Is(object target)
        {
            return Of(target) != Kind.None;
        }
    }

    // THE CAPSULE'S RULES, the game's own: which cell takes which part is
    // GameManager.CyborgPartsMatching, asked the way CapsuleCheck asks it (the person
    // first, then the item key). Nothing here decides a fit; it only reads one and
    // says where a part would fit.
    internal static class Capsule
    {
        internal const int Cells = 8;
        internal const int Body = 0;

        // Does what is in `slot` fit cell k, as CapsuleCheck and CreateCyborg test it.
        internal static bool Fits(GameManager g, ItemSlot slot, int k)
        {
            if (g == null || slot == null || string.IsNullOrEmpty(slot.itemKey))
            {
                return false;
            }
            return (slot.common != null && g.CyborgPartsMatching(slot.common, k))
                || g.CyborgPartsMatching(null, k, slot.itemKey);
        }

        // A WHOLE PERSON (alive, or a body), not a part cut off: the game marks a cut
        // part dead == 100 (CyborgPartsMatching). One in a part cell fits there, and is
        // used up whole for that one part.
        internal static bool Whole(ItemSlot slot)
        {
            return slot != null && slot.common != null && slot.common.dead != 100;
        }

        // Where a piece belongs, ignoring what the cells hold: a whole person is the
        // body; a part is the cell (or cells - two arms take a cyborg arm) it fits.
        // -1 for anything that is not a part.
        internal static int Home(GameManager g, ItemSlot slot, int skip = -1)
        {
            if (g == null || slot == null || string.IsNullOrEmpty(slot.itemKey))
            {
                return -1;
            }
            if (Whole(slot))
            {
                return g.CyborgPartsMatching(slot.common, Body) ? Body : -1;
            }
            for (int k = 1; k < Cells; k++)
            {
                if (k != skip && Fits(g, slot, k))
                {
                    return k;
                }
            }
            return -1;
        }

        // THE IMPRECISE DROP'S ROUTE (a release on the panel, Ctrl+click from your
        // bags): a part to its own cell - an empty one of its cells first, then one
        // holding what does not fit there, else its first (a swap: what was there
        // comes back). What is not a part goes to the first empty cell, as in a chest.
        // -1 when there is nowhere.
        internal static int Route(GameManager g, ItemSlot item, ItemSlot[] cells)
        {
            if (g == null || item == null || string.IsNullOrEmpty(item.itemKey) || cells == null)
            {
                return -1;
            }
            int first = -1, wrong = -1;
            for (int k = 0; k < Cells && k < cells.Length; k++)
            {
                bool candidate = Whole(item) ? k == Body && g.CyborgPartsMatching(item.common, Body)
                    : k != Body && Fits(g, item, k);
                if (!candidate)
                {
                    continue;
                }
                ItemSlot there = cells[k];
                if (there == null || string.IsNullOrEmpty(there.itemKey))
                {
                    return k;
                }
                if (first < 0) { first = k; }
                if (wrong < 0 && !Fits(g, there, k)) { wrong = k; }
            }
            if (wrong >= 0) { return wrong; }
            if (first >= 0) { return first; }
            for (int k = 0; k < Cells && k < cells.Length; k++)
            {
                if (cells[k] != null && string.IsNullOrEmpty(cells[k].itemKey))
                {
                    return k;
                }
            }
            return -1;
        }

        // WHERE A PIECE IN THE WRONG CELL GOES, its arrow and its Ctrl+click: a part's
        // own cell as Route picks it (an empty one of its cells first, then one holding
        // what does not fit there, else its first); -1 for what is not a part, which
        // has no cell. Route's chest-like fallback to any empty cell is never asked.
        internal static int Place(GameManager g, ItemSlot item, ItemSlot[] cells)
        {
            return Home(g, item) >= 0 ? Route(g, item, cells) : -1;
        }

        // A part's name, as the panel says it
        internal static string PartName(int k)
        {
            switch (k)
            {
                case 0: return Shared.Loc.Get("capsule.part.body", "body");
                case 1: return Shared.Loc.Get("capsule.part.head", "head");
                case 2: return Shared.Loc.Get("capsule.part.breasts", "breasts");
                case 3: return Shared.Loc.Get("capsule.part.left_arm", "left arm");
                case 4: return Shared.Loc.Get("capsule.part.right_arm", "right arm");
                case 5: return Shared.Loc.Get("capsule.part.left_leg", "left leg");
                case 6: return Shared.Loc.Get("capsule.part.right_leg", "right leg");
                case 7: return Shared.Loc.Get("capsule.part.male", "male parts");
            }
            return string.Empty;
        }
    }
}
