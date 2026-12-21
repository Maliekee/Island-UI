using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using IslandUI.UI;

namespace IslandUI
{
    // AN ITEM DROPPED ON SOMEONE IS USED ON THEM (window-system.md 6.31, D141, D180).
    // A plain use is yours; to feed, dress or treat someone you drop the item on
    // them - on their roster strip, the portrait on the target dock, the indicator
    // over the target's head, or the person in the world. What they can neither
    // eat nor wear goes in their bag, if they are yours. A cell under the
    // pointer is always asked first: a cell of their bag is a TRANSFER into it, as it
    // has always been.
    //
    // NOT THEIR BAG WINDOW'S FRAME, NOR THEIR SHEET (Forgejo #89): a release a
    // little off a cell, while placing an item in their bag, landed on the frame
    // and gave the item away - it happened a lot. A release there now does what
    // it does over any panel: the item stays in hand.
    //
    // Asked early in the Tick, above the sheets: a roster row and a sheet control
    // claim the pointer (TickSheets returns out of the input chain), so a drop there
    // used to be swallowed and the item stayed on the cursor.
    internal static partial class InventoryWindow
    {
        private static CommonStates _dropOver;
        // the ring under someone you hold an item over who is not the target; the
        // target's own ring turns gold instead (PaintWorldMarker)
        private static GameObject _offerRing;
        private static SpriteRenderer _offerRingSprite;
        private static readonly Color OfferGold = Theme.ParseColor("#F4C45C", Color.yellow);

        // For DragOwnsThePointer: a press over someone with an item in hand is a
        // drop on them, and vanilla must not read it as "drop it on the ground"
        // (InventoryManager.Hover drops on a mouse-down over the world). Over a food
        // box too (InventoryWindow.DropFood.cs), and over a chest (InventoryWindow.DropStore.cs).
        internal static bool OfferUnderPointer { get { return _dropOver != null || _dropBox != null || _dropStore != null; } }

        // True when this frame's release was a drop on someone (the chain stops).
        private static bool TickDropOnPerson(Camera cam)
        {
            _dropOver = null;
            if (HandEmpty() || _grabSource == null || _mn == null || _mn.gameMN == null
                // a worn item lifted off the loadout is not an offer to anyone: a
                // loadout grab is remembered now, and this chain stays as
                // it was before it was
                || LiftedFromLoadout()
                // a cell first: dropping on a cell of their bag moves it into the bag
                || HitCell(cam) != null)
            {
                PaintOfferRing(null);
                return false;
            }
            CommonStates who = RosterUnderPointer(cam) ?? PortraitUnderPointer();
            InventorySlot chest = who == null ? ChestUnderPointer(cam) : null;
            // Out over the world, the target's marker first - it is UI, above the
            // clutter of a camp - then a person, picked as Tab picks
            if (who == null && chest == null && !OverUI())
            {
                // a food box's marker is UI too: food on it is for the box, not for
                // whoever stands behind it (InventoryWindow.DropFood.cs)
                who = MarkerUnderPointer() ?? (OverBoxMarker() && HeldFills() ? null : PersonInWorld());
            }
            ItemSlot hand = _mn.inventory.hoverSlot;
            // THE ORDER OF A DROP (D180): they eat it, else they wear it, else it
            // goes in their bag, else nothing
            bool store = who != null && !Usable(hand);
            bool takes = who == null || (CanReceive(who) && (!store || BagOf(who) != null));
            // a favourite may be consumed, not transferred: into their bag or onto
            // their loadout it would be an item that left yours
            bool kept = who != null && !IsGift(hand) && Favourites.IsFavourite(hand);
            PaintOfferRing(takes && !kept && who != null && !ReferenceEquals(who, _unitFor) ? who : null);
            if (who == null && chest == null)
            {
                return false;
            }
            _dropOver = who;
            string name = who == null ? Shared.Loc.Get("drop.this_chest", "this chest")
                : Hostile(who) || string.IsNullOrEmpty(who.charaName) ? Shared.Loc.Get("drop.them", "them") : who.charaName;
            // Using an item on someone is an act, and acts want reach (D145): the
            // roster lists people across the map, and a drop on a strip there used
            // to feed them from wherever you stood.
            bool near = who == null || InReach(who);
            // out of reach but in walking distance: you walk over and give it
            bool walk = !near && CanWalkTo(who);
            bool gift = who != null && HeldIsGift();
            // Shift gives several, the game's Shift + right-click (ItemUse.UsesAsked)
            int uses = gift ? ItemUse.UsesAsked(_mn, hand)
                : !store ? 1
                : ClickMap.Shift ? Mathf.Min(ItemUse.ManyUses, hand.stack) : hand.stack;
            // only what is consumed flies, so only that opens the preview
            if (takes && (near || walk) && gift)
            {
                GivePile.Want(_mn.itemMN.FindItem(hand.itemKey), uses);
            }
            CursorBadge.Show(kept ? FavouriteRules.KeptWords
                : !takes ? name + "  ·  " + Shared.Loc.Get("drop.cant_take", "can't take this")
                : near && store && !ClickMap.Shift ? Shared.Loc.Get("drop.put_in", "put in  →  {0}", StoreName(who.bag))
                : near ? (uses > 1 ? Shared.Loc.Get("drop.give_many_to", "give {1} to  →  {0}", name, uses)
                    : gift ? Shared.Loc.Get("drop.give_to", "give to  →  {0}", name) : Shared.Loc.Get("drop.use_on", "use on  →  {0}", name))
                : walk ? (uses > 1 ? Shared.Loc.Get("drop.walk_give_many_to", "walk over and give {1} to  →  {0}", name, uses)
                    : gift ? Shared.Loc.Get("drop.walk_give_to", "walk over and give to  →  {0}", name) : Shared.Loc.Get("drop.walk_use_on", "walk over and use on  →  {0}", name))
                : name + "  ·  " + Shared.Loc.Get("drop.out_of_reach", "out of reach"));
            if (!Input.GetMouseButtonUp(0))
            {
                return false;
            }
            // A FAILED ATTEMPT KEEPS THE ITEM IN HAND - someone who cannot take it,
            // or one too far to walk to - so the next try is one move, not a lift
            // from the bag again. Never onto the ground: the release is consumed.
            if (kept)
            {
                FavouriteRules.Refuse();   // a favourite stays in your bags
                HomeHeld();
            }
            else if (takes && near)
            {
                UseHeldOn(who, chest, uses);
            }
            else if (takes && walk)
            {
                WalkThenGive(who, uses);
            }
            PaintOfferRing(null);
            SetPressed(_pressedCell, false);
            _pressedCell = null;
            _dragging = false;
            // a click-click begun on the portrait is this give, not also the
            // card's door to the sheet (the dock reads its input after this)
            _cardPressed = CardPressNone;
            return true;
        }

