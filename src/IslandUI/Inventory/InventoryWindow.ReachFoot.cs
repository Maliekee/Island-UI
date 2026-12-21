using System.Collections.Generic;
using IslandUI.UI;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    // The pinned foot reserves space for the two controls. The underlying
    // transfers still operate on the live scan, independent of display order.
    internal static partial class InventoryWindow
    {
        private static GameObject _reachFoot;
        private static KitTooltip _reachFootTip;
        private static bool _reachFootBound;
        private static Image _footRule;
        private static readonly string[] ReachVerbWords = { "All in", "Stack", "All out" };

        private static string ReachVerbLabel(int which)
        {
            bool filtered = SlotFilter.Vicinity.Active;
            switch (which)
            {
                case 0: return filtered ? Shared.Loc.Get("reach.store_matches", "Store matches")
                    : Shared.Loc.Get("reach.store", "Store all");
                case 1: return Shared.Loc.Get("reach.stack", "Stack");
                default: return filtered ? Shared.Loc.Get("reach.take_matches", "Take matches")
                    : Shared.Loc.Get("reach.take", "Take all");
            }
        }

        private static void EnsureReachFoot()
        {
            if (_reachFoot != null) { return; }
            _reachFoot = Owned.New("ReachFoot");
            _reachFoot.transform.SetParent(_root.transform, false);
            _footRule = Theme.KitImage(_reachFoot.transform, "Rule", "kit_cross", 0, Facelift.VicFootRule);
            _footRule.sprite = null;
            _footRule.type = Image.Type.Simple;
            BuildVicControls();
            _reachFoot.SetActive(false);
        }

        // a chip's name and what it covers, read at use
        private static string FootChipLabel(ContainerPolicy.Family family)
        {
            switch (family)
            {
                case ContainerPolicy.Family.Materials: return Shared.Loc.Get("reach.chip.materials", "Material storages");
                case ContainerPolicy.Family.Chests: return Shared.Loc.Get("reach.chip.chests", "Chests and boxes");
                case ContainerPolicy.Family.Breeding: return Shared.Loc.Get("reach.chip.breeding", "Cages, traps, planters");
                case ContainerPolicy.Family.Benches: return Shared.Loc.Get("reach.chip.benches", "Workbench strips");
                case ContainerPolicy.Family.Bags: return Shared.Loc.Get("reach.chip.bags", "Your people's bags");
                case ContainerPolicy.Family.Bodies: return Shared.Loc.Get("reach.section.bodies", "Bodies");
                case ContainerPolicy.Family.Harvest: return Shared.Loc.Get("reach.section.harvest", "Harvest");
                default: return Shared.Loc.Get("reach.section.ground", "Ground");
            }
        }

        private static string FootChipAbout(ContainerPolicy.Family family)
        {
            switch (family)
            {
                case ContainerPolicy.Family.Materials: return Shared.Loc.Get("reach.chip.materials.help", "The storages a workbench counts as its own stock.");
                case ContainerPolicy.Family.Chests: return Shared.Loc.Get("reach.chip.chests.help", "Wooden and iron chests, boxes, the mine's output.");
                case ContainerPolicy.Family.Breeding: return Shared.Loc.Get("reach.chip.breeding.help", "Cages, traps and planters outside the Harvest group.");
                case ContainerPolicy.Family.Benches: return Shared.Loc.Get("reach.chip.benches.help", "Each workbench's own ten-slot strip.");
                case ContainerPolicy.Family.Bags: return Shared.Loc.Get("reach.chip.bags.help", "The bags of the people you employ, within reach.");
                case ContainerPolicy.Family.Bodies: return Shared.Loc.Get("reach.chip.bodies.help", "Pockets of the downed and the dead.");
                case ContainerPolicy.Family.Harvest: return Shared.Loc.Get("reach.chip.harvest.help", "Hives, coops, fish traps, herb and mushroom farms.");
                default: return Shared.Loc.Get("reach.chip.ground.help", "Loose items lying on the ground.");
            }
        }

        // At the start of every rebind: the plate it sat in may be handed to
        // something else, and only BindReachFoot puts it back.
        private static void HideReachFoot()
        {
            _reachFootBound = false;
            if (_vicHead != null) { _vicHead.gameObject.SetActive(false); }
            if (_reachFoot != null && _reachFoot.activeSelf)
            {
                _reachFoot.SetActive(false);
            }
            if (_reachFootTip != null && _reachFootTip.Visible)
            {
                _reachFootTip.Hide();
            }
        }

        // Bound BEFORE the spacer, so the column's bottom-up stack puts it under
        // the list, at the window's foot.
        private static void BindReachFoot(float width)
        {
            EnsureReachFoot();
            Plate plate = TakePlate();
            plate.Column = ReachColumn;
            plate.Group = GroupReach;
            plate.Container = null;
            plate.Owner = null;
            plate.Prop = null;
            plate.IsGroupFrame = false;
            plate.IsTitle = false;
            _lastGroupBound = GroupReach;
            _prevMemberLoadout = false;
            _prevMemberShared = false;
            plate.Shown = 0;
            plate.Cols = 0;
            plate.LaidOutCols = -1;
            HideCells(plate);
            for (int i = 0; i < plate.TypeIcons.Count; i++)
            {
                if (plate.TypeIcons[i].gameObject.activeSelf)
                {
                    plate.TypeIcons[i].gameObject.SetActive(false);
                }
            }
            if (plate.Header.gameObject.activeSelf)
            {
                plate.Header.gameObject.SetActive(false);
            }
            for (int i = 0; plate.Rows != null && i < plate.Rows.Count; i++)
            {
                if (plate.Rows[i].Go.activeSelf) { plate.Rows[i].Go.SetActive(false); }
            }
            plate.RowsShown = 0;
            plate.Back.enabled = false;
            plate.Edge.enabled = false;

            var rect = (RectTransform)_reachFoot.transform;
            if (rect.parent != plate.Window.Content)
            {
                rect.SetParent(plate.Window.Content, false);
            }
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            float h = VicFootH;
            Theme.Place(_footRule, -10f * VicPx, 0f, 760f * VicPx, VicPx);
            LayoutVicFoot(width);
            plate.Height = h;
            plate.Window.Rect.sizeDelta = new Vector2(width, h);
            Theme.Place(plate.Window.Content, 0f, 0f, width, h);
            plate.LaidOutW = width;
            plate.LaidOutH = h;
            _lastColumnWidth[ReachColumn] = Mathf.Max(_lastColumnWidth[ReachColumn], width);
            if (!plate.Window.Go.activeSelf)
            {
                plate.Window.Go.SetActive(true);
            }
            if (!_reachFoot.activeSelf)
            {
                _reachFoot.SetActive(true);
            }
            _reachFootBound = true;
        }

        private static Sprite FootChipArt(FootChip chip)
        {
            // the people's bags wear the dock's backpack, the button of your own bag
            if (chip.Art == null)
            {
                return AnimeHud.Icon("bag") ?? OwnBagIcon;
            }
            if (chip.Art.StartsWith("kit_"))
            {
                return Theme.Kit(chip.Art, 0);
            }
            ItemData d = _mn != null && _mn.itemMN != null ? _mn.itemMN.FindItem(chip.Art) : null;
            return d != null && d.itemSprite != null ? d.itemSprite : Theme.FindSprite(chip.Art);
        }

        // The view flips; the containers do not. The scroll stays pinned to the
        // holder it was on (_reachAnchor), which the next layout restores.
        private static void ToggleCompact()
        {
            Settings.VicinityCompact.Value = !Settings.VicinityCompact.Value;
            _forceRefresh = true;
            _nextRefresh = 0f;
            Refresh();
        }

        // For the harness: the compact toggle, as a click would press it
        internal static bool ReachCompact(bool on)
        {
            if (!_reachFootBound)
            {
                return false;
            }
            if (on != Settings.VicinityCompact.Value)
            {
                ToggleCompact();
            }
            return true;
        }

        private static string FootChipHelp(FootChip chip)
        {
            bool bulk = chip.Family == ContainerPolicy.Family.Materials || chip.Family == ContainerPolicy.Family.Chests;
            string reach = bulk ? Shared.Loc.Get("reach.chip.bulk", "{0} · {1} · {2} reach it.", ReachVerbLabel(0), ReachVerbLabel(1), ReachVerbLabel(2))
                : chip.Family == ContainerPolicy.Family.Harvest ? Shared.Loc.Get("reach.chip.harvest", "{0} takes the harvest; the rest by hand.", ReachVerbLabel(2))
                : chip.Family == ContainerPolicy.Family.Ground || chip.Family == ContainerPolicy.Family.Bodies ? ReachVerbLabel(2)
                : Shared.Loc.Get("reach.chip.by_hand", "Listed; move things by hand.");
            string label = FootChipLabel(chip.Family);
            string about = FootChipAbout(chip.Family);
            bool sweep = ContainerPolicy.SweepBound && ContainerPolicy.CanStack(chip.Family);
            ContainerPolicy.FamilyMode mode = ContainerPolicy.Mode(chip.Family);
            if (mode == ContainerPolicy.FamilyMode.Hidden)
            {
                return "<b>" + label + "  ·  " + Shared.Loc.Get("reach.chip.hidden", "hidden") + "</b>\n" + about
                    + "\n" + Shared.Loc.Get("reach.chip.hidden.help", "Not listed here. Click to show.");
            }
            if (mode == ContainerPolicy.FamilyMode.Stack && sweep)
            {
                return "<b>" + label + "  ·  " + Shared.Loc.Get("reach.chip.shown_stack", "shown, quick-stack fills it") + "</b>\n" + about + "\n" + reach
                    + " " + Shared.Loc.Get("reach.chip.shown_stack.help", "The quick-stack key may deposit here too. Click to hide.");
            }
            return "<b>" + label + "  ·  " + Shared.Loc.Get("reach.chip.shown", "shown") + "</b>\n" + about + "\n" + reach
                + " " + (sweep ? Shared.Loc.Get("reach.chip.let_stack", "Click to let the quick-stack key fill it too.") : Shared.Loc.Get("reach.chip.click_hide", "Click to hide."));
        }

        private static string ReachVerbHelp(int which)
        {
            string only = SlotFilter.Vicinity.Active ? "\n" + Shared.Loc.Get("reach.only_filtered", "Only what matches the filter.") : "";
            switch (which)
            {
                case 0:
                    return "<b>" + ReachVerbLabel(0) + "</b>\n" + Shared.Loc.Get("reach.all_in.help", "Everything in your bags goes to the chests listed here: to one already holding it first, then the nearest with room. Favourites stay.") + only;
                case 1:
                    return "<b>" + ReachVerbLabel(1) + "</b>\n" + Shared.Loc.Get("reach.stack.help", "What a listed chest already holds goes to it. Favourites stay.") + only;
                case 2:
                    return "<b>" + ReachVerbLabel(2) + "</b>\n" + Shared.Loc.Get("reach.all_out.help", "Everything in the listed chests comes into your bags, nearest chest first, until they are full. Then the harvest: fish from the traps, eggs, honey, herbs and mushrooms.")
                        + " " + Shared.Loc.Get("reach.all_out.ground", "Then what lies on the ground, picked up as by hand.") + only;
            }
            return null;
        }

        // THE CHEST'S THREE, ACROSS THE VICINITY. Targets are what the window lists
        // of plain storage - chests and material storages in a family that is not
        // hidden, the one you have open included - nearest first. Cages, planters,
        // bench strips and people's bags are never a bulk move's destination
        // (ContainerPolicy.BulkTarget); All out also takes the breeding props'
        // harvest, as the game's Harvest job does (ContainerPolicy.HarvestSource). With the window filtered, only matching
        // items move: the filter is what the window is showing you.
        private static void ReachAct(int which)
        {
            InventoryManager inv = _mn != null ? _mn.inventory : null;
            if (inv == null || _mn.gameMN == null || _mn.gameMN.pMove == null
                || (inv.hoverSlot != null && inv.hoverSlot.gameObject.activeSelf))
            {
                return;
            }
            var targets = new List<InventorySlot>();
            ScanReach(targets);
            // All out also takes the harvest of the breeding props listed
            // (HarvestSource) - not one vanilla has open with its mirror live, whose
            // panel would write the old contents back on closing
            var harvest = new List<InventorySlot>();
            if (which == 2)
            {
                harvest.AddRange(targets);
                harvest.RemoveAll(c => !ContainerPolicy.HarvestSource(c)
                    || (VanillaContainerUI.MirrorsLive(inv) && ReferenceEquals(inv.tmpSubInventory, c)));
            }
            // ...and loots the bodies listed (All out did nothing beside a dead
            // native) - taking is what a body is for; nothing is ever
            // put INTO one by All in or Stack. Not one the game's own search has
            // open, whose mirror would write the pockets back on closing.
            var bodies = new List<InventorySlot>();
            if (which == 2)
            {
                bodies.AddRange(targets);
                bodies.RemoveAll(c => c == null || c.slots == null
                    || ContainerPolicy.FamilyOf(c) != ContainerPolicy.Family.Bodies
                    || (VanillaContainerUI.MirrorsLive(inv) && ReferenceEquals(inv.tmpSubInventory, c)));
            }
            // ...and picks up what lies loose on the ground (GroundPiles), each item
            // through the game's own pickup, as a body's pockets are emptied by hand
            var ground = new List<InventorySlot>();
            if (which == 2)
            {
                ground.AddRange(targets);
                ground.RemoveAll(c => c == null || c.slots == null || !GroundPiles.Is(c));
            }
            targets.RemoveAll(c => c == null || c.slots == null || !ContainerPolicy.BulkTarget(c));
            if (which == 2)
            {
                targets.AddRange(bodies);
            }
            if (targets.Count == 0 && harvest.Count == 0 && ground.Count == 0)
            {
                return;
            }
            FilterField filter = SlotFilter.Vicinity;
            bool filtered = filter.Active;
            CommonStates you = _mn.gameMN.pMove.common;
            ItemSlot[] yours = you != null && you.bag != null ? you.bag.slots : null;
            int moved = 0;
            var log = new List<QuickStack.Deposit>();
            if (which == 2)
            {
                for (int c = 0; c < targets.Count; c++)
                {
                    InventorySlot chest = targets[c];
                    for (int i = 0; i < chest.slots.Length; i++)
                    {
                        ItemSlot slot = chest.slots[i];
                        string key = slot != null ? slot.itemKey : null;
                        if (string.IsNullOrEmpty(key) || (filtered && !filter.Matches(_mn, key)))
                        {
                            continue;
                        }
                        int n = MoveStackOut(inv, slot, yours, out ItemData data);
                        if (n > 0 && QuickStackFlight.SourceOf(_mn, key, out Vector2 landing))
                        {
                            NoteReachFlight(log, data, chest, n, landing, reverse: true);
                        }
                        moved += n;
                    }
                }
                for (int c = 0; c < harvest.Count; c++)
                {
                    InventorySlot prop = harvest[c];
                    for (int i = 0; i < prop.slots.Length; i++)
                    {
                        ItemSlot slot = prop.slots[i];
                        string key = slot != null ? slot.itemKey : null;
                        if (!ContainerPolicy.IsHarvest(prop, key) || (filtered && !filter.Matches(_mn, key)))
                        {
                            continue;
                        }
                        int n = MoveStackOut(inv, slot, yours, out ItemData data);
                        if (n <= 0)
                        {
                            continue;
                        }
                        ContainerPolicy.AfterHarvest(_mn, prop, i);
                        if (QuickStackFlight.SourceOf(_mn, key, out Vector2 landing))
                        {
                            NoteReachFlight(log, data, prop, n, landing, reverse: true);
                        }
                        moved += n;
                    }
                }
                // the pickup shows its own notice, and refuses with its own caution:
                // at the first item a full bag leaves lying, the rest are left too,
                // so the caution is said once
                bool full = false;
                for (int c = 0; c < ground.Count && !full; c++)
                {
                    ItemSlot[] lying = (ItemSlot[])ground[c].slots.Clone();
                    for (int i = 0; i < lying.Length && !full; i++)
                    {
                        ItemSlot slot = lying[i];
                        if (!GroundPiles.IsLoose(_mn, slot) || (filtered && !filter.Matches(_mn, slot.itemKey)))
                        {
                            continue;
                        }
                        int n = GroundPiles.PickUp(_mn, slot);
                        full = n <= 0 && GroundPiles.IsLoose(_mn, slot);
                        moved += Mathf.Max(0, n);
                    }
                }
            }
            else
            {
                var sources = new List<ItemSlot>();
                for (int i = 0; i < inv.baseCount && i < inv.itemSlot.Length; i++)
                {
                    sources.Add(inv.itemSlot[i]);
                }
                if (yours != null)
                {
                    sources.AddRange(yours);
                }
                for (int s = 0; s < sources.Count; s++)
                {
                    ItemSlot src = sources[s];
                    string key = src != null ? src.itemKey : null;
                    if (string.IsNullOrEmpty(key) || Favourites.IsFavourite(src) || ToolBelt.IsHung(src)
                        || (filtered && !filter.Matches(_mn, key)))
                    {
                        continue;
                    }
                    bool seen = QuickStackFlight.SourceOf(_mn, key, out Vector2 from);
                    // like with like first, in whichever listed chest holds it...
                    for (int c = 0; c < targets.Count && !string.IsNullOrEmpty(src.itemKey); c++)
                    {
                        int n = MoveStack(inv, src, targets[c].slots, targets[c].slots.Length, true, out ItemData data);
                        if (n > 0 && seen)
                        {
                            NoteReachFlight(log, data, targets[c], n, from, reverse: false);
                        }
                        moved += n;
                    }
                    // ...and All in puts what is left in the nearest with room
                    for (int c = 0; which == 0 && c < targets.Count && !string.IsNullOrEmpty(src.itemKey); c++)
                    {
                        int n = MoveStack(inv, src, targets[c].slots, targets[c].slots.Length, false, out ItemData data);
                        if (n > 0 && seen)
                        {
                            NoteReachFlight(log, data, targets[c], n, from, reverse: false);
                        }
                        moved += n;
                    }
                }
            }
            Plugin.Log.LogInfo($"Vicinity {ReachVerbWords[which]}: {moved} item(s) across {targets.Count + harvest.Count} storage(s)"
                + (ground.Count > 0 ? $" and {ground.Count} pile(s) on the ground" : "")
                + (filtered ? " (filtered '" + filter.Query + "')" : ""));
            if (moved > 0)
            {
                for (int i = 0; i < inv.baseCount && i < inv.itemSlot.Length; i++)
                {
                    inv.StackTextChange(i);
                }
                if (_mn.npcMN != null)
                {
                    _mn.npcMN.CarryWeightCheck();
                }
                if (_mn.sound != null)
                {
                    _mn.sound.GoSound(195, _mn.inventory.transform.position);
                }
                _forceRefresh = true;
                _nextRefresh = 0f;
                // a looted body leaves the list (AddBodies lists only full pockets)
                _reachScanDirty = true;
                QuickStackFlight.Show(_mn, log);
            }
        }

        // One notice per item per chest, as the sweep's: a vicinity move lands in
        // several places, and NoteFlight's one-chest merge would credit the first.
        private static void NoteReachFlight(List<QuickStack.Deposit> log, ItemData item, InventorySlot storage,
            int count, Vector2 screen, bool reverse)
        {
            if (item == null || count <= 0)
            {
                return;
            }
            for (int i = 0; i < log.Count; i++)
            {
                if (log[i].Item == item && log[i].Storage == storage && log[i].Reverse == reverse)
                {
                    log[i].Count += count;
                    return;
                }
            }
            log.Add(new QuickStack.Deposit
            {
                Item = item, Storage = storage, Count = count, FromScreen = screen, Reverse = reverse,
            });
        }

        // For the harness: the foot's verbs by number, as a click would press them
        internal static bool ReachFootAct(int which)
        {
            if (!_reachFootBound || which < 0 || which > 2)
            {
                return false;
            }
            ReachAct(which);
            return true;
        }
    }
}
