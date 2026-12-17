using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MadIsland.FreeMode;

namespace IslandUI
{
    // THE RECYCLING MACHINE (the beta's machine_recycle_01,
    // InventorySlot.Type.Recycle). Opened in our chest window (VanillaContainerUI.
    // IsPlainStorage); this is what the window knows about it beyond a grid.
    //
    // NOTHING HERE DECIDES ANYTHING. The rule of what it takes is the game's
    // GetRecycleRecipe (InventoryManager.cs:1305: clothing and weapons whose recipe
    // is two or more whole materials, the pot not counted), read through reflection
    // and asked per item key; the act is the game's RecycleMachineNow, which breaks
    // each stack into its materials in the machine's own slots, only where they fit.
    // The same work runs by itself at midnight and noon (ProcessRecycleMachines).
    //
    // Under interception the machine's mirror is empty, and RecycleMachineContents
    // reads its slots through GetCurrentInventorySlot, which VanillaContainerUI
    // unmasks: the real slots are read and written. Its inline "open" test still
    // says yes, so it refreshes the stack text of the (empty) mirror cells, which
    // draws nothing and stores nothing.
    internal static class Recycler
    {
        // PropAction's case for the machine's act, lit by
        // PropPanelTypeChange(0, 44, 34) while its panel is loaded (UIManager.cs:4364)
        internal const int ActState = 34;
        internal const int ActText = 44;

        private static bool _looked;
        private static MethodInfo _recipe;   // static CraftInfo.Required[] GetRecycleRecipe(ItemData)
        private static MethodInfo _now;      // bool RecycleMachineNow(InventorySlot)
        private static readonly Dictionary<string, CraftInfo.Required[]> Recipes = new Dictionary<string, CraftInfo.Required[]>();

        internal static bool Is(InventorySlot c)
        {
            return c != null && c.type == InventorySlot.Type.Recycle;
        }

        // The machine the window has open, if its focus is one.
        internal static InventorySlot Open()
        {
            InventorySlot c = InventoryWindow.Focus() as InventorySlot;
            return Is(c) ? c : null;
        }

        private static void Look()
        {
            if (_looked)
            {
                return;
            }
            _looked = true;
            _recipe = AccessTools.Method(typeof(InventoryManager), "GetRecycleRecipe", new[] { typeof(ItemData) });
            _now = AccessTools.Method(typeof(InventoryManager), "RecycleMachineNow", new[] { typeof(InventorySlot) });
            if (_recipe == null || _now == null)
            {
                Plugin.Log.LogWarning("[recycle] the game's recycling methods were not found: recipe="
                    + (_recipe != null) + " now=" + (_now != null));
            }
        }

        // The game's recipe for breaking one item, or null for an item it skips.
        // `known` is false when the game's rule could not be read: then nothing is
        // claimed either way.
        internal static CraftInfo.Required[] RecipeOf(ManagersScript mn, string itemKey, out bool known)
        {
            Look();
            known = _recipe != null && mn != null && mn.itemMN != null && !string.IsNullOrEmpty(itemKey);
            if (!known)
            {
                return null;
            }
            if (Recipes.TryGetValue(itemKey, out CraftInfo.Required[] recipe))
            {
                return recipe;
            }
            try
            {
                recipe = (CraftInfo.Required[])_recipe.Invoke(null, new object[] { mn.itemMN.FindItem(itemKey) });
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("[recycle] GetRecycleRecipe threw for " + itemKey + ": " + e.InnerException);
                known = false;
                return null;
            }
            Recipes[itemKey] = recipe;
            return recipe;
        }

        // An item the machine will leave as it is. False when the rule is unknown.
        internal static bool Skips(ManagersScript mn, string itemKey)
        {
            CraftInfo.Required[] recipe = RecipeOf(mn, itemKey, out bool known);
            return known && recipe == null;
        }