        // For the harness, which cannot drag: lift the first stack of `key` in any
        // open window into the hand, as a click on its cell does; and put it back.
        // Never from the Loadout: a click there unequips, and that is not a lift.
        internal static string HarnessLift(string key)
        {
            if (!HandEmpty())
            {
                return "hand full";
            }
            foreach (Plate plate in ShownPlates())
            {
                if (plate.IsLoadout)
                {
                    continue;
                }
                for (int c = 0; c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    CellView cell = plate.Cells[c];
                    if (cell.Slot != null && cell.Slot.itemKey == key)
                    {
                        LeftClick(cell);
                        return HandEmpty() ? "refused" : "lifted";
                    }
                }
            }
            return "none";
        }

        // For the harness: a captive (anything CheckCarrySize calls oversized) out of
        // your bags, and a click on an empty cell of the target's bag - the same
        // LeftClick a click-to-place and a drag let go over the cell make. Answers
        // "kept <key>" when it stayed in hand (the game's rule) or "placed <key>"
        // when it went in, then puts it back where it was. "none: ..." when the
        // world has no captive in your bags or no person's bag on screen.
        internal static string HarnessCaptiveIntoBag()
        {
            if (!HandEmpty() || _mn == null || _mn.npcMN == null)
            {
                return "none: hand full";
            }
            string none = FindForBag(s => _mn.npcMN.CheckCarrySize(s.itemKey), "captive",
                out CellView from, out CellView into, out Plate _);
            if (none != null)
            {
                return none;
            }
            string key = from.Slot.itemKey;
            LeftClick(from);
            if (HandEmpty())
            {
                return "none: " + key + " would not lift";
            }
            LeftClick(into);
            bool kept = !HandEmpty() && _mn.inventory.hoverSlot.itemKey == key && string.IsNullOrEmpty(into.Slot.itemKey);
            if (!kept && HandEmpty() && into.Slot.itemKey == key)
            {
                LeftClick(into);   // out of their bag again, then home
            }
            if (!HandEmpty())
            {
                LeftClick(from);
            }
            return (kept ? "kept " : "placed ") + key + (HandEmpty() ? "" : "; still held");
        }

        // For the harness: a favourite does not go into the target's bag, by a click
        // on an empty cell of it (refused, and home it goes) nor by Ctrl+click. Marks
        // the first plain item of your bags whose kind their bag does not hold, tries
        // both, takes back whatever went in, and unmarks it. Answers
        // "click=kept ctrl=kept <key>" when both refused; "none: ..." as above.
        internal static string HarnessFavouriteIntoBag()
        {
            if (!HandEmpty() || _mn == null || _mn.npcMN == null)
            {
                return "none: hand full";
            }
            Plate bag = null;
            string none = FindForBag(s => s.common == null && !Favourites.IsFavourite(s) && !ToolBelt.IsHung(s)
                    && !_mn.npcMN.CheckCarrySize(s.itemKey), "plain item",
                out CellView from, out CellView into, out bag, keyNotIn: true);
            if (none != null)
            {
                return none;
            }
            ItemSlot src = from.Slot;
            string key = src.itemKey;
            var sb = new System.Text.StringBuilder();
            Favourites.Set(src, true);
            try
            {
                LeftClick(from);
                if (HandEmpty())
                {
                    return "none: " + key + " would not lift";
                }
                LeftClick(into);
                sb.Append("click=").Append(string.IsNullOrEmpty(into.Slot.itemKey) ? "kept" : "placed");
                TakeBack(bag, from, key);
                if (src.itemKey != key || !Favourites.IsFavourite(src))
                {
                    return sb.Append(" ctrl=- (not home and marked after the click) ").Append(key).ToString();
                }
                CtrlMove(from);
                sb.Append(" ctrl=").Append(src.itemKey == key && BagHolds(bag, key) == 0 ? "kept" : "moved");
                TakeBack(bag, from, key);
                return sb.Append(' ').Append(key).Append(HandEmpty() ? "" : "; still held").ToString();
            }
            finally
            {
                Favourites.Set(src, false);
                FavouriteRules.KeptUntil = 0f;
            }
        }

