using System;
using System.Collections.Generic;
using UnityEngine;

namespace IslandUI
{
    // InventoryWindow — Ctrl+click: the item skips the hand.
    internal static partial class InventoryWindow
    {
        // CTRL+CLICK MOVES, AND ONLY MOVES (D180): as shift+click is the convention
        // for splitting and alt+click for favouriting, ctrl+click is the convention
        // for moving stuff. THE GUARANTEE: a left click never destroys an item. What
        // moved can be moved back, so nothing here is eaten, worn or used up: a food
        // box turns food into a number, and that is Ctrl+right-click's alone.
        // How much is the receiver's: a stack, or one where a cell takes one at a
        // time. With Shift too, up to ten. The item goes to the
        // one other place on screen that could take it:
        //
        //   from your two bags   a seed into the target's planter while its window
        //                        is up, one to a free cell, as vanilla's shift-click;
        //                        into the target's bag or chest while its window
        //                        is up; else into the vicinity's storage while that
        //                        window is up (a chest already holding it first,
        //                        then the nearest with room - All in's rule, for one
        //                        stack); else, with no target at all, onto the
        //                        ground at your feet, as a drag out onto the world
        //   from the target's bag or chest, or a vicinity container
        //                        into your two bags (All out's rule: like with like
        //                        first, the Shared Bag's empty cells before your
        //                        bag's)
        //
        // Chests, material storage and people's bags only (ContainerPolicy's
        // Materials, Chests and Bags), and a planter: seeds in, whatever it holds out,
        // as vanilla's shift-click does both. A bench strip takes and gives only
        // while its own window is up (CtrlMovesMachine). A cage or a hive keeps
        // its own rules, and a
        // loadout is worn, not stored, so Ctrl does nothing there. A target up with
        // no bag on screen (a person on their Profile) takes nothing and drops
        // nothing: the ground is only for when nothing else is there. The exact
        // rules are still open; this is the first cut, to be played with.
        private sealed class MoveRoute
        {
            // for the badge: the fixed routes' words are read at use, in the
            // player's language; IntoRoute's is the store's name, set per frame
            internal string Name
            {
                get
                {
                    return ToYours ? Shared.Loc.Get("inv.move.your_bags", "your bags")
                        : ToReach ? Shared.Loc.Get("inv.move.nearby_storage", "nearby storage")
                        : Drop ? Shared.Loc.Get("inv.move.drop", "drop")
                        : _name;
                }
                set { _name = value; }
            }
            private string _name;
            internal InventorySlot Into;   // the target's bag or chest
            internal Plate Planter;        // the target's planter, drawn by this plate
            internal Plate Coop;           // the target's poultry farm, drawn by this plate
            internal bool ToYours;
            internal bool ToReach;
            internal bool Drop;
        }

        private static readonly MoveRoute ToYoursRoute = new MoveRoute { ToYours = true };
        private static readonly MoveRoute ToReachRoute = new MoveRoute { ToReach = true };
        private static readonly MoveRoute DropRoute = new MoveRoute { Drop = true };
        // asked every hovered frame while Ctrl is down, so these are reused
        private static readonly MoveRoute IntoRoute = new MoveRoute();
        private static readonly MoveRoute PlantRoute = new MoveRoute();
        private static readonly MoveRoute CoopRoute = new MoveRoute();

        private static bool CtrlMoves(InventorySlot c)
        {
            if (c == null || c.slots == null)
            {
                return false;
            }
            ContainerPolicy.Family f = ContainerPolicy.FamilyOf(c);
            return f == ContainerPolicy.Family.Materials || f == ContainerPolicy.Family.Chests
                || f == ContainerPolicy.Family.Bags || f == ContainerPolicy.Family.Bodies
                || f == ContainerPolicy.Family.Ground;
        }

