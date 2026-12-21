using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace IslandUI
{
    // Feature: search box on the crafting menu. Filtering uses the same mechanism as
    // bench aggregation: the active panel's craftData[id].craftInfo is swapped for a
    // filtered projection before CraftOpen fills the buttons, so the grid re-packs and
    // every consumer (checks, counts, tooltips, crafting) stays consistent.
    // Runs AFTER AggregatedCrafting's prefix (priority ordering), so on the innate
    // panel the search filters the aggregated recipe set.
    //
    // Matching is against ItemData.GetItemName() — the display name in the player's
    // active language — plus the internal key as a bonus for power users, plus the
    // derived category tags (ItemTags: "weapon", "tool", "food", …; English-only).
    [HarmonyPatch]
    internal static class BrowserSearch
    {
        private static readonly AccessTools.FieldRef<InventoryManager, ManagersScript> MnRef =
            AccessTools.FieldRefAccess<InventoryManager, ManagersScript>("mn");

        // per-bench pristine recipe arrays (panel 0's base is whatever aggregation produced)
        private static readonly Dictionary<int, CraftInfo[]> BenchPristine = new Dictionary<int, CraftInfo[]>();

        // The innate menu's recipes BEFORE the search projected them: everything in reach.
        // A recipe the card navigated to is in reach whether or not it matches the words in
        // the search box (the Drone's card led to Iron Ingot, the search
        // still said "drone", and the ingot's card refused to craft beside the furnace).
        internal static CraftInfo[] UnfilteredInnate { get; private set; }


        // ---------- filter engine ----------

        [HarmonyPatch(typeof(InventoryManager), nameof(InventoryManager.CraftOpen))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        private static void CraftOpen_Prefix(InventoryManager __instance, int id)
        {
            ManagersScript mn = MnRef(__instance);
            if (mn == null || CraftLazyFill.ShouldSkip(mn, id))
            {
                return;
            }

            CraftManager.CraftData data = mn.craftMN.craftData[id];
            CraftInfo[] baseRecipes;
            if (id == 0)
            {
                // AggregatedCrafting's prefix (higher priority) has already set this
                baseRecipes = data.craftInfo;
            }
            else if (!BenchPristine.TryGetValue(id, out baseRecipes))
            {
                baseRecipes = data.craftInfo;
                BenchPristine[id] = baseRecipes;
            }

            if (id == 0)
            {
                UnfilteredInnate = baseRecipes;
                BrowserShell.TakeStationAsk(mn, __instance, baseRecipes);
            }
            CraftGroups.Group? only = BrowserShell.GroupToken;
            int? bench = BrowserShell.BenchToken;
            if (!BrowserShell.Filter.Active && only == null && bench == null)
            {
                data.craftInfo = baseRecipes;
                return;
            }
            HashSet<int> benches = BenchesNamed(mn, id, baseRecipes);
            bool bySource = Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.SourceBench
                || Settings.GroupRecipesBy.Value == Settings.RecipeGrouping.None;
            var filtered = new List<CraftInfo>();
            foreach (CraftInfo recipe in baseRecipes)
            {
                if (recipe == null) { continue; }
                ItemData item = mn.itemMN.FindItem(recipe.name);
                if (item == null || !Matches(mn, recipe, item, benches, only, bench, out CraftInfo alternate, out int panel))
                {
                    continue;
                }
                // Only the grid assigns a recipe to a different station. A preview
                // must never change which recipe an existing cell would craft.
                if (bySource && alternate != null)
                {
                    AggregatedCrafting.SourceOf[alternate] = panel;
                    filtered.Add(alternate);
                }
                else
                {
                    filtered.Add(recipe);
                }
            }
            if (bySource && benches.Count > 0)
            {
                filtered = InSectionOrder(filtered, baseRecipes);
            }
            data.craftInfo = filtered.ToArray();
        }

        // The words the hand section answers to: its label, the old one, and the
        // label in the player's language.
        internal static string HandLabel => Shared.Loc.Get("craft.section.by_hand", "By hand");
        private static string HandWords => "by hand basic " + HandLabel.ToLowerInvariant();

        // The grid and picker share all matching rules. A station token scopes
        // the assigned source strictly. Without it a typed station name can
        // also find another version of a recipe normally listed under By hand.
        internal static bool Matches(ManagersScript mn, CraftInfo recipe, ItemData item,
            HashSet<int> named, CraftGroups.Group? group, int? station, out CraftInfo alternate, out int panel)
        {
            alternate = null;
            panel = SourcePanel(recipe);
            if ((station.HasValue && station.Value != panel)
                || (group.HasValue && CraftGroups.Of(mn, recipe) != group.Value))
            {
                return false;
            }
            if (BrowserShell.Filter.MatchesItem(mn, item) || named.Contains(panel)) { return true; }
            if (station.HasValue || named.Count == 0) { return false; }
            alternate = OfferedAt(mn, named, recipe.name, out panel);
            return alternate != null;
        }

        internal static int SourcePanel(CraftInfo recipe)
        {
            return AggregatedCrafting.SourceOf.TryGetValue(recipe, out int panel) ? panel : 0;
        }

        // The panels this list was built from - by hand, the benches and crafters
        // nearby, the one bench opened on its own - whose owner's name holds
        // every term of the query.
        internal static HashSet<int> BenchesNamed(ManagersScript mn, int id, CraftInfo[] recipes)
        {
            var named = new HashSet<int>();
            var panels = new HashSet<int>(AggregatedCrafting.LastPanelIDs);
            for (int i = 0; i < recipes.Length; i++)
            {
                if (recipes[i] != null)
                {
                    panels.Add(SourcePanel(recipes[i]));
                }
            }
            if (id != 0)
            {
                panels.Add(id);
            }
            foreach (int panel in panels)
            {
                string owner = panel == 0 ? HandWords : RecipeCatalog.PanelOwnerName(mn, panel);
                if (owner != null && BrowserShell.Filter.MatchesText(owner.ToLowerInvariant()))
                {
                    named.Add(panel);
                }
            }
            return named;
        }

        private static CraftInfo OfferedAt(ManagersScript mn, HashSet<int> panels, string itemName, out int at)
        {
            foreach (int panel in panels)
            {
                if (panel <= 0 || panel >= mn.craftMN.craftData.Length)
                {
                    continue;
                }
                CraftInfo[] offered = mn.craftMN.craftData[panel].craftInfo;
                for (int i = 0; offered != null && i < offered.Length; i++)
                {
                    if (offered[i] != null && offered[i].name == itemName)
                    {
                        at = panel;
                        return offered[i];
                    }
                }
            }
            at = 0;
            return null;
        }

        // The grid draws a header wherever the section changes, so a recipe moved
        // to its bench's section has to sit in it: stable-sort by where each
        // section first appears in the unfiltered list, a section new to it last.
        private static List<CraftInfo> InSectionOrder(List<CraftInfo> recipes, CraftInfo[] order)
        {
            var rank = new Dictionary<int, int>();
            for (int i = 0; i < order.Length; i++)
            {
                if (order[i] != null && !rank.ContainsKey(SourcePanel(order[i])))
                {
                    rank[SourcePanel(order[i])] = i;
                }
            }
            var sorted = new List<CraftInfo>(recipes);
            var at = new Dictionary<CraftInfo, int>();
            for (int i = 0; i < sorted.Count; i++)
            {
                at[sorted[i]] = i;
            }
            sorted.Sort((a, b) =>
            {
                int ra = rank.TryGetValue(SourcePanel(a), out int x) ? x : int.MaxValue;
                int rb = rank.TryGetValue(SourcePanel(b), out int y) ? y : int.MaxValue;
                if (ra != rb) { return ra.CompareTo(rb); }
                int pa = SourcePanel(a), pb = SourcePanel(b);
                if (pa != pb) { return pa.CompareTo(pb); }
                return at[a].CompareTo(at[b]);
            });
            return sorted;
        }

        private static readonly char[] SplitChars = { ' ', '\t' };

        // Lowercased searchable side-text per item: localized tips + the equip-target
        // character names the tooltip generates via RandomCharacter (EquipableNPCCache
        // -> DefaultNaming: "Female Native", "Yona", …). Only NAMED lists are indexed
        // (the tooltip shows "everyone" past 100 targets — indexing that would make a
        // character query match all generic gear). Cached per item, invalidated on
        // language change. EquipableNPCCache is warmed in the background after load
        // (see Plugin.WarmFindItemCache), so this stays cheap even on first search.
        private static readonly Dictionary<string, string> SearchTextCache = new Dictionary<string, string>();
        private static int _searchTextLang = -1;

        private static string SearchTextOf(ManagersScript mn, ItemData item)
        {
            int lang = SaveManager.SaveSettingStatic.lang;
            if (lang != _searchTextLang)
            {
                SearchTextCache.Clear();
                _searchTextLang = lang;
            }
            if (SearchTextCache.TryGetValue(item.name, out string cached))
            {
                return cached;
            }
            string text = item.GetItemTips() ?? "";
            if (mn.randChar != null && mn.randChar.ItemTypeToEquipID(item.itemType) != -1)
            {
                List<int> npcIDs = mn.randChar.EquipableNPCCache(item.name);
                if (npcIDs != null && npcIDs.Count > 0 && npcIDs.Count <= 100)
                {
                    var sb = new System.Text.StringBuilder(text);
                    for (int i = 0; i < npcIDs.Count; i++)
                    {
                        string npcName = "";
                        mn.randChar.DefaultNaming(npcIDs[i], ref npcName);
                        if (npcName.Length > 0)
                        {
                            sb.Append(' ').Append(npcName);
                        }
                    }
                    text = sb.ToString();
                }
            }
            text = text.ToLowerInvariant();
            SearchTextCache[item.name] = text;
            return text;
        }

        // ---------- the search field ----------

        // Keystrokes are debounced: each CraftOpen refill re-runs the whole
        // pipeline (aggregation scan -> filter -> fill), which is far too much per
        // keypress when typing fast. Fire once, shortly after typing pauses.
        private const float RefillDebounce = 0.25f;
        private static float _refillAt = -1f;
        private static int _sawVersion = -1;

        // Called every frame from Plugin.Update. All this still does is notice that
        // the shared query moved and re-run the crafting pipeline behind it -- the
        // field, the keyboard grab, Escape and the focus chord all live in
        // UI.SearchSurface now, because none of them were ever about crafting.
        // UI.LocLabels: the language changed - the section headings are refilled
        internal static void LanguageChanged()
        {
            CraftLazyFill.InvalidateUnchangedCache();
            _refillAt = Time.unscaledTime;
        }

        // the group token came or went: the list is refilled at once, the words
        // the pick cleared from the field included (no typing pause to wait for)
        internal static void GroupChanged()
        {
            CraftLazyFill.InvalidateUnchangedCache();
            _sawVersion = BrowserShell.Filter.Version;
            _refillAt = Time.unscaledTime;
        }

        internal static void Tick(ManagersScript mn)
        {
            if (mn == null || mn.uiMN == null)
            {
                return;
            }
            if (BrowserShell.Filter.Version != _sawVersion)
            {
                _sawVersion = BrowserShell.Filter.Version;
                _refillAt = Time.unscaledTime + RefillDebounce;
            }
            if (_refillAt < 0f || Time.unscaledTime < _refillAt)
            {
                return;
            }
            _refillAt = -1f;
            bool panelOpen = mn.uiMN.craftPanel != null && mn.uiMN.craftPanel.activeSelf;
            if (panelOpen && mn.inventory != null)
            {
                // refill through the normal pipeline (aggregation -> filter ->
                // fill) without resetting an active bench scope
                AggregatedCrafting.Refill(mn.inventory);
            }
        }
    }
}