        // For the harness: a captive (anything CheckCarrySize calls oversized) lifted
        // out of a container on screen that is not yours, and a click on an empty
        // cell of your bags - the LeftClick a click and a drag release make. At the
        // carry limit the game refuses it there (caution 16) and it stays in hand;
        // below it, it goes in. Answers "kept <key> carry=n/max" or "placed <key>
        // carry=n/max" (the count before the lift), then puts it back where it was.
        internal static string HarnessCaptiveIntoYours()
        {
            if (!HandEmpty() || _mn == null || _mn.npcMN == null)
            {
                return "none: hand full";
            }
            CellView from = null, into = null;
            foreach (Plate plate in ShownPlates())
            {
                if (plate.IsLoadout)
                {
                    continue;
                }
                for (int c = 0; c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    ItemSlot s = plate.Cells[c].Slot;
                    if (s == null)
                    {
                        continue;
                    }
                    bool yours = FavouriteMoves.Yours(_mn.inventory, s);
                    if (from == null && !yours && !string.IsNullOrEmpty(s.itemKey) && _mn.npcMN.CheckCarrySize(s.itemKey))
                    {
                        from = plate.Cells[c];
                    }
                    if (into == null && yours && plate.Column == 0 && string.IsNullOrEmpty(s.itemKey))
                    {
                        into = plate.Cells[c];
                    }
                }
            }
            if (from == null || into == null)
            {
                return from == null ? "none: no captive on screen outside your bags" : "none: no free cell in your bags";
            }
            string key = from.Slot.itemKey;
            string carry = " carry=" + _mn.npcMN.GetCarryCount() + "/" + _mn.npcMN.CarryMAX();
            LeftClick(from);
            if (HandEmpty())
            {
                return "none: " + key + " would not lift";
            }
            LeftClick(into);
            bool kept = !HandEmpty() && _mn.inventory.hoverSlot.itemKey == key && string.IsNullOrEmpty(into.Slot.itemKey);
            if (!kept && HandEmpty() && into.Slot.itemKey == key)
            {
                LeftClick(into);   // out of your bags again, then back
            }
            if (!HandEmpty())
            {
                LeftClick(from);
            }
            return (kept ? "kept " : "placed ") + key + carry + (HandEmpty() ? "" : "; still held");
        }

        // The first cell of your bags (column 0) `pick` takes, and the first empty
        // cell of a person's bag on screen (the target's column, never your own
        // bag). keyNotIn: only an item whose kind that bag does not hold yet. Null
        // when both are found, else the harness's "none: ..." answer.
        private static string FindForBag(System.Func<ItemSlot, bool> pick, string what,
            out CellView from, out CellView into, out Plate bag, bool keyNotIn = false)
        {
            CommonStates you = _mn.gameMN != null && _mn.gameMN.pMove != null ? _mn.gameMN.pMove.common : null;
            from = null;
            into = null;
            bag = null;
            foreach (Plate plate in ShownPlates())
            {
                CommonStates owner = plate.IsLoadout ? null : BagOwner(plate.Container);
                if (owner == null || ReferenceEquals(owner, you) || plate.Column != CharacterColumn)
                {
                    continue;
                }
                for (int c = 0; into == null && c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    ItemSlot s = plate.Cells[c].Slot;
                    if (s != null && string.IsNullOrEmpty(s.itemKey))
                    {
                        into = plate.Cells[c];
                        bag = plate;
                    }
                }
            }
            foreach (Plate plate in ShownPlates())
            {
                if (plate.IsLoadout || plate.Column != 0)
                {
                    continue;
                }
                for (int c = 0; from == null && c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    ItemSlot s = plate.Cells[c].Slot;
                    if (s != null && !string.IsNullOrEmpty(s.itemKey) && pick(s)
                        && (!keyNotIn || bag == null || BagHolds(bag, s.itemKey) == 0))
                    {
                        from = plate.Cells[c];
                    }
                }
            }
            if (from == null)
            {
                return "none: no " + what + " in your bags";
            }
            return into == null ? "none: no free cell in a person's bag" : null;
        }

        private static int BagHolds(Plate bag, string key)
        {
            int n = 0;
            for (int c = 0; c < bag.Shown && c < bag.Cells.Count; c++)
            {
                if (bag.Cells[c].Slot != null && bag.Cells[c].Slot.itemKey == key)
                {
                    n++;
                }
            }
            return n;
        }

        // Whatever of `key` went into the bag back into `home`, the hand emptied.
        private static void TakeBack(Plate bag, CellView home, string key)
        {
            if (!HandEmpty())
            {
                LeftClick(home);
            }
            for (int c = 0; c < bag.Shown && c < bag.Cells.Count && HandEmpty(); c++)
            {
                if (bag.Cells[c].Slot != null && bag.Cells[c].Slot.itemKey == key)
                {
                    LeftClick(bag.Cells[c]);
                    LeftClick(home);
                }
            }
        }

