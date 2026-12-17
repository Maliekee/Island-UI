using System.Collections.Generic;
using IslandUI.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    // THE DEVICE PANEL (GitHub #34): a device is your target, so its
    // panel takes the middle place, as a person's sheet or a chest's window does, and
    // your bags stay on the right to drag from. The android capsule is the first and
    // only one: its eight cells on a figure where the parts are, in the capsule's
    // own steel, glass and cyan light (the kit_cap_* art).
    //
    // THE GAME'S CELLS, ARRANGED. The panel binds the capsule's slots as any window
    // binds a container (Bind: the game's mirror while its panel has the capsule open,
    // else the real slots), so a press, a drag, Ctrl+click, the hover card and the
    // write's report are the cells' own. Only where the cells stand is ours. What fits
    // is the game's CyborgPartsMatching (Capsule), and Connect is the game's own act
    // (PropAction 15, CreateCyborg) pressed through as the dock pressed it. Nothing is
    // stored, so a save without Island UI is the same save.
    //
    //   precise stays free  a drop ON a cell puts anything there, as the game does; a
    //                       wrong part is marked, with an arrow to where it belongs
    //   imprecise is smart  a drop anywhere else on the panel, or Ctrl+click from your
    //                       bags, puts a part in its own cell (Capsule.Route); while a
    //                       part is held over the panel that cell and its limb light
    //   Connect, two levels complete is one press; incomplete (or a whole body in a
    //                       part cell) asks again - Confirm, the robot parts shown
    //   the picker          a click on an empty cell lists what fits it, from your bags
    //                       and the chests in reach
    internal static partial class InventoryWindow
    {
        // THE ONE KNOB: how big the figure is drawn, against Island UI's standard cell
        // (which never scales). 1.3 is the brief's "about 1.3x"; Mal judges it in game.
        internal const float CapsuleFigureScale = 1.0f;

        // The panel is round 2's: 108 x 192 at scale 1, a title bar, the figure, the
        // key at its foot. The figure's box (its art's whole canvas) is wider than the
        // panel - its sides are empty - so the pad that centres it is negative.
        private const float CapFigBaseW = 116f;
        private const float CapFigBaseH = 150f;
        private const float CapPadX = -4f;
        private const float CapTitleH = 20f;    // where the figure's box starts
        private const float CapFootH = 22f;
        private const float CapHeadH = 18f;     // the title bar, a plate in the frame
        private const float CapKeyW = 82f;
        private const float CapKeyArmW = 62f;   // Confirm is shorter: Cancel stands beside it
        private const float CapKeyH = 16f;
        // the panel's slice (left, bottom, right, top): the top one holds the title bar
        private static readonly Vector4 CapPanelCut = new Vector4(24f, 24f, 24f, 80f);
        private const int ConnectState = 15;   // PropAction's Connect (UIManager: CreateCyborg)

        private static float CapFigW => CapFigBaseW * CapsuleFigureScale;
        private static float CapFigH => CapFigBaseH * CapsuleFigureScale;
        private static float CapW => CapFigW + 2f * CapPadX;
        private static float CapH => CapTitleH + CapFigH + CapFootH;

        // WHERE EACH CELL STANDS, its centre in fractions of the figure box, by the
        // capsule's index (0 body, 1 head, 2 breasts, 3 left arm, 4 right arm, 5 left
        // leg, 6 right leg, 7 male parts). The figure is a mirror image: the android's
        // right is on your right. Must agree with make_capsule.py CELL_AT.
        private static readonly Vector2[] CapsuleAt =
        {
            new Vector2(0.500f, 0.434f), new Vector2(0.500f, 0.107f), new Vector2(0.675f, 0.254f),
            new Vector2(0.183f, 0.412f), new Vector2(0.817f, 0.412f), new Vector2(0.248f, 0.787f),
            new Vector2(0.752f, 0.787f), new Vector2(0.500f, 0.622f),
        };
        private static readonly string[] CapsulePart = { "torso", "head", "chest", "arm_l", "arm_r", "leg_l", "leg_r", "pelvis" };
        private static readonly string[] CapsuleGlyph = { "person", "head", "breasts", "arm_l", "arm_r", "leg_l", "leg_r", "pelvis" };
        // the figure's parts back to front: legs, arms, the torso, the head, then the
        // chest and the pelvis lying on the torso
        private static readonly int[] CapsuleDrawOrder = { 5, 6, 3, 4, 0, 1, 2, 7 };
        // the two cells whose part of the figure is the trunk itself
        private const int CapChest = 2;
        private const int CapPelvis = 7;

        // a lit part of the figure, and its glow
        private static readonly Color CapLit = Theme.ParseColor("#2CFCF8", Color.cyan);
        private static readonly Color CapCyan = Theme.ParseColor("#3BE8E0", Color.cyan);
        private static readonly Color CapCyanHot = Theme.ParseColor("#C4FCF8", Color.white);
        private static readonly Color CapAmber = Theme.ParseColor("#F0A43C", Color.yellow);
        private static readonly Color CapRed = Theme.ParseColor("#E0523C", Color.red);
        private static readonly Color CapTitleInk = Theme.ParseColor("#F0E6CC", Color.white);
        private static readonly Color CapNameInk = Theme.ParseColor("#E6E2D4", Color.white);
        private static readonly Color CapDimInk = Theme.ParseColor("#B3AB98", Color.grey);
        private static readonly Color CapAmberInk = Theme.ParseColor("#F3B25A", Color.yellow);
        private static readonly Color CapArmInk = Theme.ParseColor("#FFF1D6", Color.white);
        private static readonly Color CapGlyphInk = new Color(0.50f, 0.59f, 0.65f, 0.42f);

        private sealed class CapsuleView
        {
            public GameObject Back, Front;
            public Image Panel, Glow, Lights, Base, Close;
            public TextMeshProUGUI Title;
            public RectTransform Figure;
            public readonly Image[] Part = new Image[Capsule.Cells];
            public readonly Image[] PartGlow = new Image[Capsule.Cells];
            public readonly Image[] Lamp = new Image[Capsule.Cells];
            public readonly Image[] Mark = new Image[Capsule.Cells];
            public readonly Image[] Warn = new Image[Capsule.Cells];
            public readonly Image[] Shaft = new Image[Capsule.Cells];
            public readonly Image[] Head = new Image[Capsule.Cells];
            public readonly TextMeshProUGUI[] Name = new TextMeshProUGUI[Capsule.Cells];
            public readonly TextMeshProUGUI[] Caption = new TextMeshProUGUI[Capsule.Cells];
            public TextMeshProUGUI Hint, KeyText, Cancel;
            public Image Key;
            // the picker
            public RectTransform Picker;
            public Image PickerBack, PickerClose;
            public TextMeshProUGUI PickerTitle, PickerNone;
            public readonly List<PickRow> Rows = new List<PickRow>();
        }

        private sealed class PickRow
        {
            public RectTransform Rect;
            public Image Band, Icon, Warn;
            public TextMeshProUGUI Name, Where, Whole;
        }

        private sealed class Piece
        {
            public ItemSlot Slot;
            public InventorySlot From;
            public string Where;
            public bool Whole;
        }

        private static CapsuleView _cap;
        private static Plate _devicePlate;      // the plate drawing the device this refresh, or null
        private static InventorySlot _deviceFor;
        private static bool _capArmed;          // Connect asked once: the next press connects
        private static int _capSeen;            // the cells' signature the arming was for
        private static int _capPress = -1;      // what the press went down on (CapHit)
        private static int _capRoute = -1;      // where a part held over the panel would go
        private static int _pickFor = -1;       // the empty cell the picker is open on
        private static int _pickShutFor = -1;   // the cell whose picker this press shut
        private static int _pickHot = -1;
        private static int _capHintSaid = -1;
        private static readonly List<Piece> Pieces = new List<Piece>();
        private const int PickMaxRows = 7;
        private const float PickW = 100f;
        private const float PickRowH = 19f;
        private const float PickHeadH = 12f;

        private static readonly KeptAct ConnectAct = new KeptAct { Name = "act" + ConnectState, State = ConnectState };

        // ---------- the bind ----------

        // The capsule's cells as a window binds them, then stood on the figure, and the
        // panel's own frame hung round them after Layout (DeviceAfterRefresh).
        private static void BindDevice(InventorySlot dev)
        {
            Bind(string.Empty, dev.slots, dev.slots.Length, null, dev, false, CharacterColumn,
                Capsule.Cells, null, -1, false, group: GroupCharacter);
            Plate plate = _platesUsed > 0 ? Plates[_platesUsed - 1] : null;
            if (plate == null || !ReferenceEquals(plate.Container, dev))
            {
                return;
            }
            if (!ReferenceEquals(_deviceFor, dev))
            {
                _capArmed = false;
                _capHintSaid = -1;
                ClosePicker();
            }
            _devicePlate = plate;
            _deviceFor = dev;
            plate.FreeCells = true;
            float w = CapW, h = CapH;
            plate.Window.Rect.sizeDelta = new Vector2(w, h);
            Theme.Place(plate.Window.Content, 0f, 0f, w, h);
            plate.Height = h;
            _lastColumnWidth[CharacterColumn] = Mathf.Max(_lastColumnWidth[CharacterColumn], w);
            for (int k = 0; k < Capsule.Cells && k < plate.Cells.Count; k++)
            {
                CellView cell = plate.Cells[k];
                Vector2 c = CapCellCentre(k);
                Theme.Place(cell.Rect, c.x - CellBox * 0.5f, c.y - CellBox * 0.5f, CellBox, CellBox);
                SizeCellParts(cell);
                CapsuleCell(cell, k);
            }
        }

        // a cell's centre in the panel, top-left space
        private static Vector2 CapCellCentre(int k)
        {
            Vector2 at = CapsuleAt[k];
            return new Vector2(CapPadX + at.x * CapFigW, CapTitleH + at.y * CapFigH);
        }

        // The cell in the capsule's steel and glass: its socket or bed, the rim layer
        // PaintCellRim lights (in cyan, for a device cell), and an empty cell's hollow
        // in the shape of the part it wants.
        private static void CapsuleCell(CellView cell, int k)
        {
            bool filled = cell.Slot != null && !string.IsNullOrEmpty(cell.Slot.itemKey);
            Theme.KitSkin(cell.Box, filled ? "kit_cap_cell_full" : "kit_cap_cell", 10);
            cell.Box.color = Color.white;
            cell.Highlight.effectDistance = Vector2.zero;
            if (cell.Rim == null)
            {
                cell.Rim = Theme.KitImage(cell.Go.transform, "Rim", "kit_cap_rim_hot", 8, Color.white, stretch: true);
                cell.Rim.transform.SetAsFirstSibling();
                cell.Rim.gameObject.SetActive(false);
            }
            Theme.Place(cell.Rim, 0f, 0f, CellBox, CellBox);
            cell.Leather = true;   // the rim is painted per frame (PaintLeatherRims)
            cell.Device = true;    // ...in the device's cyan
            if (!filled)
            {
                if (cell.Ghost == null)
                {
                    var go = Owned.New("Ghost");
                    go.transform.SetParent(cell.Go.transform, false);
                    cell.Ghost = go.AddComponent<Image>();
                    cell.Ghost.raycastTarget = false;
                    cell.Ghost.preserveAspect = true;
                    go.transform.SetSiblingIndex(1);
                }
                cell.Ghost.sprite = Theme.Kit("kit_cap_glyph_" + CapsuleGlyph[k], 0);
                cell.Ghost.color = CapGlyphInk;
                Theme.Place(cell.Ghost, 0f, 0f, CellBox, CellBox);
            }
            SetShown(cell.Ghost, !filled);
            // the next ordinary bind of this pooled cell must repaint it whole
            cell.DrewSkin = 99;
        }

        // After Layout: the panel's frame, figure and controls hang from the plate the
        // device was bound to, or are put away when no device was bound.
        private static void DeviceAfterRefresh()
        {
            Plate plate = _devicePlate;
            if (plate == null)
            {
                if (_cap != null)
                {
                    SetShown(_cap.Back.transform, false);
                    SetShown(_cap.Front.transform, false);
                }
                _deviceFor = null;
                _capArmed = false;
                ClosePicker();
                return;
            }
            EnsureCapsuleView();
            Transform host = plate.Window.Go.transform;
            if (_cap.Back.transform.parent != host)
            {
                _cap.Back.transform.SetParent(host, false);
                _cap.Front.transform.SetParent(host, false);
            }
            _cap.Back.transform.SetAsFirstSibling();
            _cap.Front.transform.SetAsLastSibling();
            SetShown(_cap.Back.transform, true);
            SetShown(_cap.Front.transform, true);
            LayoutCapsule();
        }

        // ---------- the view ----------

        private static void EnsureCapsuleView()
        {
            if (_cap != null && _cap.Back != null && _cap.Front != null)
            {
                return;
            }
            var v = new CapsuleView();
            v.Back = Owned.New("CapsuleBack");
            v.Front = Owned.New("CapsuleFront");
            Transform back = v.Back.transform, front = v.Front.transform;
            v.Glow = Theme.KitImage(back, "Glow", "kit_cap_panel_glow", 34, Color.white);
            v.Panel = Theme.KitImage(back, "Panel", null, 0, Color.white);
            Theme.KitSkin(v.Panel, "kit_cap_panel", CapPanelCut);
            v.Panel.raycastTarget = true;   // a press on the panel is not a press on the world
            v.Lights = Theme.KitImage(back, "Lights", "kit_cap_lights", 0, Color.white);
            v.Title = CapText(back, "Title", true, 8f, CapTitleInk, TextAlignmentOptions.MidlineLeft);
            var fig = Owned.New("Figure");
            fig.transform.SetParent(back, false);
            v.Figure = (RectTransform)fig.transform;
            for (int i = 0; i < CapsuleDrawOrder.Length; i++)
            {
                int k = CapsuleDrawOrder[i];
                v.PartGlow[k] = Theme.KitImage(v.Figure, "Glow_" + CapsulePart[k], "kit_cap_glow_" + CapsulePart[k], 0, Color.clear, stretch: true);
            }
            // THE FIGURE IS A PAINTING, drawn as it is; a part's glow lies under it and
            // a part's light over it, both clear until the part is lit
            v.Base = Theme.KitImage(v.Figure, "Base", "kit_cap_fig_base", 0, Color.white, stretch: true);
            for (int i = 0; i < CapsuleDrawOrder.Length; i++)
            {
                int k = CapsuleDrawOrder[i];
                v.Part[k] = Theme.KitImage(v.Figure, "Part_" + CapsulePart[k], "kit_cap_fig_" + CapsulePart[k], 0, Color.clear, stretch: true);
            }
            for (int k = 0; k < Capsule.Cells; k++)
            {
                v.Shaft[k] = NewPlainImage(front, "Shaft" + k);
                v.Head[k] = Theme.KitImage(front, "Head" + k, "kit_cap_arrow", 0, Color.white, stretch: true);
                v.Lamp[k] = Theme.KitImage(front, "Lamp" + k, "kit_cap_lamp", 0, Color.white, stretch: true);
                v.Mark[k] = Theme.KitImage(front, "Mark" + k, "kit_cap_ok", 0, Color.white);
                v.Warn[k] = Theme.KitImage(front, "Warn" + k, "kit_cap_warn", 0, Color.white);
                v.Name[k] = CapText(front, "Name" + k, false, 4.6f, CapNameInk, TextAlignmentOptions.Top);
                v.Caption[k] = CapText(front, "Caption" + k, false, 4.4f, CapNameInk, TextAlignmentOptions.Bottom);
            }
            v.Close = Theme.KitImage(front, "Close", "kit_cap_close", 0, Color.white);
            v.Close.raycastTarget = true;
            v.Hint = CapText(front, "Hint", false, 4.8f, CapNameInk, TextAlignmentOptions.Bottom);
            v.Key = Theme.KitImage(front, "Key", "kit_cap_key", 12, Color.white);
            v.Key.raycastTarget = true;
            v.KeyText = CapText(v.Key.transform, "Word", true, 7f, CapTitleInk, TextAlignmentOptions.Center);
            v.Cancel = CapText(front, "Cancel", false, 5.6f, CapNameInk, TextAlignmentOptions.MidlineLeft);
            FitKeyWord(v.KeyText);
            // the picker, over everything on the panel
            var pick = Owned.New("Picker");
            pick.transform.SetParent(front, false);
            v.Picker = (RectTransform)pick.transform;
            v.PickerBack = Theme.KitImage(v.Picker, "Back", "kit_cap_glass", 10, Color.white);
            v.PickerBack.raycastTarget = true;
            v.PickerTitle = CapText(v.Picker, "Title", false, 4.4f, CapDimInk, TextAlignmentOptions.MidlineLeft);
            v.PickerClose = Theme.KitImage(v.Picker, "Close", "kit_cap_close", 0, Color.white);
            v.PickerNone = CapText(v.Picker, "None", false, 5f, CapNameInk, TextAlignmentOptions.MidlineLeft);
            pick.SetActive(false);
            _cap = v;
        }

        private static Image NewPlainImage(Transform parent, string name)
        {
            var go = Owned.New(name);
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.raycastTarget = false;
            go.SetActive(false);
            return image;
        }

        // the HUD's serif, as the leather's words are, on the glass
        private static TextMeshProUGUI CapText(Transform parent, string name, bool strong, float size,
            Color ink, TextAlignmentOptions align)
        {
            TextMeshProUGUI text = Theme.MakeText(parent, name, size, ink, align);
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            LeatherFace(text, strong, true);
            return text;
        }

        private static PickRow NewPickRow(int i)
        {
            var go = Owned.New("Row" + i);
            go.transform.SetParent(_cap.Picker, false);
            var row = new PickRow { Rect = (RectTransform)go.transform };
            row.Band = Theme.KitImage(go.transform, "Band", "kit_band", 10, Color.clear, stretch: true);
            var icon = Owned.New("Icon");
            icon.transform.SetParent(go.transform, false);
            row.Icon = icon.AddComponent<Image>();
            row.Icon.raycastTarget = false;
            row.Icon.preserveAspect = true;
            row.Name = CapText(go.transform, "Name", false, 5f, CapTitleInk, TextAlignmentOptions.MidlineLeft);
            row.Where = CapText(go.transform, "Where", false, 4.2f, CapDimInk, TextAlignmentOptions.MidlineLeft);
            row.Warn = Theme.KitImage(go.transform, "Warn", "kit_cap_warn", 0, Color.white);
            row.Whole = CapText(go.transform, "Whole", false, 4.2f, CapAmberInk, TextAlignmentOptions.MidlineRight);
            return row;
        }

        // The panel's own pieces, placed against its size (top-left space)
        private static void LayoutCapsule()
        {
            CapsuleView v = _cap;
            float w = CapW, h = CapH;
            Theme.Place(v.Back.transform as RectTransform, 0f, 0f, w, h);
            Theme.Place(v.Front.transform as RectTransform, 0f, 0f, w, h);
            float glowPad = 10f / Theme.KitPpu;
            Theme.Place(v.Glow, -glowPad, -glowPad, w + 2f * glowPad, h + 2f * glowPad);
            Theme.Place(v.Panel, 0f, 0f, w, h);
            Theme.Place(v.Title, 8f, 0f, w - 8f - 16f, CapHeadH);
            string title = CapsuleTitle();
            if (v.Title.text != title) { v.Title.text = title; }
            // the lights' housing hangs from the title bar's foot
            float lightsW = 96f / Theme.KitPpu, lightsH = 28f / Theme.KitPpu;
            Theme.Place(v.Lights, (w - lightsW) * 0.5f, CapHeadH - 0.3f, lightsW, lightsH);
            Theme.Place(v.Figure, CapPadX, CapTitleH, CapFigW, CapFigH);
            for (int k = 0; k < Capsule.Cells; k++)
            {
                Theme.Place(v.Part[k], 0f, 0f, CapFigW, CapFigH);
                Theme.Place(v.PartGlow[k], 0f, 0f, CapFigW, CapFigH);
                Vector2 c = CapCellCentre(k);
                float x = c.x - CellBox * 0.5f, y = c.y - CellBox * 0.5f;
                float pad = CellBox * 8f / 64f;
                Theme.Place(v.Lamp[k], x - pad, y - pad, CellBox + 2f * pad, CellBox + 2f * pad);
                float m = 24f / Theme.KitPpu;
                Theme.Place(v.Mark[k], x + CellBox - m * 0.72f, y - m * 0.28f, m, m);
                Theme.Place(v.Warn[k], x + CellBox - m * 0.72f, y + CellBox - m * 0.72f, m, m);
                Theme.Place(v.Name[k], c.x - 22f, y + CellBox + 0.4f, 44f, 6f);
                Theme.Place(v.Caption[k], c.x - 22f, y - 6.6f, 44f, 6f);
            }
            Theme.Place(v.Base, 0f, 0f, CapFigW, CapFigH);
            float close = 34f / Theme.KitPpu;
            Theme.Place(v.Close, w - 5f - close, (CapHeadH - close) * 0.5f + 0.3f, close, close);
            v.Close.preserveAspect = false;
            Theme.Place(v.Hint, 0f, h - 9.5f - CapKeyH - 8.6f, w, 7f);
        }

        // ---------- the state ----------

        private static readonly ItemSlot[] CapSlots = new ItemSlot[Capsule.Cells];
        private static readonly bool[] CapFits = new bool[Capsule.Cells];
        private static readonly bool[] CapWhole = new bool[Capsule.Cells];
        private static readonly int[] CapHome = new int[Capsule.Cells];

        // The cells as the game sees them this frame, and what the game says of each
        private static int ReadCapsule(out bool body, out int robots, out int wholes)
        {
            GameManager g = _mn.gameMN;
            int sig = 17;
            body = false;
            robots = 0;
            wholes = 0;
            for (int k = 0; k < Capsule.Cells; k++)
            {
                ItemSlot s = k < _devicePlate.Cells.Count ? _devicePlate.Cells[k].Slot : null;
                CapSlots[k] = s;
                bool filled = s != null && !string.IsNullOrEmpty(s.itemKey);
                CapFits[k] = filled && Capsule.Fits(g, s, k);
                CapWhole[k] = filled && k != Capsule.Body && CapFits[k] && Capsule.Whole(s);
                if (k == Capsule.Body)
                {
                    body = CapFits[k];
                }
                else
                {
                    if (!CapFits[k]) { robots++; }
                    if (CapWhole[k]) { wholes++; }
                }
                sig = sig * 31 + (filled ? s.itemKey.GetHashCode() : 0);
                sig = sig * 31 + (filled && s.common != null ? s.common.GetHashCode() : 0);
            }
            // a wrong part's arrow, once every cell is read: where Ctrl+click sends it
            CapWrongs = 0;
            for (int k = 0; k < Capsule.Cells; k++)
            {
                bool wrong = CapSlots[k] != null && !string.IsNullOrEmpty(CapSlots[k].itemKey) && !CapFits[k];
                CapHome[k] = wrong ? Capsule.Place(g, CapSlots[k], CapSlots) : -1;
                if (wrong) { CapWrongs++; }
            }
            return sig;
        }

        private static int CapWrongs;   // the red cells: what is in them is not theirs

        // ---------- the tick ----------

        private const int HitNone = -1, HitClose = 100, HitKey = 101, HitCancel = 102, HitBack = 103,
            HitPicker = 104, HitPickerClose = 105, HitRow = 200;

        private static bool Over(Component c, Camera cam)
        {
            return c != null && c.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint((RectTransform)c.transform, Input.mousePosition, cam);
        }

        // What the pointer is on: a control, a cell (0..7), the panel's glass, the
        // picker, or nothing of ours
        private static int CapHit(Camera cam)
        {
            if (_pickFor >= 0 && _cap.Picker.gameObject.activeSelf && Over(_cap.Picker, cam))
            {
                if (Over(_cap.PickerClose, cam)) { return HitPickerClose; }
                for (int i = 0; i < _cap.Rows.Count; i++)
                {
                    if (i < Pieces.Count && Over(_cap.Rows[i].Rect, cam)) { return HitRow + i; }
                }
                return HitPicker;
            }
            if (Over(_cap.Close, cam)) { return HitClose; }
            if (Over(_cap.Key, cam)) { return HitKey; }
            if (Over(_cap.Cancel, cam)) { return HitCancel; }
            for (int k = 0; k < Capsule.Cells && k < _devicePlate.Cells.Count; k++)
            {
                if (Over(_devicePlate.Cells[k].Rect, cam)) { return k; }
            }
            return Over(_devicePlate.Window.Rect, cam) ? HitBack : HitNone;
        }

        // Every frame the panel is up: the state painted, and the panel's own presses.
        // True when the press was the panel's (the cells' presses are the window's).
        private static bool TickDevice(Camera cam)
        {
            Plate plate = _devicePlate;
            if (plate == null || _cap == null || !plate.Window.Go.activeInHierarchy || _mn == null || _mn.gameMN == null)
            {
                return false;
            }
            InventoryManager inv = _mn.inventory;
            int sig = ReadCapsule(out bool body, out int robots, out int wholes);
            if (sig != _capSeen)
            {
                _capSeen = sig;
                _capArmed = false;   // what Confirm was asked for has changed
            }
            if (_pickFor >= 0 && (CapSlots[_pickFor] == null || !string.IsNullOrEmpty(CapSlots[_pickFor].itemKey)))
            {
                ClosePicker();
            }
            bool holding = !HandEmpty();
            int hit = CapHit(cam);
            _capRoute = holding && hit == HitBack && _pickFor < 0
                ? Capsule.Route(_mn.gameMN, inv.hoverSlot, CapSlots) : -1;
            ItemInfo prop = _deviceFor != null ? _deviceFor.GetComponent<ItemInfo>() : null;
            bool live = prop != null && ReachRule.LiveProp(_mn, prop)
                && _mn.buildMN != null && _mn.buildMN.OwnCheck(prop);
            bool complete = body && robots == 0;
            bool asks = !complete || wholes > 0;   // a second press before connecting

            PaintCapsule(hit, holding, body, robots, wholes, live);
            CapsuleBadge(hit, holding);

            bool down = Input.GetMouseButtonDown(0), up = Input.GetMouseButtonUp(0);
            // the picker shuts on a press anywhere off it, and the press goes on
            if (down)
            {
                _pickShutFor = -1;
            }
            if (down && _pickFor >= 0 && hit != HitPicker && hit != HitPickerClose && hit < HitRow)
            {
                _pickShutFor = _pickFor;   // a press on its own cell only shuts it
                ClosePicker();
            }
            if (down)
            {
                _capPress = hit;
            }
            bool ours = hit == HitClose || hit == HitKey || hit == HitCancel || hit >= HitPicker
                || (hit == HitBack && holding && !_dragging);
            // the picker hangs over the cells, so the pointer on it is its own every
            // frame; elsewhere only a press is taken, and the window goes on hovering
            if (!ours || (hit < HitPicker && !down && !up))
            {
                if (up) { _capPress = HitNone; }
                return ours && hit >= HitPicker;
            }
            if (up)
            {
                int was = _capPress;
                _capPress = HitNone;
                if (was == hit)
                {
                    if (hit == HitClose)
                    {
                        CloseGroup(GroupCharacter);
                    }
                    else if (hit == HitKey && live && body)
                    {
                        if (asks && !_capArmed) { _capArmed = true; }
                        else { CapsuleConnect(prop); }
                    }
                    else if (hit == HitCancel)
                    {
                        _capArmed = false;
                    }
                    else if (hit == HitPickerClose)
                    {
                        ClosePicker();
                    }
                    else if (hit >= HitRow)
                    {
                        TakePiece(hit - HitRow);
                    }
                    else if (hit == HitBack && holding)
                    {
                        CapsuleDrop();
                    }
                }
            }
            return true;
        }

        // A drag let go over the panel but off its cells: the part to its own cell.
        // False when the release was not over the panel (the world's, then).
        private static bool DeviceDropHeld(Camera cam)
        {
            if (_devicePlate == null || _cap == null || HandEmpty() || !_devicePlate.Window.Go.activeInHierarchy
                || !Over(_devicePlate.Window.Rect, cam))
            {
                return false;
            }
            ReadCapsule(out _, out _, out _);
            _capRoute = Capsule.Route(_mn.gameMN, _mn.inventory.hoverSlot, CapSlots);
            CapsuleDrop();
            return true;   // over the panel nothing falls through to the world
        }

        private static void CapsuleDrop()
        {
            int k = _capRoute;
            _capRoute = -1;
            if (k < 0 || _devicePlate == null || k >= _devicePlate.Cells.Count)
            {
                Refuse(18);   // vanilla's "cannot store any more"
                return;
            }
            LeftClick(_devicePlate.Cells[k]);   // the cell's own place: swap, report, refresh
        }

        // The press on an empty cell with nothing in hand: the pieces that fit it
        private static bool DevicePick(CellView cell)
        {
            if (_devicePlate == null || cell == null || !HandEmpty())
            {
                return false;
            }
            int k = _devicePlate.Cells.IndexOf(cell);
            if (k < 0 || k >= Capsule.Cells || cell.Slot == null || !string.IsNullOrEmpty(cell.Slot.itemKey))
            {
                return false;
            }
            if (k == _pickShutFor)
            {
                _pickShutFor = -1;
                return true;   // the press that shut the picker on this cell
            }
            OpenPicker(k);
            return true;
        }

        // Ctrl+click into the capsule from your bags: the part to its own cell, through
        // the slots the move would have used (the game's mirror while its panel is open).
        //
        // A CELL ALREADY HOLDING SOMETHING TRADES, it is never written over: the game's
        // SlotToSlot from a bag cell copies onto a different item and clears the source,
        // so a left leg sitting in the right leg's cell was simply gone. What was there
        // goes to the cell the part just left - always free, and in your bags, which
        // are the only place a Ctrl+click into the capsule starts from. The one thing
        // that can refuse it is the carry limit, and that counts both bags alike, so
        // no other cell of yours could take it either: then nothing moves.
        // -1 nowhere to go, -2 refused for the carry limit.
        private static int CapsuleCtrlInto(InventoryManager inv, ItemSlot from, InventorySlot into, ItemSlot[] slots)
        {
            int k = Capsule.Route(_mn.gameMN, from, slots);
            if (k < 0 || k >= slots.Length || slots[k] == null)
            {
                return -1;
            }
            ItemSlot cell = slots[k];
            if (string.IsNullOrEmpty(cell.itemKey))
            {
                inv.SlotToSlot(from, cell);
                return k;
            }
            NPCManager npcs = _mn.npcMN;
            if (npcs != null && npcs.CheckCarrySize(cell.itemKey) && !npcs.CheckCarrySize(from.itemKey)
                && npcs.GetCarryCount() >= npcs.CarryMAX())
            {
                return -2;
            }
            CarryCascade.Swap(from, cell);
            CarryCascade.Redraw(_mn, from);
            CarryCascade.Redraw(_mn, cell);
            if (npcs != null)
            {
                npcs.CarryWeightCheck();
            }
            Plugin.Log.LogInfo($"Capsule: {cell.itemKey} into cell {k}, {from.itemKey} back to your bags");
            return k;
        }

        // ---------- put in place ----------
        //
        // A PART IN A CELL NOT ITS OWN FOLLOWS ITS ARROW on Ctrl+click (a red cell's
        // "to the other side" is the cell it belongs in), and the Put in place key does
        // that for every red cell until nothing more moves. Where it goes is the arrow's
        // cell (Capsule.Place, the game's fit through Route), and what that cell holds
        // decides the rest:
        //   empty                the part moves in
        //   a part not its own   the two trade places, each whole (swapped legs: one press)
        //   its own part         this one is a second: back to your bags
        //   (no cell at all)     not a part: back to your bags
        // Your bags as Ctrl+click out of the capsule fills them, the carry limit and a
        // full bag refusing with the game's own words, and then nothing moves. Every
        // move is a trade of whole cells or a load into an empty one: nothing is
        // written over, so nothing is lost or made twice.

        // Where cell k's piece goes: a cell, -1 your bags, -2 when k holds nothing wrong
        private static int CapsuleFixTo(int k)
        {
            Plate plate = _devicePlate;
            GameManager g = _mn != null ? _mn.gameMN : null;
            if (plate == null || g == null || k < 0 || k >= Capsule.Cells || k >= plate.Cells.Count)
            {
                return -2;
            }
            for (int i = 0; i < Capsule.Cells; i++)
            {
                CapSlots[i] = i < plate.Cells.Count ? plate.Cells[i].Slot : null;
            }
            ItemSlot s = CapSlots[k];
            if (s == null || string.IsNullOrEmpty(s.itemKey) || Capsule.Fits(g, s, k))
            {
                return -2;
            }
            int to = Capsule.Place(g, s, CapSlots);
            if (to < 0 || to == k || CapSlots[to] == null)
            {
                return -1;
            }
            ItemSlot there = CapSlots[to];
            return string.IsNullOrEmpty(there.itemKey) || !Capsule.Fits(g, there, to) ? to : -1;
        }

        // One red cell put in place: 1 moved, 0 nothing to do, -c refused with caution c
        private static int CapsuleFix(int k)
        {
            int to = CapsuleFixTo(k);
            if (to == -2)
            {
                return 0;
            }
            Plate plate = _devicePlate;
            ItemSlot s = CapSlots[k];
            string key = s.itemKey;
            if (to >= 0)
            {
                ItemSlot there = CapSlots[to];
                string was = there.itemKey;
                // the full-field trade the carry cascade uses: the person behind each
                // part travels with it, and an empty cell trades its emptiness
                CarryCascade.Swap(s, there);
                CarryCascade.Redraw(_mn, s);
                CarryCascade.Redraw(_mn, there);
                ReportWrite(plate, there);
                ReportWrite(plate, s);
                Plugin.Log.LogInfo(string.IsNullOrEmpty(was)
                    ? $"Capsule: {key} from cell {k} into cell {to}"
                    : $"Capsule: {key} from cell {k} into cell {to}, {was} to cell {k}");
                return 1;
            }
            int refused = CapsuleToBags(plate, s);
            if (refused == 0)
            {
                Plugin.Log.LogInfo($"Capsule: {key} from cell {k} back to your bags");
                return 1;
            }
            return -refused;
        }

        // Ctrl+click out of the capsule's own way into your bags: the game's carry gate,
        // then the Shared Bag before your bag. A part with a person behind it only ever
        // takes an empty cell, never a top-up onto a same-key stack that would drop
        // the person. 0 moved, else the caution that refused it.
        private static int CapsuleToBags(Plate plate, ItemSlot s)
        {
            InventoryManager inv = _mn.inventory;
            NPCManager npcs = _mn.npcMN;
            if (npcs != null && npcs.CheckCarrySize(s.itemKey) && !npcs.CarriableCheck())
            {
                return 16;   // vanilla's "cannot carry any more"
            }
            CommonStates you = _mn.gameMN.pMove != null ? _mn.gameMN.pMove.common : null;
            ItemSlot[] yours = you != null && you.bag != null ? you.bag.slots : null;
            int moved;
            if (s.common != null)
            {
                ItemSlot to = FirstEmpty(inv.itemSlot, Mathf.Min(inv.baseCount, inv.itemSlot.Length))
                    ?? FirstEmpty(yours, yours != null ? yours.Length : 0);
                moved = 0;
                if (to != null)
                {
                    moved = s.stack;
                    inv.SlotLoadSlot(s, to);
                    inv.SlotClear(s);
                }
            }
            else
            {
                moved = MoveStackOut(inv, s, yours, out _);
            }
            if (moved == 0)
            {
                return 2;   // vanilla's "the inventory is full"
            }
            ReportWrite(plate, s);
            return 0;
        }

        private static ItemSlot FirstEmpty(ItemSlot[] slots, int count)
        {
            for (int i = 0; slots != null && i < count && i < slots.Length; i++)
            {
                if (slots[i] != null && string.IsNullOrEmpty(slots[i].itemKey))
                {
                    return slots[i];
                }
            }
            return null;
        }

        // Ctrl+click on a capsule cell: a red one follows its arrow. False for any other
        // cell, whose Ctrl+click is the ordinary one, out to your bags.
        private static bool CapsuleCtrlFix(CellView cell)
        {
            if (_devicePlate == null || cell == null || !HandEmpty() || !ReferenceEquals(PlateOf(cell), _devicePlate))
            {
                return false;
            }
            int k = _devicePlate.Cells.IndexOf(cell);
            if (k < 0 || k >= Capsule.Cells || CapsuleFixTo(k) == -2)
            {
                return false;
            }
            int done = CapsuleFix(k);
            if (done < 0)
            {
                Refuse(-done);   // nothing moved, the cell stays red, and the game says why
                return true;
            }
            AfterCtrlMove();
            return true;
        }

        // Right-click on a capsule cell: a red one whose own cell is there to take it
        // follows its arrow, as Ctrl+click does. False for any other cell - one with
        // no place to go too - so right-click keeps its ordinary use (eating meat).
        private static bool CapsuleRightFix(CellView cell)
        {
            if (_devicePlate == null || cell == null || !HandEmpty() || !ReferenceEquals(PlateOf(cell), _devicePlate))
            {
                return false;
            }
            int k = _devicePlate.Cells.IndexOf(cell);
            if (k < 0 || k >= Capsule.Cells || CapsuleFixTo(k) < 0 || CapsuleFix(k) != 1)
            {
                return false;
            }
            AfterCtrlMove();
            return true;
        }

        // the words for Ctrl+click on a red cell, or null for any other cell
        private static string CapsuleFixWords(CellView cell)
        {
            if (_devicePlate == null || cell == null || !HandEmpty() || ClickMap.Alt
                || !ReferenceEquals(PlateOf(cell), _devicePlate))
            {
                return null;
            }
            int k = _devicePlate.Cells.IndexOf(cell);
            int to = k >= 0 && k < Capsule.Cells ? CapsuleFixTo(k) : -2;
            if (to == -2)
            {
                return null;
            }
            string where = to >= 0 ? Shared.Loc.Get("capsule.badge.route", "into the {0} cell", Capsule.PartName(to))
                : Shared.Loc.Get("inv.move.your_bags", "your bags");
            return to >= 0
                ? Shared.Loc.Get("capsule.hint.fix", "ctrl-click or right-click  →  {0}", where)
                : Shared.Loc.Get("inv.hint.move", "ctrl-click  →  {0}", where);
        }

        // CONNECT: the game's own act, pressed through as the dock pressed it (vanilla
        // opened first if it had let the capsule go). CreateCyborg reads the cells,
        // consumes what fits, and makes the android.
        private static void CapsuleConnect(ItemInfo prop)
        {
            _capArmed = false;
            if (prop == null)
            {
                return;
            }
            Note("capsule: connect");
            PressThingAct(prop, ConnectAct);
            _forceRefresh = true;
            _nextRefresh = 0f;
        }

        // ---------- the paint ----------

        private static void PaintCapsule(int hit, bool holding, bool body, int robots, int wholes, bool live)
        {
            CapsuleView v = _cap;
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5.5f);
            bool routing = _capRoute >= 0 || (holding && hit >= 0 && hit < Capsule.Cells);
            Color glow = CapCyan;
            glow.a = routing ? 0.55f + 0.3f * pulse : 0f;
            SetColor(v.Glow, glow);
            for (int k = 0; k < Capsule.Cells; k++)
            {
                bool filled = CapSlots[k] != null && !string.IsNullOrEmpty(CapSlots[k].itemKey);
                bool routed = k == _capRoute;
                bool robot = _capArmed && body && k != Capsule.Body && !CapFits[k];
                // the limb: the painting as it is, the hologram when what is in it fits,
                // grey in an amber rim while Confirm shows what becomes a robot part,
                // bright where a held part goes. THE TRUNK IS THE BODY'S: its chest and
                // its hips light with the body until Confirm marks them robot parts.
                bool trunk = (k == CapChest || k == CapPelvis) && CapFits[Capsule.Body] && !robot;
                Color part = Color.clear, partGlow = Color.clear;
                if (routed)
                {
                    part = Color.Lerp(CapLit, CapCyanHot, pulse);
                    part.a = 0.96f;
                    partGlow = CapCyanHot;
                    partGlow.a = 0.6f + 0.3f * pulse;
                }
                else if (CapFits[k] || trunk)
                {
                    part = CapLit;
                    part.a = 0.96f;
                    partGlow = CapLit;
                    partGlow.a = 0.95f;
                }
                else if (robot)
                {
                    part = CapAmber;
                    part.a = 0.20f + 0.10f * pulse;
                    partGlow = CapAmber;
                    partGlow.a = 0.6f + 0.35f * pulse;
                }
                SetColor(v.Part[k], part);
                SetColor(v.PartGlow[k], partGlow);
                // the cell's lamp: where a held part goes, a robot part to confirm, a wrong
                // part, a whole body that this one part uses up
                bool wrong = filled && !CapFits[k];
                Color lamp = routed ? new Color(CapCyanHot.r, CapCyanHot.g, CapCyanHot.b, 0.7f + 0.3f * pulse)
                    : robot ? new Color(CapAmber.r, CapAmber.g, CapAmber.b, 0.5f + 0.45f * pulse)
                    : wrong || CapWhole[k] ? new Color(CapRed.r, CapRed.g, CapRed.b, 0.85f)
                    : Color.clear;
                SetShown(v.Lamp[k], lamp.a > 0f);
                SetColor(v.Lamp[k], lamp);
                // the mark: it fits, or it is not this cell's; and at the cell's foot the
                // warning that a whole body is used up whole
                string mark = !filled ? null : wrong ? "kit_cap_bad" : "kit_cap_ok";
                SetShown(v.Mark[k], mark != null);
                SetShown(v.Warn[k], CapWhole[k]);
                if (mark != null)
                {
                    Sprite s = Theme.Kit(mark, 0);
                    if (v.Mark[k].sprite != s) { v.Mark[k].sprite = s; }
                }
                // the donor's name under the cell, as written; "Whole body" over it
                string name = filled && CapSlots[k].common != null ? CapSlots[k].common.charaName ?? string.Empty : string.Empty;
                if (v.Name[k].text != name) { v.Name[k].text = name; }
                SetShown(v.Name[k], name.Length > 0);
                string caption = CapWhole[k] ? Shared.Loc.Get("capsule.whole_body", "Whole body") : string.Empty;
                if (v.Caption[k].text != caption) { v.Caption[k].text = caption; }
                SetShown(v.Caption[k], caption.Length > 0);
                PaintArrow(k, wrong ? CapHome[k] : -1);
            }
            // the close
            Sprite close = Theme.Kit(hit == HitClose ? "kit_cap_close_hot" : "kit_cap_close", 0);
            if (v.Close.sprite != close) { v.Close.sprite = close; }
            PaintCapsuleKey(hit, body, robots, wholes, live);
            PaintPicker(hit);
        }

        private static string CapsuleTitle()
        {
            return Shared.Loc.Get("capsule.title", "Android Assembly");
        }

        // A wrong part's arrow: from its cell's edge to the edge of the cell it belongs in
        private static void PaintArrow(int k, int to)
        {
            Image shaft = _cap.Shaft[k], head = _cap.Head[k];
            bool on = to >= 0 && to != k;
            SetShown(shaft, on);
            SetShown(head, on);
            if (!on)
            {
                return;
            }
            Vector2 a = CapCellCentre(k), b = CapCellCentre(to);
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 1f) { return; }
            Vector2 u = d / len;
            float trim = CellBox * 0.62f;
            // two parts swapped point at each other along one line: each keeps to its side
            Vector2 side = new Vector2(-u.y, u.x) * 1.6f;   // to its own right, so the pair part
            Vector2 from = a + u * trim + side, end = b - u * trim + side;
            float run = Mathf.Max(0f, (end - from).magnitude);
            float angle = Mathf.Atan2(-u.y, u.x) * Mathf.Rad2Deg;   // y runs down in our space
            Color ink = new Color(CapAmber.r, CapAmber.g, CapAmber.b, 0.9f);
            var rs = shaft.rectTransform;
            rs.anchorMin = rs.anchorMax = new Vector2(0f, 1f);
            rs.pivot = new Vector2(0f, 0.5f);
            rs.anchoredPosition = new Vector2(from.x, -from.y);
            rs.sizeDelta = new Vector2(Mathf.Max(0f, run - 2f), 1.1f);
            rs.localRotation = Quaternion.Euler(0f, 0f, angle);
            SetColor(shaft, ink);
            var rh = head.rectTransform;
            rh.anchorMin = rh.anchorMax = new Vector2(0f, 1f);
            rh.pivot = new Vector2(1f, 0.5f);
            rh.anchoredPosition = new Vector2(end.x, -end.y);
            rh.sizeDelta = new Vector2(4.6f, 4.6f);
            rh.localRotation = Quaternion.Euler(0f, 0f, angle);
            SetColor(head, ink);
        }

        // CONNECT AT THE FIGURE'S BASE: unlit "Add a body" until a body is in; Connect
        // (one press when complete); Confirm burning brighter with Cancel beside it once asked,
        // the robot parts flashing on the figure; what it costs in a line over it.
        private static void PaintCapsuleKey(int hit, bool body, int robots, int wholes, bool live)
        {
            CapsuleView v = _cap;
            float w = CapW, h = CapH;
            bool armed = _capArmed && body;
            bool can = live && body;
            bool pressed = hit == HitKey && _capPress == HitKey && Input.GetMouseButton(0);
            string face = !can ? "kit_cap_key_off" : armed ? "kit_cap_key_arm"
                : pressed ? "kit_cap_key_down" : hit == HitKey ? "kit_cap_key_hot" : "kit_cap_key";
            Sprite s = Theme.Kit(face, 12);
            if (v.Key.sprite != s) { v.Key.sprite = s; }
            float keyW = armed ? CapKeyArmW : CapKeyW;
            float keyX = armed ? 9f : (w - CapKeyW) * 0.5f;
            float keyY = h - 9.5f - CapKeyH;
            Theme.Place(v.Key, keyX, keyY, keyW, CapKeyH);
            Theme.Place(v.KeyText, 0f, pressed ? 0.3f : 0f, keyW, CapKeyH);
            string word = !body ? Shared.Loc.Get("capsule.add_body", "Add a body")
                : armed ? Shared.Loc.Get("capsule.confirm", "Confirm")
                : Shared.Loc.Get("unit.prop.connect", "Connect");
            if (v.KeyText.text != word) { v.KeyText.text = word; }
            SetColor(v.KeyText, !can ? CapDimInk : armed ? CapArmInk : CapTitleInk);
            SetShown(v.Cancel, armed);
            if (armed)
            {
                string cancel = Shared.Loc.Get("capsule.cancel", "Cancel");
                if (v.Cancel.text != cancel) { v.Cancel.text = cancel; }
                Theme.Place(v.Cancel, keyX + keyW + 4f, keyY, 28f, CapKeyH);
                SetColor(v.Cancel, hit == HitCancel ? CapTitleInk : CapNameInk);
            }
            // the line over the key: what Connect will cost, worded again only when
            // one of its inputs moved
            int said = ((robots * 8 + wholes) * 2 + (body ? 1 : 0)) * 4 + (live ? 2 : 0) + (armed ? 1 : 0);
            SetColor(v.Hint, CapNameInk);
            if (said == _capHintSaid && v.Hint.text != null)
            {
                return;
            }
            _capHintSaid = said;
            string hint = string.Empty;
            if (body)
            {
                string whole = wholes > 0 ? Shared.Loc.Get("capsule.hint.whole", "Whole body used up") : null;
                string robot = robots > 0 ? Shared.Loc.Plural("capsule.hint.robots", "{0} robot part", "{0} robot parts", robots) : null;
                hint = whole != null && robot != null ? whole + "  " + Shared.Loc.Separator.Trim() + "  " + robot
                    : whole ?? robot ?? Shared.Loc.Get("capsule.hint.complete", "Complete");
                if (!live)
                {
                    hint = Shared.Loc.Get("capsule.hint.far", "Connect when you're at the capsule");
                }
            }
            if (v.Hint.text != hint) { v.Hint.text = hint; }
            SetShown(v.Hint, hint.Length > 0);
        }

        // a key's word shrinks to its key rather than spill past it, as it can in half a
        // row; at its own size it is the key's word as it always was
        private static void FitKeyWord(TextMeshProUGUI word)
        {
            word.enableAutoSizing = true;
            word.fontSizeMax = word.fontSize;
            word.fontSizeMin = word.fontSize * 0.6f;
        }

        // what the cursor carries over the panel: where the held part will go, or that a
        // click on an empty cell lists what fits it
        private static void CapsuleBadge(int hit, bool holding)
        {
            if (holding && _capRoute >= 0)
            {
                CursorBadge.Show(Shared.Loc.Get("capsule.badge.route", "into the {0} cell", Capsule.PartName(_capRoute)),
                    HudGlyphs.Get("move"));
            }
            else if (holding && hit >= 0 && hit < Capsule.Cells)
            {
                ItemSlot held = _mn.inventory.hoverSlot;
                if (Capsule.Fits(_mn.gameMN, held, hit))
                {
                    return;
                }
                int home = Capsule.Home(_mn.gameMN, held);
                CursorBadge.Show(home >= 0
                    ? Shared.Loc.Get("capsule.badge.belongs", "not this cell: it goes in the {0} cell", Capsule.PartName(home))
                    : Shared.Loc.Get("capsule.badge.not_part", "not a part: it will not light"), null);
            }
            else if (!holding && hit >= 0 && hit < Capsule.Cells && _pickFor < 0
                && (CapSlots[hit] == null || string.IsNullOrEmpty(CapSlots[hit].itemKey)))
            {
                CursorBadge.Show(Shared.Loc.Get("capsule.badge.pick", "click  →  what fits here"), null);
            }
        }

        // ---------- the picker ----------

        private static void ClosePicker()
        {
            _pickFor = -1;
            _pickHot = -1;
            Pieces.Clear();
            if (_cap != null && _cap.Picker != null && _cap.Picker.gameObject.activeSelf)
            {
                _cap.Picker.gameObject.SetActive(false);
            }
        }

        // WHAT FITS THIS CELL, from where crafting reaches: your two bags, then the
        // storage in reach (the vicinity's, the same rule), each with where it is. A
        // whole person for a part cell is listed after the parts, and says it is used
        // up whole. A favourite stays in your bags, so it is not offered.
        private static void OpenPicker(int k)
        {
            EnsureCapsuleView();
            Pieces.Clear();
            InventoryManager inv = _mn.inventory;
            GameManager g = _mn.gameMN;
            CommonStates you = g.pMove != null ? g.pMove.common : null;
            if (you != null && you.bag != null && you.bag.slots != null)
            {
                AddPieces(you.bag.slots, you.bag, Shared.Loc.Get("capsule.pick.your_bag", "Your bag"), k, true);
            }
            var shared = new ItemSlot[Mathf.Min(inv.baseCount, inv.itemSlot.Length)];
            System.Array.Copy(inv.itemSlot, shared, shared.Length);
            AddPieces(shared, null, Shared.Loc.Get("inv.shared_bag", "Shared Bag"), k, true);
            List<InventorySlot> stores = ReachStoresNow();
            for (int i = 0; i < stores.Count; i++)
            {
                if (ReferenceEquals(stores[i], _deviceFor)) { continue; }
                AddPieces(VanillaContainerUI.LiveSlots(inv, stores[i]), stores[i], StoreName(stores[i]), k, false);
            }
            // the parts before the whole bodies, each kept in the order found
            var parts = Pieces.FindAll(p => !p.Whole);
            parts.AddRange(Pieces.FindAll(p => p.Whole));
            Pieces.Clear();
            Pieces.AddRange(parts);
            _pickFor = k;
            _pickHot = -1;
            _cap.Picker.gameObject.SetActive(true);
            LayoutPicker();
        }

        private static void AddPieces(ItemSlot[] slots, InventorySlot from, string where, int k, bool yours)
        {
            if (slots == null)
            {
                return;
            }
            GameManager g = _mn.gameMN;
            for (int i = 0; i < slots.Length; i++)
            {
                ItemSlot s = slots[i];
                if (s == null || string.IsNullOrEmpty(s.itemKey) || !Capsule.Fits(g, s, k))
                {
                    continue;
                }
                if (yours && Favourites.IsFavourite(s))
                {
                    continue;
                }
                Pieces.Add(new Piece { Slot = s, From = from, Where = where, Whole = k != Capsule.Body && Capsule.Whole(s) });
            }
        }

        private static void LayoutPicker()
        {
            CapsuleView v = _cap;
            int shown = Mathf.Min(Pieces.Count, PickMaxRows);
            float bodyH = shown > 0 ? shown * PickRowH : 11f;
            float h = PickHeadH + bodyH + 4f;
            Vector2 c = CapCellCentre(_pickFor);
            // beside a cell on either side, under one down the middle, inside the panel
            bool middle = Mathf.Abs(c.x - CapW * 0.5f) < 5f;
            float x = middle ? c.x - PickW * 0.5f
                : c.x < CapW * 0.5f ? c.x + CellBox * 0.5f + 2f : c.x - CellBox * 0.5f - 2f - PickW;
            float y = middle ? c.y + CellBox * 0.5f + 2f : c.y - CellBox * 0.5f;
            x = Mathf.Clamp(x, 4f, Mathf.Max(4f, CapW - PickW - 4f));
            y = Mathf.Clamp(y, 4f, Mathf.Max(4f, CapH - h - 4f));
            Theme.Place(v.Picker, x, y, PickW, h);
            Theme.Place(v.PickerBack, 0f, 0f, PickW, h);
            string title = Capsule.PartName(_pickFor);
            if (v.PickerTitle.text != title) { v.PickerTitle.text = title; }
            Theme.Place(v.PickerTitle, 5f, 1.5f, PickW - 20f, PickHeadH - 2f);
            float close = 8.5f;
            Theme.Place(v.PickerClose, PickW - close - 2.5f, 2f, close, close);
            v.PickerClose.preserveAspect = false;
            SetShown(v.PickerNone, shown == 0);
            if (shown == 0)
            {
                string none = Shared.Loc.Get("capsule.pick.none", "No fitting pieces");
                if (v.PickerNone.text != none) { v.PickerNone.text = none; }
                Theme.Place(v.PickerNone, 6f, PickHeadH, PickW - 12f, 10f);
            }
            while (v.Rows.Count < shown)
            {
                v.Rows.Add(NewPickRow(v.Rows.Count));
            }
            for (int i = 0; i < v.Rows.Count; i++)
            {
                PickRow row = v.Rows[i];
                bool on = i < shown;
                SetShown(row.Rect, on);
                if (!on) { continue; }
                Piece p = Pieces[i];
                bool more = i == PickMaxRows - 1 && Pieces.Count > PickMaxRows;
                Theme.Place(row.Rect, 2f, PickHeadH + i * PickRowH, PickW - 4f, PickRowH);
                Theme.Place(row.Band, 0f, 0.5f, PickW - 4f, PickRowH - 1f);
                ItemData data = _mn.itemMN != null ? _mn.itemMN.FindItem(p.Slot.itemKey) : null;
                row.Icon.sprite = p.Slot.itemImage != null ? p.Slot.itemImage : data != null ? data.itemSprite : null;
                row.Icon.enabled = row.Icon.sprite != null;
                Theme.Place(row.Icon, 2.5f, 1.5f, PickRowH - 3f, PickRowH - 3f);
                string name = p.Slot.common != null && !string.IsNullOrEmpty(p.Slot.common.charaName)
                    ? p.Slot.common.charaName : data != null ? data.GetItemName() : p.Slot.itemKey;
                row.Name.text = more ? Shared.Loc.Get("capsule.pick.more", "{0} more in reach", Pieces.Count - PickMaxRows + 1) : name;
                Theme.Place(row.Name, PickRowH + 1.5f, 1.5f, PickW - PickRowH - 8f, 8f);
                row.Where.text = more ? string.Empty : p.Where;
                Theme.Place(row.Where, PickRowH + 1.5f, 9.5f, PickW - PickRowH - 8f, 7f);
                SetShown(row.Icon, !more);
                bool whole = p.Whole && !more;
                SetShown(row.Warn, whole);
                SetShown(row.Whole, whole);
                if (whole)
                {
                    row.Whole.text = Shared.Loc.Get("capsule.pick.whole", "Used up whole");
                    Theme.Place(row.Whole, PickRowH + 1.5f, 9.5f, PickW - PickRowH - 8f, 7f);
                    float m = 5.6f;
                    float wordW = row.Whole.preferredWidth;
                    Theme.Place(row.Warn, PickW - 4f - 6.5f - wordW - m - 1f, 10.2f, m, m);
                }
            }
        }

        private static void PaintPicker(int hit)
        {
            if (_pickFor < 0 || _cap.Picker == null || !_cap.Picker.gameObject.activeSelf)
            {
                return;
            }
            _pickHot = hit >= HitRow ? hit - HitRow : -1;
            for (int i = 0; i < _cap.Rows.Count; i++)
            {
                bool more = i == PickMaxRows - 1 && Pieces.Count > PickMaxRows;
                Color band = i == _pickHot && !more ? new Color(CapCyan.r, CapCyan.g, CapCyan.b, 0.22f) : Color.clear;
                SetColor(_cap.Rows[i].Band, band);
            }
            Sprite close = Theme.Kit(hit == HitPickerClose ? "kit_cap_close_hot" : "kit_cap_close", 0);
            if (_cap.PickerClose.sprite != close) { _cap.PickerClose.sprite = close; }
        }

        // A row picked: that piece into the cell, as Ctrl+click would move it - the
        // capsule's write reported as any cell's is, and a machine it came from told
        private static void TakePiece(int i)
        {
            int k = _pickFor;
            bool more = i == PickMaxRows - 1 && Pieces.Count > PickMaxRows;
            if (k < 0 || i < 0 || i >= Pieces.Count || more || _devicePlate == null || k >= _devicePlate.Cells.Count)
            {
                return;
            }
            Piece p = Pieces[i];
            ItemSlot into = _devicePlate.Cells[k].Slot;
            InventoryManager inv = _mn.inventory;
            ClosePicker();
            if (into == null || !string.IsNullOrEmpty(into.itemKey) || p.Slot == null
                || string.IsNullOrEmpty(p.Slot.itemKey) || !Capsule.Fits(_mn.gameMN, p.Slot, k))
            {
                return;   // it moved meanwhile: nothing is put anywhere it was not asked to go
            }
            int fromIndex = p.From != null ? SlotIndexIn(p.From, p.Slot) : -1;
            inv.SlotToSlot(p.Slot, into);
            ReportWrite(_devicePlate, into);
            if (fromIndex >= 0 && ContainerPolicy.IsViewedRack(p.From))
            {
                ContainerPolicy.AfterWrite(_mn, p.From, fromIndex);
            }
            Plugin.Log.LogInfo($"Capsule: {into.itemKey} from {p.Where} into cell {k}");
            AfterCtrlMove();
        }

        // harness: the panel as it stands (read-only)
        internal static string DeviceProbe()
        {
            if (_devicePlate == null || _cap == null)
            {
                return "no device panel (target " + (_target != null ? _target.GetType().Name : "-") + ")";
            }
            ReadCapsule(out bool body, out int robots, out int wholes);
            var sb = new System.Text.StringBuilder();
            var r = _devicePlate.Window.Rect;
            sb.Append("panel ").Append(r.sizeDelta).Append(" at ").Append(r.anchoredPosition)
                .Append(" active=").Append(_devicePlate.Window.Go.activeInHierarchy)
                .Append(" body=").Append(body).Append(" robots=").Append(robots).Append(" wholes=").Append(wholes)
                .Append(" red=").Append(CapWrongs)
                .Append(" armed=").Append(_capArmed).Append(" picker=").Append(_pickFor)
                .Append(" key='").Append(_cap.KeyText.text).Append("' hint='").Append(_cap.Hint.text).Append('\'');
            for (int k = 0; k < Capsule.Cells; k++)
            {
                ItemSlot s = CapSlots[k];
                sb.Append(" | ").Append(k).Append(':')
                    .Append(s == null || string.IsNullOrEmpty(s.itemKey) ? "-" : s.itemKey)
                    .Append(CapFits[k] ? " fits" : "").Append(CapWhole[k] ? " whole" : "")
                    .Append(CapHome[k] >= 0 ? " home=" + CapHome[k] : "");
                int to = CapsuleFixTo(k);
                if (to != -2) { sb.Append(to >= 0 ? " ctrl->" + to : " ctrl->bags"); }
            }
            return sb.ToString();
        }
    }
}
