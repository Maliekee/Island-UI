using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace IslandUI
{
    // The crafting window, as the harness reads it: what the player sees in the
    // custom view, from the rows it built.
    internal static partial class BrowserShell
    {
        // For the harness, read-only: the crafting window's sections as drawn.
        //   mode=      how the recipes are grouped: bench, group, type, none
        //   flat=      headings hidden independently of mode
        //   packed=    every match in order with no gaps except at the end
        //   filter=    words or tokens narrow the list
        //   terminal=  an owned Fabrication Terminal within crafting reach
        //   drinkmaker= inreach when the drink maker is among the benches in reach
        //              (in the terminal or standing), else absent
        //   drinkrows= the recipes under the drink maker's section, - when it has none
        //   sections=  section headers drawn; total= the recipes under them
        // then, after " | ", every section in order as label=recipes, "(folded)"
        // when shut. A folded section draws no rows; its recipes are counted by the
        // rule the rows are built by (the window's merged list, locked ones left out).
        // "closed" when the custom crafting window is not up.
        internal static string CraftSections()
        {
            if (!Active || _mn == null || _inv == null)
            {
                return "closed";
            }
            ManagersScript mn = _mn;
            Settings.RecipeGrouping grouping = Settings.GroupRecipesBy.Value;

            int drinkPanel = AggregatedCrafting.PanelOf("bench_drink");
            string drinkLabel = grouping == Settings.RecipeGrouping.SourceBench && drinkPanel != 0
                ? Sections.PanelLabel(mn, drinkPanel) : null;

            var list = new StringBuilder();
            int sections = 0, total = 0, drinkRows = -1;
            int ungrouped = 0;   // recipes drawn with no header above them
            for (int r = 0; r < Rows.Count; r++)
            {
                RowDef def = Rows[r];
                if (def.Header == null)
                {
                    if (sections == 0)
                    {
                        ungrouped += Drawn(def);
                    }
                    continue;
                }
                int count = def.Count;
                sections++;
                total += count;
                if (drinkLabel != null && def.Header == drinkLabel)
                {
                    drinkRows = count;
                }
                if (list.Length > 0)
                {
                    list.Append("; ");
                }
                list.Append(def.Header).Append('=').Append(count);
                if (def.Collapsed)
                {
                    list.Append("(folded)");
                }
            }
            total += ungrouped;

            var sb = new StringBuilder();
            sb.Append("mode=").Append(ModeName(grouping));
            sb.Append(" flat=").Append(Settings.RecipesFlat ? "yes" : "no");
            sb.Append(" packed=").Append(PackedRecipes() ? "yes" : "no");
            sb.Append(" filter=").Append(FilterOn ? "on" : "off");
            sb.Append(" terminal=").Append(TerminalInReach(mn) ? "yes" : "no");
            sb.Append(" drinkmaker=").Append(drinkPanel != 0 && AggregatedCrafting.LastPanelIDs.Contains(drinkPanel)
                ? "inreach" : "absent");
            sb.Append(" drinkrows=").Append(drinkRows >= 0 ? drinkRows.ToString() : "-");
            sb.Append(" sections=").Append(sections);
            sb.Append(" total=").Append(total);
            sb.Append(" | ").Append(list);
            return sb.ToString();
        }

        private static bool PackedRecipes()
        {
            int last = -1, count = 0;
            foreach (RowDef row in Rows)
            {
                if (row.Header != null) return false;
                foreach (int i in row.Recipes)
                {
                    if (i < 0)
                    {
                        if (count != _matchCount) return false;
                        continue;
                    }
                    if (i <= last) return false;
                    last = i;
                    count++;
                }
            }
            return count == _matchCount;
        }

        // A harness door: group the open crafting window's sections by bench, group,
        // type or none - the same switch as the window's own - and answer with the
        // CraftSections reading after the refill. "closed" when the window is not up.
        internal static string HarnessSections(string mode)
        {
            if (!Active || _inv == null)
            {
                return "closed";
            }
            Settings.RecipeGrouping grouping;
            switch (mode)
            {
                case "flat": SetFlat(true); return CraftSections();
                case "sections": SetFlat(false); return CraftSections();
                case "bench": grouping = Settings.RecipeGrouping.SourceBench; break;
                case "group": grouping = Settings.RecipeGrouping.GameGroup; break;
                case "type": grouping = Settings.RecipeGrouping.ItemType; break;
                case "none": grouping = Settings.RecipeGrouping.None; break;
                default: return "unknown mode " + mode;
            }
            SetSections(grouping);
            return CraftSections();
        }

        // Read the same offers the focused field would draw, without picking one.
        // For each unpinned axis, its counts partition the visible recipes when
        // the search box has no partial word restricting the offered labels.
        internal static string CraftOfferCounts()
        {
            if (!Active || !_filter.Alive || _mn == null || _inv == null) { return "closed"; }
            Offer(_filter.Query ?? "");
            int groups = 0, stations = 0, groupRows = 0, stationRows = 0, term = -1;
            int hand = -1, first = -1, headers = 0, counted = 0;
            foreach (MenuRow row in OfferRows)
            {
                int n = row.Count;
                switch (row.Kind)
                {
                    case RowKind.Term: term = n; break;
                    case RowKind.Group:
                        groupRows++;
                        groups += n;
                        if ((int)row.Group == 0) { first = n; }
                        break;
                    case RowKind.Bench:
                        stationRows++;
                        stations += n;
                        if (row.Panel == 0) { hand = n; }
                        break;
                }
            }
            foreach (RowDef row in Rows)
            {
                if (row.Header == null) { continue; }
                headers++;
                if (row.Count > 0) { counted += row.Count; }
            }
            return $"matches={_matchCount} term={term} groups={groups} stations={stations} groupRows={groupRows}"
                + $" stationRows={stationRows} hand={hand} first={first} headers={headers} counted={counted}";
        }

        // For the harness, read-only: the station rows the open drop-down offers
        // for the field as it stands, one "panel:owner:mark:x" per row, joined by
        // spaces. owner is hand, npc or bench; mark is yes or no; x is where the
        // row's words start. "closed" when the custom crafting window is not up.
        internal static string CraftOfferMarks()
        {
            if (!Active || !_filter.Alive || _mn == null || _inv == null) { return "closed"; }
            Offer(_filter.Query ?? "");
            bool markColumn = MarkColumn();
            var parts = new List<string>();
            float groupX = -1f;
            foreach (MenuRow row in OfferRows)
            {
                if (row.Kind == RowKind.Group && groupX < 0f) { groupX = RowLabelX(row, markColumn); }
                if (row.Kind != RowKind.Bench) { continue; }
                string owner = row.Panel == 0 ? "hand" : RecipeCatalog.IsNpcPanel(row.Panel) ? "npc" : "bench";
                parts.Add(row.Panel + ":" + owner + ":" + (row.Mark != null ? "yes" : "no")
                    + ":" + RowLabelX(row, markColumn).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            return "groupX=" + groupX.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " rows=" + string.Join(" ", parts.ToArray());
        }

        // For the harness, read-only: what stands in the crafting filter.
        //   group=  the group token, - when none
        //   bench=  the bench token's panel id (0 is by hand), - when none
        //   pins=   the pinned terms
        //   x=      shown while the clear cross is up, else hidden
        // then query="..." last, the typed words as they stand.
        // "closed" when the custom crafting window is not up.
        internal static string FilterTokens()
        {
            if (!Active || !_filter.Alive)
            {
                return "closed";
            }
            return "group=" + (_groupToken != null ? _groupToken.Value.ToString() : "-")
                + " bench=" + (_benchToken != null ? _benchToken.Value.ToString() : "-")
                + " pins=" + _filter.PinnedCount
                + " x=" + (_filter.ClearShown ? "shown" : "hidden")
                + " query=\"" + _filter.Query + "\"";
        }

        // A harness door into the crafting filter: "group" stands the first group as
        // a token, "bench" the by-hand bench, "pin:<words>" pins the words as a term,
        // "type:<words>" edits the field and "pick:<kind>" uses the first matching row.
        // "key:down" / "key:up" take one arrow step through the offered rows, by the
        // keys' own path, and answer "lit=<row> rows=<count>" instead.
        // "focus" gives the field the keys (the drop-down shows, for a screenshot),
        // "x" presses the clear cross by the click's own path, and "reset" drops it
        // all directly (a scenario's finally), and "reveal" follows a card's recipe
        // link (RevealRecipe) to the first reachable recipe the filter now hides.
        // Answers FilterTokens after.
        internal static string HarnessFilter(string what)
        {
            if (!Active || !_filter.Alive)
            {
                return "closed";
            }
            what = what ?? "";
            if (what == "group")
            {
                _groupToken = (CraftGroups.Group)0;
                TokensChanged();
            }
            else if (what == "bench")
            {
                _benchToken = 0;
                TokensChanged();
            }
            else if (what.StartsWith("type:"))
            {
                _filter.Field.text = what.Substring(5);
            }
            else if (what.StartsWith("pick:"))
            {
                Offer(_filter.Query ?? "");
                string kind = what.Substring(5);
                int row = OfferRows.FindIndex(r => r.Kind.ToString().ToLowerInvariant() == kind);
                if (row < 0) { return "no offer " + kind; }
                PickRow(row);
            }
            else if (what.StartsWith("pin:"))
            {
                _filter.Pin(what.Substring(4));
                TokensChanged();
            }
            else if (what == "key:down" || what == "key:up")
            {
                string query = _filter.Query ?? "";
                Offer(query);
                _litFor = query;
                MoveLit(what == "key:down" ? 1 : -1);
                return "lit=" + _lit + " rows=" + OfferRows.Count;
            }
            else if (what == "x")
            {
                _filter.PressClear();
            }
            else if (what == "focus")
            {
                _filter.Focus();
            }
            else if (what == "reveal")
            {
                CraftInfo[] all = BrowserSearch.UnfilteredInnate;
                CraftInfo[] shown = _mn.craftMN.craftData[0].craftInfo;
                CraftInfo hidden = null;
                for (int i = 0; all != null && i < all.Length && hidden == null; i++)
                {
                    if (all[i] != null && System.Array.IndexOf(shown, all[i]) < 0
                        && RecipeCatalog.IsReachable(RecipeCatalog.Of(all[i])))
                    {
                        hidden = all[i];
                    }
                }
                if (hidden == null)
                {
                    return "nothing hidden " + FilterTokens();
                }
                RevealRecipe(hidden);
                return FilterTokens() + " selected=" + (SelectedRecipe >= 0 ? "yes" : "no");
            }
            else if (what == "reset")
            {
                DropWholeFilter();
            }
            else
            {
                return "unknown " + what;
            }
            return FilterTokens();
        }

        private static string ModeName(Settings.RecipeGrouping grouping)
        {
            switch (grouping)
            {
                case Settings.RecipeGrouping.SourceBench: return "bench";
                case Settings.RecipeGrouping.GameGroup: return "group";
                case Settings.RecipeGrouping.ItemType: return "type";
                case Settings.RecipeGrouping.None: return "none";
                default: return grouping.ToString();
            }
        }

        private static int Drawn(RowDef row)
        {
            if (row.Recipes == null)
            {
                return 0;
            }
            int n = 0;
            for (int c = 0; c < row.Recipes.Length; c++)
            {
                if (row.Recipes[c] >= 0)
                {
                    n++;
                }
            }
            return n;
        }

        // an owned Fabrication Terminal within crafting reach of the player, by the
        // aggregation scan's own test
        private static bool TerminalInReach(ManagersScript mn)
        {
            PlayerMove pMove = mn.gameMN != null ? mn.gameMN.pMove : null;
            if (pMove == null || mn.buildMN == null)
            {
                return false;
            }
            Vector3 center = pMove.transform.position;
            Collider[] hits = Physics.OverlapSphere(center, ReachRule.Workshop, LayerMask.GetMask("BG"));
            for (int i = 0; i < hits.Length; i++)
            {
                InventorySlot bench = hits[i].GetComponent<InventorySlot>();
                if (bench == null || bench.type != InventorySlot.Type.Bench)
                {
                    continue;
                }
                ItemInfo info = bench.GetComponent<ItemInfo>();
                if (info != null && info.itemKey == AggregatedCrafting.TerminalKey
                    && mn.buildMN.OwnCheck(info) && ReachRule.Live(bench, center, ReachRule.Workshop))
                {
                    return true;
                }
            }
            return false;
        }
    }
}