        // For the harness, read-only: where the first stack of `key` in your own
        // bags (column 0, never the Loadout) sits on screen, in game pixels from the
        // top left (a shot's own), for a real pointer and a real key to aim at; the
        // count your bags hold of it in all; and the item key the pointer is over
        // now (`hover=-`: none); fav: that stack is a favourite. "none": no such
        // stack on screen.
        internal static string HarnessCellOf(string key)
        {
            CellView at = null;
            int total = 0;
            foreach (Plate plate in ShownPlates())
            {
                if (plate.IsLoadout || plate.Column != 0)
                {
                    continue;
                }
                for (int c = 0; c < plate.Shown && c < plate.Cells.Count; c++)
                {
                    CellView cell = plate.Cells[c];
                    if (cell.Slot != null && cell.Slot.itemKey == key)
                    {
                        total += cell.Slot.stack;
                        if (at == null) { at = cell; }
                    }
                }
            }
            string hover = _leatherHover != null && _leatherHover.Slot != null
                && !string.IsNullOrEmpty(_leatherHover.Slot.itemKey) ? _leatherHover.Slot.itemKey : "-";
            if (at == null)
            {
                return "none total=0 hover=" + hover;
            }
            Canvas canvas = at.Rect.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.rootCanvas.worldCamera : null;
            Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, at.Rect.TransformPoint(at.Rect.rect.center));
            return Mathf.RoundToInt(s.x) + "," + Mathf.RoundToInt(Screen.height - s.y)
                + " stack=" + at.Slot.stack + " total=" + total + " fav=" + (Favourites.IsFavourite(at.Slot) ? "yes" : "no")
                + " hover=" + hover;
        }

        internal static string HarnessHome()
        {
            if (HandEmpty() || _grabSource == null)
            {
                return "hand empty";
            }
            LeftClick(_grabSource);
            return HandEmpty() ? "home" : "still held";
        }

        // For the harness, read-only: what the hand holds and what owns the
        // pointer. hand: the game's own cursor item (inv.hoverSlot), key x count,
        // and where it was taken from. drag: our held-button gestures. build: the
        // game's placement mode. use: an item picked for use (inv.useSlotID).
        // open: Island UI's windows on screen; focus: who the Inventory deals with.
        internal static string HoldState()
        {
            ManagersScript mn = _mn != null ? _mn : Object.FindObjectOfType<ManagersScript>();
            InventoryManager inv = mn != null ? mn.inventory : null;
            if (inv == null || inv.hoverSlot == null)
            {
                return "no inventory";
            }
            var sb = new System.Text.StringBuilder();
            ItemSlot held = inv.hoverSlot;
            if (held.gameObject.activeSelf)
            {
                sb.Append("hand=").Append(string.IsNullOrEmpty(held.itemKey) ? "?" : held.itemKey)
                    .Append('x').Append(held.stack);
                Plate from = _grabSource != null ? PlateOf(_grabSource) : null;
                sb.Append(" from=").Append(_heldOffGround ? "ground"
                    : from != null && from.Container != null ? from.Container.name
                    : _grabSource != null ? "cell" : "-");
            }
            else
            {
                sb.Append("hand=empty");
            }
            sb.Append(" drag=");
            int drags = sb.Length;
            if (IsDragging) sb.Append("cell,");
            if (SheetDragging) sb.Append("sheet,");
            if (BoardDragging) sb.Append("board,");
            if (ActionBar.IsDragging) sb.Append("bar,");
            if (sb.Length == drags) sb.Append('-'); else sb.Length--;
            sb.Append(" build=").Append(mn.buildMN != null && mn.buildMN.nowBuild ? "on" : "off");
            sb.Append(" use=").Append(inv.useSlotID);
            sb.Append(" onUI=").Append(mn.gameMN != null && mn.gameMN.OnUI ? "yes" : "no");
            sb.Append(" open=");
            int opens = sb.Length;
            if (IsOpen) sb.Append("inventory,");
            if (BrowserShell.Active) sb.Append("browser,");
            if (SettingsWindow.IsOpen) sb.Append("settings,");
            if (SplitDialog.IsOpen) sb.Append("split,");
            if (NameEdit.Open) sb.Append("name,");
            if (TalkBubble.IsOpen) sb.Append("talk,");
            if (DevConsole.IsOpen) sb.Append("console,");
            if (sb.Length == opens) sb.Append('-'); else sb.Length--;
            sb.Append(" typing=").Append(FilterInput.AnyFocused ? "yes" : "no");
            object focus = mn.gameMN != null ? Focus() : null;
            sb.Append(" focus=").Append(focus == null ? "-"
                : focus is Component c && c != null ? c.name : focus.GetType().Name);
            return sb.ToString();
        }

        // The real "is the pointer over UI" answer - gameMN.OnUI is forced true for
        // the length of a drag (DragOwnsThePointer). Our marker draws no raycasts,
        // so the pointer over it is still "over the world" here.
        private static bool OverUI()
        {
            EventSystem events = EventSystem.current;
            return events != null && events.IsPointerOverGameObject();
        }

        // Who a held item would go to, by name, for the hints that teach the drop:
        // the target when it is a person the window may name (D89), else null.
        internal static string GiveName()
        {
            CommonStates who = Focus() as CommonStates;
            return who == null || Hostile(who) || string.IsNullOrEmpty(who.charaName)
                ? null : who.charaName;
        }

