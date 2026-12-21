using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IslandUI
{
    // THE GROUP AS A FILTER TOKEN (art/ref/craft-groups/b-filter.png).
    //
    // The focused filter offers, under it, what the words could mean: the words
    // THEMSELVES as a term, the game's recipe groups whose name they begin, and
    // the benches in reach whose name they begin - the two axes the list can be
    // sectioned by, both pickable, which is the consistency: what can head a
    // section can stand in the search. Each group wears its mark, each row its
    // count after applying the current filters. The term is first and lit, so Enter keeps
    // meaning "search these words" - it pins them as a token - and a group or a
    // bench is an arrow or a click away.
    // A picked token sits at the field's left (a group: its mark, its name, a
    // cross; a bench: its name, a cross; a term: the words in quotes, a cross).
    // Pinning the words clears the edit line. A group or station is offered
    // when its name begins with the words, or with the last word; picking it
    // takes the words it completed out of the field and keeps the ones before,
    // and its count forecasts that. Backspace in an empty field drops the last
    // token. Each cross drops its own.
    //
    // One group at most (a recipe has one group), one bench at most (a recipe
    // has one source), any number of terms. With both picked the menu still
    // offers the term, so words can be pinned within them.
    //
    // A group or bench with nothing in reach is not offered, as an empty one
    // has no heading in the list.
    //
    // Works in either sectioning: by bench it narrows every bench's recipes to
    // the group, by group it leaves the one heading - and the other way round.
    internal static partial class BrowserShell
    {
        private static CraftGroups.Group? _groupToken;
        private static int? _benchToken;

        // the group picked in the field; BrowserSearch keeps only its recipes
        internal static CraftGroups.Group? GroupToken
        {
            get { return _groupToken; }
            set { _groupToken = value; }
        }

        // the source bench picked in the field (a panel id; 0 is by hand)
        internal static int? BenchToken
        {
            get { return _benchToken; }
            set { _benchToken = value; }
        }

        // the list is narrowed: by words, a token, or both (pinned terms are
        // the filter's own terms, so Active covers them)
        private static bool FilterOn => _filter.Active || _groupToken != null || _benchToken != null;

        // something is pinned at the field's left (the count drops its total
        // to give the typing room back)
        private static bool TokensOn => _groupToken != null || _benchToken != null || _filter.PinnedCount > 0;

        private const float MenuCaptionH = 8f;
        private const float MenuRowH = 11f;
        private const float MenuFootH = 8f;
        private const float MenuPadX = 4f;
        private const float MenuTextSize = 8f;
        private const float MenuSmallSize = 5.5f;
        private const float TokenY = 2f;
        private const float TokenH = 9f;
        private const float TokenTextSize = 7f;
        private const float TokenCross = 4.5f;
        private const float TokenLabelMax = 26f;   // a long name is cut, the field keeps its room
        private const float StationMarkSize = 8f;  // a bench drawing is airier than a group's stencil
        private const int StationMarkPixels = 44;  // the section header's drawing size, one cached copy

        private sealed class MenuRowView
        {
            public RectTransform Rect;
            public Image Fill;
            public Image Mark;
            public TextMeshProUGUI Label;
            public TextMeshProUGUI Count;
        }

        private sealed class CaptionView
        {
            public TextMeshProUGUI Text;
            public Image Rule;
        }

        private sealed class TokenView
        {
            public RectTransform Rect;
            public Image Mark;
            public TextMeshProUGUI Label;
            public Image Cross;
            public float CrossX;
            public float W;
        }

        // what one offered row means: the words, a group, or a bench
        private enum RowKind { Term, Group, Bench }

        private struct MenuRow
        {
            public RowKind Kind;
            public CraftGroups.Group Group;
            public int Panel;
            public int Drops;   // the typed words a pick takes out of the field
            public string Label;
            public int Count;
            public Sprite Mark;
        }

        private static RectTransform _groupMenu;
        private static TextMeshProUGUI _groupHint;
        private static Image _hintDown, _hintUp;
        private static readonly List<MenuRowView> _rowViews = new List<MenuRowView>();
        private static readonly CaptionView[] _captions = new CaptionView[3];

        private static readonly List<TokenView> _tokens = new List<TokenView>();
        private static Transform _tokenHome;
        private static string _tokensDrawn;
        private static float _tokensW;

        private static readonly List<MenuRow> OfferRows = new List<MenuRow>();
        private static readonly int[] GroupCounts = new int[CraftGroups.Count];
        private static readonly int[] GroupCountsBare = new int[CraftGroups.Count];
        private static readonly Dictionary<int, int> PanelCounts = new Dictionary<int, int>();
        private static readonly Dictionary<int, int> PanelCountsBare = new Dictionary<int, int>();
        private static readonly List<int> PanelsInReach = new List<int>();
        private static readonly bool[] GroupsInReach = new bool[CraftGroups.Count];
        private static CraftInfo[] _countedFrom;
        private static int _countedVersion = -1, _termCount;
        private static CraftGroups.Group? _countedGroup;
        private static int? _countedBench;
        private static bool _menuShown;
        private static int _lit = -1;
        private static string _litFor;
        private static int _refocus;
        private static bool _queryWasEmpty = true;
        private static bool _groupMenuUnderPointer;

        // Every frame while the window is up. True when a click was the menu's or
        // a token's, so nothing under it reads the same click.
        private static bool TickGroupFilter(Camera cam)
        {
            _groupMenuUnderPointer = false;
            GameObject well = _filter.Go;
            if (well == null || !well.activeInHierarchy)
            {
                HideGroupMenu();
                return false;
            }
            EnsureGroupViews(well.transform);
            string query = _filter.Query ?? "";
            bool click = Input.GetMouseButtonDown(0);
            Vector2 mouse = Input.mousePosition;

            // ENTER AND THE CLICK ARE JUDGED ON THE MENU AS IT WAS LAST DRAWN. The
            // field may already have let go of the keys this frame: TMP takes
            // Enter as the end of the edit, and the event system drops the
            // selection on any press that lands on no raycast target.
            if (_menuShown)
            {
                if (_lit >= 0 && _lit < OfferRows.Count
                    && (UI.FilterInput.RawKeyDown(KeyCode.Return) || UI.FilterInput.RawKeyDown(KeyCode.KeypadEnter)))
                {
                    PickRow(_lit);
                    return false;
                }
                if (click && RectTransformUtility.RectangleContainsScreenPoint(_groupMenu, mouse, cam))
                {
                    for (int i = 0; i < OfferRows.Count && i < _rowViews.Count; i++)
                    {
                        if (RectTransformUtility.RectangleContainsScreenPoint(_rowViews[i].Rect, mouse, cam))
                        {
                            PickRow(i);
                            return true;
                        }
                    }
                    // the caption or the foot: still the menu's, and the field keeps the keys
                    _refocus = 3;
                    return true;
                }
            }
            // Backspace in a field that was already empty drops the last token (one
            // that only emptied it this frame was deleting a letter)
            if (TokensOn && _filter.IsFocused && _queryWasEmpty && query.Length == 0
                && UI.FilterInput.RawKeyDown(KeyCode.Backspace))
            {
                if (_filter.PinnedCount > 0)
                {
                    _filter.Unpin(_filter.PinnedCount - 1);
                    TokensChanged();
                }
                else if (_benchToken != null)
                {
                    _benchToken = null;
                    TokensChanged();
                }
                else
                {
                    DropGroup();
                }
            }
            _queryWasEmpty = query.Length == 0;
            // a pick by Enter: the field let go of the keys, and takes them back
            if (_refocus > 0)
            {
                _refocus--;
                if (!_filter.IsFocused)
                {
                    _filter.Focus();
                }
            }

            DrawTokens(well);
            if (click && _tokens.Count > 0)
            {
                int hit = TokenCrossHit(mouse, cam);
                if (hit >= 0)
                {
                    DropTokenAt(hit);
                    _filter.Focus();
                    return true;
                }
            }

            bool show = _filter.IsFocused && Offer(query);
            if (!show)
            {
                HideGroupMenu();
                return false;
            }
            if (query != _litFor)
            {
                _litFor = query;
                _lit = query.Trim().Length > 0 ? 0 : -1;
            }
            // a held arrow keeps stepping, as in a text editor (UI.KeyRepeat)
            if (UI.KeyRepeat.Pressed(KeyCode.DownArrow))
            {
                MoveLit(1);
            }
            else if (UI.KeyRepeat.Pressed(KeyCode.UpArrow))
            {
                MoveLit(-1);
            }
            _lit = Mathf.Min(_lit, OfferRows.Count - 1);
            LayoutGroupMenu(well);
            _groupMenuUnderPointer = RectTransformUtility.RectangleContainsScreenPoint(_groupMenu, mouse, cam);
            if (_groupMenuUnderPointer)
            {
                for (int i = 0; i < OfferRows.Count && i < _rowViews.Count; i++)
                {
                    if (RectTransformUtility.RectangleContainsScreenPoint(_rowViews[i].Rect, mouse, cam))
                    {
                        _lit = i;
                        break;
                    }
                }
            }
            PaintGroupRows();
            return false;
        }

        // One arrow step through the offered rows, wrapping at both ends.
        private static void MoveLit(int step)
        {
            if (OfferRows.Count == 0)
            {
                return;
            }
            if (step > 0)
            {
                _lit = _lit >= OfferRows.Count - 1 ? 0 : _lit + 1;
            }
            else
            {
                _lit = _lit <= 0 ? OfferRows.Count - 1 : _lit - 1;
            }
        }

        private static void PickRow(int row)
        {
            if (row < 0 || row >= OfferRows.Count)
            {
                return;
            }
            MenuRow r = OfferRows[row];
            switch (r.Kind)
            {
                case RowKind.Term:
                    _filter.Pin(_filter.Query);
                    _filter.Clear();
                    break;
                case RowKind.Group:
                    _groupToken = r.Group;
                    _filter.DropLastWords(r.Drops);
                    break;
                case RowKind.Bench:
                    _benchToken = r.Panel;
                    _filter.DropLastWords(r.Drops);
                    break;
            }
            AfterPick();
        }

        private static void AfterPick()
        {
            _scroll = 0f;
            _lit = -1;
            _litFor = null;
            _queryWasEmpty = string.IsNullOrEmpty(_filter.Query);
            BrowserSearch.GroupChanged();
            _refocus = 3;
            HideGroupMenu();
        }

        // THE FIELD'S x ANSWERS FOR THESE TOO. The group and the bench are this
        // window's, not the field's, so the field is told they stand and how to
        // drop them (FilterField.HasExtras / ClearExtras); it drops the words and
        // the pinned terms itself. Handed over at every attach (EnsureFilter): one
        // delegate each, so a hot reload's new field gets the new window's.
        private static readonly System.Func<bool> TokensStand =
            () => _groupToken != null || _benchToken != null;

        private static readonly System.Action DropTokens = () =>
        {
            _groupToken = null;
            _benchToken = null;
            TokensChanged();
        };

        private static void HandTokensToField()
        {
            _filter.HasExtras = TokensStand;
            _filter.ClearExtras = DropTokens;
        }

        // everything that narrows the list: the words, the pinned terms and the
        // tokens (a recipe link, the harness's reset)
        private static void DropWholeFilter()
        {
            _filter.Clear();
            while (_filter.PinnedCount > 0)
            {
                _filter.Unpin(0);
            }
            _groupToken = null;
            _benchToken = null;
            TokensChanged();
        }

        // A HOLDER'S CRAFT OPENS THE WINDOW ON ITS STATION. The Craft of a bench or
        // a crafter asks for its station before the window opens; the open's own
        // search pass then sets it as the bench token, the same token the picker
        // sets, so its cross or Backspace gives the whole list back. The words and
        // other tokens go with it: the list is what that holder makes. A holder
        // with no station value in the menu keeps the scroll to its section.
        private static int? _stationAsked;
        private static bool _stationPinned;

        internal static void AskStationOnOpen(int panel)
        {
            _stationAsked = panel;
            _stationPinned = false;
        }

        // the press opened nothing: the ask must not wait for another way in
        internal static void DropStationAsk()
        {
            _stationAsked = null;
        }

        // From the search pass of an open that will be drawn, once the menu is built
        internal static void TakeStationAsk(ManagersScript mn, InventoryManager inv, CraftInfo[] menu)
        {
            if (_stationAsked == null)
            {
                return;
            }
            int panel = _stationAsked.Value;
            _stationAsked = null;
            _stationPinned = false;
            int? station = AggregatedCrafting.StationOf(mn, panel, menu, recipe =>
            {
                ItemData item = mn.itemMN.FindItem(recipe.name);
                return item != null && inv.CraftListCheck(item);
            });
            if (station == null)
            {
                return;
            }
            _filter.Clear();
            while (_filter.PinnedCount > 0)
            {
                _filter.Unpin(0);
            }
            _groupToken = null;
            _benchToken = station;
            _stationPinned = true;
            TokensChanged();
        }

        private static void DropGroup()
        {
            _groupToken = null;
            TokensChanged();
        }

        // the tokens stand group, bench, terms - the cross hit drops its own
        private static void DropTokenAt(int i)
        {
            if (_groupToken != null && i == 0)
            {
                _groupToken = null;
            }
            else
            {
                int after = _groupToken != null ? i - 1 : i;
                if (_benchToken != null && after == 0)
                {
                    _benchToken = null;
                }
                else
                {
                    _filter.Unpin(_benchToken != null ? after - 1 : after);
                }
            }
            TokensChanged();
        }

        private static void TokensChanged()
        {
            _scroll = 0f;
            _litFor = null;
            BrowserSearch.GroupChanged();
        }

        private static void HideGroupMenu()
        {
            _menuShown = false;
            _groupMenuUnderPointer = false;
            if (_groupMenu != null && _groupMenu.gameObject.activeSelf)
            {
                _groupMenu.gameObject.SetActive(false);
            }
        }

        // What the words could mean. The words themselves are a term while there
        // are any; the groups are every one with recipes in reach while the field
        // is empty, else those whose name (or English name) the words begin - and
        // none once a group is picked, a recipe having one group. The benches the
        // same way, by their shown names (By hand and a crafter's name included).
        private static bool Offer(string query)
        {
            CraftInfo[] all = BrowserSearch.UnfilteredInnate;
            if (!ReferenceEquals(all, _countedFrom) || _countedVersion != _filter.Version
                || _countedGroup != _groupToken || _countedBench != _benchToken)
            {
                CountGroups(all);
            }
            OfferRows.Clear();
            string q = query.Trim().ToLowerInvariant();
            string[] words = UI.FilterField.QueryWords(query);
            string last = words.Length > 0 ? words[words.Length - 1] : "";
            if (q.Length > 0)
            {
                OfferRows.Add(new MenuRow
                {
                    Kind = RowKind.Term,
                    Label = "\u201C" + q + "\u201D",
                    Count = _termCount,
                });
            }
            if (_groupToken == null)
            {
                for (int g = 0; g < CraftGroups.Count; g++)
                {
                    if (!GroupsInReach[g])
                    {
                        continue;
                    }
                    var group = (CraftGroups.Group)g;
                    int drops = Mathf.Max(
                        Completes(CraftGroups.Label(group).ToLowerInvariant(), q, last, words.Length),
                        Completes(group.ToString().ToLowerInvariant(), q, last, words.Length));
                    if (drops >= 0)
                    {
                        OfferRows.Add(new MenuRow
                        {
                            Kind = RowKind.Group,
                            Group = group,
                            Drops = drops,
                            Label = CraftGroups.Label(group).ToUpperInvariant(),
                            Count = drops > 1 ? GroupCountsBare[g] : GroupCounts[g],
                            Mark = CraftGroups.Mark(group),
                        });
                    }
                }
            }
            if (_benchToken == null && _mn != null)
            {
                for (int p = 0; p < PanelsInReach.Count; p++)
                {
                    int panel = PanelsInReach[p];
                    string label = Sections.PanelLabel(_mn, panel);
                    int drops = Completes(label.ToLowerInvariant(), q, last, words.Length);
                    if (drops >= 0)
                    {
                        PanelCounts.TryGetValue(panel, out int count);
                        if (drops > 1) { PanelCountsBare.TryGetValue(panel, out count); }
                        OfferRows.Add(new MenuRow
                        {
                            Kind = RowKind.Bench,
                            Panel = panel,
                            Drops = drops,
                            Label = label.ToUpperInvariant(),
                            Count = count,
                            Mark = StationMark(panel),
                        });
                    }
                }
            }
            return OfferRows.Count > 0;
        }

        // How many typed words a name completes: none while nothing is typed;
        // all of them when the name begins with the whole query (a name of
        // several words, "By hand"); the last one when it begins with that; -1
        // when it begins with neither, and is not offered.
        private static int Completes(string name, string q, string last, int words)
        {
            if (q.Length == 0) { return 0; }
            if (name.StartsWith(q)) { return words; }
            if (words > 1 && name.StartsWith(last)) { return 1; }
            return -1;
        }

        // A bench row wears the bench's icon as the section header draws it
        // (HeaderIconOf, SheetHeader): the bench item's sprite as a line drawing,
        // tinted like the group marks. By hand and the crafting NPCs have none.
        private static Sprite StationMark(int panel)
        {
            Sprite icon = RecipeCatalog.PanelOwnerIcon(_mn, panel);
            return icon != null ? UI.Blueprint.Drawing(icon, StationMarkPixels) : null;
        }

        // Where a row's words start: past the mark column when the row has a
        // mark, and on a group or bench row also when it has none but another
        // group or bench row in the menu does, so their words line up.
        private static float RowLabelX(MenuRow r, bool markColumn)
        {
            bool indent = r.Mark != null || (markColumn && r.Kind != RowKind.Term);
            return indent ? MenuPadX + 8.5f : MenuPadX + 1f;
        }

        private static bool MarkColumn()
        {
            foreach (MenuRow r in OfferRows)
            {
                if (r.Kind != RowKind.Term && r.Mark != null)
                {
                    return true;
                }
            }
            return false;
        }

        // Keep the unfiltered set of choices and its order. Count only the
        // intersection with the current tokens and what the pick leaves of the
        // edit line: the term row with every typed word, a group or bench row
        // without the words its pick takes out (the last one, or all of them
        // for a name the whole query begins). This runs before the grid's
        // debounced refill, once per edit or recipe-list change.
        private static void CountGroups(CraftInfo[] all)
        {
            _countedFrom = all;
            _countedVersion = _filter.Version;
            _countedGroup = _groupToken;
            _countedBench = _benchToken;
            _termCount = 0;
            System.Array.Clear(GroupCounts, 0, GroupCounts.Length);
            System.Array.Clear(GroupCountsBare, 0, GroupCountsBare.Length);
            System.Array.Clear(GroupsInReach, 0, GroupsInReach.Length);
            PanelCounts.Clear();
            PanelCountsBare.Clear();
            PanelsInReach.Clear();
            if (all == null || _mn == null || _inv == null) { return; }
            foreach (CraftInfo recipe in all)
            {
                ItemData item = recipe != null ? _mn.itemMN.FindItem(recipe.name) : null;
                if (item == null || !_inv.CraftListCheck(item)) { continue; }
                GroupsInReach[(int)CraftGroups.Of(_mn, recipe)] = true;
                int source = BrowserSearch.SourcePanel(recipe);
                if (!PanelCounts.ContainsKey(source))
                {
                    PanelsInReach.Add(source);
                    PanelCounts.Add(source, 0);
                }
            }
            int words = UI.FilterField.QueryWords(_filter.Query).Length;
            _termCount = CountPass(all, words > 0 ? null : GroupCounts, words > 0 ? null : PanelCounts);
            if (words == 0) { return; }
            _filter.PreviewWithoutLastWords(1);
            try { CountPass(all, GroupCounts, PanelCounts); }
            finally { _filter.EndPreview(); }
            if (words < 2) { return; }
            _filter.PreviewWithoutLastWords(words);
            try { CountPass(all, GroupCountsBare, PanelCountsBare); }
            finally { _filter.EndPreview(); }
        }

        // One count over the recipes in reach under the filter's terms as they
        // stand now; per group and per source bench when asked. Returns the total.
        private static int CountPass(CraftInfo[] all, int[] groups, Dictionary<int, int> panels)
        {
            int total = 0;
            var named = BrowserSearch.BenchesNamed(_mn, 0, all);
            foreach (CraftInfo recipe in all)
            {
                ItemData item = recipe != null ? _mn.itemMN.FindItem(recipe.name) : null;
                if (item == null || !_inv.CraftListCheck(item)) { continue; }
                if (!BrowserSearch.Matches(_mn, recipe, item, named, _groupToken, _benchToken,
                        out CraftInfo alternate, out _)) { continue; }
                total++;
                if (groups != null) { groups[(int)CraftGroups.Of(_mn, recipe)]++; }
                // A new station token would exclude alternate-source matches.
                if (panels != null && alternate == null)
                {
                    int source = BrowserSearch.SourcePanel(recipe);
                    panels.TryGetValue(source, out int n);
                    panels[source] = n + 1;
                }
            }
            return total;
        }

        // ---------- the views ----------

        private static void EnsureGroupViews(Transform well)
        {
            if (_tokenHome != well)
            {
                foreach (TokenView t in _tokens)
                {
                    if (t.Rect != null)
                    {
                        Object.Destroy(t.Rect.gameObject);
                    }
                }
                _tokens.Clear();
                _tokenHome = well;
                _tokensDrawn = null;
            }
            if (_groupMenu == null || _groupMenu.parent != well)
            {
                if (_groupMenu != null)
                {
                    Object.Destroy(_groupMenu.gameObject);
                }
                BuildGroupMenu(well);
            }
        }

        private static TokenView NewToken(Transform well)
        {
            var go = Owned.New("Token" + _tokens.Count);
            go.transform.SetParent(well, false);
            var t = new TokenView { Rect = (RectTransform)go.transform };
            Image fill = go.AddComponent<Image>();
            fill.raycastTarget = false;
            fill.color = UI.Blueprint.Ink;
            t.Mark = MarkImage(t.Rect, "Mark");
            t.Label = UI.Blueprint.Text(t.Rect, "Label", TokenTextSize, UI.Blueprint.Ground,
                TextAlignmentOptions.MidlineLeft);
            t.Label.overflowMode = TextOverflowModes.Ellipsis;
            t.Label.enableWordWrapping = false;
            t.Cross = UI.Theme.KitImage(t.Rect, "Cross", "kit_cross", 0, UI.Blueprint.Ground);
            return t;
        }

        private static Image MarkImage(Transform parent, string name)
        {
            Image mark = UI.Theme.KitImage(parent, name, null, 0, UI.Blueprint.Ink);
            mark.preserveAspect = true;
            return mark;
        }

        private static MenuRowView NewMenuRow()
        {
            var rowGo = Owned.New("Row" + _rowViews.Count);
            rowGo.transform.SetParent(_groupMenu, false);
            var row = new MenuRowView { Rect = (RectTransform)rowGo.transform };
            row.Fill = rowGo.AddComponent<Image>();
            row.Fill.raycastTarget = false;
            row.Fill.color = UI.Blueprint.Ink;
            row.Mark = MarkImage(row.Rect, "Mark");
            row.Label = UI.Blueprint.Text(row.Rect, "Label", MenuTextSize, UI.Blueprint.Ink,
                TextAlignmentOptions.MidlineLeft);
            row.Count = UI.Blueprint.Text(row.Rect, "Count", MenuTextSize * 0.85f, UI.Blueprint.Ink,
                TextAlignmentOptions.MidlineRight);
            _rowViews.Add(row);
            return row;
        }

        private static void BuildGroupMenu(Transform well)
        {
            var go = Owned.New("GroupMenu");
            go.transform.SetParent(well, false);
            _groupMenu = (RectTransform)go.transform;
            Image ground = go.AddComponent<Image>();
            ground.raycastTarget = false;
            ground.color = UI.Blueprint.Ground;
            Image frame = UI.Theme.KitImage(_groupMenu, "Frame", "kit_bp_box", 6, UI.Blueprint.Ink);
            frame.pixelsPerUnitMultiplier = UI.Theme.KitPpu;
            Stretch(frame.rectTransform);
            _rowViews.Clear();
            for (int c = 0; c < _captions.Length; c++)
            {
                _captions[c] = new CaptionView
                {
                    Text = UI.Blueprint.Text(_groupMenu, "Caption" + c, MenuSmallSize, UI.Blueprint.Dim,
                        TextAlignmentOptions.MidlineLeft),
                    Rule = UI.Blueprint.Rule(_groupMenu, "CaptionRule" + c, 0.42f),
                };
            }
            _groupHint = UI.Blueprint.Text(_groupMenu, "Hint", MenuSmallSize, UI.Blueprint.Dim,
                TextAlignmentOptions.MidlineRight);
            _hintDown = UI.Theme.KitImage(_groupMenu, "HintDown", null, 0, UI.Blueprint.Dim);
            _hintDown.sprite = UI.Theme.Triangle;
            _hintUp = UI.Theme.KitImage(_groupMenu, "HintUp", null, 0, UI.Blueprint.Dim);
            _hintUp.sprite = UI.Theme.Triangle;
            _hintUp.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
            go.SetActive(false);
        }

        private static string CaptionFor(RowKind kind)
        {
            switch (kind)
            {
                case RowKind.Term: return Shared.Loc.Get("craft.group.term", "Term").ToUpperInvariant();
                case RowKind.Group: return Shared.Loc.Get("craft.group.caption", "Group").ToUpperInvariant();
                default: return Shared.Loc.Get("craft.group.bench", "Bench").ToUpperInvariant();
            }
        }

        // a caption and its rule on one line; returns the next row's y
        private static float PlaceCaption(CaptionView caption, string text, float y, float w)
        {
            caption.Text.gameObject.SetActive(true);
            caption.Rule.gameObject.SetActive(true);
            caption.Text.text = text;
            float captionW = caption.Text.GetPreferredValues(text).x;
            UI.Theme.Place(caption.Text, MenuPadX, y + 1.5f, captionW + 1f, MenuCaptionH - 1.5f);
            UI.Theme.Place(caption.Rule, MenuPadX + captionW + 3f, y + MenuCaptionH * 0.5f + 0.8f,
                Mathf.Max(0f, w - 2f * MenuPadX - captionW - 3f), 0.4f);
            return y + MenuCaptionH;
        }

        private static void LayoutGroupMenu(GameObject well)
        {
            var wellRect = (RectTransform)well.transform;
            float w = wellRect.rect.width;
            int sections = 0;
            RowKind? last = null;
            for (int i = 0; i < OfferRows.Count; i++)
            {
                if (last == null || OfferRows[i].Kind != last.Value)
                {
                    sections++;
                    last = OfferRows[i].Kind;
                }
            }
            float h = sections * MenuCaptionH + OfferRows.Count * MenuRowH + MenuFootH;
            UI.Theme.Place(_groupMenu, 0f, wellRect.rect.height + 1f, w, h);

            while (_rowViews.Count < OfferRows.Count)
            {
                NewMenuRow();
            }
            float y = 0f;
            int caption = 0;
            bool markColumn = MarkColumn();
            last = null;
            for (int i = 0; i < OfferRows.Count; i++)
            {
                MenuRow r = OfferRows[i];
                if (last == null || r.Kind != last.Value)
                {
                    last = r.Kind;
                    if (caption < _captions.Length)
                    {
                        y = PlaceCaption(_captions[caption++], CaptionFor(r.Kind), y, w);
                    }
                }
                MenuRowView row = _rowViews[i];
                if (!row.Rect.gameObject.activeSelf)
                {
                    row.Rect.gameObject.SetActive(true);
                }
                UI.Theme.Place(row.Rect, 1.5f, y, w - 3f, MenuRowH);
                row.Mark.sprite = r.Mark;
                row.Mark.enabled = r.Mark != null;
                if (r.Kind == RowKind.Bench)
                {
                    UI.Theme.Place(row.Mark, MenuPadX - 2f, 1.5f, StationMarkSize, StationMarkSize);
                }
                else
                {
                    UI.Theme.Place(row.Mark, MenuPadX - 1.5f, 2f, 7f, 7f);
                }
                row.Label.text = r.Label;
                float labelX = RowLabelX(r, markColumn);
                UI.Theme.Place(row.Label, labelX, 0f, w - labelX - MenuPadX - 16f, MenuRowH);
                row.Count.text = r.Count.ToString();
                UI.Theme.Place(row.Count, w - 3f - MenuPadX + 1.5f - 16f, 0f, 16f, MenuRowH);
                y += MenuRowH;
            }
            for (int c = caption; c < _captions.Length; c++)
            {
                _captions[c].Text.gameObject.SetActive(false);
                _captions[c].Rule.gameObject.SetActive(false);
            }
            for (int i = OfferRows.Count; i < _rowViews.Count; i++)
            {
                if (_rowViews[i].Rect.gameObject.activeSelf)
                {
                    _rowViews[i].Rect.gameObject.SetActive(false);
                }
            }

            // the keys the menu answers: the arrows only when there is a choice
            float footY = y;
            _groupHint.text = Shared.Loc.Get("craft.group.enter", "Enter").ToUpperInvariant();
            float hintW = _groupHint.GetPreferredValues(_groupHint.text).x + 1f;
            UI.Theme.Place(_groupHint, w - MenuPadX - hintW, footY, hintW, MenuFootH - 1f);
            bool arrows = OfferRows.Count > 1;
            _hintDown.enabled = _hintUp.enabled = arrows;
            float arrowX = w - MenuPadX - hintW - 2.5f;
            PlaceArrow(_hintUp, arrowX - 2f, footY + (MenuFootH - 1f) * 0.5f);
            PlaceArrow(_hintDown, arrowX - 6.5f, footY + (MenuFootH - 1f) * 0.5f);

            if (!_groupMenu.gameObject.activeSelf)
            {
                _groupMenu.gameObject.SetActive(true);
            }
            _menuShown = true;
        }

        // a hint arrow centred on (x, y), measured from the menu's top-left
        private static void PlaceArrow(Image arrow, float x, float y)
        {
            RectTransform rect = arrow.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(4f, 3f);
        }

        // the lit row wears the ink, its words the ground
        private static void PaintGroupRows()
        {
            for (int i = 0; i < OfferRows.Count && i < _rowViews.Count; i++)
            {
                MenuRowView row = _rowViews[i];
                bool lit = i == _lit;
                Color ink = lit ? UI.Blueprint.Ground : UI.Blueprint.Ink;
                if (OfferRows[i].Count == 0) { ink = UI.Blueprint.WithAlpha(ink, lit ? .7f : .45f); }
                row.Fill.enabled = lit;
                row.Mark.color = ink;
                row.Label.color = ink;
                row.Count.color = ink;
            }
        }

        // The tokens at the well's left - the group, the bench, then each pinned
        // term - and the typing starts after them.
        private static void DrawTokens(GameObject well)
        {
            int want = (_groupToken != null ? 1 : 0) + (_benchToken != null ? 1 : 0) + _filter.PinnedCount;
            string key = (_groupToken != null ? _groupToken.Value.ToString() : "-")
                + "/" + (_benchToken != null ? _benchToken.Value.ToString() : "-");
            for (int p = 0; p < _filter.PinnedCount; p++)
            {
                key += "|" + _filter.Pinned(p);
            }
            key += "@" + Shared.Loc.Generation;
            if (key != _tokensDrawn)
            {
                _tokensDrawn = key;
                while (_tokens.Count < want)
                {
                    _tokens.Add(NewToken(well.transform));
                }
                float x = 2f;
                int benchAt = _groupToken != null ? 1 : 0;
                for (int i = 0; i < _tokens.Count; i++)
                {
                    TokenView t = _tokens[i];
                    bool on = i < want;
                    if (t.Rect.gameObject.activeSelf != on)
                    {
                        t.Rect.gameObject.SetActive(on);
                    }
                    if (!on)
                    {
                        continue;
                    }
                    if (_groupToken != null && i == 0)
                    {
                        CraftGroups.Group group = _groupToken.Value;
                        t.Mark.sprite = CraftGroups.Mark(group);
                        t.Mark.enabled = t.Mark.sprite != null;
                        t.Mark.color = UI.Blueprint.Ground;
                        t.Label.text = CraftGroups.Label(group).ToUpperInvariant();
                    }
                    else if (_benchToken != null && i == benchAt)
                    {
                        t.Mark.enabled = false;
                        t.Label.text = _mn != null
                            ? Sections.PanelLabel(_mn, _benchToken.Value).ToUpperInvariant() : "?";
                    }
                    else
                    {
                        int p = i - benchAt - (_benchToken != null ? 1 : 0);
                        t.Mark.enabled = false;
                        t.Label.text = "\u201C" + _filter.Pinned(p) + "\u201D";
                    }
                    float labelX = t.Mark.enabled ? 9.5f : 2f;
                    float labelW = Mathf.Min(TokenLabelMax,
                        t.Label.GetPreferredValues(t.Label.text).x + 0.5f);
                    t.CrossX = labelX + labelW + 2f;
                    t.W = t.CrossX + TokenCross + 2f;
                    UI.Theme.Place(t.Mark, 1.5f, 1f, 7f, 7f);
                    UI.Theme.Place(t.Label, labelX, 0f, labelW, TokenH);
                    UI.Theme.Place(t.Cross, t.CrossX, (TokenH - TokenCross) * 0.5f, TokenCross, TokenCross);
                    UI.Theme.Place(t.Rect, x, TokenY, t.W, TokenH);
                    x += t.W + 1.5f;
                }
                _tokensW = want > 0 ? x : 0f;
            }
            _filter.SetInset(want > 0 ? _tokensW : 0f);
            _filter.SetPlaceholder(want > 0 ? "" : Shared.Loc.Get("slot.filter", "Filter…"));
        }

        // which token's cross the click is on, or -1: a small mark, hit with a
        // little room around it
        private static int TokenCrossHit(Vector2 mouse, Camera cam)
        {
            for (int i = 0; i < _tokens.Count; i++)
            {
                TokenView t = _tokens[i];
                if (t.Rect == null || !t.Rect.gameObject.activeInHierarchy
                    || !RectTransformUtility.ScreenPointToLocalPointInRectangle(t.Rect, mouse, cam, out Vector2 local))
                {
                    continue;
                }
                if (t.Rect.rect.Contains(local) && local.x >= t.CrossX - 2f)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
