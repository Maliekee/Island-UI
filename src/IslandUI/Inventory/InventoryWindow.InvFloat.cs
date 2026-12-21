using IslandUI.UI;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    internal static partial class InventoryWindow
    {
        // THE TARGET'S INVENTORY FLOATS LEFT TOO (Mal, on the body that opens on
        // its loot: "give the target inventory the same opportunity as the
        // character sheet"). The window a target's grid opens in - a person's or
        // a body's bag (GroupBag), a chest's grid (the character group, wearing
        // the leather) - may stand in the free left slot instead of the middle,
        // its foot on the slot's floor. The sheet's own rule, run a second time
        // on its own setting (Settings.InventoryFloatLeft): the same dock chip
        // beside the window's close switches it in play, a left window opening
        // sends it back to the middle and closing the last brings it back, and
        // a click on the chip slides it (Float.cs). It is DRAGGED as the sheet is
        // (Mal on PR #275: "I can't drag it with the mouse like the character
        // sheet"), by the sheet's own drag (TickSheetDrag), from anywhere on it
        // that has no press of its own - not a cell, an act or a control
        // (InvHandleAt).
        //
        // BOTH IN THE SLOT: the sheet stands on the inventory, as it does in the
        // middle - the grid at the slot's floor, the sheet's floor on its top
        // rail, its top rail where it always is (the sheet scrolls in what is
        // left). Inventory left and sheet in the middle: the sheet comes down to
        // the dock, since nothing of the target's stands under it there now.
        private static int _invFloatGroup = -1;   // this layout's inventory group, or -1
        private static float _invFloat;           // 0 the middle .. 1 the left slot
        private static float _invShiftX;          // this layout's x offset of the window
        private static float _invSpan;            // the slide's length in root units, for a drag
        private static bool _invFloatActive;      // laid out away from the middle this layout
        private static bool _invLaidOut;          // the window was placed by the last layout
        private static bool _invSliding;
        private static bool _invFreeSeen;
        // where the window stood in the middle this layout, before the float moved
        // it: the middle's outline in a drag reads it (PlaceInvDropZone)
        private static float _invMidHi = float.NaN, _invMidLo = float.NaN;
        private static Image _invTab;
        private static bool _invTabPressed;

        // the slide eases; a drag follows the pointer as it is
        private static float InvFloatEase()
        {
            return _floatDragging && _dragInv ? _invFloat : _invFloat * _invFloat * (3f - 2f * _invFloat);
        }

        private static bool InvDragging => _floatDragging && _dragInv;

        // which group is the target's inventory, as bound for this layout
        private static int InvGroupBound()
        {
            int g = Focus() is CommonStates ? GroupBag : IsLeather(GroupCharacter) ? GroupCharacter : -1;
            return g >= 0 && _groupW[g] > 0f ? g : -1;
        }

        private static bool InvFloatPossible()
        {
            return _invFloatGroup >= 0 && _root != null && Slot.Read(_mn, (RectTransform)_root.transform);
        }

        private static float InvFloatTarget()
        {
            return Settings.InventoryFloatLeft.Value && LeftSlotFree() ? 1f : 0f;
        }

        // From LayoutFloat, once the columns have their x.
        private static void LayoutInvFloat(bool pinned, float barX, bool free)
        {
            _invShiftX = 0f;
            _invFloatActive = false;
            _invFloatGroup = InvGroupBound();
            if (_invLaidOut && free != _invFreeSeen)
            {
                _invSliding = true;
            }
            _invFreeSeen = free;
            _invLaidOut = false;
            if (!_invSliding && !InvDragging)
            {
                _invFloat = InvFloatTarget();
            }
            _invSpan = pinned && InvFloatPossible() ? Slot.Left - barX : 0f;
            if (!pinned || _invFloat <= 0f || !InvFloatPossible())
            {
                return;
            }
            _invShiftX = (Slot.Left - barX) * InvFloatEase();
            _invFloatActive = true;
        }

        // After the plates are stacked and before the sheet hangs: the window's
        // foot eased from where it stands in the middle down (or up) to the
        // slot's floor. The x was given with every plate (FloatShiftX).
        private static void ShiftInvFloatY()
        {
            int g = _invFloatGroup;
            if (g < 0 || _groupMembers[g] == 0)
            {
                _invMidHi = _invMidLo = float.NaN;
                return;
            }
            _invMidHi = _groupHi[g];
            _invMidLo = _groupLo[g];
            if (!_invFloatActive)
            {
                return;
            }
            float dy = (Slot.Bottom - _groupLo[g]) * InvFloatEase();
            if (Mathf.Abs(dy) < 0.01f)
            {
                return;
            }
            for (int i = 0; i < _platesUsed; i++)
            {
                Plate p = Plates[i];
                if (p.Group != g || p.IsGroupFrame)
                {
                    continue;
                }
                Vector2 at = p.Window.Rect.anchoredPosition;
                p.Window.Rect.anchoredPosition = new Vector2(at.x, at.y + dy);
            }
            _groupLo[g] += dy;
            _groupHi[g] += dy;
        }

        // Every frame, from TickFloat: the slide, or a layout the moment the slot
        // or the setting changes. True when a layout is wanted.
        private static bool StepInvFloat()
        {
            if (InvDragging)
            {
                return false;   // the drag lays out as the pointer moves (TickSheetDrag)
            }
            float to = InvFloatTarget();
            if (!_invLaidOut)
            {
                _invSliding = false;
                _invFloat = to;
                return false;
            }
            if (_invSliding)
            {
                _invFloat = Mathf.MoveTowards(_invFloat, to, Time.unscaledDeltaTime / FloatSeconds);
                _invSliding = !Mathf.Approximately(_invFloat, to);
                return true;
            }
            return !Mathf.Approximately(_invFloat, to) || LeftSlotFree() != _invFreeSeen;
        }

        // After the frames: the inventory's dock chip, left of its close, the
        // sheet's chip and glyph (PaintDockChip). A child of the frame, so it
        // rides the slide with it.
        private static void PlaceInvFloatTab()
        {
            int g = _invFloatGroup;
            int index = g >= 0 ? _groupFrame[g] : -1;
            _invLaidOut = index >= 0 && _groupMembers[g] > 0;
            bool show = _invLaidOut && _colAnchorX[CharacterColumn] < 0.5f && InvFloatPossible()
                && Plates[index].Close != null && Plates[index].Close.gameObject.activeSelf;
            if (!show)
            {
                if (_invTab != null && _invTab.gameObject.activeSelf)
                {
                    _invTab.gameObject.SetActive(false);
                }
                return;
            }
            Plate frame = Plates[index];
            if (_invTab == null)
            {
                _invTab = Theme.KitImage(frame.Window.Go.transform, "IslandUI_InvDock", "kit_dock_left_idle", 0, Color.white);
                _invTab.raycastTarget = true;
                _invTab.preserveAspect = true;
            }
            if (_invTab.transform.parent != frame.Window.Go.transform)
            {
                _invTab.transform.SetParent(frame.Window.Go.transform, false);
            }
            if (!_invTab.gameObject.activeSelf)
            {
                _invTab.gameObject.SetActive(true);
            }
            RectTransform close = frame.Close.rectTransform;
            float size = close.sizeDelta.x;
            RectTransform r = _invTab.rectTransform;
            r.anchorMin = close.anchorMin;
            r.anchorMax = close.anchorMax;
            r.pivot = close.pivot;
            r.sizeDelta = new Vector2(size, size);
            r.anchoredPosition = new Vector2(close.anchoredPosition.x - size - TileGap, close.anchoredPosition.y);
            r.SetAsLastSibling();
            PaintDockChip(_invTab, Settings.InventoryFloatLeft.Value, false, false);
            PlaceLift();
        }

        // The drag's door, as FloatDragAllowed is the sheet's: laid out with its
        // chip up (the chip is where the setting shows), and a slide to make.
        private static bool InvFloatDragAllowed()
        {
            return _invLaidOut && _invTab != null && _invTab.gameObject.activeInHierarchy
                && InvFloatPossible() && Mathf.Abs(_invSpan) > 1f;
        }

        // THE WHOLE WINDOW IS ITS HANDLE, as the sheet's is (Mal on PR #275: "It
        // should work elsewhere on the window as well, like the character sheet,
        // but not on slots in the inventory window that actually have another
        // handler for mouse press"): the leather, its head and name plate, the
        // margins, the gaps between cells, the section heads - everywhere a press
        // has nothing else to do. Not a cell (empty ones too: a hand puts down
        // there), an act, a button, a tile, a scrollbar, any Selectable (the
        // filter field), the close or the dock chip; nor with an item in the hand.
        private static bool OverInvHandle(Camera cam)
        {
            return InvHandleAt(Input.mousePosition, cam);
        }

        private static bool InvHandleAt(Vector2 m, Camera cam)
        {
            int g = _invFloatGroup;
            int index = g >= 0 ? _groupFrame[g] : -1;
            if (index < 0 || !HandEmpty())
            {
                return false;
            }
            Plate frame = Plates[index];
            bool inside = Hits(frame.Window.Rect, m, cam);
            for (int i = 0; i < _platesUsed && !inside; i++)
            {
                // the name plate hangs half out over the top rail
                Plate p = Plates[i];
                inside = p.Group == g && p.IsTitle && p.Window.Go.activeInHierarchy && Hits(p.Window.Rect, m, cam);
            }
            if (!inside || HitsImage(frame.Close, m, cam) || HitsImage(_invTab, m, cam)
                || HitsSelectable(frame.Window.Go, m, cam))
            {
                return false;
            }
            for (int i = 0; i < _platesUsed; i++)
            {
                Plate p = Plates[i];
                if (p.Group != g || p.IsGroupFrame || !p.Window.Go.activeInHierarchy)
                {
                    continue;
                }
                if (p.Frozen == 0 && CellAt(p, m, cam) != null
                    || p.Acts != null && p.Acts.SocketAt(m)
                    || HitsAny(p.Buttons, m, cam) || HitsAny(p.Tiles, m, cam)
                    || HitsImage(p.Close, m, cam) || HitsImage(p.Scroll, m, cam) || HitsImage(p.ScrollThumb, m, cam)
                    || HitsImage(p.SheetTrack, m, cam)
                    || HitsSelectable(p.Window.Go, m, cam))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool Hits(RectTransform r, Vector2 m, Camera cam)
        {
            return r != null && RectTransformUtility.RectangleContainsScreenPoint(r, m, cam);
        }

        private static bool HitsImage(Graphic img, Vector2 m, Camera cam)
        {
            return img != null && img.gameObject.activeInHierarchy && Hits(img.rectTransform, m, cam);
        }

        private static bool HitsAny(System.Collections.Generic.List<Image> imgs, Vector2 m, Camera cam)
        {
            for (int i = 0; imgs != null && i < imgs.Count; i++)
            {
                if (HitsImage(imgs[i], m, cam)) { return true; }
            }
            return false;
        }

        // a live uGUI control under the point: a button, a field, a scrollbar
        private static bool HitsSelectable(GameObject root, Vector2 m, Camera cam)
        {
            foreach (Selectable s in root.GetComponentsInChildren<Selectable>(false))
            {
                if (s.IsInteractable() && Hits((RectTransform)s.transform, m, cam))
                {
                    return true;
                }
            }
            return false;
        }

        // Both homes outlined while it is dragged, the sheet's way (PlaceZone):
        // the slot from its floor, and the middle where it stood before the float.
        private static void PlaceInvDropZone()
        {
            int g = _invFloatGroup;
            int index = g >= 0 ? _groupFrame[g] : -1;
            if (index < 0 || float.IsNaN(_invMidHi))
            {
                return;
            }
            float w = Plates[index].Window.Rect.sizeDelta.x;
            float h = _invMidHi - _invMidLo;
            bool left = _invFloat >= 0.5f;
            PlaceZone(0, Slot.Left, Slot.Bottom, w, Slot.Bottom + h, left);
            PlaceZone(1, _colX[CharacterColumn], _invMidLo, w, _invMidHi, !left);
        }

        // the chip's room on the leather's head, so a name there stops short of it
        private static float InvChipReserve(int group)
        {
            return _invTab != null && _invTab.gameObject.activeSelf && group == _invFloatGroup
                ? _invTab.rectTransform.sizeDelta.x + TileGap : 0f;
        }

        // The chip's click, the sheet chip's way (TickFloatTab).
        private static bool TickInvFloatTab(Camera cam)
        {
            if (_invTab == null || !_invTab.gameObject.activeInHierarchy)
            {
                _invTabPressed = false;
                return false;
            }
            bool over = RectTransformUtility.RectangleContainsScreenPoint(
                _invTab.rectTransform, Input.mousePosition, cam);
            if (over && Input.GetMouseButtonDown(0) && !_dragging)
            {
                _invTabPressed = true;
            }
            else if (_invTabPressed && Input.GetMouseButtonUp(0))
            {
                _invTabPressed = false;
                if (over)
                {
                    ToggleInvFloat();
                }
                PaintDockChip(_invTab, Settings.InventoryFloatLeft.Value, over, false);
                return true;
            }
            else if (_invTabPressed && !Input.GetMouseButton(0))
            {
                _invTabPressed = false;
            }
            PaintDockChip(_invTab, Settings.InventoryFloatLeft.Value, over, over && _invTabPressed);
            return over || _invTabPressed;
        }

        private static void ToggleInvFloat()
        {
            Settings.InventoryFloatLeft.Value = !Settings.InventoryFloatLeft.Value;
            _invSliding = true;
        }

        // For the harness: a dock chip pressed, as a click on it does - "inv" the
        // inventory's, "sheet" the sheet's - refused when it is not up.
        internal static string HarnessFloatChip(string which)
        {
            bool sheet = which == "sheet";
            Image chip = sheet ? _floatTab : _invTab;
            if (chip == null || !chip.gameObject.activeInHierarchy)
            {
                return "no chip";
            }
            if (sheet)
            {
                Settings.SheetFloatLeft.Value = !Settings.SheetFloatLeft.Value;
                _floatSliding = true;
                return "sheet left=" + Settings.SheetFloatLeft.Value;
            }
            ToggleInvFloat();
            return "inv left=" + Settings.InventoryFloatLeft.Value;
        }

        // For the harness, read-only: a point on the inventory's head bar, in game
        // pixels from the top left (a shot's own), for a real drag to start at -
        // a third of the way along, half way down the head - and span, how far
        // right the middle is from the slot, in pixels; "none" without one.
        internal static string HarnessInvHead()
        {
            int g = _invFloatGroup;
            int index = g >= 0 ? _groupFrame[g] : -1;
            if (index < 0 || !InvFloatDragAllowed())
            {
                return "none";
            }
            RectTransform fr = Plates[index].Window.Rect;
            Canvas canvas = fr.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.rootCanvas.worldCamera : null;
            var corners = new Vector3[4];
            float floor = float.NegativeInfinity;
            for (int i = 0; i < _platesUsed; i++)
            {
                Plate p = Plates[i];
                if (p.Group != g || p.IsGroupFrame || p.IsTitle || !p.Window.Go.activeInHierarchy)
                {
                    continue;
                }
                p.Window.Rect.GetWorldCorners(corners);
                floor = Mathf.Max(floor, fr.InverseTransformPoint(corners[1]).y);
            }
            Rect r = fr.rect;
            float y = float.IsNegativeInfinity(floor) ? r.yMax - 10f : (r.yMax + floor) * 0.5f;
            Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, fr.TransformPoint(new Vector3(r.xMin + r.width / 3f, y, 0f)));
            // the slide's length in screen pixels, left to middle: a drag's reach
            Transform root = _root.transform;
            float span = RectTransformUtility.WorldToScreenPoint(cam, root.TransformPoint(new Vector3(_invSpan, 0f, 0f))).x
                - RectTransformUtility.WorldToScreenPoint(cam, root.TransformPoint(Vector3.zero)).x;
            return Mathf.RoundToInt(s.x) + "," + Mathf.RoundToInt(Screen.height - s.y) + " span=" + Mathf.RoundToInt(-span);
        }

        // For the harness, read-only: what a press would do at the window's
        // telling spots - the head, a margin, a gap between two cells, a cell, an
        // act, the close, the dock chip - "True" where it would take the window
        // (InvHandleAt), "-" where the spot is not on this window.
        internal static string HarnessInvHandleMap()
        {
            int g = _invFloatGroup;
            int index = g >= 0 ? _groupFrame[g] : -1;
            if (index < 0)
            {
                return "none";
            }
            Plate frame = Plates[index];
            Canvas canvas = frame.Window.Rect.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.rootCanvas.worldCamera : null;
            System.Func<RectTransform, Vector2, string> at = (r, local) =>
                r == null || !r.gameObject.activeInHierarchy ? "-"
                : InvHandleAt(RectTransformUtility.WorldToScreenPoint(cam, r.TransformPoint(local)), cam).ToString();
            Rect fr = frame.Window.Rect.rect;
            Plate grid = null;
            Plate acts = null;
            for (int i = 0; i < _platesUsed; i++)
            {
                Plate p = Plates[i];
                if (p.Group != g || p.IsGroupFrame || !p.Window.Go.activeInHierarchy) { continue; }
                if (grid == null && !p.FreeCells && p.Cols > 1 && p.Shown > 1) { grid = p; }
                if (acts == null && p.Acts != null && p.Acts.FirstSocket() != null) { acts = p; }
            }
            string cell = "-", gap = "-";
            if (grid != null)
            {
                float y = -(grid.CellTop + CellBox * 0.5f);
                cell = at(grid.Window.Content, new Vector2(grid.CellLeft + CellBox * 0.5f, y));
                gap = at(grid.Window.Content, new Vector2(grid.CellLeft + (CellBox + CellPitch) * 0.5f, y));
            }
            RectTransform socket = acts != null ? acts.Acts.FirstSocket() : null;
            return "head=" + at(frame.Window.Rect, new Vector2(fr.center.x, fr.yMax - 6f))
                + " margin=" + at(frame.Window.Rect, new Vector2(fr.xMin + 2f, fr.yMin + 2f))
                + " gap=" + gap + " cell=" + cell
                + " act=" + (socket != null ? at(socket, socket.rect.center) : "-")
                + " close=" + (frame.Close != null ? at(frame.Close.rectTransform, frame.Close.rectTransform.rect.center) : "-")
                + " chip=" + (_invTab != null ? at(_invTab.rectTransform, _invTab.rectTransform.rect.center) : "-");
        }

        // For the harness: where the target's windows stand - which group is the
        // inventory, its frame's left and floor, the sheet's, and both settings.
        internal static string FloatProbe()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("invSetting=").Append(Settings.InventoryFloatLeft.Value)
                .Append(" sheetSetting=").Append(Settings.SheetFloatLeft.Value)
                .Append(" slotFree=").Append(LeftSlotFree())
                .Append(" invGroup=").Append(_invFloatGroup)
                .Append(" invChip=").Append(_invTab != null && _invTab.gameObject.activeInHierarchy)
                .Append(" inv=").Append(FrameAt(_invFloatGroup))
                .Append(" sheet=").Append(Focus() is CommonStates ? FrameAt(GroupCharacter) : "-")
                .Append(" slot=").Append(Slot.Left.ToString("0")).Append(',').Append(Slot.Bottom.ToString("0"))
                .Append(" bar=").Append(_colX[CharacterColumn].ToString("0"));
            return sb.ToString();
        }

        // For the harness: the flight between the middle and the left slot, swept.
        // "both" moves the sheet and the inventory together (a left window opening
        // or closing with both floated), "sheet" the sheet alone over an inventory
        // in the middle, "inv" the inventory alone under a sheet in the middle.
        // Each step is laid out at once and the two frames measured; answers the
        // least room between the sheet's foot and the inventory's head wherever
        // the frames share x (negative: the sheet hangs over it), and the step.
        // Puts both back where their settings say on the way out.
        internal static string HarnessFlightGap(string mode)
        {
            int g = _invFloatGroup;
            if (g < 0 || _groupFrame[g] < 0 || _groupFrame[GroupCharacter] < 0 || !FloatPossible() || !InvFloatPossible())
            {
                return "none";
            }
            float least = float.PositiveInfinity, at = -1f;
            int shared = 0;
            for (int step = 0; step <= 20; step++)
            {
                float t = step / 20f;
                _float = mode == "inv" ? 0f : t;
                _invFloat = mode == "sheet" ? 0f : t;
                _floatSliding = _invSliding = true;
                Layout();
                if (!FrameBox(GroupCharacter, out Rect sheet) || !FrameBox(g, out Rect inv))
                {
                    continue;
                }
                if (sheet.xMax <= inv.xMin + 1f || inv.xMax <= sheet.xMin + 1f)
                {
                    continue;
                }
                shared++;
                float gap = sheet.yMin - inv.yMax;
                if (gap < least) { least = gap; at = t; }
            }
            _float = FloatTarget();
            _invFloat = InvFloatTarget();
            Layout();
            return shared == 0 ? "apart" : "least=" + least.ToString("0.0") + " at=" + at.ToString("0.00") + " shared=" + shared;
        }

        // For the harness: the flight held at t (both windows, "sheet" or "inv" as
        // HarnessFlightGap), for a shot of it mid-way; "off" lets it go home.
        private static float _flightHold = float.NaN;
        private static string _flightHoldMode;

        internal static string HarnessFlightHold(string arg)
        {
            string[] parts = (arg ?? "off").Split('|');
            if (parts[0] == "off" || !float.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out float t))
            {
                _flightHold = float.NaN;
                _floatSliding = _invSliding = true;
                return "released";
            }
            _flightHold = Mathf.Clamp01(t);
            _flightHoldMode = parts.Length > 1 ? parts[1] : "both";
            return "held at " + _flightHold;
        }

        // From TickFloat: true while a harness hold has the flight
        private static bool HoldFlight()
        {
            if (float.IsNaN(_flightHold))
            {
                return false;
            }
            _float = _flightHoldMode == "inv" ? 0f : _flightHold;
            _invFloat = _flightHoldMode == "sheet" ? 0f : _flightHold;
            _floatSliding = _invSliding = true;
            Layout();
            return true;
        }

        // a group's frame in the root's units
        private static bool FrameBox(int group, out Rect box)
        {
            box = default(Rect);
            int index = group >= 0 ? _groupFrame[group] : -1;
            if (index < 0 || _groupMembers[group] == 0 || !Plates[index].Window.Go.activeInHierarchy)
            {
                return false;
            }
            var corners = new Vector3[4];
            Plates[index].Window.Rect.GetWorldCorners(corners);
            Transform root = _root.transform;
            Vector3 lo = root.InverseTransformPoint(corners[0]), hi = root.InverseTransformPoint(corners[2]);
            box = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            return true;
        }

        private static string FrameAt(int group)
        {
            int index = group >= 0 ? _groupFrame[group] : -1;
            if (index < 0 || _groupMembers[group] == 0 || !Plates[index].Window.Go.activeInHierarchy)
            {
                return "-";
            }
            RectTransform r = Plates[index].Window.Rect;
            return r.anchoredPosition.x.ToString("0") + "," + r.anchoredPosition.y.ToString("0")
                + "+" + r.sizeDelta.x.ToString("0") + "x" + r.sizeDelta.y.ToString("0");
        }
    }
}