        // THE OFFER: food, a drink or a consumable in hand and a person in walking
        // distance targeted. Their indicator lights up as the place it can be
        // dropped - UI, above the clutter of a camp - and the words come only at
        // the cursor, over it. Giving is a drop (D141), and a drop nobody knows
        // about is a feature nobody has: the first report after 0.3.0 was a potion
        // spent on yourself by a player who never found it. (A text slip over the
        // target dock came first and read poorly; the dock was a drop place too,
        // until a release beside the bags gave an item away - now only its
        // portrait is, Forgejo #89.)
        private static bool GiftOffered(CommonStates who)
        {
            return who != null && _mn != null && !HandEmpty() && _grabSource != null
                && !LiftedFromLoadout() && CanReceive(who)
                && (InReach(who) || CanWalkTo(who)) && HeldIsGift();
        }

        // WHO AN ITEM CAN BE USED ON: whom vanilla would have let you, which is
        // whoever its click opens a menu for (PlayerMove.InteractNPC) - a living
        // person (charaType 1) who has not turned on you, or a shopkeeper (2).
        // An animal, an enemy or a boss (10, 11, 100) is attacked or searched
        // instead, and vanilla's use refuses the knocked out and the dead (caution
        // 40). Every drop place asks this, the world and the windows alike.
        private static bool CanReceive(CommonStates who)
        {
            if (who == null || who.dead != 0 || who.life <= 0.0
                || (_mn != null && _mn.gameMN != null && _mn.gameMN.pMove != null
                    && ReferenceEquals(who, _mn.gameMN.pMove.common)))
            {
                return false;
            }
            return (who.charaType == 1 && (who.debuff == null || who.debuff.discontent != 4))
                || who.charaType == 2;
        }

        private static void PaintOfferRing(CommonStates who)
        {
            PaintRing(ref _offerRing, ref _offerRingSprite, "IslandUI_OfferRing",
                who != null ? who.transform : null, OfferGold, PersonRadius);
        }

        // The target, when the pointer is on its marker (the medallion, the plate,
        // its footer) - null otherwise.
        private static CommonStates MarkerUnderPointer()
        {
            if (_unitFor == null || _markerHit == null || !_markerHit.gameObject.activeInHierarchy)
            {
                return null;
            }
            return RectTransformUtility.RectangleContainsScreenPoint(_markerHit.rectTransform, Input.mousePosition, null)
                ? _unitFor : null;
        }

        // THE PERSON IN THE WORLD, picked as Tab picks (D159) so a drop and a click
        // agree on who is meant: whose drawn shape the pointer is ON - near is not
        // enough, a drop in a crowd must not guess - and the target first where
        // shapes overlap, else the smallest. One who can take the item wins over
        // one who cannot; one who cannot is still returned, so the badge can say
        // so and the release does not throw the item on the ground.
        private static CommonStates PersonInWorld()
        {
            Camera world = Camera.main;
            PlayerMove p = _mn.gameMN.pMove;
            if (world == null || p == null)
            {
                return null;
            }
            Vector2 cursor = Input.mousePosition;
            if (!PointerGround(world, p, cursor, out Vector3 point))
            {
                return null;
            }
            Collider[] hits = Physics.OverlapSphere(point, TabRadius, LayerMask.GetMask("NPC"));
            CommonStates best = null;
            float bestArea = float.MaxValue;
            bool bestTakes = false;
            for (int i = 0; i < hits.Length; i++)
            {
                if (!(TargetableAt(hits[i].gameObject, p) is CommonStates who)
                    || !ScreenShape(world, who, out Rect shape) || !shape.Contains(cursor))
                {
                    continue;
                }
                bool takes = CanReceive(who);
                if (takes && ReferenceEquals(who, _unitFor))
                {
                    return who;
                }
                float area = shape.width * shape.height;
                if ((takes && !bestTakes) || (takes == bestTakes && area < bestArea))
                {
                    best = who;
                    bestArea = area;
                    bestTakes = takes;
                }
            }
            return best;
        }

        // What a person can be given by a drop: what is eaten, drunk or used up.
        // Equipment dropped on someone dresses them, which their loadout says.
        private static bool HeldIsGift()
        {
            return IsGift(_mn.inventory != null ? _mn.inventory.hoverSlot : null);
        }

        private static bool IsGift(ItemSlot slot)
        {
            ItemData data = slot != null && !string.IsNullOrEmpty(slot.itemKey) && _mn.itemMN != null
                ? _mn.itemMN.FindItem(slot.itemKey) : null;
            return data != null && (data.itemType == ItemData.ItemType.Food
                || data.itemType == ItemData.ItemType.Bottle
                || data.itemType == ItemData.ItemType.Consumables);
        }

        // What a person can do something with: eat it, drink it, use it up or wear
        // it. The rest goes in their bag.
        private static bool Usable(ItemSlot slot)
        {
            ItemData data = slot != null && !string.IsNullOrEmpty(slot.itemKey) && _mn.itemMN != null
                ? _mn.itemMN.FindItem(slot.itemKey) : null;
            return data != null && (IsGift(slot) || ItemUse.IsEquipType(data));
        }

        // Whose roster strip is under the pointer; null over anything else. The
        // bag window and the sheet were drop places too, the whole of their frames,
        // until a release beside a cell gave the item away (Forgejo #89).
        private static CommonStates RosterUnderPointer(Camera cam)
        {
            Vector2 mouse = Input.mousePosition;
            for (int i = 0; i < SheetPlates.Count; i++)
            {
                Plate plate = SheetPlates[i];
                if (plate == null || !plate.IsRoster || !(plate.Owner is CommonStates owner)
                    || !plate.Window.Go.activeInHierarchy || ClippedAway(plate, cam))
                {
                    continue;
                }
                if (RectTransformUtility.RectangleContainsScreenPoint(plate.Window.Rect, mouse, cam))
                {
                    return owner;
                }
            }
            return null;
        }