        // A MACHINE YOU HAVE OPEN (a viewed rack: the cutting machine, the capsule, a
        // body rack, a show case): Ctrl+click moves into and out of it as with a
        // chest while it is your target, as the game lets you drag. Never a sweep's
        // destination, and its rows in the vicinity are left alone, since only the
        // open one has the game's checks watching.
        private static bool CtrlMovesMachine(Plate plate)
        {
            // the recycling machine too: a bag, filled by hand while it is open -
            // and a bench's strip, the Fabrication Terminal's bench rack included,
            // as vanilla's Shift+click fills any open sub-inventory (QuickMove)
            return plate != null && plate.Column == CharacterColumn
                && (ContainerPolicy.IsViewedRack(plate.Container) || Recycler.Is(plate.Container)
                    || ContainerPolicy.IsBenchStrip(plate.Container));
        }

        // `slot` is the item the route is for: only a seed goes to a planter.
        private static MoveRoute RouteFrom(Plate plate, ItemSlot slot)
        {
            if (plate == null || plate.IsLoadout || _mn == null || _mn.inventory == null)
            {
                return null;
            }
            if (!WearsFavourites(plate))
            {
                return (plate.Column == CharacterColumn || plate.Column == ReachColumn)
                    && (CtrlMoves(plate.Container) || CtrlMovesMachine(plate) || ContainerPolicy.IsPlanter(plate.Container)
                        || ContainerPolicy.IsCoop(plate.Container)) ? ToYoursRoute : null;
            }
            Plate planter = slot != null && slot.toolType == ItemData.ToolType.Plant ? TargetPlanter() : null;
            if (planter != null)
            {
                PlantRoute.Planter = planter;
                PlantRoute.Name = StoreName(planter.Container);
                return PlantRoute;
            }
            // into the poultry farm, as vanilla's Shift+click puts anything (QuickMove)
            Plate coop = slot != null ? TargetCoop() : null;
            if (coop != null)
            {
                CoopRoute.Coop = coop;
                CoopRoute.Name = StoreName(coop.Container);
                return CoopRoute;
            }
            Plate target = TargetStore();
            if (target != null)
            {
                IntoRoute.Into = target.Container;
                IntoRoute.Name = StoreName(target.Container);
                return IntoRoute;
            }
            if (_reachOpen && _slotView == ViewReach)
            {
                // a list of racks, benches and bags has nothing Ctrl may fill, and
                // the badge may not promise what the click will not do
                return HasReachStore() ? ToReachRoute : null;
            }
            // A target whose window is UP and takes nothing (a person's sheet, a pen,
            // a signboard) takes the click: no drop behind a window you are looking
            // into. One whose window is closed is no reason to refuse it - the target
            // outlives its window (Tab from afar, the Inventory door shut), and then
            // nothing on screen takes the item. A pen takes animals by the game's own
            // drag, so it is one of those either way.
            // A target food box is a target: food does not land at your feet instead.
            return !_focusShown && TargetBox() == null ? DropRoute : null;
        }

        private static readonly List<InventorySlot> ReachStores = new List<InventorySlot>();

        // The vicinity's plain storage, nearest first (All in's destinations).
        private static List<InventorySlot> ReachStoresNow()
        {
            ReachStores.Clear();
            ScanReach(ReachStores);
            ReachStores.RemoveAll(c => c == null || c.slots == null || !ContainerPolicy.BulkTarget(c));
            return ReachStores;
        }

        private static bool HasReachStore()
        {
            return ReachStoresNow().Count > 0;
        }

        // ClickMap's word for the route: 0 nowhere, 1 somewhere, 2 the ground.
        private static int MoveKind(Plate plate, ItemSlot slot)
        {
            if (!ClickMap.Ctrl)
            {
                return 0;   // the route is only worth asking while Ctrl is down
            }
            MoveRoute route = RouteFrom(plate, slot);
            return route == null ? 0 : route.Drop ? 2 : 1;
        }

        // How many a Ctrl+click sends: what the receiver takes at a time, or with
        // Shift up to ten.
        private static int MoveCount(MoveRoute route, ItemSlot slot)
        {
            return ClickMap.Shift ? Mathf.Min(ItemUse.ManyUses, slot.stack)
                : route.Planter != null || (route.Coop != null && ContainerPolicy.IsChicken(slot.itemKey)) ? 1 : slot.stack;
        }