        // What one of it breaks into, in the game's words: "Cloth 2, String 1". The
        // pot is a tool the recipe needs and never comes back (TryRecycleStack).
        internal static string Yield(CraftInfo.Required[] recipe)
        {
            var parts = new List<string>();
            foreach (CraftInfo.Required r in recipe)
            {
                if (r == null || r.itemData == null || r.itemData.name == "pot_00")
                {
                    continue;
                }
                parts.Add(r.itemData.GetItemName() + " " + (int)r.count);
            }
            return string.Join(", ", parts);
        }

        // Why it is skipped, worded for the player. The verdict is the game's
        // (Skips); this only picks the sentence, so the kinds are named here: the
        // two families GetRecycleRecipe admits at all.
        internal static string SkipReason(ItemData item)
        {
            bool kind = item != null
                && (item.itemType == ItemData.ItemType.Cloth || item.itemType == ItemData.ItemType.ClothU
                    || item.itemType == ItemData.ItemType.Tool
                        && (item.toolType == ItemData.ToolType.Weapon || item.toolType == ItemData.ToolType.Stun
                            || item.toolType == ItemData.ToolType.Bow || item.toolType == ItemData.ToolType.Knife
                            || item.toolType == ItemData.ToolType.Throwing));
            return kind
                ? Shared.Loc.Get("recycle.skip.materials", "not crafted from two or more materials")
                : Shared.Loc.Get("recycle.skip.kind", "only clothing and weapons are recycled");
        }

        // For the harness, read-only: the game's verdict for each item key, space
        // or comma separated - "key=Cloth 2, String 1" or "key=skip (why)"
        internal static string Probe(string keys)
        {
            UnityEngine.GameObject go = UnityEngine.GameObject.Find("Managers");
            ManagersScript mn = go != null ? go.GetComponent<ManagersScript>() : null;
            var sb = new System.Text.StringBuilder();
            foreach (string raw in (keys ?? "").Split(' ', ','))
            {
                string key = raw.Trim();
                if (key.Length == 0) { continue; }
                CraftInfo.Required[] recipe = RecipeOf(mn, key, out bool known);
                sb.Append(key).Append('=').Append(!known ? "unknown"
                    : recipe != null ? Yield(recipe)
                    : "skip (" + SkipReason(mn.itemMN.FindItem(key)) + ")").Append(" | ");
            }
            return sb.ToString();
        }

        internal static string ActTip(string label)
        {
            return "<b>" + label + "</b>\n"
                + Shared.Loc.Get("recycle.tip", "Breaks clothing and weapons back into their materials, in its own slots, where they fit.") + "\n"
                + Shared.Loc.Get("recycle.tip.clock", "It also runs by itself at midnight and noon.");
        }

        // Recycle now: the game's own call, as its panel's button makes it
        // (UIManager.PropAction case 34). In co-op the game sends a press to the host
        // instead (FreeCoopSession.TryManualRecycle); Island UI is off in free mode
        // (FreeModeGate), so a network scene is only refused here, never handled.
        // The machine's twice-daily run skips one co-op says is busy, and so does this.
        internal static bool Press(ManagersScript mn, InventorySlot machine)
        {
            Look();
            if (mn == null || mn.inventory == null || !Is(machine) || _now == null
                || FreeCoopSession.NetworkScene(machine) || FreeCoopSession.FacilityBusy(machine))
            {
                return false;
            }
            bool done;
            try
            {
                done = (bool)_now.Invoke(mn.inventory, new object[] { machine });
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning("[recycle] RecycleMachineNow threw: " + e.InnerException);
                return false;
            }
            // the game says nothing when it skipped everything, which read as a
            // broken machine: say why once, in the game's own message log
            if (!done && mn.uiMN != null)
            {
                mn.uiMN.GoLogText(Shared.Loc.Get("recycle.nothing",
                    "Nothing recycled: it takes clothing and weapons crafted from two or more materials, and only where the materials fit in its slots."));
            }
            return done;
        }
    }
}