        // THE PORTRAIT ON THE TARGET DOCK (Forgejo #89): the card itself, not the
        // dock around it. The dock sits on the action bar and under the bags, where
        // an item is moved about all the time, and a release a little off its mark
        // there gave the item away - so the dock stays out, and only the face is a
        // place to drop on. The person's, while they are the dock's; a thing's
        // card is not, and the favourite's star on the corner keeps its click.
        private static CommonStates PortraitUnderPointer()
        {
            if (_unitFor == null || _unitThing != null || _animeIdentity == null
                || !_animeIdentity.gameObject.activeInHierarchy || OnCardStar
                || !ReferenceEquals(Focus(), _unitFor))
            {
                return null;
            }
            return RectTransformUtility.RectangleContainsScreenPoint(_animeIdentity.rectTransform, Input.mousePosition, null)
                ? _unitFor : null;
        }

        // A chest's own window, for the one item that acts on a chest (pocket_01).
        private static InventorySlot ChestUnderPointer(Camera cam)
        {
            if (!(_target is InventorySlot chest) || !HeldIs("pocket_01"))
            {
                return null;
            }
            int frame = _groupFrame[GroupCharacter];
            return frame >= 0 && frame < Plates.Count && Plates[frame].Window.Go.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(Plates[frame].Window.Rect, Input.mousePosition, cam)
                ? chest : null;
        }

        private static bool HeldIs(string key)
        {
            ItemSlot hand = _mn.inventory != null ? _mn.inventory.hoverSlot : null;
            return hand != null && hand.itemKey == key;
        }

        // The stack goes back where it came from, and the item is used from there
        // through the one dispatcher (ItemUse), aimed at them - so staging, equipment
        // and vanilla's own refusals behave exactly as a right-click does on you.
        private static void UseHeldOn(CommonStates who, InventorySlot chest, int uses)
        {
            if (who != null && !Usable(_mn.inventory.hoverSlot))
            {
                PutHeldInBag(who, uses);
                return;
            }
            CellView source = _grabSource;
            if (!PutBack(source, out bool mine))
            {
                return;
            }
            if (who != null)
            {
                GiveFrom(who, source, mine, uses);
                return;
            }
            Done(UsePocket(chest, source.Slot, source.VanillaSlotId, mine));
        }

        // The one item that acts on a chest: the game's use, aimed at it.
        private static bool UsePocket(InventorySlot chest, ItemSlot slot, int vanillaSlotId, bool mine)
        {
            VanillaContainerUI.PocketDrop = chest;
            try
            {
                return ItemUse.Use(_mn, slot, vanillaSlotId, use => ItemUse.OnYou(_mn, use), mine);
            }
            finally
            {
                VanillaContainerUI.PocketDrop = null;
            }
        }

        // the stack back in its cell, and whether the cell is one of yours
        private static bool PutBack(CellView source, out bool mine)
        {
            mine = false;
            LeftClick(source);
            if (!HandEmpty() || source.Slot == null || string.IsNullOrEmpty(source.Slot.itemKey))
            {
                return false;   // it could not go back (the cell filled meanwhile): keep it in hand
            }
            Plate plate = PlateOf(source);
            CommonStates sourceOwner = plate != null ? plate.Owner : null;
            mine = sourceOwner == null || ReferenceEquals(sourceOwner, _mn.gameMN.pMove.common);
            return true;
        }

        // THE STACK STAYS IN YOUR HAND. One of it is given, or `uses` of it with Shift;
        // the rest comes back to the cursor - at once on a refusal, and once the one
        // has left on a give (Relift) - so a stack of ten can be handed round a camp
        // one by one, and the flight always starts where the hand is. `cell` is the
        // cell the stack was put back into for the use. Without `relift` it stays
        // there: a Ctrl+right-click (TargetUse) never had it in hand.
        private static void GiveFrom(CommonStates who, CellView cell, bool mine, int uses, bool relift = true)
        {
            ItemSlot slot = cell.Slot;
            int vanillaSlotId = cell.VanillaSlotId;
            string key = slot.itemKey;
            ItemData item = _mn.itemMN != null ? _mn.itemMN.FindItem(key) : null;   // before the stack goes
            bool consumed = IsGift(slot);   // worn, it is a transfer, and does not fly
            int before = CountHeld(key, slot);
            // A REFUSAL IS SAID INSIDE THE CALL: vanilla raises its caution before
            // the first yield of the use (the collapsed, a perfume that does
            // nothing), so a caution during the call is the refusal, at once. Unless
            // some of it went: several uses can end on one, and what left has left.
            int cautions = CautionsRaised;
            bool fired = ItemUse.UseMany(_mn, slot, vanillaSlotId, use => ItemUse.OnThem(_mn, who, use), mine, uses);
            bool refused = !fired || (CautionsRaised != cautions && CountHeld(key, slot) >= before);
            Plugin.Log.LogInfo("Drop: " + key + " used on " + who.charaName + (refused ? " (refused)" : ""));
            if (refused)
            {
                if (!fired && _mn.eventMN != null)
                {
                    _mn.eventMN.StartCoroutine(_mn.eventMN.GoCaution(34));
                }
                // back in the hand, for another try - as a failed drop leaves it
                if (relift)
                {
                    Relift(cell, key);
                }
                _nextRefresh = 0f;
                Refresh();
                return;
            }
            // THE TARGET STAYS WHO IT WAS. A give used to make the recipient the
            // target; but acting on someone is not choosing them - in a fight you
            // act on what is not your target all the time - and handing a stack
            // round a camp moved the target with every one. The flight says who
            // got it.
            FlyTo(who, item, cell, before, relift, consumed);
            Done(true);
        }

