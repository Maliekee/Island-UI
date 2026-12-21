using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    // Feature: custom-built view for the innate/aggregated crafting menu.
    //
    // The vanilla panel's floor was a ~40-53ms native canvas-batching frame per open
    // (500 live cells churning ~100 graphics at once — probe data). This
    // view replaces the vanilla "mask" (the 500-button grid) with a FIXED pool of
    // ~cols x (rows+2) minimal cells inside the same craftPanel shell; scrolling
    // REBINDS pooled cells instead of creating/activating anything, positions are
    // computed arithmetic (no GridLayoutGroup, no ContentSizeFitter, no per-cell
    // Buttons), and the shell already sits on its own isolation sub-canvas.
    //
    // Reuse over rebuild:
    // - Data: the CraftOpen prefix pipeline (aggregation -> search -> clamp ->
    //   grouping) runs unchanged; this class only renders craftData[0].craftInfo.
    // - Shell: the vanilla craftPanel GameObject stays (background, header, search
    //   field, activeSelf conventions) — Escape/C/movement integrations untouched.
    // - Cells: cloned from a real recipe button, stripped to Image + icon + count —
    //   native look for free.
    // - Game entry points: clicking calls CraftItem, hovering fills the hidden
    //   vanilla slot and calls ItemDescOpen — consumption rules and the tooltip
    //   (incl. TooltipAvailability) work unmodified.
    //
    // Bench panels (craftPanelID != 0) keep the vanilla grid: OnVanillaOpen()
    // restores the mask and hides this view.
    internal static partial class BrowserShell
    {
        // vanilla's own pitch, by choice: the crafting window uses the original
        // spacing; the cell is the vanilla 20-unit slot, pivot-centred
        private const float CellPitch = UI.Slot.CraftPitch;
        private const float CellHalf = 10f;
        private const float SearchRowH = 14f;       // compact rounded bar
        // The title's ROW is now the filter's. The word "Crafting" is gone and
        // comes back later, with the title plates and the UI kit — a title drawn
        // twice in two places is a title argued about twice.
        // the crafting window's own field in the slot's header (UI.SlotFilter)
        private static UI.FilterField _filter => UI.SlotFilter.Crafting;
        internal static UI.FilterField Filter => _filter;
        private static Image _panelFill;
        // 2, not 0: the content is a RectMask2D, and a field flush with its top edge
        // had the paper's rim clipped off (it cropped some of the search bar at the
        // top). The row wants a hair of air above it.
        private const float SearchTopMargin = 2f;
        private const float CollapseAllW = 18f;     // expand/collapse-all toggle
        private const float SwitchW = 26f;          // sections by bench | by group
        private const float GridToggleW = UI.Slot.HeaderH;
        private const float GroupMarkSize = 7.25f;
        private const float HeaderGap = 3f;
        private const float MarkSpace = 10f;
        private const float RowTextInset = 1f;
        // WI-6: the tab bar owns a row of its own. Sharing the search row was the
        // first attempt and it does not fit — the plate is only ~145 units wide
        // (GridColumns x CellPitch), and two tabs plus a search well wide enough
        // to read a query in overrun it, so "Items" landed on top of the field.
        // A row costs one row of grid height and reads the way tabbed windows are
        // expected to.
        private const float TitleRowH = 13f;  // was the tab bar's height
        // how far the panel is lifted from vanilla's place, clear of the
        // bottom-left buttons, and the grid's nudge from the centred position
        private const float PanelLift = 35f;
        private const float GridOffsetX = -2f;
        private const float SearchRowY = SearchTopMargin + TitleRowH + 2f;

        // The search row is GONE from this window, not hidden in it. The
        // field it held now floats as UI.SearchSurface and belongs to no window,
        // which is the whole point — a field docked into a window's chrome is what
        // made search a per-window feature, and what forced every window that
        // wanted it to reserve a row of its own.
        // 0: the header row lives on the SHELL now, above the grid's own rect, so
        // nothing inside the grid has to leave room for it
        private const float GridTop = 0f;
        // The collapse-all pill shares the title's row now. It was never a search
        // control and does not leave with the search.
        private const float PillRowY = SearchTopMargin;
        private const float PillRowH = TitleRowH;

        private sealed class CellView
        {
            public GameObject Go;
            public RectTransform Rect;
            public Image Background;
            public Image Icon;
            public Text Count;
            public int Recipe = -1;
            public int VanillaCountSize;
            // the blueprint's parts (BrowserShell.Sheet.cs), made on first use
            public Image Square;    // its square of the sheet's grid
            public Image Drawn;     // the recipe as a drawing, when it cannot be made
            public Image Pin;       // the chosen recipe's amber box
            public Outline Halo;    // a thin drawn edge under a colour icon
            public bool OwedDrawing; // its drawing was put off to a later frame
        }

        // Click = select; the detail window renders/crafts the selection.
        // Selection is held BY IDENTITY: the CraftInfo reference is the
        // truth and survives refills AND walking out of bench reach — the grid
        // index (for the cell outline) is re-derived after every list change
        // and simply goes -1 while the recipe isn't displayed.
        internal static int SelectedRecipe = -1;
        // The Items tab pins BY KEY. Recipes pin by CraftInfo identity because a
        // recipe can leave and re-enter the list; an item key never changes, so
        // the same guarantee costs nothing here.
        private static CraftInfo _selectedRef;
        internal static CraftInfo SelectedRef => _selectedRef;

        private sealed class HeaderView
        {
            public GameObject Go;
            public RectTransform Rect;
            public TextMeshProUGUI Label;
            public Image Icon;      // bench item sprite; hidden when none
            public Image Arrow;
            public Image Rule;      // the blueprint's rule from the name to the arrow
            public Image Highlight;
            public int Row;
        }

        private struct RowDef
        {
            // Scroll offsets stay in recipe pitches. A heading occupies half a pitch.
            public float Top;
            public float Height => Header == null ? 1f : UI.Theme.SectionRowHeight / CellPitch;
            public float End => Top + Height;
            public string Header;     // non-null => header row
            public Sprite HeaderIcon; // bench icon beside the label
            public bool HeaderMark;   // ...or a group's mark: a stencil, shown as it is
            public int Count;         // header rows: matching recipes, including folded ones
            public bool Collapsed;    // header rows: section folded shut
            public int[] Recipes;     // length = columns, -1 = empty cell
        }

        // collapsed state per section label; survives rebuilds and reopens.
        // _defaultCollapsed covers sections NOT in the dictionary — so
        // collapse-all also applies to benches that come into reach later
        private static readonly Dictionary<string, bool> CollapsedGroups
            = new Dictionary<string, bool>();
        private static bool _defaultCollapsed;

        private static bool IsCollapsed(string group)
        {
            return CollapsedGroups.TryGetValue(group, out bool collapsed)
                ? collapsed
                : _defaultCollapsed;
        }

        private static GameObject _root;        // replaces the mask, child of craftPanel
        private static RectTransform _content;  // top-left coordinate space for cells
        private static RectTransform _plateRect; // the dark menu surface
        private static Vector2 _panelBasePos;   // vanilla craftPanel position
        // The panel stays where TryHandleOpen lifted it after it closes; only a
        // vanilla open puts it back. The vicinity window reads this to know
        // whether the slot's rect already includes the lift.
        internal static bool PanelLifted { get; private set; }
        private static bool _panelBaseCaptured;
        private static RectTransform _titlePill; // vanilla "Craft" bubble above the panel
        // THE CRAFTING WINDOW WEARS THE KIT'S FRAME TOO (its borders use our own
        // style, like every other window): vanilla's
        // ui_frame on the panel is switched off, PanelFill becomes the kit's
        // textured field tinted down to the bench colour, and a hairline walnut
        // rail closes the shape. The close chip is the settings window's, on the
        // panel's top-right corner, and does what vanilla's close does
        // (LeftPanelState(0)).
        private static Image _panelRail;
        private static Image _vanillaFrame;
        // THE PLATE ROW IS THE TAB ROW (T14): "Crafting" wears
        // the oak plate while this window is up, "In reach" the walnut one beside
        // it, and picking the walnut plate swaps the slot to the vicinity window -
        // same frame, same dimensions, the field changing from bench to parchment.
        private const float TitlePlateX = 9f;

        private static Image _closeChip;
        private static bool _closePressed;
        private static readonly Color KitParch = new Color(238f / 255f, 206f / 255f, 168f / 255f, 1f);

        // THE SHELL: our own window on the root canvas, at the slot (UI.Slot),
        // holding the field, the rail, the tabs, the chip, the header row and
        // the grid. The crafting window used to be vanilla's panel with our fill,
        // cover strip, mask and header layered on it, "several different colours
        // in boxes" - the layers were the boxes.
        // Vanilla's panel stays ACTIVE and invisible underneath, because the game
        // reads craftPanel.activeSelf for its own state; only the bench grid,
        // which is vanilla's, shows it again.
        private static GameObject _shell;
        private static RectTransform _shellRect;
        internal static RectTransform NavigationFrame => _shellRect;
        private static RectTransform _header;

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
        private static Vector2 _titleBasePos;
        private static Vector2 _titleBaseAnchorMin, _titleBaseAnchorMax, _titleBasePivot;
        private static GameObject _maskGo;      // the vanilla grid we displace
        private static Scrollbar _scrollbar;
        private static GameObject _collapseAllGo;             // expand/collapse-all pill
        private static UnityEngine.UI.Image _collapseAllPlate;
        private static UnityEngine.UI.Image _collapseAllArrow;
        private static RectTransform _switch;                 // sections: by bench | by group
        private static Image _switchLit, _switchBench, _switchGroups;
        private static Image _gridToggle, _gridMark;
        private static bool _canFold, _anyExpanded;
        private static HeaderView _hotHeader;
        private static UI.KitTooltip _switchTip;
        private static TMPro.TextMeshProUGUI _noMatches;      // empty-state message
        private static int _matchCount;
        private static int _recipeTotal;   // every recipe in reach, before the words in the field
        private static CellView[] _cells;
        private static HeaderView[] _headers;
        private static int _poolColumns, _poolRows;
        private static readonly List<RowDef> Rows = new List<RowDef>();
        private static float _scroll;           // in rows; 0 = top
        private static int _hoverRecipe = -1;
        private static InventoryManager _inv;
        private static ManagersScript _mn;

        // set by CraftLazyFill's fill prefix; read by the Sections postfix
        internal static bool HandledThisOpen;

        internal static bool Active =>
            Settings.CustomGrid.Value && _root != null && _root.activeInHierarchy
            && _inv != null && _inv.craftPanelID == 0;

        // ---------- open/close ----------

        // Called from the CraftOpen fill prefix for id == 0 when the feature is on.
        // Returns false to fall back to the vanilla path (build failure).
        internal static bool TryHandleOpen(InventoryManager inv, ManagersScript mn)
        {
            if (!EnsureBuilt(inv, mn))
            {
                return false;
            }
            _inv = inv;
            _mn = mn;
            // one occupant of the left slot (D48): the vicinity window yields
            InventoryWindow.CloseReach();
            if (_maskGo.activeSelf)
            {
                _maskGo.SetActive(false);
            }
            ShowVanillaParts(false);
            // THE ORIGINAL FRAME STAYS ON. It used to be switched off so our
            // dark plate could be the menu surface; now the window is meant to look
            // like the game's, and the game's own panel Image is that look, at the
            // right geometry, with no harvest and no timing to get wrong.
            //
            // The first attempt copied Theme.Frame onto our own plate instead, and
            // it rendered a WHITE BOX: the plate is built before Theme.Ensure has
            // run, so the sprite assigned was null, and a null-sprite Image is a
            // white quad. Using vanilla's own enabled Image cannot fail that way.
            // vanilla's frame is off while the shell is up; OnVanillaOpen puts it
            // back for the bench grid, which is vanilla's own
            if (_vanillaFrame != null && _vanillaFrame.enabled)
            {
                _vanillaFrame.enabled = false;
            }
            if (_shell != null && !_shell.activeSelf)
            {
                _shell.SetActive(true);
                _shell.transform.SetAsLastSibling();
            }
            // lift the panel clear of the bottom-left buttons / storage strip
            var panelMove = (RectTransform)mn.uiMN.craftPanel.transform;
            if (!_panelBaseCaptured)
            {
                _panelBasePos = panelMove.anchoredPosition;
                _panelBaseCaptured = true;
            }
            panelMove.anchoredPosition = _panelBasePos
                + new Vector2(0f, PanelLift);
            PanelLifted = true;
            // the vanilla scrollbar (our clone's source) would show a stale thumb
            if (mn.uiMN.craftPanelScroll != null && mn.uiMN.craftPanelScroll.gameObject.activeSelf)
            {
                mn.uiMN.craftPanelScroll.gameObject.SetActive(false);
            }
            SyncGeometry();
            if (!_root.activeSelf)
            {
                _root.SetActive(true);
            }
            EnsureFilter(mn);
            RebuildRows(inv, mn);
            RevealPendingSection(inv, mn);
            UpdateSearchFeedback();
            inv.FindCraftReference(); // player-centered chest scan (vanilla open rhythm)
            CraftingPatches.BeginSweepWindow();
            BindVisible();
            CraftingPatches.EndSweepWindow();

            // The docked detail window rides along with the menu. Selection is
            // sticky: remap the remembered recipe to its index in the new list
            // (it drops only when the recipe truly left the menu).
            if (ItemCard.EnsureBuilt(inv, mn))
            {
                ItemCard.SetVisible(true);
                // the pin persists by identity even when its recipe left the
                // grid (bench out of reach, filtered out): no outline then, and
                // the card shows the out-of-reach state instead
                SelectedRecipe = _selectedRef != null
                    ? System.Array.IndexOf(mn.craftMN.craftData[0].craftInfo, _selectedRef)
                    : -1;
                RefreshSelectionOutlines();
                _hoverRecipe = -2; // indices shifted: force a preview re-fire
                ItemCard.NotifyChanged();
            }
            return true;
        }

        // THE FILTER TAKES THE TITLE'S ROW, and it is built HERE rather than in
        // EnsureBuilt -- which is the bug that made it never appear at all.
        // EnsureBuilt also runs from Prewarm, moments after a save loads, and
        // uiMN.mainInputField (the field we clone) is not populated that early. So
        // Build returned false, EnsureBuilt returned true anyway and was never
        // called again, and there was no filter for the rest of the session.
        //
        // The lesson is not "call it later", it is that AN EARLY-RETURN CACHE MUST
        // NOT CACHE A FAILURE. This one is idempotent and retried on every open, so
        // one bad moment costs one frame instead of the session.
        //
        // FontBody, not FontHeader: a FontHeader line in a 13-unit row is exactly
        // Theme.CaptionH's case, where TMP's Ellipsis overflow DROPS a line too
        // tall for its rect rather than clipping it, silently, space still
        // reserved. That is how "Crafting" once rendered as nothing at all.
        // The slot's shared field (UI.SlotFilter), in this shell's header row
        // while the crafting window is up, at the row's left edge.
        private static void EnsureFilter(ManagersScript mn)
        {
            if (_shellRect == null)
            {
                return;
            }
            // the field ends short of the section switch as well as the pill
            UI.SlotFilter.Attach(_shellRect, mn, UI.Slot.Inset, UI.Slot.Height - UI.Slot.PadTop, dark: true,
                reserve: UI.Slot.PillReserve + SwitchW + GridToggleW + 2f * HeaderGap);
            HandTokensToField();
        }

        // The shared search field lives inside our bar while the custom grid
        // is active, and returns to its floating spot for the vanilla/bench grid
        // The only search feedback this window still owns: an empty grid has to
        // say WHY it is empty. The match count and the × went with the bar — they
        // described the FIELD, and the field does not live here any more.
        private static void UpdateSearchFeedback()
        {
            // matches out of everything, as the vicinity and the roster count -
            // but with tokens standing at the field's left the total goes, so the
            // few units left are the typing's
            _filter.SetCount(!FilterOn ? "" : TokensOn ? _matchCount.ToString()
                : _matchCount + "/" + _recipeTotal);
            if (_noMatches != null)
            {
                _noMatches.gameObject.SetActive(FilterOn && _matchCount == 0);
                _noMatches.text = Shared.Loc.Get("craft.no_matches", "No matches");
            }
        }

        // A vanilla-grid open (bench panel, or the feature toggled off): give the
        // mask back and stand down.
        // THE LIFT IS A RELATIVE EDIT OF A VANILLA RECT, and the one thing a hot
        // reload cannot see. A new generation captures the panel's position as
        // its base on the first open and lifts from there - so a panel left
        // lifted by the generation before it climbed PanelLift higher on every
        // reload (the craft window kept moving upwards).
        // Called from Plugin.Teardown as well as from a vanilla open, so the
        // panel a generation hands over is the panel it was handed.
        internal static void RestoreVanillaPanel()
        {
            if (_mn == null || _mn.uiMN == null || _mn.uiMN.craftPanel == null)
            {
                return;
            }
            if (_panelBaseCaptured)
            {
                ((RectTransform)_mn.uiMN.craftPanel.transform).anchoredPosition = _panelBasePos;
                PanelLifted = false;
            }
            if (_titlePill != null)
            {
                _titlePill.anchorMin = _titleBaseAnchorMin;
                _titlePill.anchorMax = _titleBaseAnchorMax;
                _titlePill.pivot = _titleBasePivot;
                _titlePill.anchoredPosition = _titleBasePos;
            }
        }

        // THE GAME'S OWN CRAFTING CONTROLS the shell replaces, where the build has
        // them: the beta's 0.6.0.5 rework added category tabs ("Panel",
        // cateButton_00-05) and page buttons. Left on, the tabs stood out above
        // the shell's top edge. Hidden while the shell is up, back for vanilla's.
        private static readonly string[] VanillaPartNames = { "Panel", "BackButton", "NextButton" };
        private static readonly List<GameObject> _vanillaParts = new List<GameObject>();

        private static void ShowVanillaParts(bool on)
        {
            for (int i = 0; i < _vanillaParts.Count; i++)
            {
                if (_vanillaParts[i] != null && _vanillaParts[i].activeSelf != on)
                {
                    _vanillaParts[i].SetActive(on);
                }
            }
        }

        internal static void OnVanillaOpen()
        {
            ShowVanillaParts(true);
            // a bench menu takes the slot too
            InventoryWindow.CloseReach();
            if (_shell != null && _shell.activeSelf)
            {
                _shell.SetActive(false);
            }
            if (_vanillaFrame != null && !_vanillaFrame.enabled)
            {
                _vanillaFrame.enabled = true;   // the bench grid is vanilla's, frame and all
            }
            if (_root != null && _root.activeSelf)
            {
                _root.SetActive(false);
            }
            if (_scrollbar != null && _scrollbar.gameObject.activeSelf)
            {
                _scrollbar.gameObject.SetActive(false);
            }
            if (_maskGo != null && !_maskGo.activeSelf)
            {
                _maskGo.SetActive(true);
            }
            if (_mn != null && _mn.uiMN != null && _mn.uiMN.craftPanelScroll != null)
            {
                _mn.uiMN.craftPanelScroll.gameObject.SetActive(true);
            }
            // the frame is never switched off any more; only the position
            // needs putting back
            RestoreVanillaPanel();
            if (_mn != null && _mn.uiMN != null && _mn.uiMN.craftPanel != null)
            {
                if (_titlePill != null && !_titlePill.gameObject.activeSelf)
                {
                    _titlePill.gameObject.SetActive(true);
                }
            }
            _hoverRecipe = -1;
            ItemCard.SetVisible(false);
        }

        // ---------- construction ----------

        private static bool EnsureBuilt(InventoryManager inv, ManagersScript mn)
        {
            if (_root != null)
            {
                UI.Slot.Read(mn, _shellRect.parent as RectTransform);
                if (_poolColumns == UI.Slot.CraftCols && _poolRows >= RequiredPoolRows())
                {
                    return true;
                }
                Object.Destroy(_shell); // column config changed: rebuild the pool
                _shell = null;
                _root = null;
            }
            if (mn.uiMN == null || mn.uiMN.craftPanel == null)
            {
                return false;
            }
            Transform panel = mn.uiMN.craftPanel.transform;
            _maskGo = panel.Find("mask") != null ? panel.Find("mask").gameObject : null;
            if (_maskGo == null || inv.itemSlot.Length <= 100 || inv.itemSlot[100] == null)
            {
                return false;
            }

            // leftovers of the days this window lived on vanilla's panel
            for (int i = panel.childCount - 1; i >= 0; i--)
            {
                Transform child = panel.GetChild(i);
                if (child.name == "PanelFill" || child.name == "PanelRail"
                    || child.name == "Close" || child.name == "PlateTabs")
                {
                    Object.Destroy(child.gameObject);
                }
            }
            _vanillaFrame = panel.GetComponent<Image>();
            _vanillaParts.Clear();
            foreach (string part in VanillaPartNames)
            {
                Transform t = panel.Find(part);
                if (t != null)
                {
                    _vanillaParts.Add(t.gameObject);
                }
            }

            Canvas panelCanvas = mn.uiMN.craftPanel.GetComponentInParent<Canvas>();
            if (panelCanvas == null)
            {
                return false;
            }
            if (_shell != null)
            {
                Object.Destroy(_shell);
            }
            _shell = Owned.New("IslandUI_Crafting");
            _shell.transform.SetParent(panelCanvas.rootCanvas.transform, false);
            _shellRect = (RectTransform)_shell.transform;
            _shellRect.anchorMin = Vector2.zero;   // placed from the canvas's bottom-left,
            _shellRect.anchorMax = Vector2.zero;   // like the inventory's columns
            _shellRect.pivot = Vector2.zero;
            UI.CanvasIsolation.Isolate(_shell);
            // the field: the kit's textured parchment, multiplied down to the
            // bench colour by ApplyCraftSurface (D46: dark because this window MAKES)
            _panelFill = UI.Theme.KitImage(_shellRect, "Field", "kit_field", 12, Color.white);
            _panelFill.raycastTarget = true;   // the surface feeds the game's OnUI flag
            Stretch(_panelFill.rectTransform);
            _panelRail = UI.Theme.KitImage(_shellRect, "Rail", "kit_rail", 12, Color.white);
            Stretch(_panelRail.rectTransform);
            _closeChip = UI.CloseChip.Create(_shellRect);
            // Navigation lives in the bottom dock.
            // the header row: the filter and the collapse-all pill, placed by
            // SyncGeometry under the top padding
            var headerGo = Owned.New("Header");
            headerGo.transform.SetParent(_shellRect, false);
            _header = (RectTransform)headerGo.transform;

            _root = Owned.New("CustomCraftGrid");
            _root.transform.SetParent(_shellRect, false);
            var rootRect = (RectTransform)_root.transform;
            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(0f, 1f);
            rootRect.pivot = new Vector2(0f, 1f);

            // the invisible raycast catcher the grid keeps under its cells
            var plateGo = Owned.New("plate");
            plateGo.transform.SetParent(_root.transform, false);
            var plateRect = (RectTransform)plateGo.transform;
            Stretch(plateRect);
            _plateRect = plateRect;
            var plate = plateGo.AddComponent<Image>();
            plate.color = new Color(0f, 0f, 0f, 0f);
            plate.raycastTarget = true;

            // top-left coordinate space + pointer catcher + cell clipping
            var contentGo = Owned.New("content");
            contentGo.transform.SetParent(_root.transform, false);
            _content = (RectTransform)contentGo.transform;
            _content.anchorMin = new Vector2(0f, 0f);
            _content.anchorMax = new Vector2(1f, 1f);
            _content.pivot = new Vector2(0f, 1f);
            _content.offsetMin = Vector2.zero;
            _content.offsetMax = Vector2.zero;
            var mask = contentGo.AddComponent<RectMask2D>(); // clip partial rows, same as vanilla mask
            // Vector4 is (left, bottom, right, top), and NEGATIVE EXPANDS. The
            // sideways expansion is real work: the selection outline reaches 1.5u
            // past its cell, and on the first and last column an exact mask cuts
            // it off. The top stays exact — the cover strip handles that edge.
            //
            // THE BOTTOM WAS EXPANDED FOR THE SAME REASON AND SHOULD NOT HAVE
            // BEEN. Sideways, the thing being saved from the crop is a 1.5u line
            // on a cell that is fully on screen. Downward, the bottom row is the
            // SCROLLING edge — the row there is usually a partial one, so the 3u
            // of slack was not protecting an outline, it was letting a sixth of a
            // cell hang over the panel edge before the crop caught it.
            // Losing the last row's outline underline is the cheaper of the two.
            mask.padding = new Vector4(-3f, 0f, -3f, 0f);
            Image catcher = contentGo.AddComponent<Image>();
            catcher.color = new Color(0f, 0f, 0f, 0f); // absorbs UI raycasts over the grid

            // the collapse-all pill at the header row's right end
            _collapseAllGo = Owned.New("CollapseAll");
            _collapseAllGo.transform.SetParent(_header, false);
            var caRect = (RectTransform)_collapseAllGo.transform;
            caRect.anchorMin = new Vector2(1f, 1f);
            caRect.anchorMax = new Vector2(1f, 1f);
            caRect.pivot = new Vector2(1f, 1f);
            caRect.anchoredPosition = Vector2.zero;
            caRect.sizeDelta = new Vector2(CollapseAllW, UI.Slot.HeaderH);
            _collapseAllPlate = _collapseAllGo.AddComponent<Image>();
            _collapseAllPlate.sprite = UI.Theme.RoundedFill;
            _collapseAllPlate.type = Image.Type.Sliced;
            _collapseAllPlate.raycastTarget = false;
            var caArrowGo = Owned.New("Arrow");
            caArrowGo.transform.SetParent(_collapseAllGo.transform, false);
            _collapseAllArrow = caArrowGo.AddComponent<Image>();
            _collapseAllArrow.sprite = UI.Theme.Kit("kit_fold_all", 0);
            _collapseAllArrow.raycastTarget = false;
            var caArrowRect = (RectTransform)caArrowGo.transform;
            caArrowRect.anchorMin = new Vector2(0.5f, 0.5f);
            caArrowRect.anchorMax = new Vector2(0.5f, 0.5f);
            caArrowRect.pivot = new Vector2(0.5f, 0.5f);
            caArrowRect.anchoredPosition = Vector2.zero;
            caArrowRect.sizeDelta = new Vector2(7f, 7f);
            BuildSwitch();

            _noMatches =UI.Theme.MakeText(_content, "NoMatches",
                UI.Theme.FontBody, UI.Theme.InkDim, TMPro.TextAlignmentOptions.Center);
            var nmRect = (RectTransform)_noMatches.transform;
            nmRect.anchorMin = new Vector2(0f, 1f);
            nmRect.anchorMax = new Vector2(1f, 1f);
            nmRect.pivot = new Vector2(0f, 1f);
            nmRect.offsetMin = new Vector2(0f, -(GridTop + 60f));
            nmRect.offsetMax = new Vector2(0f, -(GridTop + 40f));
            _noMatches.gameObject.SetActive(false);

            BuildPools(inv, mn);
            BuildScrollbar(mn);
            ApplyCraftSurface();
            _poolColumns = UI.Slot.CraftCols;
            _root.SetActive(false); // shown by TryHandleOpen
            Plugin.Log.LogDebug($"Custom craft menu built: {_cells.Length} pooled cells, {_headers.Length} headers");
            return true;
        }

        // build the pool during idle time after a save loads, so the first menu
        // open doesn't pay ~90 Instantiate calls. Also parks the vanilla mask right
        // away: if it is still active when the panel first shows, the open pays the
        // 500-button canvas enable AND the mask->custom swap (measured 53-67ms).
        // Bench opens reactivate it via OnVanillaOpen.
        internal static void Prewarm(ManagersScript mn)
        {
            if (Settings.CustomGrid.Value && mn != null && mn.inventory != null
                && EnsureBuilt(mn.inventory, mn))
            {
                if (_maskGo != null && _maskGo.activeSelf)
                {
                    _maskGo.SetActive(false);
                }
            }
        }

        private static int RequiredPoolRows() => Mathf.CeilToInt(UI.Slot.GridH / CellPitch) + 2;

        private static void BuildPools(InventoryManager inv, ManagersScript mn)
        {
            UI.Slot.Read(mn, _shellRect.parent as RectTransform);
            int columns = UI.Slot.CraftCols;
            int poolRows = RequiredPoolRows();
            _poolRows = poolRows;

            // native look for free: clone a real recipe button, strip logic
            GameObject template = Owned.Instantiate(inv.itemSlot[100].gameObject);
            template.SetActive(false);
            foreach (Component comp in template.GetComponents<Component>())
            {
                if (!(comp is RectTransform) && !(comp is CanvasRenderer) && !(comp is Image))
                {
                    Object.DestroyImmediate(comp);
                }
            }
            var doomed = new List<GameObject>();
            foreach (Transform child in template.transform)
            {
                if (child.name != "itemImage" && child.name != "stack")
                {
                    doomed.Add(child.gameObject);
                }
                else
                {
                    foreach (Component comp in child.GetComponents<Component>())
                    {
                        if (!(comp is RectTransform) && !(comp is CanvasRenderer)
                            && !(comp is Image) && !(comp is Text))
                        {
                            Object.DestroyImmediate(comp);
                        }
                    }
                }
            }
            for (int i = 0; i < doomed.Count; i++)
            {
                Object.DestroyImmediate(doomed[i]);
            }

            _cells = new CellView[columns * poolRows];
            for (int i = 0; i < _cells.Length; i++)
            {
                GameObject go = Owned.Instantiate(template, _content, false);
                go.name = "cell";
                var rect = (RectTransform)go.transform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                Transform iconT = go.transform.Find("itemImage");
                Transform countT = go.transform.Find("stack");
                _cells[i] = new CellView
                {
                    Go = go,
                    Rect = rect,
                    Background = go.GetComponent<Image>(),
                    Icon = iconT != null ? iconT.GetComponent<Image>() : null,
                    Count = countT != null ? countT.GetComponent<Text>() : null,
                };
            }
            Object.Destroy(template);

            // header rows: one TMP label spanning the grid width (font borrowed from
            // the game's canvas, same approach as Sections)
            TMP_FontAsset font = null;
            TextMeshProUGUI reference = mn.uiMN.craftPanel.GetComponentInParent<Canvas>() != null
                ? mn.uiMN.craftPanel.GetComponentInParent<Canvas>().GetComponentInChildren<TextMeshProUGUI>()
                : null;
            if (reference != null)
            {
                font = reference.font;
            }
            _headers = new HeaderView[poolRows * 2]; // even a page of folded headings fits
            float width = columns * CellPitch - 5f;
            for (int i = 0; i < _headers.Length; i++)
            {
                var go = Owned.New("header");
                go.transform.SetParent(_content, false);
                var rect = (RectTransform)go.transform;
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.sizeDelta = new Vector2(width, UI.Theme.SectionRowHeight);
                // Ink on the parchment surface. It was AccentGold, which was
                // right when the grid sat on a dark plate — and now the
                // surface decides, so the swing back to cream on wood is the rule
                // working rather than the argument reopening.
                var label = UI.Theme.MakeText(go.transform, "Label",
                    UI.Theme.FontBody, UI.Theme.Ink, TextAlignmentOptions.MidlineLeft);
                if (font != null)
                {
                    label.font = font;
                }
                // NOTE the font swap above: ApplyCraftSurface runs after this loop,
                // so the material it instances is the one the label actually keeps.
                // Stripping the outline before the swap would have decorated a
                // material that is about to be thrown away.
                label.enableWordWrapping = false;
                var labelRect = (RectTransform)label.transform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;
                var arrowGo = Owned.New("Arrow");
                arrowGo.transform.SetParent(go.transform, false);
                var arrow = arrowGo.AddComponent<Image>();
                arrow.sprite = UI.Theme.Kit(UI.Theme.FoldMark, 0);
                arrow.raycastTarget = false;
                var arrowRect = (RectTransform)arrowGo.transform;
                arrowRect.anchorMin = new Vector2(1f, 0.5f);
                arrowRect.anchorMax = new Vector2(1f, 0.5f);
                arrowRect.pivot = new Vector2(0.5f, 0.5f);
                arrowRect.anchoredPosition = new Vector2(-4f, 0f);
                arrowRect.sizeDelta = UI.Theme.FoldSize;
                // bench icon beside the label, like the detail card's Bench row
                var iconGo = Owned.New("Icon");
                iconGo.transform.SetParent(go.transform, false);
                var icon = iconGo.AddComponent<Image>();
                icon.raycastTarget = false;
                icon.preserveAspect = true;
                var iconRect = (RectTransform)iconGo.transform;
                iconRect.anchorMin = new Vector2(0f, 0.5f);
                iconRect.anchorMax = new Vector2(0f, 0.5f);
                iconRect.pivot = new Vector2(0f, 0.5f);
                iconRect.anchoredPosition = new Vector2(RowTextInset, 0f);
                iconRect.sizeDelta = new Vector2(UI.Theme.SectionIconSize, UI.Theme.SectionIconSize);
                go.SetActive(false);
                _headers[i] = new HeaderView { Go = go, Rect = rect, Label = label, Icon = icon, Arrow = arrow };
            }
        }

        private static void BuildScrollbar(ManagersScript mn)
        {
            var go = Owned.New("CustomCraftScrollbar");
            go.transform.SetParent(_shellRect, false);
            var track = go.AddComponent<Image>();
            track.sprite = UI.Theme.RoundedFill;
            track.type = Image.Type.Sliced;
            track.color = new Color(0f, 0f, 0f, 0.16f);
            track.raycastTarget = true;
            var slide = Owned.New("SlidingArea");
            slide.transform.SetParent(go.transform, false);
            Stretch((RectTransform)slide.transform);
            var handle = Owned.New("Thumb");
            handle.transform.SetParent(slide.transform, false);
            var thumb = handle.AddComponent<Image>();
            thumb.sprite = UI.Theme.RoundedFill;
            thumb.type = Image.Type.Sliced;
            thumb.color = UI.SlotFilter.Accent(0, true);
            Stretch(thumb.rectTransform);
            _scrollbar = go.AddComponent<Scrollbar>();
            _scrollbar.handleRect = thumb.rectTransform;
            _scrollbar.targetGraphic = thumb;
            _scrollbar.direction = Scrollbar.Direction.BottomToTop;
            _scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            _scrollbar.onValueChanged.AddListener(OnScrollbarValue);
            go.SetActive(false);
        }

        // Position the grid + scrollbar as one block, CENTERED horizontally in the
        // panel window and vertically where the vanilla mask sits — computed from
        // the actual rects (no magic offsets; the vanilla mask position leans left
        // because it reserved space for a left-side scrollbar). GridOffsetX
        // fine-tunes around the centered position.
        // D46 in one place. EVERY colour the crafting window's material decides is
        // assigned here and nowhere else — construction sets none of them — so
        // "what colour is the header label" has exactly one answer to read, and a
        // live config edit and a fresh build converge on the same code rather than
        // on two copies that agree until one of them is edited.
        //
        // This is the shape the parchment surface wanted and did not have: the parchment pass had to
        // find and change eleven scattered assignments, and the one it missed (the
        // search field's own text, in another file) shipped Ink on Ink for a day.
        internal static void ApplyCraftSurface()
        {
            if (_panelFill == null)
            {
                return; // not built yet; EnsureBuilt calls this at the end
            }
            UI.Theme.Surface s = UI.Theme.CraftSurface;

            // the kit field is parchment-coloured art; multiplying it down to the
            // bench colour keeps its grain as the dark field's own
            _panelFill.color = _panelFill.sprite != null
                ? new Color(s.Field.r / KitParch.r, s.Field.g / KitParch.g, s.Field.b / KitParch.b, 1f)
                : s.Field;
            if (_collapseAllPlate != null)
            {
                _collapseAllPlate.color = s.Well;
            }
            if (_collapseAllArrow != null)
            {
                _collapseAllArrow.color = s.TextSoft;
            }
            if (_scrollbar != null)
            {
                _scrollbar.targetGraphic.color = UI.SlotFilter.Accent(0, true);
                _scrollbar.GetComponent<Image>().color = new Color(0.30f, 0.22f, 0.16f, 1f);
            }
            if (Active) EnsureFilter(_mn);
            if (_filter.Alive)
            {
                _filter.Paint(s);
            }
            PaintText(_noMatches, s.TextSoft);
            if (_headers != null)
            {
                for (int i = 0; i < _headers.Length; i++)
                {
                    HeaderView h = _headers[i];
                    if (h == null)
                    {
                        continue;
                    }
                    PaintText(h.Label, s.Text);
                    if (h.Arrow != null)
                    {
                        h.Arrow.color = s.TextSoft;
                    }
                }
            }
            ApplySheet(); // the blueprint paints over the surface's colours
        }

        // The chip's press-and-release; true while the pointer is over it, so the
        // grid beneath does not also read the click.
        private static bool TickClose(ManagersScript mn, Camera cam)
        {
            if (_closeChip == null || !_closeChip.gameObject.activeInHierarchy)
            {
                return false;
            }
            bool over = RectTransformUtility.RectangleContainsScreenPoint(
                _closeChip.rectTransform, Input.mousePosition, cam);
            if (Input.GetMouseButtonDown(0) && over)
            {
                _closePressed = true;
            }
            if (Input.GetMouseButtonUp(0))
            {
                bool fire = _closePressed && over;
                _closePressed = false;
                if (fire && mn != null && mn.uiMN != null)
                {
                    mn.uiMN.LeftPanelState(0); // vanilla's own close for the left panels
                    return true;
                }
            }
            else if (_closePressed && !Input.GetMouseButton(0))
            {
                _closePressed = false;
            }
            UI.CloseChip.Paint(_closeChip, over, over && _closePressed);
            return over;
        }

        private static void PaintText(TMPro.TextMeshProUGUI text, Color color)
        {
            if (text == null)
            {
                return;
            }
            text.color = color;
            UI.Theme.FlattenType(text);
        }

        internal static void SyncGeometry()
        {
            if (_root == null || _shellRect == null || _mn == null || _mn.uiMN == null
                || _mn.uiMN.craftPanel == null)
            {
                return;
            }
            var panelRect = (RectTransform)_mn.uiMN.craftPanel.transform;
            var canvasRoot = _shellRect.parent as RectTransform;
            if (canvasRoot == null || !UI.Slot.Read(_mn, canvasRoot))
            {
                return;
            }
            float w = UI.Slot.Width;
            float h = UI.Slot.Height;
            _shellRect.anchoredPosition = new Vector2(UI.Slot.Left, UI.Slot.Bottom);
            _shellRect.sizeDelta = new Vector2(w, h);
            UI.Theme.Place(_header, UI.Slot.Inset, UI.Slot.PadTop, w - 2f * UI.Slot.Inset, UI.Slot.HeaderH);
            float contentW = UI.Slot.CraftW;
            float gridTop = UI.Slot.GridTop;
            float gridH = UI.Slot.GridH;
            var rootRect = (RectTransform)_root.transform;
            UI.Theme.Place(rootRect, UI.Slot.CraftLeft + GridOffsetX, gridTop, contentW, gridH);
            if (_scrollbar != null)
            {
                UI.Theme.Place((RectTransform)_scrollbar.transform,
                    w - UI.Slot.Inset - UI.Slot.BarW, gridTop, UI.Slot.BarW, gridH);
            }
            // the preview card docks right of the shell. It is a child of vanilla's
            // panel and measures from that panel's top-left, which is NOT the
            // shell's: the beta's crafting rework (pages, categories) reshaped the
            // panel, and the card rode up. So the shell's top-right is measured
            // into the panel's own space, on any build.
            var corners = new Vector3[4];
            _shellRect.GetWorldCorners(corners);   // 1 top-left, 2 top-right
            Vector3 topRight = panelRect.InverseTransformPoint(corners[2]);
            Rect pr = panelRect.rect;
            ItemCard.AlignTo(new Vector2(topRight.x - pr.xMin + 6f, topRight.y - pr.yMax));   // tops flush

            // the vanilla "Craft" bubble retires — the title lives INSIDE the
            // plate now (the shared header language); OnVanillaOpen restores the bubble
            if (_titlePill == null)
            {
                _titlePill = FindTitlePill(panelRect);
                if (_titlePill != null)
                {
                    _titleBasePos = _titlePill.anchoredPosition;
                    _titleBaseAnchorMin = _titlePill.anchorMin;
                    _titleBaseAnchorMax = _titlePill.anchorMax;
                    _titleBasePivot = _titlePill.pivot;
                }
            }
            if (_titlePill != null && _titlePill.gameObject.activeSelf)
            {
                _titlePill.gameObject.SetActive(false);
            }
        }

        // ---------- row model ----------

        private static float ContentRows => Rows.Count == 0 ? 0f : Rows[Rows.Count - 1].End;

        private static void AddRow(RowDef row)
        {
            row.Top = ContentRows;
            Rows.Add(row);
        }

        // First row whose bottom is below this offset. The end of the list
        // maps to Rows.Count, including the empty list.
        private static int RowAt(float offset)
        {
            int lo = 0, hi = Rows.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (Rows[mid].End <= offset) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }

        private static void RebuildRows(InventoryManager inv, ManagersScript mn)
        {
            Rows.Clear();
            _matchCount = 0;
            CraftInfo[] recipes = mn.craftMN.craftData[0].craftInfo;
            int columns = Mathf.Max(1, _poolColumns);
            bool grouped = !Settings.RecipesFlat;
            // The source map and recipe unlocks may change even if the array is reused.
            _countedVersion = -1;
            bool groupMark = Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.GameGroup;
            string currentGroup = null;
            int headerRow = -1;
            var buffer = new List<int>(columns);

            // every recipe: the pooled rows have no button limit (the clamp to the
            // vanilla grid's 500 is for the vanilla grid only)
            for (int i = 0; i < recipes.Length; i++)
            {
                if (recipes[i] == null)
                {
                    continue;
                }
                ItemData item = mn.itemMN.FindItem(recipes[i].name);
                if (item == null || !inv.CraftListCheck(item))
                {
                    continue; // locked/hidden, exactly like the vanilla fill
                }
                if (grouped)
                {
                    string group = Sections.GroupLabel(mn, recipes[i]);
                    if (group != currentGroup)
                    {
                        FlushRow(buffer, columns);
                        headerRow = Rows.Count;
                        AddRow(new RowDef
                        {
                            Header = group,
                            HeaderIcon = HeaderIconOf(mn, recipes[i]),
                            HeaderMark = groupMark,
                            Collapsed = IsCollapsed(group),
                        });
                        currentGroup = group;
                    }
                    RowDef head = Rows[headerRow];
                    head.Count++;
                    Rows[headerRow] = head;
                    if (IsCollapsed(currentGroup))
                    {
                        _matchCount++; // still a filter match, just folded away
                        continue;
                    }
                }
                buffer.Add(i);
                _matchCount++;
                if (buffer.Count == columns)
                {
                    FlushRow(buffer, columns);
                }
            }
            FlushRow(buffer, columns);
            _recipeTotal = FilterOn ? CountInReach(inv, mn) : _matchCount;
            UpdateCollapseAllArrow();
            UpdateSwitch();
        }

        // The innate menu's recipes before the search projected them, counted by
        // the same rule as the rows above
        private static int CountInReach(InventoryManager inv, ManagersScript mn)
        {
            CraftInfo[] all = BrowserSearch.UnfilteredInnate;
            if (all == null)
            {
                return _matchCount;
            }
            int total = 0;
            for (int i = 0; i < all.Length; i++)
            {
                ItemData item = all[i] != null ? mn.itemMN.FindItem(all[i].name) : null;
                if (item != null && inv.CraftListCheck(item))
                {
                    total++;
                }
            }
            return total;
        }

        private static void FlushRow(List<int> buffer, int columns)
        {
            if (buffer.Count == 0)
            {
                return;
            }
            var row = new int[columns];
            for (int i = 0; i < columns; i++)
            {
                row[i] = i < buffer.Count ? buffer[i] : -1;
            }
            AddRow(new RowDef { Recipes = row });
            buffer.Clear();
        }

        // Keep the grid's selection in agreement with in-card navigation.
        internal sealed class RecipePlace
        {
            public string Query;
            public CraftGroups.Group? Group;
            public float Scroll;
            public bool DefaultCollapsed;
            public Dictionary<string, bool> Groups;
        }

        internal static RecipePlace CaptureRecipePlace() => new RecipePlace
        {
            Query = _filter.Query,
            Group = GroupToken,
            Scroll = _scroll,
            DefaultCollapsed = _defaultCollapsed,
            Groups = new Dictionary<string, bool>(CollapsedGroups),
        };

        internal static void RestoreRecipePlace(RecipePlace place)
        {
            if (place == null || _inv == null) return;
            if (_filter.Field != null) _filter.Field.text = place.Query;
            GroupToken = place.Group;
            _defaultCollapsed = place.DefaultCollapsed;
            CollapsedGroups.Clear();
            foreach (var group in place.Groups) CollapsedGroups[group.Key] = group.Value;
            AggregatedCrafting.Refill(_inv);
            _scroll = Mathf.Clamp(place.Scroll, 0, MaxScroll());
            BindVisible();
            RefreshSelectionOutlines();
        }

        // A CRAFTER'S CRAFT OPENS ONTO THEIR SECTION: the panel a crafter's Craft
        // asked for (AggregatedCrafting's redirect sets it), taken by the open it
        // led to. Their section is unfolded and, when its head is out of view,
        // scrolled to the top; every other section stays folded or open as it was.
        internal static int RevealPanel;

        private static void RevealPendingSection(InventoryManager inv, ManagersScript mn)
        {
            int panel = RevealPanel;
            RevealPanel = 0;
            // the holder's station is pinned: its recipes are the whole list
            if (_stationPinned)
            {
                _stationPinned = false;
                return;
            }
            if (panel == 0 || (Settings.GroupRecipesBy.Value != Settings.RecipeGrouping.SourceBench
                && Settings.GroupRecipesBy.Value != Settings.RecipeGrouping.None)) return;
            if (Settings.RecipesFlat)
            {
                // A station shortcut still leads to its first visible recipe.
                CraftInfo[] recipes = mn.craftMN.craftData[0].craftInfo;
                foreach (RowDef row in Rows)
                {
                    foreach (int i in row.Recipes)
                    {
                        if (i < 0 || !AggregatedCrafting.SourceOf.TryGetValue(recipes[i], out int source)
                            || source != panel) continue;
                        if (row.Top < _scroll || row.End > _scroll + VisibleRows())
                            _scroll = Mathf.Clamp(row.Top, 0f, MaxScroll());
                        return;
                    }
                }
                return;
            }
            string group = Sections.PanelLabel(mn, panel);
            if (IsCollapsed(group))
            {
                CollapsedGroups[group] = false;
                RebuildRows(inv, mn);
            }
            for (int row = 0; row < Rows.Count; row++)
            {
                if (Rows[row].Header != group) continue;
                // the head and its first row in view already: the scroll stays
                if (Rows[row].Top < _scroll || Rows[row].End + 1f > _scroll + VisibleRows())
                    _scroll = Mathf.Clamp(Rows[row].Top, 0f, MaxScroll());
                break;
            }
        }

        internal static void RevealRecipe(CraftInfo recipe)
        {
            if (recipe == null || _mn == null || _inv == null) return;
            // Filtering swaps the actual vanilla recipe array. A navigated-to
            // ingredient must enter that array before its Craft button can work,
            // so the whole filter goes, as the field's x drops it: the words, the
            // pinned terms, the group and the bench - any one left could still
            // hide the recipe.
            if (System.Array.IndexOf(_mn.craftMN.craftData[0].craftInfo, recipe) < 0
                && RecipeCatalog.IsReachable(RecipeCatalog.Of(recipe)))
            {
                DropWholeFilter();
                AggregatedCrafting.Refill(_inv);
            }
            SelectFromCard(recipe);
            if (SelectedRecipe < 0) return;
            string group = Settings.RecipesFlat ? null : Sections.GroupLabel(_mn, recipe);
            if (group != null && IsCollapsed(group))
            {
                CollapsedGroups[group] = false;
                RebuildRows(_inv, _mn);
            }
            for (int row = 0; row < Rows.Count; row++)
            {
                if (Rows[row].Recipes == null || System.Array.IndexOf(Rows[row].Recipes, SelectedRecipe) < 0) continue;
                if (Rows[row].Top < _scroll || Rows[row].End > _scroll + VisibleRows())
                    _scroll = Mathf.Clamp(row > 0 ? Rows[row - 1].Top : 0f, 0f, MaxScroll());
                break;
            }
            BindVisible();
            RefreshSelectionOutlines();
        }

        internal static void SelectFromCard(CraftInfo recipe)
        {
            _selectedRef = recipe;
            SelectedRecipe = recipe != null && _mn != null
                ? System.Array.IndexOf(_mn.craftMN.craftData[0].craftInfo, recipe) : -1;
            RefreshSelectionOutlines();
        }

        // Escape cascade: peel the deepest chain card first, then the
        // pin — only a bare Escape falls through to the close-all (CloseAll.cs)
        internal static bool TryEscapeDeselect()
        {
            if (!Active)
            {
                return false;
            }
            if (ItemCard.TryBack()) return true;
            // Escape RESETS and gets out of the way: it clears the pins, the chain
            // and every disclosure, then returns false so the close-all runs in the
            // same press. It used to peel one chain card at a time, which made
            // closing a menu you had browsed into cost as many presses as you had
            // taken steps — Escape means "put this away", not "one step back".
            DeselectFromCard();
            return false;
        }

        // the card's enamel tag: put the card away outright — the pin, the chain
        // and the previews — without Escape's step back through a detour
        internal static void DeselectFromCard()
        {
            SelectedRecipe = -1;
            _selectedRef = null;
            RefreshSelectionOutlines();
            _hoverRecipe = -2; // re-fire the hover preview under the cursor
            ItemCard.ResetChain();
            ItemCard.NotifyChanged();
        }

        // Keep the disabled button in place so changing the view moves no controls.
        private static void UpdateCollapseAllArrow()
        {
            if (_collapseAllGo == null)
            {
                return;
            }
            _canFold = _anyExpanded = false;
            for (int i = 0; i < Rows.Count; i++)
            {
                if (Rows[i].Header != null)
                {
                    _canFold = true;
                    if (!Rows[i].Collapsed)
                    {
                        _anyExpanded = true;
                        break;
                    }
                }
            }
            _collapseAllPlate.color = _collapseAllArrow.color = _canFold
                ? UI.Blueprint.Ink : UI.Blueprint.WithAlpha(UI.Blueprint.Ink, 0.35f);
            _collapseAllArrow.rectTransform.localRotation =
                Quaternion.Euler(0f, 0f, _anyExpanded || !_canFold ? 0f : 90f);
        }

        // Order and section visibility are independent. Changing order while
        // flat keeps the continuous grid and every active filter token.
        private static void BuildSwitch()
        {
            var go = Owned.New("SectionSwitch");
            go.transform.SetParent(_header, false);
            _switch = (RectTransform)go.transform;
            _switch.anchorMin = new Vector2(1f, 1f);
            _switch.anchorMax = new Vector2(1f, 1f);
            _switch.pivot = new Vector2(1f, 1f);
            _switch.anchoredPosition = new Vector2(-(CollapseAllW + GridToggleW + 2f * HeaderGap), 0f);
            _switch.sizeDelta = new Vector2(SwitchW, UI.Slot.HeaderH);
            var litGo = Owned.New("Lit");
            litGo.transform.SetParent(_switch, false);
            _switchLit = litGo.AddComponent<Image>();
            _switchLit.raycastTarget = false;
            _switchLit.color = UI.Blueprint.Ink;
            Image frame = UI.Theme.KitImage(_switch, "Frame", "kit_bp_box", 6, UI.Blueprint.Ink);
            Stretch(frame.rectTransform);
            _switchBench = SwitchGlyph(_switch, "Bench", "kit_bp_bench", 0.25f);
            _switchGroups = SwitchGlyph(_switch, "Groups", "kit_bp_index", 0.75f);

            _gridToggle = UI.Theme.KitImage(_header, "FlatRecipes", "kit_bp_box", 6, UI.Blueprint.Ink);
            RectTransform toggle = _gridToggle.rectTransform;
            toggle.anchorMin = toggle.anchorMax = toggle.pivot = Vector2.one;
            toggle.anchoredPosition = new Vector2(-(CollapseAllW + HeaderGap), 0f);
            toggle.sizeDelta = new Vector2(GridToggleW, UI.Slot.HeaderH);
            _gridMark = SwitchGlyph(toggle, "Grid", "kit_bp_flat", 0.5f);
            UpdateSwitch();
        }

        private static Image SwitchGlyph(Transform parent, string name, string sprite, float x)
        {
            Image glyph = UI.Theme.KitImage(parent, name, sprite, 0, UI.Blueprint.Ink);
            RectTransform rect = glyph.rectTransform;
            rect.anchorMin = new Vector2(x, 0.5f);
            rect.anchorMax = new Vector2(x, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(9f, 9f);
            return glyph;
        }

        private static void UpdateSwitch()
        {
            if (_switch == null)
            {
                return;
            }
            Settings.RecipeGrouping mode = Settings.GroupRecipesBy.Value;
            bool bench = mode == Settings.RecipeGrouping.SourceBench || mode == Settings.RecipeGrouping.None;
            bool groups = mode == Settings.RecipeGrouping.GameGroup;
            _switchLit.enabled = bench || groups;
            RectTransform lit = _switchLit.rectTransform;
            lit.anchorMin = new Vector2(groups ? 0.5f : 0f, 0f);
            lit.anchorMax = new Vector2(groups ? 1f : 0.5f, 1f);
            lit.offsetMin = Vector2.zero;
            lit.offsetMax = Vector2.zero;
            _switchBench.color = bench ? UI.Blueprint.Ground : UI.Blueprint.Ink;
            _switchGroups.color = groups ? UI.Blueprint.Ground : UI.Blueprint.Ink;
            bool flat = Settings.RecipesFlat;
            UI.Theme.KitSkin(_gridToggle, flat ? null : "kit_bp_box", flat ? 0 : 6);
            _gridMark.color = flat ? UI.Blueprint.Ground : UI.Blueprint.Ink;
        }

        private static void SetFlat(bool flat)
        {
            if (Settings.RecipesFlat == flat) return;
            // None in an older config means a flat list in source order.
            if (Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.None)
                Settings.GroupRecipesBy.Value = Settings.RecipeGrouping.SourceBench;
            Settings.FlatRecipes.Value = flat;

            // Keep the first visible recipe near the top when rows repack.
            // At the start stay at the start, even with folded groups there.
            int anchor = -1;
            if (_scroll > 0f)
            {
                for (int i = RowAt(_scroll); i < Rows.Count && Rows[i].Top < _scroll + VisibleRows(); i++)
                {
                    if (Rows[i].Recipes == null) continue;
                    anchor = Rows[i].Recipes[0];
                    break;
                }
            }
            RefreshAfterFold(anchor);
        }

        private static void RefreshAfterFold(int anchor = -1)
        {
            RebuildRows(_inv, _mn);
            if (anchor >= 0)
            {
                foreach (RowDef row in Rows)
                {
                    if (row.Recipes == null || System.Array.IndexOf(row.Recipes, anchor) < 0) continue;
                    _scroll = row.Top;
                    break;
                }
            }
            CraftingPatches.BeginSweepWindow();
            BindVisible();
            CraftingPatches.EndSweepWindow();
        }

        private static void SetSections(Settings.RecipeGrouping mode)
        {
            if (Settings.GroupRecipesBy.Value == mode)
            {
                return;
            }
            // SettingChanged drops the open's unchanged-list cache; the refill
            // re-sorts the list (AggregatedCrafting.ApplyGrouping) and rebuilds it
            if (Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.None)
                Settings.FlatRecipes.Value = true;
            Settings.GroupRecipesBy.Value = mode;
            _scroll = 0f;
            UpdateSwitch();
            AggregatedCrafting.Refill(_inv);
        }

        private static int _switchTipGeneration = -1;
        private static string _tipByBench, _tipByGroup, _tipHide, _tipShow;

        // the switch's hover and press; true while the pointer is over it
        private static bool TickSwitch(Camera cam)
        {
            string tip = null;
            bool toggle = _gridToggle != null && _gridToggle.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(_gridToggle.rectTransform, Input.mousePosition, cam);
            Vector2 local = Vector2.zero;
            if (toggle || (_switch != null && _switch.gameObject.activeInHierarchy
                && RectTransformUtility.ScreenPointToLocalPointInRectangle(_switch, Input.mousePosition, cam, out local)
                && _switch.rect.Contains(local)))
            {
                bool groups = local.x > _switch.rect.center.x;
                if (_switchTipGeneration != Shared.Loc.Generation)
                {
                    _switchTipGeneration = Shared.Loc.Generation;
                    _tipByBench = UI.TipCard.Titled(Shared.Loc.Get("craft.sections.by_bench", "Sort by bench"))
                        .Paragraph(Shared.Loc.Get("craft.sections.by_bench_tip",
                            "Each recipe under where it is made: by hand, then every bench and crafter in reach."));
                    _tipByGroup = UI.TipCard.Titled(Shared.Loc.Get("craft.sections.by_group", "Sort by group"))
                        .Paragraph(Shared.Loc.Get("craft.sections.by_group_tip",
                            "Each recipe under the game's own group: Facility, Weapon, Costume, Decoration, Food or Other."));
                    string detail = Shared.Loc.Get("craft.sections.toggle_tip", "Keep the current order and filters.");
                    _tipHide = UI.TipCard.Titled(Shared.Loc.Get("craft.sections.hide", "Hide sections")).Paragraph(detail);
                    _tipShow = UI.TipCard.Titled(Shared.Loc.Get("craft.sections.show", "Show sections")).Paragraph(detail);
                }
                if (Input.GetMouseButtonDown(0))
                {
                    if (toggle) SetFlat(!Settings.RecipesFlat);
                    else SetSections(groups ? Settings.RecipeGrouping.GameGroup : Settings.RecipeGrouping.SourceBench);
                }
                tip = toggle ? (Settings.RecipesFlat ? _tipShow : _tipHide) : (groups ? _tipByGroup : _tipByBench);
            }
            if (tip != null && _switchTip == null && _shellRect != null)
            {
                _switchTip = UI.KitTooltip.Create((RectTransform)_shellRect.parent);
            }
            if (_switchTip != null)
            {
                _switchTip.Tick(tip, cam);
            }
            return tip != null;
        }

        // The vanilla title bubble is the panel child whose rect pokes ABOVE the
        // panel's top edge (everything else lives inside); ours are excluded.
        private static bool _titleDumped;

        private static RectTransform FindTitlePill(RectTransform panelRect)
        {
            var panelCorners = new Vector3[4];
            panelRect.GetWorldCorners(panelCorners); // [1] = top-left
            var corners = new Vector3[4];
            RectTransform found = null;
            var dump = new System.Text.StringBuilder("Custom menu: craftPanel children:");
            for (int i = 0; i < panelRect.childCount; i++)
            {
                var child = panelRect.GetChild(i) as RectTransform;
                if (child == null)
                {
                    continue;
                }
                child.GetWorldCorners(corners); // [1] = top-left, [0] = bottom-left
                bool ours = (_root != null && child.gameObject == _root)
                    || child.name == "ItemCard" || child.name == "FilterWell";
                dump.Append($"\n  '{child.name}' active={child.gameObject.activeSelf} " +
                    $"top={corners[1].y:0.0} bottom={corners[0].y:0.0} panelTop={panelCorners[1].y:0.0} ours={ours}");
                if (found == null && !ours && child.gameObject.activeSelf
                    && child.name != "mask"
                    && corners[1].y > panelCorners[1].y + 0.5f)
                {
                    found = child;
                }
            }
            if (!_titleDumped)
            {
                _titleDumped = true;
                Plugin.Log.LogInfo(dump.ToString());
                Plugin.Log.LogInfo(found != null
                    ? $"Custom menu: title bubble = '{found.name}'"
                    : "Custom menu: title bubble NOT found");
            }
            return found;
        }

        // The section's bench item sprite, like the detail card's Bench row.
        // Innate ("Basic"), NPC crafters and ItemType groupings have no bench item.
        // The game's groups have their tab icons (CraftGroups.Mark).
        private static Sprite HeaderIconOf(ManagersScript mn, CraftInfo recipe)
        {
            if (Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.GameGroup)
            {
                return CraftGroups.Mark(CraftGroups.Of(mn, recipe));
            }
            if (Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.ItemType
                || !AggregatedCrafting.SourceOf.TryGetValue(recipe, out int panelID)
                || panelID == 0)
            {
                return null;
            }
            string benchKey = AggregatedCrafting.BenchKeyOf(panelID);
            ItemData bench = benchKey != null ? mn.itemMN.FindItem(benchKey) : null;
            return bench != null ? bench.itemSprite : null;
        }

        // ---------- binding ----------

        private static float VisibleRows()
        {
            return Mathf.Max(1f, (_content.rect.height - GridTop) / CellPitch);
        }

        private static float MaxScroll()
        {
            return Mathf.Max(0f, ContentRows - VisibleRows());
        }

        private static void BindVisible()
        {
            _scroll = Mathf.Clamp(_scroll, 0f, MaxScroll());
            HighlightHeader(-1);
            int firstRow = RowAt(_scroll);
            float bottom = _scroll + VisibleRows();
            int cellCursor = 0;
            int headerCursor = 0;
            CraftInfo[] recipes = _mn.craftMN.craftData[0].craftInfo;

            for (int row = firstRow; row < Rows.Count && Rows[row].Top < bottom; row++)
            {
                RowDef def = Rows[row];
                float y = -((def.Top + def.Height * 0.5f - _scroll) * CellPitch + GridTop);
                if (def.Header != null)
                {
                    if (headerCursor < _headers.Length)
                    {
                        HeaderView header = _headers[headerCursor++];
                        header.Row = row;
                        bool hasIcon = def.HeaderIcon != null;
                        header.Icon.enabled = hasIcon;
                        header.Icon.sprite = def.HeaderIcon;
                        float iconSize = def.HeaderMark ? GroupMarkSize : 9f;
                        header.Icon.rectTransform.sizeDelta = new Vector2(iconSize, iconSize);
                        header.Arrow.rectTransform.localRotation =
                            Quaternion.Euler(0f, 0f, def.Collapsed ? 90f : 0f);
                        // indent the label past the icon (TMP margin, not a move)
                        header.Label.margin = new Vector4(
                            RowTextInset + (hasIcon ? MarkSpace : 0f), 0f, 10f, 0f);
                        // x=0: the row IS the grid's span. It used to sit at 2,
                        // which pushed its right edge (and its arrow) 2 units past
                        // the last column and left its label 2 units short of the
                        // tab and filter labels above — off in both directions at
                        // once, which is why it read as a wobble rather than a
                        // margin.
                        header.Rect.anchoredPosition = new Vector2(0f, y);
                        SheetHeader(header, def.Header, hasIcon, def.HeaderMark, def.Count);
                        if (!header.Go.activeSelf)
                        {
                            header.Go.SetActive(true);
                        }
                    }
                    continue;
                }
                for (int col = 0; col < def.Recipes.Length && cellCursor < _cells.Length; col++)
                {
                    int recipeIdx = def.Recipes[col];
                    if (recipeIdx < 0)
                    {
                        continue;
                    }
                    CellView cell = _cells[cellCursor++];
                    cell.Rect.anchoredPosition = new Vector2(col * CellPitch + CellHalf, y);
                    {
                        BindCell(cell, recipeIdx, recipes[recipeIdx]);
                    }
                    if (!cell.Go.activeSelf)
                    {
                        cell.Go.SetActive(true);
                    }
                }
            }
            for (int i = cellCursor; i < _cells.Length; i++)
            {
                if (_cells[i].Go.activeSelf)
                {
                    _cells[i].Go.SetActive(false);
                }
                _cells[i].Recipe = -1;
            }
            for (int i = headerCursor; i < _headers.Length; i++)
            {
                if (_headers[i].Go.activeSelf)
                {
                    _headers[i].Go.SetActive(false);
                }
            }
            UpdateScrollbar();
        }

        private static void BindCell(CellView cell, int recipeIdx, CraftInfo recipe)
        {
            cell.Recipe = recipeIdx;
            ItemData item = _mn.itemMN.FindItem(recipe.name);
            if (cell.Icon != null)
            {
                cell.Icon.overrideSprite = item != null ? item.itemSprite : null;
            }
            RefreshCellAvailability(cell, recipe);
        }

        private static void RefreshCellAvailability(CellView cell, CraftInfo recipe)
        {
            bool craftable = _mn.gameMN.creative
                || CraftingPatches.RequirementsMet(_inv, recipe, bench: false);
            cell.Background.color = craftable
                ? new Color(1f, 1f, 1f, 1f)
                : new Color(1f, 1f, 1f, 0.5f);
            if (cell.Icon != null)
            {
                // vanilla dims the icon through the Button's disabled tint (we
                // stripped the Button) — apply the same standard disabled color
                cell.Icon.color = craftable
                    ? Color.white
                    : new Color(0.784f, 0.784f, 0.784f, 0.502f);
            }
            SheetCell(cell, craftable);
            if (cell.Count != null)
            {
                if (!_mn.gameMN.creative)
                {
                    int crafts = CraftCountDisplay.CraftableTimes(_inv, recipe, bench: false);
                    cell.Count.text = crafts <= 0 ? "" : (crafts > 999 ? "x999+" : $"x{crafts}");
                }
                else
                {
                    cell.Count.text = "";
                }
            }
        }

        // availability changed (inventory delta, chest re-scan) — no re-layout needed
        internal static void RefreshAvailability(InventoryManager inv)
        {
            if (!Active || _mn == null)
            {
                return;
            }
            CraftInfo[] recipes = _mn.craftMN.craftData[0].craftInfo;
            CraftingPatches.BeginSweepWindow();
            for (int i = 0; i < _cells.Length; i++)
            {
                int idx = _cells[i].Recipe;
                if (idx >= 0 && idx < recipes.Length && recipes[idx] != null && _cells[i].Go.activeSelf)
                {
                    RefreshCellAvailability(_cells[i], recipes[idx]);
                }
            }
            CraftingPatches.EndSweepWindow();
            ItemCard.RefreshCounts();
        }

        // ---------- scrolling ----------

        // same sign convention as CraftPanelLayout.ScrollRows: positive = toward top
        internal static void ScrollRows(float signedRows)
        {
            if (!Active)
            {
                return;
            }
            float before = _scroll;
            _scroll = Mathf.Clamp(_scroll - signedRows, 0f, MaxScroll());
            if (!Mathf.Approximately(before, _scroll))
            {
                CraftingPatches.BeginSweepWindow();
                BindVisible();
                CraftingPatches.EndSweepWindow();
            }
        }

        internal static float PageRows()
        {
            return Mathf.Floor(VisibleRows());
        }

        private static void OnScrollbarValue(float value)
        {
            if (!Active)
            {
                return;
            }
            // vanilla scrollbar convention: 1 = top
            _scroll = (1f - value) * MaxScroll();
            CraftingPatches.BeginSweepWindow();
            BindVisible();
            CraftingPatches.EndSweepWindow();
        }

        private static void UpdateScrollbar()
        {
            if (_scrollbar == null)
            {
                return;
            }
            float max = MaxScroll();
            _scrollbar.gameObject.SetActive(max > 0f);
            if (max > 0f)
            {
                _scrollbar.SetValueWithoutNotify(1f - _scroll / max);
                _scrollbar.size = Mathf.Clamp(VisibleRows() / Mathf.Max(1f, ContentRows),
                    Mathf.Min(1f, 12f / Mathf.Max(1f, _content.rect.height)), 1f);
            }
        }

        // ---------- pointer input (polled, same proven path as hover) ----------

        private static int HitTest(Vector2 screenPos, Camera cam, out bool insideGrid, out int row)
        {
            row = -1;
            insideGrid = false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_content, screenPos, cam, out Vector2 local))
            {
                return -1;
            }
            Rect rect = _content.rect;
            if (local.x < 0f || local.x > rect.width || local.y > 0f || local.y < -rect.height)
            {
                return -1;
            }
            insideGrid = true;
            float gridY = -local.y - GridTop;
            if (gridY < 0f)
            {
                return -1; // in the search bar strip, not the grid
            }
            row = RowAt(_scroll + gridY / CellPitch);
            if (row < 0 || row >= Rows.Count || Rows[row].Header != null)
            {
                return -1;
            }
            int col = Mathf.FloorToInt(local.x / CellPitch);
            if (col < 0 || col >= Rows[row].Recipes.Length)
            {
                return -1;
            }
            return Rows[row].Recipes[col];
        }

        // ---------- hover / wheel / click (called every frame from Plugin.Update) ----------

        internal static void Tick(ManagersScript mn)
        {

            // the shell is not a child of the panel any more, so the panel
            // closing (LeftPanelState(0), Escape, the chip) has to take it down
            if (_shell != null && _shell.activeSelf
                && (mn == null || mn.uiMN == null || mn.uiMN.craftPanel == null
                    || !mn.uiMN.craftPanel.activeSelf))
            {
                _shell.SetActive(false);
            }
            if (!Active)
            {
                if (_switchTip != null && _switchTip.Visible)
                {
                    _switchTip.Hide();
                }
                HideGroupMenu();
                if (_hoverRecipe != -1)
                {
                    _hoverRecipe = -1;
                    ItemCard.Preview(-1);
                }
                // closing the menu drops the pin — each open starts unselected
                // (the ref can be set with index -1: an out-of-reach pin).
                if (SelectedRecipe >= 0 || _selectedRef != null)
                {
                    SelectedRecipe = -1;
                    _selectedRef = null;
                    ItemCard.NotifyChanged();
                }
                return;
            }
            Canvas canvas = _content.GetComponentInParent<Canvas>();
            Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.rootCanvas.worldCamera
                : null;
            // The close chip, filter and view switches consume clicks before the grid.
            if (TickClose(mn, cam))
            {
                return;
            }
            // the group menu under the field, and the token in it, before the field
            if (TickGroupFilter(cam))
            {
                return;
            }
            if (Input.GetMouseButtonDown(0)
                && _filter.HandleClick(Input.mousePosition, cam))
            {
                return;
            }
            if (TickSwitch(cam) && Input.GetMouseButtonDown(0))
            {
                return;
            }
            int recipe = HitTest(Input.mousePosition, cam, out bool insideGrid, out int pointedRow);
            if (_groupMenuUnderPointer)
            {
                // the grid under the open menu is not pointed at
                recipe = -1;
                insideGrid = false;
            }

            // Wheel over either the list or its scroll gutter.
            bool overScrollbar = _scrollbar != null && _scrollbar.gameObject.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(
                    (RectTransform)_scrollbar.transform, Input.mousePosition, cam);
            if (insideGrid || overScrollbar)
            {
                float wheel = Input.mouseScrollDelta.y;
                if (!Mathf.Approximately(wheel, 0f))
                {
                    ScrollRows((wheel > 0f ? 1f : -1f) * Mathf.Max(0.1f, Settings.ScrollSpeed.Value));
                    if (insideGrid)
                        recipe = HitTest(Input.mousePosition, cam, out insideGrid, out pointedRow);
                }
            }
            bool onHeader = insideGrid && pointedRow >= 0 && pointedRow < Rows.Count && Rows[pointedRow].Header != null;
            HighlightHeader(onHeader ? pointedRow : -1);
            if (onHeader && Input.GetMouseButtonDown(0))
            {
                string group = Rows[pointedRow].Header;
                CollapsedGroups[group] = !IsCollapsed(group);
                RefreshAfterFold();
            }
            if (_canFold && Input.GetMouseButtonDown(0) && _collapseAllGo != null && _collapseAllGo.activeInHierarchy
                && RectTransformUtility.RectangleContainsScreenPoint(
                    (RectTransform)_collapseAllGo.transform, Input.mousePosition, cam))
            {
                // GLOBAL state: the default covers sections not yet seen, so
                // a bench walked into later arrives in the same fold state
                _defaultCollapsed = _anyExpanded;
                CollapsedGroups.Clear();
                RefreshAfterFold();
            }

            // RIGHT-CLICK CRAFTS. The gesture was free on this grid, and it already
            // means "do what this item does" in the Inventory — for a recipe that
            // is: make one. It saves the trip to the card for the common case
            // without taking anything from the left button, which still only pins.
            // More than one goes through the count dialog and nowhere else (crafting
            // several at once happens via the shift-click dialog) — Ctrl's x100 is gone.
            if (recipe >= 0 && Input.GetMouseButtonDown(1))
            {
                CraftInfo[] all = _mn.craftMN.craftData[0].craftInfo;
                CraftInfo info = recipe < all.Length ? all[recipe] : null;
                if (info != null)
                {
                    if (ClickMap.Shift)
                    {
                        ItemCard.ChooseQuantity(info);
                        return;
                    }
                    // craftableCheck lets vanilla refuse: out of reach, short of
                    // a material, or clamped out of the live grid - asked first as
                    // well, so the card's "Crafted" note follows only a real craft
                    bool craftable = _inv.CraftableCheckSlot(recipe);
                    _inv.CraftItem(100 + recipe, craftableCheck: true);
                    if (craftable) ItemCard.NoteCrafted(info, 1);
                }
            }

            // Interaction model: click purely toggles the pin — crafting lives
            // in the detail card's buttons. Clicking the pinned item again unpins
            // it (back to hover-preview mode); clicking another item moves the pin.
            if (recipe >= 0 && Input.GetMouseButtonDown(0))
            {
                ItemCard.ResetChain();
                SelectedRecipe = SelectedRecipe == recipe ? -1 : recipe;
                CraftInfo[] recipes = _mn.craftMN.craftData[0].craftInfo;
                _selectedRef = SelectedRecipe >= 0 && SelectedRecipe < recipes.Length
                    ? recipes[SelectedRecipe]
                    : null;
                RefreshSelectionOutlines();
                ItemCard.NotifyChanged();
                // keep showing the hovered item either way (NotifyChanged clears
                // the preview, and the pointer hasn't moved)
                ItemCard.Preview(recipe);
            }

            // hover previews in the docked window (the vanilla teaser is gone) —
            // but a PINNED item locks the card: hover changes nothing until unpinned
            if (recipe != _hoverRecipe)
            {
                _hoverRecipe = recipe;
                if (_selectedRef == null) // an out-of-reach pin still locks the card
                {
                    ItemCard.Preview(recipe);
                }
            }
            SettleDrawings();
            ItemCard.Tick(cam);
        }

        private static void RefreshSelectionOutlines()
        {
            for (int i = 0; i < _cells.Length; i++)
            {
                // the choice is the sheet's amber box (BrowserShell.Sheet.cs)
                if (_cells[i].Pin != null)
                {
                    _cells[i].Pin.enabled = _cells[i].Go.activeSelf && _cells[i].Recipe == SelectedRecipe;
                }
            }
        }
    }
}
