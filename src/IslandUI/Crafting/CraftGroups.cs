using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace IslandUI
{
    // THE GAME'S RECIPE GROUPS: Facility, Weapon, Costume, Decoration, Food,
    // Other - the tabs of the game's own crafting window, which Island UI hides.
    // The crafting window can head its sections by them instead of by bench
    // (Settings.RecipeGrouping.GameGroup); every recipe is in exactly one.
    //
    // A recipe names its group in CraftInfo.category, a field newer builds of the
    // game have and older ones lack. It is read by reflection, so one DLL loads on
    // both, and a build without it reads as Auto. Auto is decided by the product,
    // by Island UI's copy of the game's rule (ByProduct).
    internal static class CraftGroups
    {
        // the headings' order, top to bottom
        internal enum Group
        {
            Facility,
            Weapon,
            Costume,
            Decoration,
            Food,
            Other,
        }

        internal const int Count = 6;

        private static readonly FieldInfo CategoryField =
            typeof(CraftInfo).GetField("category", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        // the field's values by number -> a group, matched by NAME, so a reordered
        // or extended enum still lands right; Auto and any name we do not know
        // are absent, and fall to the product rule
        private static readonly Dictionary<int, Group> Declared = BuildDeclared();

        private static Dictionary<int, Group> BuildDeclared()
        {
            var map = new Dictionary<int, Group>();
            Type type = CategoryField != null ? CategoryField.FieldType : null;
            if (type == null || !type.IsEnum)
            {
                return map;
            }
            foreach (string name in Enum.GetNames(type))
            {
                if (Enum.IsDefined(typeof(Group), name))
                {
                    map[Convert.ToInt32(Enum.Parse(type, name))] = (Group)Enum.Parse(typeof(Group), name);
                }
            }
            return map;
        }

        internal static Group Of(ManagersScript mn, CraftInfo recipe)
        {
            return Of(mn, recipe, out _);
        }

        // `declared`: the recipe names its group itself (not Auto)
        internal static Group Of(ManagersScript mn, CraftInfo recipe, out bool declared)
        {
            declared = false;
            if (recipe == null)
            {
                return Group.Other;
            }
            if (CategoryField != null)
            {
                object value = CategoryField.GetValue(recipe);
                if (value != null && Declared.TryGetValue(Convert.ToInt32(value), out Group group))
                {
                    declared = true;
                    return group;
                }
            }
            ItemData product = Product(mn, recipe);
            return product != null ? ByProduct(product) : Group.Other;
        }

        private static ItemData Product(ManagersScript mn, CraftInfo recipe)
        {
            ItemData product = recipe.GetComponent<ItemData>();
            if (product == null && mn != null && mn.itemMN != null)
            {
                product = mn.itemMN.FindItem(recipe.name);
            }
            return product;
        }

        // A copy of the game's rule for a recipe left on Auto
        // (InventoryManager.GetCraftCategory): a build without the category field
        // has no such method, and it is private where it exists.
        private static Group ByProduct(ItemData product)
        {
            if (product.itemType == ItemData.ItemType.Food || product.toolType == ItemData.ToolType.Cook)
            {
                return Group.Food;
            }
            switch (product.itemType)
            {
                case ItemData.ItemType.Tool:
                case ItemData.ItemType.Tool2:
                case ItemData.ItemType.Shield:
                    return Group.Weapon;
                case ItemData.ItemType.Hat:
                case ItemData.ItemType.Cloth:
                case ItemData.ItemType.ClothU:
                case ItemData.ItemType.Acce:
                case ItemData.ItemType.Shoes:
                case ItemData.ItemType.Support:
                case ItemData.ItemType.Hip:
                    return Group.Costume;
                case ItemData.ItemType.Prop:
                    return Group.Facility;
                default:
                    return Group.Other;
            }
        }

        internal static string Label(Group group)
        {
            switch (group)
            {
                case Group.Facility: return Shared.Loc.Get("craft.group.facility", "Facility");
                case Group.Weapon: return Shared.Loc.Get("craft.group.weapon", "Weapon");
                case Group.Costume: return Shared.Loc.Get("craft.group.costume", "Costume");
                case Group.Decoration: return Shared.Loc.Get("craft.group.decoration", "Decoration");
                case Group.Food: return Shared.Loc.Get("craft.group.food", "Food");
                default: return Shared.Loc.Get("craft.group.other", "Other");
            }
        }

        // A heading's mark: the game's own tab icon, its white only (Theme.LightOf).
        // Other has no tab in the game, so its mark is ours. A build without an
        // icon shows the heading without one.
        internal static Sprite Mark(Group group)
        {
            switch (group)
            {
                case Group.Facility: return UI.Theme.LightOf("ui_craft_facility");
                case Group.Weapon: return UI.Theme.LightOf("ui_equip_sword", fatten: true);
                case Group.Costume: return UI.Theme.LightOf("ui_equip_cloth");
                case Group.Decoration: return UI.Theme.LightOf("ui_craft_decoration");
                case Group.Food: return UI.Theme.LightOf("ui_craft_food");
                default: return UI.Theme.Kit("kit_bp_other", 0);
            }
        }

        // ONCE A SESSION, at the first open: how the window's recipes fall into
        // the groups, and how many named their group themselves (the rest were
        // Auto, sorted by the product rule).
        private static bool _logged;

        internal static void LogOnce(ManagersScript mn, CraftInfo[] recipes)
        {
            if (_logged || recipes == null || mn == null || mn.inventory == null)
            {
                return;
            }
            _logged = true;
            var counts = new int[Count];
            int declared = 0, auto = 0;
            for (int i = 0; i < recipes.Length; i++)
            {
                CraftInfo recipe = recipes[i];
                ItemData product = recipe != null ? Product(mn, recipe) : null;
                if (product == null || !mn.inventory.CraftListCheck(product))
                {
                    continue;
                }
                counts[(int)Of(mn, recipe, out bool named)]++;
                if (named) declared++; else auto++;
            }
            var line = new System.Text.StringBuilder("Craft groups: ");
            for (int g = 0; g < Count; g++)
            {
                line.Append(g == 0 ? "" : ", ").Append((Group)g).Append(' ').Append(counts[g]);
            }
            line.Append($" | {declared} named their group, {auto} Auto"
                + (CategoryField == null ? " (this build has no CraftInfo.category)" : ""));
            Plugin.Log.LogDebug(line.ToString());
        }
    }
}
