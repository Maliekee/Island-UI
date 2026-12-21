using System.Collections.Generic;
using IslandUI.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    internal static partial class InventoryWindow
    {
        // Shared by the two rows and the menus. A press belongs to its original
        // key through release, even when a refresh rebinds the pooled foot.
        private sealed class VicKey
        {
            public Image Back, Glyph;
            public TextMeshProUGUI Word;
            public System.Action Click;
            public System.Func<string> Tip;
            public bool Lit, InMenu;
        }

        private sealed class FootChip
        {
            public ContainerPolicy.Family Family;
            public string Art;
            public VicKey Key;
            public Image Mark;
        }

        private static readonly List<VicKey> VicKeys = new List<VicKey>();
        private static readonly List<FootChip> FootChips = new List<FootChip>();
        private static RectTransform _vicHead;
        private static Image _vicSources, _vicMoves;
        private static VicKey _vicSourceKey, _vicNearest, _vicType, _vicCompact, _vicStack, _vicTransfers;
        private static VicKey _vicStore, _vicTake, _vicMenu, _vicPressed;
        private static TextMeshProUGUI _vicScope, _vicStoreNote, _vicTakeNote;
        private static int _vicEscapeFrame = -10;
        private static readonly Color VicDark = Theme.ParseColor("#432514", Color.black);

        private static VicKey VicButton(Transform parent, string name, string icon, System.Action click,
            float wordPx = 19f, bool menu = false)
        {
            Image back = Facelift.Make(parent, name, "vicinity-button-idle");
            back.raycastTarget = true;
            var key = new VicKey { Back = back, Click = click, InMenu = menu };
            if (icon != null)
            {
                key.Glyph = Theme.KitImage(back.transform, "Glyph", icon, 0, Facelift.VicInk);
                key.Glyph.preserveAspect = true;
            }
            if (wordPx > 0f)
            {
                key.Word = Facelift.Text(back.transform, "Label", true, wordPx, Facelift.VicInk,
                    menu ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center);
                key.Word.enableAutoSizing = true;
                key.Word.fontSizeMax = wordPx * VicPx;
                key.Word.fontSizeMin = wordPx * .65f * VicPx;
            }
            VicKeys.Add(key);
            return key;
        }

        private static void VicPlace(Component part, float x, float y, float w, float h)
        {
            RectTransform rect = Theme.Place(part, x * VicPx, y * VicPx, w * VicPx, h * VicPx);
            // Chevrons and transfer arrows rotate around their centres.
            if (part is Image image && image.preserveAspect)
            {
                rect.pivot = new Vector2(.5f, .5f);
                rect.anchoredPosition = new Vector2((x + w * .5f) * VicPx, -(y + h * .5f) * VicPx);
            }
        }

        private static void BuildVicControls()
        {
            VicKeys.Clear();
            FootChips.Clear();
            _vicHead = (RectTransform)Owned.New("VicinityControls").transform;
            _vicHead.SetParent(_root.transform, false);
            _vicHead.gameObject.SetActive(false);
            _vicSourceKey = VicButton(_vicHead, "Sources", "kit_chevron", () => OpenVicMenu(_vicSourceKey));
            _vicNearest = VicButton(_vicHead, "Nearest", "kit_vic_near", () => Settings.VicinityGroupByType.Value = false);
            _vicType = VicButton(_vicHead, "Type", "kit_bp_index", () => Settings.VicinityGroupByType.Value = true);
            _vicCompact = VicButton(_vicHead, "Compact", "kit_vic_compact", ToggleCompact, 0);
            _vicCompact.Tip = () => Settings.VicinityCompact.Value
                ? Shared.Loc.Get("reach.slots.show", "Show all slots")
                : Shared.Loc.Get("reach.slots.hide", "Hide empty slots");
            _vicType.Tip = _vicNearest.Tip = () => Shared.Loc.Get("settings.vicinity.group_type.help",
                "Keep bodies together, chests together and so on. The nearest comes first within each group.\nOff  nearest first across the whole list.\nOnly the display order changes.");
            VicPlace(_vicSourceKey.Back, 358, 17, 117, 38);
            VicPlace(_vicSourceKey.Word, 5, 0, 87, 38);
            VicPlace(_vicSourceKey.Glyph, 92, 12, 16, 14);
            VicPlace(_vicNearest.Back, 484, 17, 118, 38);
            VicPlace(_vicNearest.Glyph, 8, 8, 22, 22);
            VicPlace(_vicNearest.Word, 32, 0, 81, 38);
            VicPlace(_vicType.Back, 602, 17, 95, 38);
            VicPlace(_vicType.Glyph, 9, 8, 22, 22);
            VicPlace(_vicType.Word, 32, 0, 57, 38);
            VicPlace(_vicCompact.Back, 706, 17, 38, 38);
            VicPlace(_vicCompact.Glyph, 6, 6, 26, 26);

            Transform foot = _reachFoot.transform;
            _vicStack = VicButton(foot, "Stack", "kit_vic_arrow", () => ReachAct(1), 21);
            _vicStack.Lit = true;
            _vicStack.Tip = () => ReachVerbHelp(1);
            _vicTransfers = VicButton(foot, "Transfers", "kit_chevron", () => OpenVicMenu(_vicTransfers), 21);
            _vicScope = Facelift.Text(foot, "Scope", false, 17f, Facelift.VicCaption, TextAlignmentOptions.MidlineLeft);
            Theme.FitLanguage(_vicScope, 17f * VicPx);

            _vicSources = Theme.KitImage(_vicHead, "SourceMenu", "kit_vic_menu", 5, Color.white);
            _vicSources.raycastTarget = true;
            AddFootChip(ContainerPolicy.Family.Materials, "tent_spider");
            AddFootChip(ContainerPolicy.Family.Chests, "chest_01");
            AddFootChip(ContainerPolicy.Family.Breeding, "planter_01");
            AddFootChip(ContainerPolicy.Family.Benches, "bench_wood");
            AddFootChip(ContainerPolicy.Family.Bags, "kit_vic_people");
            AddFootChip(ContainerPolicy.Family.Bodies, "kit_emblem_skull");
            AddFootChip(ContainerPolicy.Family.Ground, "kit_vic_ground");
            AddFootChip(ContainerPolicy.Family.Harvest, "food_honey_01");
            VicPlace(_vicSources, 145, 60, 330, 14 + FootChips.Count * 51);
            _vicMoves = Theme.KitImage(_vicHead, "TransferMenu", "kit_vic_menu", 5, Color.white);
            _vicMoves.raycastTarget = true;
            _vicStore = VicButton(_vicMoves.transform, "Store", "kit_vic_arrow", () => ReachAct(0), 20, true);
            _vicTake = VicButton(_vicMoves.transform, "Take", "kit_vic_arrow", () => ReachAct(2), 20, true);
            _vicStore.Tip = () => ReachVerbHelp(0);
            _vicTake.Tip = () => ReachVerbHelp(2);
            _vicTake.Glyph.rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
            _vicStoreNote = VicNote(_vicStore, 7);
            _vicTakeNote = VicNote(_vicTake, 77);
            CloseVicMenu();
        }

        private static TextMeshProUGUI VicNote(VicKey key, float y)
        {
            VicPlace(key.Back, 7, y, 396, 69);
            VicPlace(key.Glyph, 12, 23, 23, 23);
            VicPlace(key.Word, 46, 6, 340, 26);
            var note = Facelift.Text(key.Back.transform, "Scope", false, 16f, Facelift.VicCount,
                TextAlignmentOptions.MidlineLeft);
            note.enableWordWrapping = true;
            note.enableAutoSizing = true;
            note.fontSizeMax = 16f * VicPx;
            note.fontSizeMin = 12f * VicPx;
            VicPlace(note, 46, 30, 340, 36);
            return note;
        }

        private static void AddFootChip(ContainerPolicy.Family family, string art)
        {
            var chip = new FootChip { Family = family, Art = art };
            VicKey key = VicButton(_vicSources.transform, "Source_" + family, "kit_cross", () =>
            {
                ContainerPolicy.Cycle(family);
                ForgetVicHold();
                OnConfigChanged();
            }, 19, true);
            chip.Key = key;
            key.Tip = () => FootChipHelp(chip);
            VicPlace(key.Back, 7, 7 + FootChips.Count * 51, 316, 50);
            VicPlace(key.Glyph, 9, 9, 32, 32);
            VicPlace(key.Word, 51, 0, 227, 50);
            chip.Mark = Theme.KitImage(key.Back.transform, "State", "kit_check", 0, Facelift.VicCount);
            chip.Mark.preserveAspect = true;
            VicPlace(chip.Mark, 282, 14, 22, 22);
            FootChips.Add(chip);
        }

        private static void LayoutVicFoot(float width)
        {
            float right = width / VicPx - 6;
            VicPlace(_vicStack.Back, right - 308, 19, 142, 43);
            VicPlace(_vicStack.Glyph, 18, 10, 23, 23);
            VicPlace(_vicStack.Word, 43, 0, 85, 43);
            VicPlace(_vicTransfers.Back, right - 156, 19, 156, 43);
            VicPlace(_vicTransfers.Word, 5, 0, 116, 43);
            VicPlace(_vicTransfers.Glyph, 126, 14, 18, 15);
            VicPlace(_vicScope, 0, 19, right - 320, 43);
            _vicStack.Word.text = ReachVerbLabel(1);
            _vicTransfers.Word.text = Shared.Loc.Get("reach.transfers", "Transfers");
            _vicScope.text = SlotFilter.Vicinity.Active ? Shared.Loc.Get("reach.only_filtered", "Only what matches the filter.") : "";
        }

        private static void PlaceVicControls()
        {
            // Use the shared header's final position, outside the scrolling mask.
            Transform parent = SlotFilter.Vicinity.Go.transform.parent;
            if (_vicHead.parent != parent) { _vicHead.SetParent(parent, false); }
            _vicHead.SetAsLastSibling();
            Theme.Place(_vicHead, -Slot.Inset, -Slot.PadTop, VicW, Slot.HeaderH);
            _vicHead.gameObject.SetActive(true);
            _vicNearest.Word.text = Shared.Loc.Get("reach.nearest", "Nearest");
            _vicType.Word.text = Shared.Loc.Get("reach.type", "Type");
            _vicStore.Word.text = ReachVerbLabel(0);
            _vicTake.Word.text = ReachVerbLabel(2);
            _vicStoreNote.text = Shared.Loc.Get("reach.store.note", "Fill stacks, then use free storage slots");
            _vicTakeNote.text = Shared.Loc.Get("reach.take.note", "Includes storage, bodies, harvest and loose items");
            Vector3 foot = _vicHead.InverseTransformPoint(_vicTransfers.Back.rectTransform.TransformPoint(
                _vicTransfers.Back.rectTransform.rect.max));
            Theme.Place(_vicMoves, foot.x - 410f * VicPx, -foot.y - 159f * VicPx, 410f * VicPx, 153f * VicPx);
            BindVicSources();
            PaintVicKeys(null);
        }

        private static void BindVicSources()
        {
            int shown = 0;
            foreach (FootChip chip in FootChips)
            {
                VicKey key = chip.Key;
                key.Word.text = FootChipLabel(chip.Family);
                if (key.Glyph.sprite == null || key.Glyph.sprite == Theme.Kit("kit_cross", 0))
                {
                    key.Glyph.sprite = FootChipArt(chip);
                    key.Glyph.enabled = key.Glyph.sprite != null;
                }
                var mode = ContainerPolicy.Mode(chip.Family);
                bool on = mode != ContainerPolicy.FamilyMode.Hidden;
                if (on) { shown++; }
                key.Glyph.color = on ? Color.white : new Color(1, 1, 1, .4f);
                key.Word.alpha = on ? 1f : .55f;
                bool sweep = mode == ContainerPolicy.FamilyMode.Stack && ContainerPolicy.SweepBound;
                chip.Mark.sprite = sweep ? Theme.FindSprite("ui_carry_button") ?? Theme.Kit("kit_check", 0)
                    : Theme.Kit("kit_check", 0);
                chip.Mark.color = sweep ? Color.white : Facelift.VicCount;
                chip.Mark.enabled = on;
            }
            string label = Shared.Loc.Get("reach.sources", "Sources");
            _vicSourceKey.Word.text = shown == FootChips.Count ? label : label + " " + shown;
        }

        private static void PaintVicKeys(VicKey hot)
        {
            _vicType.Lit = Settings.VicinityGroupByType.Value;
            _vicNearest.Lit = !_vicType.Lit;
            _vicCompact.Lit = Settings.VicinityCompact.Value;
            foreach (VicKey key in VicKeys)
            {
                if (!key.Back.gameObject.activeInHierarchy) { continue; }
                bool hover = key == hot;
                bool down = hover && key == _vicPressed;
                if (key.InMenu)
                {
                    key.Back.color = hover ? Color.white : Color.clear;
                    if (hover) { Facelift.Skin(key.Back, down ? "vicinity-button-pressed" : "vicinity-button-hover"); }
                    continue;
                }
                if (key.Lit)
                {
                    Theme.KitSkin(key.Back, "kit_vic_lit", 5);
                    float k = down ? .82f : hover ? 1.1f : 1f;
                    key.Back.color = new Color(k, k, k);
                }
                else
                {
                    Facelift.Skin(key.Back, down || key == _vicMenu ? "vicinity-button-pressed"
                        : hover ? "vicinity-button-hover" : "vicinity-button-idle");
                    key.Back.color = Color.white;
                }
                key.Glyph.color = key.Lit ? VicDark : Facelift.VicInk;
                if (key.Word != null) { key.Word.color = key.Glyph.color; }
            }
        }

        private static void OpenVicMenu(VicKey key)
        {
            _vicMenu = key;
            _vicSources.gameObject.SetActive(key == _vicSourceKey);
            _vicMoves.gameObject.SetActive(key == _vicTransfers);
            _vicSourceKey.Glyph.rectTransform.localRotation = Quaternion.Euler(0, 0, key == _vicSourceKey ? 180 : 0);
            _vicTransfers.Glyph.rectTransform.localRotation = Quaternion.Euler(0, 0, key == _vicTransfers ? 0 : 180);
        }

        private static void CloseVicMenu()
        {
            _vicPressed = null;
            if (_vicHead != null) { OpenVicMenu(null); }
            _vicMenu = null;
            _reachFootTip?.Hide();
        }

        internal static bool VicMenuSwallows(KeyCode key)
        {
            return key == KeyCode.Escape && ((_vicMenu != null && _vicHead != null && _vicHead.gameObject.activeInHierarchy)
                || Time.frameCount - _vicEscapeFrame <= 1);
        }

        private static bool VicHit(Image image, Camera cam)
        {
            return image.gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(image.rectTransform, Input.mousePosition, cam);
        }

        private static VicKey VicHot(Camera cam, bool menu)
        {
            foreach (VicKey key in VicKeys)
            {
                if (key.InMenu == menu && VicHit(key.Back, cam)) { return key; }
            }
            return null;
        }

        private static void VicTip(string tip, Camera cam)
        {
            if (_reachFootTip == null) { _reachFootTip = KitTooltip.Create((RectTransform)_root.transform); }
            _reachFootTip.Tick(tip, cam);
        }

        // Source switches keep the list open for multiple edits. A bulk action
        // requires a separate press and release on the same row of Transfers.
        private static bool TickVicMenu(Camera cam)
        {
            if (_vicMenu == null) { return false; }
            if (!_reachFootBound || _vicHead == null || !_vicHead.gameObject.activeInHierarchy || _dragging)
            {
                CloseVicMenu();
                return false;
            }
            if (FilterInput.RawKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1))
            {
                _vicEscapeFrame = Time.frameCount;
                CloseVicMenu();
                return true;
            }
            VicKey hot = VicHot(cam, true);
            bool inside = VicHit(_vicMenu == _vicSourceKey ? _vicSources : _vicMoves, cam);
            if (Input.GetMouseButtonDown(0))
            {
                if (!inside)
                {
                    CloseVicMenu();
                    return true;
                }
                _vicPressed = hot;
            }
            if (Input.GetMouseButtonUp(0))
            {
                bool clicked = hot != null && hot == _vicPressed;
                _vicPressed = null;
                if (clicked)
                {
                    if (_vicMenu == _vicTransfers) { CloseVicMenu(); }
                    hot.Click();
                    if (_vicMenu != null) { BindVicSources(); }
                    return true;
                }
            }
            PaintVicKeys(hot);
            VicTip(hot?.Tip?.Invoke(), cam);
            return true;
        }

        private static bool TickReachFoot(Camera cam)
        {
            if (!_reachFootBound || _reachFoot == null || !_reachFoot.activeInHierarchy || _dragging)
            {
                _vicPressed = null;
                if (_reachFootTip != null && _reachFootTip.Visible) { _reachFootTip.Hide(); }
                PaintVicIdentityHover();
                return false;
            }
            VicKey hot = VicHot(cam, false);
            if (Input.GetMouseButtonDown(0)) { _vicPressed = hot; }
            bool taken = hot != null || _vicPressed != null;
            if (Input.GetMouseButtonUp(0) || !Input.GetMouseButton(0))
            {
                bool clicked = Input.GetMouseButtonUp(0) && hot != null && hot == _vicPressed;
                _vicPressed = null;
                if (clicked) { hot.Click(); }
            }
            string tip = null;
            bool identity = !taken && TickVicIdentity(cam, out tip);
            PaintVicIdentityHover();
            PaintVicKeys(hot);
            VicTip(tip ?? hot?.Tip?.Invoke(), cam);
            return taken || identity;
        }

        // Harness access to view controls only. Never invoke a transfer here.
        internal static string VicViewAction(string action)
        {
            if (!_reachFootBound || _vicHead == null || !_vicHead.gameObject.activeInHierarchy)
            {
                return "skip open Vicinity";
            }
            CloseVicMenu();
            switch (action)
            {
                case "sources": _vicSourceKey.Click(); break;
                case "transfers": _vicTransfers.Click(); break;
                case "nearest": _vicNearest.Click(); break;
                case "type": _vicType.Click(); break;
                case "compact": _vicCompact.Click(); break;
                case "close": break;
                default: return "unknown action";
            }
            PaintVicKeys(null);
            return VicControlsProbe();
        }

        internal static string VicControlsProbe()
        {
            if (!_reachFootBound || _vicHead == null || !_vicHead.gameObject.activeInHierarchy)
            {
                return "skip open Vicinity";
            }
            bool order = _vicType.Lit == Settings.VicinityGroupByType.Value && _vicType.Lit != _vicNearest.Lit;
            bool compact = _vicCompact.Lit == Settings.VicinityCompact.Value && _vicCompact.Glyph.sprite != null;
            int count = 0;
            foreach (var chip in FootChips)
            {
                if (chip.Mark.enabled != ContainerPolicy.FamilyShown(chip.Family)) { return "source mismatch " + chip.Family; }
                count++;
            }
            return $"order={order} compact={compact} sources={count} menu={_vicMenu?.Back.name ?? "closed"}"
                + $" grouped={_vicType.Lit} packed={_vicCompact.Lit}";
        }
    }
}