        // `move` run on only `count` of a stack: the rest of it stays behind, and
        // what would not fit comes back. The game's scratch cell carries the part.
        private static int MoveSome(InventoryManager inv, ItemSlot from, int count, Func<ItemSlot, int> move)
        {
            if (count >= from.stack)
            {
                return move(from);
            }
            ItemSlot part = inv.stockSlot;
            inv.SlotLoadSlot(from, part);
            part.stack = count;
            from.stack -= count;
            int moved = move(part);
            if (!string.IsNullOrEmpty(part.itemKey))
            {
                from.stack += part.stack;
                inv.SlotClear(part);
            }
            return moved;
        }

        // The target's bag or chest, while its window shows one Ctrl may fill.
        private static Plate TargetStore()
        {
            for (int p = 0; p < _platesUsed; p++)
            {
                Plate plate = Plates[p];
                if (plate.Column == CharacterColumn && !plate.IsLoadout
                    && (CtrlMoves(plate.Container) || CtrlMovesMachine(plate))
                    && plate.Window.Go.activeInHierarchy)
                {
                    return plate;
                }
            }
            return null;
        }

        // harness (GitHub #26): every plate in use, and where a seed's Ctrl+click would go
        internal static string HarnessRoutes()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("platesUsed=").Append(_platesUsed);
            for (int p = 0; p < _platesUsed; p++)
            {
                Plate plate = Plates[p];
                InventorySlot c = plate.Container;
                sb.Append(" | #").Append(p).Append(" col=").Append(plate.Column)
                    .Append(plate.IsLoadout ? " loadout" : "")
                    .Append(" c=").Append(c != null ? c.name + "/" + c.type : "-")
                    .Append(c != null && ContainerPolicy.IsPlanter(c) ? " PLANTER" : "")
                    .Append(c != null && CtrlMoves(c) ? " ctrl" : "")
                    .Append(plate.Window != null && plate.Window.Go != null && plate.Window.Go.activeInHierarchy ? " shown" : " hidden");
            }
            Plate planter = TargetPlanter();
            Plate store = TargetStore();
            sb.Append(" || targetPlanter=").Append(planter != null && planter.Container != null ? planter.Container.name : "-")
                .Append(" targetStore=").Append(store != null && store.Container != null ? store.Container.name : "-")
                .Append(" sub=").Append(_mn != null && _mn.inventory != null && _mn.inventory.tmpSubInventory != null ? _mn.inventory.tmpSubInventory.name : "-");
            return sb.ToString();
        }

        // The target's planter, while its window is up.
        private static Plate TargetPlanter()
        {
            for (int p = 0; p < _platesUsed; p++)
            {
                Plate plate = Plates[p];
                if (plate.Column == CharacterColumn && !plate.IsLoadout && ContainerPolicy.IsPlanter(plate.Container)
                    && plate.Window.Go.activeInHierarchy)
                {
                    return plate;
                }
            }
            return null;
        }

        // The target's poultry farm, while its window is up.
        private static Plate TargetCoop()
        {
            for (int p = 0; p < _platesUsed; p++)
            {
                Plate plate = Plates[p];
                if (plate.Column == CharacterColumn && !plate.IsLoadout && ContainerPolicy.IsCoop(plate.Container)
                    && plate.Window.Go.activeInHierarchy)
                {
                    return plate;
                }
            }
            return null;
        }