        // Every caution vanilla raises, counted (TargetPatches): GiveFrom reads a
        // change across its call as the use's refusal.
        internal static int CautionsRaised;

        // THE ITEM FLIES TO THEM: the quick-stack's flight (ItemFlight), from the
        // cursor - where the hand is, the rest of the stack back on it - to the
        // middle of their drawn body. "-1" in vanilla's own format: it left your bags.
        //
        // ONLY WHEN IT LEFT. A use that was fired is not a use that took: vanilla
        // refuses inside the call (a perfume on someone it does nothing for, the
        // collapsed - "Cannot be used for collapsed NPC") and keeps the item, and a
        // flight then said the opposite of the caution under it. Most uses spend
        // the item at once; a consumable's coroutine can spend it a few frames
        // later, so the count is watched for a moment before the flight is let go -
        // and before the rest is lifted back: lifted sooner, the coroutine would
        // spend from an emptied slot.
        private static void FlyTo(CommonStates who, ItemData item, CellView cell, int before, bool relift, bool fly)
        {
            UIManager ui = _mn.uiMN;
            // StartCoroutine throws on an inactive behaviour
            if (ui == null || !ui.isActiveAndEnabled || item == null || who == null)
            {
                if (relift)
                {
                    Relift(cell, item != null ? item.name : null);
                }
                return;
            }
            ui.StartCoroutine(FlyWhenSpent(ui, who, item, cell, cell.Slot, before, relift, fly));
        }

        private static IEnumerator FlyWhenSpent(UIManager ui, CommonStates who, ItemData item, CellView cell,
            ItemSlot source, int before, bool relift, bool fly)
        {
            float until = Time.unscaledTime + SpentWithin;
            while (CountHeld(item.name, source) >= before)
            {
                if (Time.unscaledTime > until)
                {
                    if (relift)
                    {
                        Relift(cell, item.name);
                    }
                    yield break;   // it never left: back in the hand, no flight
                }
                yield return null;
            }
            int spent = before - CountHeld(item.name, source);   // before the hand takes the rest
            if (relift)
            {
                Relift(cell, item.name);
            }
            if (fly && who != null)
            {
                FlyTo(ui, item, spent, who);
            }
        }

        // SEVERAL LEFT, SEVERAL FLY: one tile each, no count, each tile is one item
        // and not a stack (GivePile). `to` is what ScreenShape takes: a person, or a
        // thing's GameObject.
        private static void FlyTo(UIManager ui, ItemData item, int spent, object to)
        {
            Camera world = Camera.main;
            if (world != null && ScreenShape(world, to, out Rect body))
            {
                FlyToScreen(ui, item, spent, body.center);
            }
        }

        private static void FlyToScreen(UIManager ui, ItemData item, int spent, Vector2 toScreen)
        {
            // StartCoroutine throws on an inactive behaviour
            if (ui == null || !ui.isActiveAndEnabled)
            {
                return;
            }
            RectTransform canvasRect = ItemFlight.RootCanvas(ui, out Camera uiCam);
            if (canvasRect != null)
            {
                GivePile.Launch(ui, canvasRect, uiCam, item, spent, toScreen);
            }
        }

        private const float SpentWithin = 0.5f;

        // The rest of the stack back onto the cursor: from the cell it was used
        // from, or - when the use staged it through the Shared Bag and left the
        // remainder there - from a cell of yours holding the same item. Never over
        // something the hand took up meanwhile.
        private static void Relift(CellView cell, string key)
        {
            if (string.IsNullOrEmpty(key) || _mn == null || !HandEmpty())
            {
                return;
            }
            if (cell != null && cell.Slot != null && cell.Slot.itemKey == key)
            {
                LeftClick(cell);
                return;
            }
            CommonStates you = _mn.gameMN != null && _mn.gameMN.pMove != null ? _mn.gameMN.pMove.common : null;
            foreach (Plate plate in Plates)
            {
                if (plate.Owner != null && !ReferenceEquals(plate.Owner, you))
                {
                    continue;
                }
                foreach (CellView c in plate.Cells)
                {
                    if (c.Slot != null && c.Slot.itemKey == key && !plate.IsLoadout)
                    {
                        LeftClick(c);
                        return;
                    }
                }
            }
        }

        // How many of `key` you hold where a give takes it from: the Shared Bag,
        // your own bag (staging may have moved it into either), and the cell it
        // came from when that is someone else's.
        internal static int CountHeld(string key, ItemSlot source)
        {
            int n = 0;
            InventoryManager inv = _mn != null ? _mn.inventory : null;
            for (int i = 0; inv != null && i < inv.baseCount && i < inv.itemSlot.Length; i++)
            {
                n += Count(inv.itemSlot[i], key);
            }
            CommonStates you = _mn != null && _mn.gameMN != null && _mn.gameMN.pMove != null ? _mn.gameMN.pMove.common : null;
            ItemSlot[] bag = you != null && you.bag != null ? you.bag.slots : null;
            bool seen = false;
            for (int i = 0; bag != null && i < bag.Length; i++)
            {
                n += Count(bag[i], key);
                seen |= ReferenceEquals(bag[i], source);
            }
            for (int i = 0; inv != null && i < inv.baseCount && i < inv.itemSlot.Length; i++)
            {
                seen |= ReferenceEquals(inv.itemSlot[i], source);
            }
            return seen ? n : n + Count(source, key);
        }

