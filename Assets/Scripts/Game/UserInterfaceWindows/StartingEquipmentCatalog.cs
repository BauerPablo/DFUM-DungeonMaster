using System;
using System.Collections.Generic;
using DaggerfallConnect;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.Player;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// Curated starting outfitter catalog for the Dark Fantasy Character Creator.
    /// Designed around a tight, grounded TTRPG starting budget (120 GP) so players
    /// can afford e.g. a bow + arrows + basic clothing + travel supplies with a small
    /// remainder of gold, or a melee starter kit.
    /// </summary>
    public static class StartingEquipmentCatalog
    {
        public const int DefaultStartingBudget = 120;

        public enum Category
        {
            Weapons = 0,
            Armor = 1,
            Clothing = 2,
            Supplies = 3,
            Provisions = 4
        }

        public class CatalogItem
        {
            public string id;
            public string displayName;
            public string shortNote;
            public Category category;
            public ItemGroups itemGroup;
            public int templateIndex;
            public int femaleTemplateIndex = -1;
            public int materialValue;
            public int bundleQuantity = 1;
            public int cost;
            public bool autoEquip;
            public bool isClothing;
            public bool isHealingPotion;
            public bool isModCustomItem;
            public DFCareer.ProficiencyFlags weaponProficiency;
            public DFCareer.ArmorFlags armorFlag;
            public DFCareer.ShieldFlags shieldFlag;
            public DFCareer.MaterialFlags materialFlag;
        }

        private static List<CatalogItem> cachedItems;
        private static readonly List<CatalogItem> dynamicModProvisions = new List<CatalogItem>();

        private static readonly string[] SurvivalProvisionKeywords =
        {
            "waterskin",
            "ration",
            "bread",
            "apple",
            "orange",
            "cheese",
            "meat",
            "fish",
            "ale",
            "wine",
            "beer",
            "cider",
            "camping",
            "bedroll",
            "tent",
            "skillet"
        };

        /// <summary>
        /// Dynamically discovers active custom survival food/water/camp items registered by mods
        /// such as Climates & Calories (templateIndex > ItemHelper.LastDFTemplate).
        /// Safe no-op when no survival mod is enabled.
        /// </summary>
        public static void RefreshDynamicModItems()
        {
            dynamicModProvisions.Clear();

            if (DaggerfallUnity.Instance == null || DaggerfallUnity.Instance.ItemHelper == null)
                return;

            ItemHelper itemHelper = DaggerfallUnity.Instance.ItemHelper;
            DaggerfallConnect.FallExe.ItemTemplate[] templates = itemHelper.ItemTemplates;
            if (templates == null)
                return;

            HashSet<int> seenIndices = new HashSet<int>();
            for (int i = 0; i < templates.Length; i++)
            {
                var tmpl = templates[i];
                if (tmpl.index <= ItemHelper.LastDFTemplate || string.IsNullOrWhiteSpace(tmpl.name))
                    continue;
                if (!seenIndices.Add(tmpl.index))
                    continue;

                // Only include items whose custom runtime class is actively registered by an enabled mod
                if (!itemHelper.GetCustomItemClass(tmpl.index, out Type customType) || customType == null)
                    continue;

                string nameLower = tmpl.name.ToLowerInvariant();
                if (nameLower.Contains("rotten") || nameLower.Contains("spoiled") || nameLower.Contains("raw "))
                    continue;

                bool matched = false;
                for (int k = 0; k < SurvivalProvisionKeywords.Length; k++)
                {
                    if (nameLower.Contains(SurvivalProvisionKeywords[k]))
                    {
                        matched = true;
                        break;
                    }
                }
                if (!matched)
                    continue;

                // Keep starter prices modest and balanced against the 120 GP starting budget
                int baseVal = tmpl.basePrice > 0 ? tmpl.basePrice : 5;
                int starterCost;
                if (nameLower.Contains("camping") || nameLower.Contains("tent") || nameLower.Contains("bedroll"))
                    starterCost = UnityEngine.Mathf.Clamp(baseVal / 5, 14, 24);
                else if (nameLower.Contains("waterskin"))
                    starterCost = UnityEngine.Mathf.Clamp(baseVal, 6, 10);
                else if (nameLower.Contains("ration"))
                    starterCost = UnityEngine.Mathf.Clamp(baseVal, 5, 8);
                else
                    starterCost = UnityEngine.Mathf.Clamp(baseVal, 2, 8);

                dynamicModProvisions.Add(new CatalogItem
                {
                    id = $"mod_prov_{tmpl.index}",
                    displayName = tmpl.name,
                    shortNote = "Mod survival provision",
                    category = Category.Provisions,
                    itemGroup = ItemGroups.UselessItems2,
                    templateIndex = tmpl.index,
                    cost = starterCost,
                    autoEquip = false,
                    isModCustomItem = true
                });
            }

            // Sort essentials first (Waterskin, Rations, Bread, Camping, then alphabetical)
            dynamicModProvisions.Sort((a, b) =>
            {
                int pa = GetProvisionSortPriority(a.displayName);
                int pb = GetProvisionSortPriority(b.displayName);
                if (pa != pb) return pa.CompareTo(pb);
                return string.Compare(a.displayName, b.displayName, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static int GetProvisionSortPriority(string name)
        {
            string n = (name ?? string.Empty).ToLowerInvariant();
            if (n.Contains("waterskin")) return 0;
            if (n.Contains("ration")) return 1;
            if (n.Contains("bread")) return 2;
            if (n.Contains("cheese")) return 3;
            if (n.Contains("apple") || n.Contains("orange")) return 4;
            if (n.Contains("meat") || n.Contains("fish")) return 5;
            if (n.Contains("camping") || n.Contains("tent")) return 6;
            return 10;
        }

        public static bool HasModProvisions()
        {
            return dynamicModProvisions.Count > 0;
        }

        public static List<CatalogItem> GetAllItems()
        {
            if (cachedItems != null)
                return cachedItems;

            cachedItems = new List<CatalogItem>
            {
                // --- WEAPONS (Iron / Starter Tier) ---
                new CatalogItem
                {
                    id = "wpn_short_bow",
                    displayName = "Short Bow",
                    shortNote = "Ranged, 2H (Requires Arrows)",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Short_Bow,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 42,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.MissileWeapons,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_long_bow",
                    displayName = "Long Bow",
                    shortNote = "Heavy Ranged, 2H (Requires Arrows)",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Long_Bow,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 58,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.MissileWeapons,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_arrows_20",
                    displayName = "Iron Arrows (x20)",
                    shortNote = "Bundle of 20 arrows",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Arrow,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    bundleQuantity = 20,
                    cost = 12,
                    autoEquip = false,
                    weaponProficiency = DFCareer.ProficiencyFlags.MissileWeapons
                },
                new CatalogItem
                {
                    id = "wpn_dagger",
                    displayName = "Iron Dagger",
                    shortNote = "Light Short Blade, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Dagger,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 14,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.ShortBlades,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_staff",
                    displayName = "Iron Staff",
                    shortNote = "Blunt Quarterstaff, 2H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Staff,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 16,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.BluntWeapons,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_shortsword",
                    displayName = "Iron Shortsword",
                    shortNote = "Quick Short Blade, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Shortsword,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 26,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.ShortBlades,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_mace",
                    displayName = "Iron Mace",
                    shortNote = "Blunt Weapon, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Mace,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 28,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.BluntWeapons,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_saber",
                    displayName = "Iron Saber",
                    shortNote = "Long Blade, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Saber,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 34,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.LongBlades,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_broadsword",
                    displayName = "Iron Broadsword",
                    shortNote = "Balanced Long Blade, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Broadsword,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 38,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.LongBlades,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_battle_axe",
                    displayName = "Iron Battle Axe",
                    shortNote = "Heavy Axe, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Battle_Axe,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 40,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.Axes,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_longsword",
                    displayName = "Iron Longsword",
                    shortNote = "Classic Knightly Blade, 1H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Longsword,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 46,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.LongBlades,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },
                new CatalogItem
                {
                    id = "wpn_warhammer",
                    displayName = "Iron Warhammer",
                    shortNote = "Two-Handed Blunt, 2H",
                    category = Category.Weapons,
                    itemGroup = ItemGroups.Weapons,
                    templateIndex = (int)Weapons.Warhammer,
                    materialValue = (int)WeaponMaterialTypes.Iron,
                    cost = 44,
                    autoEquip = true,
                    weaponProficiency = DFCareer.ProficiencyFlags.BluntWeapons,
                    materialFlag = DFCareer.MaterialFlags.Iron
                },

                // --- ARMOR (Leather & Starter Shields) ---
                new CatalogItem
                {
                    id = "arm_leather_cuirass",
                    displayName = "Leather Cuirass",
                    shortNote = "Light Chest Armor",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Cuirass,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 30,
                    autoEquip = true,
                    armorFlag = DFCareer.ArmorFlags.Leather
                },
                new CatalogItem
                {
                    id = "arm_leather_greaves",
                    displayName = "Leather Greaves",
                    shortNote = "Light Leg Armor",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Greaves,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 18,
                    autoEquip = true,
                    armorFlag = DFCareer.ArmorFlags.Leather
                },
                new CatalogItem
                {
                    id = "arm_leather_boots",
                    displayName = "Leather Boots",
                    shortNote = "Light Foot Armor",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Boots,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 14,
                    autoEquip = true,
                    armorFlag = DFCareer.ArmorFlags.Leather
                },
                new CatalogItem
                {
                    id = "arm_leather_gauntlets",
                    displayName = "Leather Gauntlets",
                    shortNote = "Light Hand Protection",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Gauntlets,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 12,
                    autoEquip = true,
                    armorFlag = DFCareer.ArmorFlags.Leather
                },
                new CatalogItem
                {
                    id = "arm_leather_helm",
                    displayName = "Leather Helm",
                    shortNote = "Light Head Protection",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Helm,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 14,
                    autoEquip = true,
                    armorFlag = DFCareer.ArmorFlags.Leather
                },
                new CatalogItem
                {
                    id = "arm_buckler",
                    displayName = "Buckler Shield",
                    shortNote = "Light Left-Hand Shield",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Buckler,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 18,
                    autoEquip = true,
                    shieldFlag = DFCareer.ShieldFlags.Buckler
                },
                new CatalogItem
                {
                    id = "arm_round_shield",
                    displayName = "Round Shield",
                    shortNote = "Sturdy Left-Hand Shield",
                    category = Category.Armor,
                    itemGroup = ItemGroups.Armor,
                    templateIndex = (int)Armor.Round_Shield,
                    materialValue = (int)ArmorMaterialTypes.Leather,
                    cost = 26,
                    autoEquip = true,
                    shieldFlag = DFCareer.ShieldFlags.RoundShield
                },

                // --- CLOTHING (Basic Travel Attire) ---
                new CatalogItem
                {
                    id = "clo_shirt",
                    displayName = "Traveler's Shirt",
                    shortNote = "Simple linen shirt",
                    category = Category.Clothing,
                    itemGroup = ItemGroups.MensClothing,
                    templateIndex = (int)MensClothing.Short_shirt,
                    femaleTemplateIndex = (int)WomensClothing.Short_shirt_closed,
                    cost = 6,
                    autoEquip = true,
                    isClothing = true
                },
                new CatalogItem
                {
                    id = "clo_pants",
                    displayName = "Casual Pants",
                    shortNote = "Sturdy wool trousers",
                    category = Category.Clothing,
                    itemGroup = ItemGroups.MensClothing,
                    templateIndex = (int)MensClothing.Casual_pants,
                    femaleTemplateIndex = (int)WomensClothing.Casual_pants,
                    cost = 6,
                    autoEquip = true,
                    isClothing = true
                },
                new CatalogItem
                {
                    id = "clo_boots",
                    displayName = "Traveling Boots",
                    shortNote = "Worn road boots",
                    category = Category.Clothing,
                    itemGroup = ItemGroups.MensClothing,
                    templateIndex = (int)MensClothing.Boots,
                    femaleTemplateIndex = (int)WomensClothing.Boots,
                    cost = 8,
                    autoEquip = true,
                    isClothing = true
                },
                new CatalogItem
                {
                    id = "clo_cloak",
                    displayName = "Woolen Cloak",
                    shortNote = "Warm road cloak",
                    category = Category.Clothing,
                    itemGroup = ItemGroups.MensClothing,
                    templateIndex = (int)MensClothing.Casual_cloak,
                    femaleTemplateIndex = (int)WomensClothing.Casual_cloak,
                    cost = 10,
                    autoEquip = true,
                    isClothing = true
                },
                new CatalogItem
                {
                    id = "clo_robes",
                    displayName = "Plain Robes",
                    shortNote = "Simple hooded scholar robes",
                    category = Category.Clothing,
                    itemGroup = ItemGroups.MensClothing,
                    templateIndex = (int)MensClothing.Plain_robes,
                    femaleTemplateIndex = (int)WomensClothing.Plain_robes,
                    cost = 12,
                    autoEquip = true,
                    isClothing = true
                },

                // --- SUPPLIES & TRAVEL GEAR ---
                new CatalogItem
                {
                    id = "sup_torch",
                    displayName = "Torch",
                    shortNote = "Light source for dark roads & ruins",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems2,
                    templateIndex = (int)UselessItems2.Torch,
                    cost = 3,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_lantern",
                    displayName = "Lantern",
                    shortNote = "Reliable hooded oil lantern",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems2,
                    templateIndex = (int)UselessItems2.Lantern,
                    cost = 12,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_oil",
                    displayName = "Lamp Oil",
                    shortNote = "Fuel flask for lanterns",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems2,
                    templateIndex = (int)UselessItems2.Oil,
                    cost = 4,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_bandage",
                    displayName = "Bandage",
                    shortNote = "Field dressing supplies",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems2,
                    templateIndex = (int)UselessItems2.Bandage,
                    cost = 5,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_candle",
                    displayName = "Tallow Candle",
                    shortNote = "Compact light for camp",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems2,
                    templateIndex = (int)UselessItems2.Candle,
                    cost = 2,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_quiver",
                    displayName = "Leather Quiver",
                    shortNote = "Arrow carrier",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems1,
                    templateIndex = (int)UselessItems1.Quiver,
                    cost = 8,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_backpack",
                    displayName = "Canvas Backpack",
                    shortNote = "Camp travel pack",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems1,
                    templateIndex = (int)UselessItems1.Backpack,
                    cost = 14,
                    autoEquip = false
                },
                new CatalogItem
                {
                    id = "sup_heal_potion",
                    displayName = "Healing Potion",
                    shortNote = "Restores health in emergencies",
                    category = Category.Supplies,
                    itemGroup = ItemGroups.UselessItems1,
                    templateIndex = 1,
                    cost = 24,
                    autoEquip = false,
                    isHealingPotion = true
                }
            };

            return cachedItems;
        }

        public static List<CatalogItem> GetByCategory(Category category)
        {
            if (category == Category.Provisions)
                return new List<CatalogItem>(dynamicModProvisions);

            List<CatalogItem> result = new List<CatalogItem>();
            foreach (CatalogItem item in GetAllItems())
            {
                if (item.category == category)
                    result.Add(item);
            }
            return result;
        }

        public static CatalogItem FindById(string id)
        {
            foreach (CatalogItem item in GetAllItems())
            {
                if (string.Equals(item.id, id, StringComparison.Ordinal))
                    return item;
            }
            foreach (CatalogItem item in dynamicModProvisions)
            {
                if (string.Equals(item.id, id, StringComparison.Ordinal))
                    return item;
            }
            return null;
        }

        public static bool IsProhibitedByClass(DFCareer career, CatalogItem item)
        {
            if (career == null || item == null)
                return false;

            if (item.weaponProficiency != 0 && career.IsProficiencyForbidden(item.weaponProficiency))
                return true;

            if (item.materialFlag != 0 && career.IsMaterialForbidden(item.materialFlag))
                return true;

            if (item.armorFlag != 0 && career.IsArmorForbidden(item.armorFlag))
                return true;

            if (item.shieldFlag != 0 && career.IsShieldForbidden(item.shieldFlag))
                return true;

            return false;
        }

        public static StartingGearEntry ToEntry(CatalogItem item, int purchaseCount)
        {
            return new StartingGearEntry
            {
                id = item.id,
                displayName = item.displayName,
                itemGroup = item.itemGroup,
                templateIndex = item.templateIndex,
                femaleTemplateIndex = item.femaleTemplateIndex,
                materialValue = item.materialValue,
                quantity = item.bundleQuantity * purchaseCount,
                unitCost = item.cost,
                autoEquip = item.autoEquip,
                isClothing = item.isClothing,
                isHealingPotion = item.isHealingPotion
            };
        }

        /// <summary>
        /// Builds a sensible, class-legal starter kit well inside the 120 GP budget.
        /// </summary>
        public static Dictionary<string, int> BuildRecommendedStarterKit(DFCareer career, int budget = DefaultStartingBudget)
        {
            Dictionary<string, int> cart = new Dictionary<string, int>();
            int remaining = budget;

            void TryAdd(string id, int count = 1)
            {
                CatalogItem item = FindById(id);
                if (item == null || IsProhibitedByClass(career, item))
                    return;
                int totalCost = item.cost * count;
                if (totalCost > remaining)
                    return;
                if (cart.ContainsKey(id))
                    cart[id] += count;
                else
                    cart[id] = count;
                remaining -= totalCost;
            }

            // Pick primary weapon aligned with class skills & prohibitions
            bool prefersBow = career != null && (
                career.PrimarySkill1 == DFCareer.Skills.Archery ||
                career.PrimarySkill2 == DFCareer.Skills.Archery ||
                career.PrimarySkill3 == DFCareer.Skills.Archery ||
                career.MajorSkill1 == DFCareer.Skills.Archery);

            bool prefersMagic = career != null && career.SpellPointMultiplierValue >= 1.5f;

            if (prefersBow && !IsProhibitedByClass(career, FindById("wpn_short_bow")))
            {
                TryAdd("wpn_short_bow", 1);
                TryAdd("wpn_arrows_20", 1);
            }
            else if (prefersMagic)
            {
                TryAdd("wpn_staff", 1);
                if (cart.Count == 0)
                    TryAdd("wpn_dagger", 1);
            }
            else
            {
                if (!IsProhibitedByClass(career, FindById("wpn_broadsword")))
                    TryAdd("wpn_broadsword", 1);
                else if (!IsProhibitedByClass(career, FindById("wpn_shortsword")))
                    TryAdd("wpn_shortsword", 1);
                else if (!IsProhibitedByClass(career, FindById("wpn_mace")))
                    TryAdd("wpn_mace", 1);
                else if (!IsProhibitedByClass(career, FindById("wpn_dagger")))
                    TryAdd("wpn_dagger", 1);
                else
                    TryAdd("wpn_staff", 1);
            }

            // Basic traveling clothing
            if (prefersMagic)
            {
                TryAdd("clo_robes", 1);
                TryAdd("clo_boots", 1);
                TryAdd("clo_cloak", 1);
            }
            else
            {
                TryAdd("clo_shirt", 1);
                TryAdd("clo_pants", 1);
                TryAdd("clo_boots", 1);
                TryAdd("clo_cloak", 1);
            }

            // Light leather cuirass if allowed and affordable
            if (!prefersMagic && !IsProhibitedByClass(career, FindById("arm_leather_cuirass")))
                TryAdd("arm_leather_cuirass", 1);

            // If a survival mod (e.g., Climates & Calories) is active, pack a waterskin + rations/bread
            if (dynamicModProvisions.Count > 0)
            {
                CatalogItem water = dynamicModProvisions.Find(p => p.displayName.ToLowerInvariant().Contains("waterskin"));
                if (water != null)
                    TryAdd(water.id, 1);

                CatalogItem rations = dynamicModProvisions.Find(p => p.displayName.ToLowerInvariant().Contains("ration"))
                    ?? dynamicModProvisions.Find(p => p.displayName.ToLowerInvariant().Contains("bread"));
                if (rations != null)
                    TryAdd(rations.id, 2);
            }

            // Essential camp supplies
            TryAdd("sup_torch", 2);
            TryAdd("sup_bandage", 1);

            return cart;
        }
    }
}