        // Into the coop's free cells, one bird to a cell, each write reported so
        // FarmCheck stands the bird in its pen. Stops short of FarmCheck's cap
        // rather than letting it hand a fourth bird back onto the cursor. Anything
        // else goes as vanilla's QuickMove sends it: onto its own stacks, then into
        // a free cell, each cell written reported all the same.
        private static int Coop(InventoryManager inv, ItemSlot from, Plate coop, int count)
        {
            if (!ContainerPolicy.IsChicken(from.itemKey))
            {
                int n = Mathf.Min(coop.Shown, coop.Cells.Count);
                var cells = new ItemSlot[n];
                var before = new string[n];
                for (int c = 0; c < n; c++)
                {
                    cells[c] = coop.Cells[c].Slot;
                    before[c] = cells[c] != null ? cells[c].itemKey + "#" + cells[c].stack : null;
                }
                int sent = MoveSome(inv, from, count, part => MoveStack(inv, part, cells, n, false, out _));
                for (int c = 0; c < n; c++)
                {
                    if (cells[c] != null && before[c] != cells[c].itemKey + "#" + cells[c].stack)
                    {
                        ReportWrite(coop, cells[c]);
                    }
                }
                return sent;
            }
            int moved = 0;
            for (int c = 0; c < coop.Shown && c < coop.Cells.Count; c++)
            {
                if (ContainerPolicy.CoopFull(coop.Container))
                {
                    break;
                }
                ItemSlot cell = coop.Cells[c].Slot;
                if (cell != null && PutOne(inv, from, cell))
                {
                    ReportWrite(coop, cell);
                    moved++;
                    if (moved >= count || string.IsNullOrEmpty(from.itemKey))
                    {
                        break;
                    }
                }
            }
            return moved;
        }

        // Into the planter's free cells in order, one seed to a cell, `count` of
        // them or as many as the stack reaches. Through the plate's cells, as a click
        // on one plants: they are the mirror while vanilla has the planter open.
        private static int Plant(InventoryManager inv, ItemSlot from, Plate planter, int count)
        {
            int planted = 0;
            for (int c = 0; c < planter.Shown && c < planter.Cells.Count; c++)
            {
                ItemSlot cell = planter.Cells[c].Slot;
                if (cell != null && PlantOne(inv, from, cell))
                {
                    ReportWrite(planter, cell);
                    planted++;
                    if (planted >= count || string.IsNullOrEmpty(from.itemKey))
                    {
                        break;
                    }
                }
            }
            return planted;
        }

        private static string StoreName(InventorySlot c)
        {
            CommonStates owner = BagOwner(c);
            if (owner != null && ContainerPolicy.IsBodyBag(c))
            {
                return string.IsNullOrEmpty(owner.charaName) ? Shared.Loc.Get("inv.move.body_pockets", "the body's pockets")
                    : Shared.Loc.Get("inv.move.pockets_of", "{0}'s pockets", owner.charaName);
            }
            if (owner != null)
            {
                return string.IsNullOrEmpty(owner.charaName) ? Shared.Loc.Get("inv.move.their_bag", "their bag")
                    : Shared.Loc.Get("inv.move.bag_of", "{0}'s bag", owner.charaName);
            }
            return ChestTitle(c);
        }