        private static int Count(ItemSlot slot, string key)
        {
            return slot != null && slot.itemKey == key ? slot.stack : 0;
        }

        private static void Done(bool done)
        {
            if (!done && _mn.eventMN != null)
            {
                _mn.eventMN.StartCoroutine(_mn.eventMN.GoCaution(34));
            }
            _nextRefresh = 0f;
            Refresh();
        }

        // GIVING FROM AFAR. A drop on someone out of reach walks you over and
        // gives it the frame you are in reach. The stack stays on the cursor for the
        // walk, and the give at the end is a drop's own (UseHeldOn), so it flies from
        // the cursor and the rest stays in hand. Vanilla does the walking:
        // pMove.target is their interaction collider, as a click leaves it, and the
        // give lands at reach (3 m), before vanilla's own arrival at 1 m
        // (InteractNPC, which would open their menu). Anything that takes the walk
        // away - WASD, a click elsewhere, a new target - ends it with the item still
        // in hand, and so does the item leaving the hand. Across the map is not "out
        // of reach" but away: a roster strip of someone far off still says so.
        private sealed class WalkGive
        {
            public CommonStates Who;
            public bool ToBox;         // to a food box, Box, not to Who (DropFood.cs)
            public InventorySlot Box;
            public string Key;
            public GameObject Aim;
            public float Until;
            public int Uses;   // as asked on the release: Shift may be let go on the way
        }

        private static WalkGive _walkGive;
        private const float WalkGiveMax = 20f;
        private const float WalkGiveSeconds = 20f;

        private static bool CanWalkTo(CommonStates who)
        {
            PlayerMove p = _mn.gameMN.pMove;
            return p != null && who != null && who.nMove != null && CanReceive(who)
                && (who.transform.position - p.transform.position).sqrMagnitude <= WalkGiveMax * WalkGiveMax;
        }

        private static void WalkThenGive(CommonStates who, int uses)
        {
            ItemSlot hand = _mn.inventory.hoverSlot;
            GameObject aim = InteractCollider(who);
            _mn.gameMN.pMove.target = aim;
            _walkGive = new WalkGive
            {
                Who = who, Key = hand.itemKey, Aim = aim, Until = Time.unscaledTime + WalkGiveSeconds, Uses = uses,
            };
            Plugin.Log.LogInfo("Drop: walking to " + who.charaName + " to give " + _walkGive.Key);
        }

        // what a click on them leaves in pMove.target: the layer-14 child collider
        // PlayerMove.InteractNPC reads its NPCMove through
        private static GameObject InteractCollider(CommonStates who)
        {
            foreach (Collider c in who.GetComponentsInChildren<Collider>())
            {
                if (c.gameObject.layer == 14 && c.transform.parent == who.transform)
                {
                    return c.gameObject;
                }
            }
            return who.gameObject;
        }

        internal static void TickWalkGive(ManagersScript mn)
        {
            WalkGive w = _walkGive;
            if (w == null)
            {
                return;
            }
            _mn = mn;
            PlayerMove p = mn != null && mn.gameMN != null ? mn.gameMN.pMove : null;
            string why = p == null ? "no player"
                : !ReferenceEquals(p.target, w.Aim) ? "the walk was taken over"
                : (w.ToBox ? w.Box == null || !w.Box.gameObject.activeInHierarchy
                    : w.Who == null || !w.Who.gameObject.activeInHierarchy || !CanReceive(w.Who)) ? "they can no longer take it"
                : !StillHeld(w.Key) ? "the item left the hand"
                : Time.unscaledTime > w.Until ? "too long on the way"
                : null;
            if (why != null)
            {
                _walkGive = null;
                Plugin.Log.LogInfo("Drop: the walk to give " + w.Key + " ended - " + why);
                return;
            }
            if (!(w.ToBox ? ReachRule.Live(mn, w.Box) : ReachRule.Live(mn, w.Who)))
            {
                return;
            }
            Arrive(p, w);
        }

        private static bool StillHeld(string key)
        {
            return !HandEmpty() && _grabSource != null && _mn.inventory.hoverSlot.itemKey == key;
        }

        // arrived: vanilla's walk ends here, not at its 1 m menu, and the give is a
        // drop's own - the stack held, one of it given
        private static void Arrive(PlayerMove p, WalkGive w)
        {
            _walkGive = null;
            p.target = null;
            if (StillHeld(w.Key))
            {
                if (w.ToBox)
                {
                    FillBoxFromHand(w.Box, w.Uses);
                }
                else
                {
                    UseHeldOn(w.Who, null, w.Uses);
                }
            }
        }

        // For the patch on PlayerMove.InteractNPC: vanilla arrived before reach
        // did (it should not - reach is wider) - the give, not their menu.
        internal static bool ArrivedToGive(PlayerMove p)
        {
            WalkGive w = _walkGive;
            if (w == null || p == null || !ReferenceEquals(p.target, w.Aim))
            {
                return false;
            }
            Arrive(p, w);
            return true;
        }
    }
}