        // The click, on release. The route is asked again rather than carried from
        // the badge: what is on screen can change while the button is down. `asked`
        // is how many, for a caller who knows (0: MoveCount). A transfer has no flight:
        // you pressed that item, and you know where it ends up.
        private static void CtrlMove(CellView cell, int asked = 0)
        {
            ItemSlot slot = cell != null ? cell.Slot : null;
            InventoryManager inv = _mn != null ? _mn.inventory : null;
            Plate plate = PlateOf(cell);
            MoveRoute route = RouteFrom(plate, slot);
            if (inv == null || route == null || slot == null || string.IsNullOrEmpty(slot.itemKey)
                || !HandEmpty() || _mn.gameMN == null || _mn.gameMN.pMove == null)
            {
                return;
            }
            // what the destination refuses stays in its cell (ContainerPolicy's
            // gate): a favourite, a captive for a person's bag
            if (!route.ToYours && ContainerPolicy.Refuses(_mn, slot, route.Into, out int caution))
            {
                Refuse(caution);
                return;
            }
            string key = slot.itemKey;
            // AN ITEM ON THE GROUND IS PICKED UP, as E on it picks it up: the game's
            // own pickup, all of it, a full bag refusing as the game refuses
            // (GroundPiles.PickUp, Forgejo #172)
            if (plate != null && GroundPiles.Is(plate.Container))
            {
                int took = GroundPiles.PickUp(_mn, slot);
                Plugin.Log.LogInfo($"Ctrl+click: picked up {key} x{took} off the ground");
                InvalidateReachScan();
                AfterCtrlMove();
                return;
            }
            int count = asked > 0 ? Mathf.Min(asked, slot.stack) : MoveCount(route, slot);
            if (route.Drop)
            {
                // exactly a drag let go over the world: into the hand, then out
                if (count < slot.stack)
                {
                    inv.SlotLoadSlot(slot, inv.hoverSlot);
                    inv.hoverSlot.stack = count;
                    slot.stack -= count;
                }
                else
                {
                    inv.SlotToSlot(slot, inv.hoverSlot);
                }
                HeldOrigin.From(inv, slot);
                ReportWrite(plate, slot);
                inv.ItemDrop(inv.hoverSlot);
                NormalizeHover();
                Plugin.Log.LogInfo($"Ctrl+click: dropped {key} x{count}");
                AfterCtrlMove();
                return;
            }
            int moved = 0;
            if (route.ToYours)
            {
                // the carry limit (ContainerPolicy's gate)
                if (ContainerPolicy.RefusesYours(_mn, key, null, out caution))
                {
                    Refuse(caution);
                    return;
                }
                CommonStates you = _mn.gameMN.pMove.common;
                ItemSlot[] yours = you != null && you.bag != null ? you.bag.slots : null;
                moved = MoveSome(inv, slot, count, part => MoveStackOut(inv, part, yours, out _));
            }
            else if (route.Planter != null)
            {
                moved = Plant(inv, slot, route.Planter, count);
            }
            else if (route.Coop != null)
            {
                moved = Coop(inv, slot, route.Coop, count);
            }
            else if (route.Into != null)
            {
                InventorySlot into = route.Into;
                ItemSlot[] intoSlots = VanillaContainerUI.LiveSlots(inv, into);
                // a machine held without the game's panel has no poll to run its
                // check: run it for the cells that changed, once each
                bool unwatched = ContainerPolicy.IsViewedRack(into) && ReferenceEquals(intoSlots, into.slots);
                string[] before = unwatched ? KeysOf(intoSlots) : null;
                if (Device.Of(into) == Device.Kind.Capsule)
                {
                    // A DEVICE TAKES A PART WHERE IT GOES (Device.cs): the capsule's
                    // own cell for it, never the first free one; a swap gives back
                    // what was there, to the cell the part left
                    int cellAt = CapsuleCtrlInto(inv, slot, into, intoSlots);
                    if (cellAt < -1)
                    {
                        Refuse(-cellAt);   // what came back would pass the carry limit
                        return;
                    }
                    moved = cellAt >= 0 ? 1 : 0;
                }
                else
                {
                    moved = MoveSome(inv, slot, count, part => MoveStack(inv, part, intoSlots, intoSlots.Length, false, out _));
                }
                if (unwatched)
                {
                    for (int i = 0; i < intoSlots.Length; i++)
                    {
                        if (intoSlots[i] != null && intoSlots[i].itemKey != before[i])
                        {
                            ContainerPolicy.AfterWrite(_mn, into, i);
                        }
                    }
                }
            }
            else if (route.ToReach)
            {
                moved = MoveSome(inv, slot, count, part =>
                {
                    int sent = 0;
                    List<InventorySlot> targets = ReachStoresNow();
                    for (int c = 0; c < targets.Count && !string.IsNullOrEmpty(part.itemKey); c++)
                    {
                        ItemSlot[] s = VanillaContainerUI.LiveSlots(inv, targets[c]);
                        sent += MoveStack(inv, part, s, s.Length, true, out _);
                    }
                    for (int c = 0; c < targets.Count && !string.IsNullOrEmpty(part.itemKey); c++)
                    {
                        ItemSlot[] s = VanillaContainerUI.LiveSlots(inv, targets[c]);
                        sent += MoveStack(inv, part, s, s.Length, false, out _);
                    }
                    return sent;
                });
            }
            if (moved == 0)
            {
                Refuse(ContainerPolicy.NoRoom(route.ToYours));
                return;
            }
            ReportWrite(plate, slot);
            Plugin.Log.LogInfo($"Ctrl+click: {key} x{moved} of {count} to {route.Name}");
            AfterCtrlMove();
        }

        private static string[] KeysOf(ItemSlot[] slots)
        {
            var keys = new string[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                keys[i] = slots[i] != null ? slots[i].itemKey : null;
            }
            return keys;
        }

        // Refused rather than done, and it says so: a silent no-op reads as a bug.
        private static void Refuse(int caution)
        {
            ContainerPolicy.Say(_mn, caution);
        }

        // Harness doors, since /ui/click cannot hold Ctrl. CtrlRoutes: where the
        // first item of every plate on screen would go. CtrlMoveProbe: the click
        // itself, on the first item in a plate of `column` (0 yours, 1 the target,
        // 2 the vicinity) whose key contains `key`. CtrlShiftMoveProbe: the same
        // click with Shift held too: up to ten.
        internal static string CtrlRoutes()
        {
            var sb = new System.Text.StringBuilder();
            foreach (Plate plate in ShownPlates())
            {
                for (int c = 0; c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    ItemSlot slot = plate.Cells[c].Slot;
                    if (slot != null && !string.IsNullOrEmpty(slot.itemKey))
                    {
                        MoveRoute route = RouteFrom(plate, slot);
                        sb.Append(plate.Column).Append(':').Append(slot.itemKey).Append(" -> ")
                            .Append(route != null ? route.Name : "nothing").Append("; ");
                        break;
                    }
                }
            }
            return sb.ToString();
        }

        internal static string CtrlMoveProbe(int column, string key)
        {
            return MoveProbe(column, key, 0);
        }

        internal static string CtrlShiftMoveProbe(int column, string key)
        {
            return MoveProbe(column, key, ItemUse.ManyUses);
        }

        private static string MoveProbe(int column, string key, int asked)
        {
            foreach (Plate plate in ShownPlates())
            {
                if (plate.Column != column)
                {
                    continue;
                }
                for (int c = 0; c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    ItemSlot slot = plate.Cells[c].Slot;
                    if (slot != null && !string.IsNullOrEmpty(slot.itemKey) && slot.itemKey.Contains(key))
                    {
                        string was = slot.itemKey + " x" + slot.stack;
                        MoveRoute route = RouteFrom(plate, slot);
                        CtrlMove(plate.Cells[c], asked);
                        return was + " -> " + (route != null ? route.Name : "nothing")
                            + "; left in the cell: " + (string.IsNullOrEmpty(slot.itemKey) ? "empty" : slot.itemKey + " x" + slot.stack);
                    }
                }
            }
            return "no " + key + " in column " + column;
        }

        private static IEnumerable<Plate> ShownPlates()
        {
            for (int p = 0; p < _platesUsed; p++)
            {
                if (Plates[p].Window.Go.activeInHierarchy) { yield return Plates[p]; }
            }
            for (int p = 0; p < _reachPlatesUsed; p++)
            {
                if (ReachPlates[p].Window.Go.activeInHierarchy && ReachPlates[p].Frozen == 0) { yield return ReachPlates[p]; }
            }
        }

        private static void AfterCtrlMove()
        {
            InventoryManager inv = _mn.inventory;
            for (int i = 0; i < inv.baseCount && i < inv.itemSlot.Length; i++)
            {
                inv.StackTextChange(i);
            }
            if (_mn.npcMN != null)
            {
                _mn.npcMN.CarryWeightCheck();
            }
            _forceRefresh = true;
            _nextRefresh = 0f;
            Refresh();
        }
    }
}
