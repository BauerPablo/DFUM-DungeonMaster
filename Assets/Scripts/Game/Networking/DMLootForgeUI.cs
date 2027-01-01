// Project:         Daggerfall Unity
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Web Site:        http://www.dfworkshop.net
// Description:     Complete Tree-based DM Loot & Forge UI dynamically mapping ALL vanilla
//                  Daggerfall items (weapons, armor, artifacts, magic items, potions, books,
//                  clothing, jewellery, gems, alchemy ingredients, misc) AND ALL custom mod items,
//                  with category foldouts, search filter, material dropdown, multi-item drop basket,
//                  direct inventory delivery, and 1-click random surprise loot generator.

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Mirror;
using DaggerfallConnect;
using DaggerfallConnect.FallExe;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Utility.AssetInjection;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Renders the complete DM Loot &amp; Forge panel inside the TTRPG Master Suite.
    /// Dynamically maps every vanilla ItemGroup, Artifact, Potion Recipe, Book, and Custom Mod Item
    /// into a searchable collapsible category tree with material selection, direct delivery, and drop basket.
    /// </summary>
    public static class DMLootForgeUI
    {
        private enum CatalogItemKind
        {
            Weapon,
            CustomWeapon,
            Armor,
            CustomArmor,
            Artifact,
            RandomMagicItem,
            FilledSoulTrap,
            Gold,
            RandomPotion,
            SpecificPotion,
            RandomRecipe,
            RandomBook,
            SpecificBook,
            ClothingMale,
            ClothingFemale,
            GenericTemplate
        }

        private sealed class CatalogEntry
        {
            public string category;
            public string displayName;
            public string searchKey;
            public CatalogItemKind kind;
            public ItemGroups itemGroup;
            public int templateOrKey;
            public Weapons weapon;
            public Armor armor;
        }

        private sealed class StagedDropEntry
        {
            public string label;
            public CatalogEntry entry;
            public WeaponMaterialTypes weaponMat;
            public ArmorMaterialTypes armorMat;
            public int quantity;
        }

        private static readonly string[] CategoryOrder = new string[]
        {
            "Armas (Vanilla y Mods)",
            "Armaduras y Escudos",
            "Artefactos y Magia",
            "Pociones, Recetas y Drogas",
            "Oro, Gemas y Joyería",
            "Ropa (Hombre y Mujer)",
            "Alquimia e Ingredientes",
            "Libros y Grimorios",
            "Religiosos, Transporte y Varios",
            "Objetos de Mods (Custom)"
        };

        private static readonly Dictionary<string, bool> ExpandedCategories = new Dictionary<string, bool>();

        private static readonly WeaponMaterialTypes[] WeaponMaterials = new WeaponMaterialTypes[]
        {
            WeaponMaterialTypes.Iron,
            WeaponMaterialTypes.Steel,
            WeaponMaterialTypes.Silver,
            WeaponMaterialTypes.Elven,
            WeaponMaterialTypes.Dwarven,
            WeaponMaterialTypes.Mithril,
            WeaponMaterialTypes.Adamantium,
            WeaponMaterialTypes.Ebony,
            WeaponMaterialTypes.Orcish,
            WeaponMaterialTypes.Daedric
        };

        private static readonly ArmorMaterialTypes[] ArmorMaterials = new ArmorMaterialTypes[]
        {
            ArmorMaterialTypes.Leather,
            ArmorMaterialTypes.Chain,
            ArmorMaterialTypes.Iron,
            ArmorMaterialTypes.Steel,
            ArmorMaterialTypes.Silver,
            ArmorMaterialTypes.Elven,
            ArmorMaterialTypes.Dwarven,
            ArmorMaterialTypes.Mithril,
            ArmorMaterialTypes.Adamantium,
            ArmorMaterialTypes.Ebony,
            ArmorMaterialTypes.Orcish,
            ArmorMaterialTypes.Daedric
        };

        private static readonly string[] ContainerStyles = new string[]
        {
            "Cofre",
            "Cadáver",
            "Bolsa / Suelo",
            "Tesoro Mágico"
        };

        private static readonly List<CatalogEntry> Catalog = new List<CatalogEntry>();
        private static readonly List<StagedDropEntry> DropBasket = new List<StagedDropEntry>();
        private static bool catalogBuilt = false;
        private static int lastKnownTemplateCount = -1;

        private static string searchFilter = "";
        private static CatalogEntry selectedEntry = null;
        private static int selectedWeaponMatIdx = 1; // Steel
        private static int selectedArmorMatIdx = 3;  // Steel
        private static bool materialDropdownOpen = false;
        private static int selectedQuantity = 1;
        private static int selectedContainerStyleIdx = 0;
        private static string customContainerTitle = "Cofre del DM";
        private static int directTargetConnId = 0;
        private static Vector2 treeScrollPos = Vector2.zero;
        private static Vector2 basketScrollPos = Vector2.zero;

        private static void EnsureCatalogBuilt(bool forceRebuild = false)
        {
            ItemHelper itemHelper = DaggerfallUnity.Instance != null ? DaggerfallUnity.Instance.ItemHelper : null;
            int currentTemplateCount = (itemHelper != null && itemHelper.ItemTemplates != null) ? itemHelper.ItemTemplates.Length : 0;

            if (!forceRebuild && catalogBuilt && currentTemplateCount == lastKnownTemplateCount && Catalog.Count > 0)
                return;

            Catalog.Clear();
            ExpandedCategories.Clear();
            for (int i = 0; i < CategoryOrder.Length; i++)
                ExpandedCategories[CategoryOrder[i]] = (i == 0);

            lastKnownTemplateCount = currentTemplateCount;
            catalogBuilt = true;

            HashSet<int> mappedCustomIndices = new HashSet<int>();

            // 1. WEAPONS (Vanilla + Custom Mod Weapons)
            foreach (Weapons w in Enum.GetValues(typeof(Weapons)))
            {
                string niceName = CleanTemplateName(GetTemplateDisplayName(itemHelper, (int)w, w.ToString()));
                if (w == Weapons.Arrow) niceName += " (x20)";
                AddEntry("Armas (Vanilla y Mods)", niceName, CatalogItemKind.Weapon, ItemGroups.Weapons, (int)w, weapon: w);
            }
            if (itemHelper != null)
            {
                int[] customWeapons = itemHelper.GetCustomItemsForGroup(ItemGroups.Weapons);
                for (int i = 0; i < customWeapons.Length; i++)
                {
                    int idx = customWeapons[i];
                    if (mappedCustomIndices.Add(idx))
                    {
                        string name = CleanTemplateName(GetTemplateDisplayName(itemHelper, idx, $"Custom Weapon #{idx}")) + " [MOD]";
                        AddEntry("Armas (Vanilla y Mods)", name, CatalogItemKind.CustomWeapon, ItemGroups.Weapons, idx);
                    }
                }
            }

            // 2. ARMOR & SHIELDS (Vanilla + Custom Mod Armor)
            foreach (Armor a in Enum.GetValues(typeof(Armor)))
            {
                string niceName = CleanTemplateName(GetTemplateDisplayName(itemHelper, (int)a, a.ToString()));
                AddEntry("Armaduras y Escudos", niceName, CatalogItemKind.Armor, ItemGroups.Armor, (int)a, armor: a);
            }
            if (itemHelper != null)
            {
                int[] customArmors = itemHelper.GetCustomItemsForGroup(ItemGroups.Armor);
                for (int i = 0; i < customArmors.Length; i++)
                {
                    int idx = customArmors[i];
                    if (mappedCustomIndices.Add(idx))
                    {
                        string name = CleanTemplateName(GetTemplateDisplayName(itemHelper, idx, $"Custom Armor #{idx}")) + " [MOD]";
                        AddEntry("Armaduras y Escudos", name, CatalogItemKind.CustomArmor, ItemGroups.Armor, idx);
                    }
                }
            }

            // 3. ARTIFACTS & MAGIC ITEMS
            AddEntry("Artefactos y Magia", "Objeto Mágico Aleatorio (Nivel Actual)", CatalogItemKind.RandomMagicItem, ItemGroups.MagicItems, 0);
            AddEntry("Artefactos y Magia", "Gema de Alma Cargada (Soul Trap)", CatalogItemKind.FilledSoulTrap, ItemGroups.MiscItems, (int)MiscItems.Soul_trap);
            if (itemHelper != null && itemHelper.ArtifactItemTemplates != null)
            {
                MagicItemTemplate[] artifacts = itemHelper.ArtifactItemTemplates;
                for (int i = 0; i < artifacts.Length; i++)
                {
                    string artName = !string.IsNullOrEmpty(artifacts[i].name) ? artifacts[i].name : $"Artifact #{i}";
                    AddEntry("Artefactos y Magia", $"★ {artName}", CatalogItemKind.Artifact, ItemGroups.Artifacts, i);
                }
            }

            // 4. POTIONS, RECIPES & DRUGS
            AddEntry("Pociones, Recetas y Drogas", "Poción Aleatoria", CatalogItemKind.RandomPotion, ItemGroups.UselessItems1, 1);
            AddEntry("Pociones, Recetas y Drogas", "Receta de Poción Aleatoria", CatalogItemKind.RandomRecipe, ItemGroups.MiscItems, 4);
            if (GameManager.Instance != null && GameManager.Instance.EntityEffectBroker != null)
            {
                try
                {
                    List<int> recipeKeys = GameManager.Instance.EntityEffectBroker.GetPotionRecipeKeys();
                    if (recipeKeys != null)
                    {
                        List<KeyValuePair<string, int>> namedPotions = new List<KeyValuePair<string, int>>();
                        for (int i = 0; i < recipeKeys.Count; i++)
                        {
                            int rk = recipeKeys[i];
                            PotionRecipe pr = GameManager.Instance.EntityEffectBroker.GetPotionRecipe(rk);
                            string pName = (pr != null && !string.IsNullOrEmpty(pr.DisplayName)) ? $"Poción: {pr.DisplayName}" : $"Poción #{rk}";
                            namedPotions.Add(new KeyValuePair<string, int>(pName, rk));
                        }
                        namedPotions.Sort((x, y) => string.Compare(x.Key, y.Key, StringComparison.OrdinalIgnoreCase));
                        for (int i = 0; i < namedPotions.Count; i++)
                            AddEntry("Pociones, Recetas y Drogas", namedPotions[i].Key, CatalogItemKind.SpecificPotion, ItemGroups.UselessItems1, namedPotions[i].Value);
                    }
                }
                catch { }
            }
            AddEnumGroup(itemHelper, "Pociones, Recetas y Drogas", ItemGroups.Drugs, typeof(Drugs));

            // 5. GOLD, GEMS & JEWELLERY
            AddEntry("Oro, Gemas y Joyería", "Monedas de Oro (x100)", CatalogItemKind.Gold, ItemGroups.Currency, 100);
            AddEntry("Oro, Gemas y Joyería", "Bolsa de Oro (x500)", CatalogItemKind.Gold, ItemGroups.Currency, 500);
            AddEntry("Oro, Gemas y Joyería", "Cofre de Oro (x2,000)", CatalogItemKind.Gold, ItemGroups.Currency, 2000);
            AddEntry("Oro, Gemas y Joyería", "Tesoro de Oro (x10,000)", CatalogItemKind.Gold, ItemGroups.Currency, 10000);
            AddEntry("Oro, Gemas y Joyería", "Carta de Crédito (Letter of Credit)", CatalogItemKind.GenericTemplate, ItemGroups.MiscItems, (int)MiscItems.Letter_of_credit);
            AddEnumGroup(itemHelper, "Oro, Gemas y Joyería", ItemGroups.Gems, typeof(Gems));
            AddEnumGroup(itemHelper, "Oro, Gemas y Joyería", ItemGroups.Jewellery, typeof(Jewellery));
            AddCustomGroupEntries(itemHelper, "Oro, Gemas y Joyería", ItemGroups.Jewellery, mappedCustomIndices);
            AddCustomGroupEntries(itemHelper, "Oro, Gemas y Joyería", ItemGroups.Gems, mappedCustomIndices);

            // 6. CLOTHING (Men's & Women's + Custom Mod Clothing)
            foreach (MensClothing mc in Enum.GetValues(typeof(MensClothing)))
            {
                string name = CleanTemplateName(GetTemplateDisplayName(itemHelper, (int)mc, mc.ToString())) + " (H)";
                AddEntry("Ropa (Hombre y Mujer)", name, CatalogItemKind.ClothingMale, ItemGroups.MensClothing, (int)mc);
            }
            foreach (WomensClothing wc in Enum.GetValues(typeof(WomensClothing)))
            {
                string name = CleanTemplateName(GetTemplateDisplayName(itemHelper, (int)wc, wc.ToString())) + " (M)";
                AddEntry("Ropa (Hombre y Mujer)", name, CatalogItemKind.ClothingFemale, ItemGroups.WomensClothing, (int)wc);
            }
            AddCustomGroupEntries(itemHelper, "Ropa (Hombre y Mujer)", ItemGroups.MensClothing, mappedCustomIndices);
            AddCustomGroupEntries(itemHelper, "Ropa (Hombre y Mujer)", ItemGroups.WomensClothing, mappedCustomIndices);

            // 7. ALCHEMY & INGREDIENTS (All 8 Ingredient Groups)
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.PlantIngredients1, typeof(PlantIngredients1));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.PlantIngredients2, typeof(PlantIngredients2));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.CreatureIngredients1, typeof(CreatureIngredients1));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.CreatureIngredients2, typeof(CreatureIngredients2));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.CreatureIngredients3, typeof(CreatureIngredients3));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.MetalIngredients, typeof(MetalIngredients));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.MiscellaneousIngredients1, typeof(MiscellaneousIngredients1));
            AddEnumGroup(itemHelper, "Alquimia e Ingredientes", ItemGroups.MiscellaneousIngredients2, typeof(MiscellaneousIngredients2));

            // 8. BOOKS & TOMES (All Classic + Mod Books)
            AddEntry("Libros y Grimorios", "Libro Aleatorio", CatalogItemKind.RandomBook, ItemGroups.Books, 0);
            PopulateAllBooks(itemHelper);

            // 9. RELIGIOUS, PAINTINGS, MAPS, TRANSPORTATION, DEEDS & MISC/USELESS
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.ReligiousItems, typeof(ReligiousItems));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.Transportation, typeof(Transportation));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.Deeds, typeof(Deeds));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.Paintings, typeof(Paintings));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.Maps, typeof(Maps));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.MiscItems, typeof(MiscItems));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.UselessItems1, typeof(UselessItems1));
            AddEnumGroup(itemHelper, "Religiosos, Transporte y Varios", ItemGroups.UselessItems2, typeof(UselessItems2));

            // 10. ALL REMAINING CUSTOM MOD ITEMS (index > LastDFTemplate = 287)
            if (itemHelper != null && itemHelper.ItemTemplates != null)
            {
                // First add custom items explicitly registered under non-weapon/armor/clothing/jewellery groups
                ItemGroups[] customScanGroups = new ItemGroups[]
                {
                    ItemGroups.UselessItems2, ItemGroups.UselessItems1, ItemGroups.MiscItems,
                    ItemGroups.ReligiousItems, ItemGroups.Drugs, ItemGroups.Books,
                    ItemGroups.Transportation, ItemGroups.Deeds, ItemGroups.PlantIngredients1,
                    ItemGroups.CreatureIngredients1, ItemGroups.MetalIngredients, ItemGroups.MiscellaneousIngredients1
                };
                for (int g = 0; g < customScanGroups.Length; g++)
                    AddCustomGroupEntries(itemHelper, "Objetos de Mods (Custom)", customScanGroups[g], mappedCustomIndices);

                // Sweep any remaining custom template registered directly in ItemTemplates (e.g. Climates & Calories, Druid Tome, etc.)
                ItemTemplate[] allTemplates = itemHelper.ItemTemplates;
                List<CatalogEntry> modExtras = new List<CatalogEntry>();
                for (int i = 0; i < allTemplates.Length; i++)
                {
                    ItemTemplate tpl = allTemplates[i];
                    if (tpl.index <= ItemHelper.LastDFTemplate)
                        continue;
                    if (!mappedCustomIndices.Add(tpl.index))
                        continue;

                    string rawName = !string.IsNullOrEmpty(tpl.name) ? CleanTemplateName(tpl.name) : $"Mod Item #{tpl.index}";
                    ItemGroups inferredGroup = InferGroupForCustomTemplate(tpl);
                    modExtras.Add(new CatalogEntry
                    {
                        category = "Objetos de Mods (Custom)",
                        displayName = $"{rawName} [MOD #{tpl.index}]",
                        searchKey = $"{rawName} mod {tpl.index}".ToLowerInvariant(),
                        kind = CatalogItemKind.GenericTemplate,
                        itemGroup = inferredGroup,
                        templateOrKey = tpl.index
                    });
                }
                modExtras.Sort((x, y) => string.Compare(x.displayName, y.displayName, StringComparison.OrdinalIgnoreCase));
                Catalog.AddRange(modExtras);
            }

            if (selectedEntry == null && Catalog.Count > 0)
                selectedEntry = Catalog[0];
        }

        private static void PopulateAllBooks(ItemHelper itemHelper)
        {
            if (itemHelper == null) return;

            Dictionary<int, string> books = new Dictionary<int, string>();
            try
            {
                // Access ItemHelper's bookIDNameMapping via reflection to list every classic + imported book
                FieldInfo mapField = typeof(ItemHelper).GetField("bookIDNameMapping", BindingFlags.NonPublic | BindingFlags.Instance);
                if (mapField != null && mapField.GetValue(itemHelper) is Dictionary<int, string> idMap)
                {
                    foreach (var kv in idMap)
                    {
                        string title = itemHelper.GetBookTitle(kv.Key, kv.Value);
                        if (!string.IsNullOrEmpty(title))
                            books[kv.Key] = title;
                    }
                }
            }
            catch { }

            try
            {
                if (BookReplacement.BookMappingEntries != null)
                {
                    foreach (var kv in BookReplacement.BookMappingEntries)
                    {
                        if (!books.ContainsKey(kv.Key))
                        {
                            string title = !string.IsNullOrEmpty(kv.Value.Title) ? kv.Value.Title : kv.Value.Name;
                            if (!string.IsNullOrEmpty(title))
                                books[kv.Key] = title + " [MOD]";
                        }
                    }
                }
            }
            catch { }

            List<KeyValuePair<int, string>> sorted = new List<KeyValuePair<int, string>>(books);
            sorted.Sort((a, b) => string.Compare(a.Value, b.Value, StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < sorted.Count; i++)
                AddEntry("Libros y Grimorios", sorted[i].Value, CatalogItemKind.SpecificBook, ItemGroups.Books, sorted[i].Key);
        }

        private static void AddEnumGroup(ItemHelper itemHelper, string category, ItemGroups group, Type enumType)
        {
            List<KeyValuePair<string, int>> items = new List<KeyValuePair<string, int>>();
            foreach (object val in Enum.GetValues(enumType))
            {
                int idx = Convert.ToInt32(val);
                string fallback = val.ToString().Replace('_', ' ');
                string name = CleanTemplateName(GetTemplateDisplayName(itemHelper, idx, fallback));
                items.Add(new KeyValuePair<string, int>(name, idx));
            }
            items.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < items.Count; i++)
                AddEntry(category, items[i].Key, CatalogItemKind.GenericTemplate, group, items[i].Value);
        }

        private static void AddCustomGroupEntries(ItemHelper itemHelper, string category, ItemGroups group, HashSet<int> mappedCustomIndices)
        {
            if (itemHelper == null) return;
            int[] customIds = itemHelper.GetCustomItemsForGroup(group);
            if (customIds == null || customIds.Length == 0) return;

            List<KeyValuePair<string, int>> list = new List<KeyValuePair<string, int>>();
            for (int i = 0; i < customIds.Length; i++)
            {
                int idx = customIds[i];
                if (!mappedCustomIndices.Add(idx))
                    continue;
                string name = CleanTemplateName(GetTemplateDisplayName(itemHelper, idx, $"Mod Item #{idx}")) + " [MOD]";
                list.Add(new KeyValuePair<string, int>(name, idx));
            }
            list.Sort((a, b) => string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < list.Count; i++)
                AddEntry(category, list[i].Key, CatalogItemKind.GenericTemplate, group, list[i].Value);
        }

        private static ItemGroups InferGroupForCustomTemplate(ItemTemplate tpl)
        {
            if (tpl.isIngredient) return ItemGroups.MiscellaneousIngredients1;
            if (tpl.isLiquid) return ItemGroups.UselessItems2;
            return ItemGroups.UselessItems2;
        }

        private static string GetTemplateDisplayName(ItemHelper itemHelper, int templateIndex, string fallback)
        {
            if (itemHelper != null)
            {
                try
                {
                    ItemTemplate tpl = itemHelper.GetItemTemplate(templateIndex);
                    if (!string.IsNullOrEmpty(tpl.name) && tpl.name != "Unknown Item")
                        return tpl.name;
                }
                catch { }
            }
            return fallback.Replace('_', ' ');
        }

        private static string CleanTemplateName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Item";
            return raw.Replace("%it", "").Replace("  ", " ").Trim();
        }

        private static void AddEntry(string cat, string name, CatalogItemKind kind, ItemGroups group, int templateOrKey, Weapons weapon = 0, Armor armor = 0)
        {
            Catalog.Add(new CatalogEntry
            {
                category = cat,
                displayName = name,
                searchKey = $"{name} {cat}".ToLowerInvariant(),
                kind = kind,
                itemGroup = group,
                templateOrKey = templateOrKey,
                weapon = weapon,
                armor = armor
            });
        }

        public static void DrawLootForgeContent(DFUNetworkManager mgr)
        {
            GUILayout.Space(4);
            if (!NetworkSession.ShouldHandleSpawns)
            {
                GUILayout.Label("El generador de botín y forja solo está disponible para el Host/DM.", GUI.skin.box);
                return;
            }

            EnsureCatalogBuilt();

            // === 1. INSTANT RANDOM SURPRISE LOOT ===
            GUILayout.Label("✦ 1. BOTÍN SORPRESA RÁPIDO (1 CLICK) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("🎲 Sorpresa Bajo", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
                SpawnRandomSurpriseLoot(mgr, 0);
            if (GUILayout.Button("🎲 Sorpresa Medio", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
                SpawnRandomSurpriseLoot(mgr, 1);
            if (GUILayout.Button("🎲 Sorpresa Alto", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
                SpawnRandomSurpriseLoot(mgr, 2);
            if (GUILayout.Button("👑 Legendario", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(28)))
                SpawnRandomSurpriseLoot(mgr, 3);
            GUILayout.EndHorizontal();

            // === 2. FULL TREE-BASED ITEM EXPLORER (ALL VANILLA + ALL MOD ITEMS) ===
            GUILayout.Space(8);
            GUILayout.Label($"✦ 2. CATÁLOGO COMPLETO ({Catalog.Count} OBJETOS: VANILLA + MODS) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Buscar:", GUILayout.Width(50));
            searchFilter = GUILayout.TextField(searchFilter ?? "", GUILayout.ExpandWidth(true));
            if (GUILayout.Button("X", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(24)))
                searchFilter = "";
            if (GUILayout.Button("↻", GUI.skin.button, GUILayout.Width(26)))
                EnsureCatalogBuilt(forceRebuild: true);
            GUILayout.EndHorizontal();

            string filterLower = (searchFilter ?? "").Trim().ToLowerInvariant();
            bool filtering = !string.IsNullOrEmpty(filterLower);

            // Collapsible Category Tree
            GUILayout.BeginVertical(GUI.skin.box);
            treeScrollPos = GUILayout.BeginScrollView(treeScrollPos, GUILayout.Height(195));
            for (int c = 0; c < CategoryOrder.Length; c++)
            {
                string cat = CategoryOrder[c];
                List<CatalogEntry> matches = new List<CatalogEntry>();
                for (int i = 0; i < Catalog.Count; i++)
                {
                    if (Catalog[i].category != cat) continue;
                    if (!filtering || Catalog[i].searchKey.Contains(filterLower))
                        matches.Add(Catalog[i]);
                }

                if (matches.Count == 0)
                    continue;

                bool isExpanded = filtering || (ExpandedCategories.TryGetValue(cat, out bool exp) && exp);
                string arrow = isExpanded ? "▼" : "▶";
                if (GUILayout.Button($"{arrow}  {cat} ({matches.Count})", isExpanded ? DarkFantasyPixelArtTheme.GoldButtonStyle : GUI.skin.button, GUILayout.Height(22)))
                {
                    if (!filtering)
                        ExpandedCategories[cat] = !isExpanded;
                }

                if (isExpanded)
                {
                    int col = 0;
                    GUILayout.BeginHorizontal();
                    for (int m = 0; m < matches.Count; m++)
                    {
                        CatalogEntry entry = matches[m];
                        bool isSel = ReferenceEquals(entry, selectedEntry);
                        if (GUILayout.Button(entry.displayName, isSel ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(22)))
                        {
                            selectedEntry = entry;
                            materialDropdownOpen = false;
                        }
                        col++;
                        if (col % 2 == 0 && m < matches.Count - 1)
                        {
                            GUILayout.EndHorizontal();
                            GUILayout.BeginHorizontal();
                        }
                    }
                    GUILayout.EndHorizontal();
                    GUILayout.Space(2);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            // Selected Item Configuration (Material Dropdown + Quantity + Basket / Direct Delivery)
            if (selectedEntry != null)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label($"Objeto Seleccionado: <color=#FFDF78><b>{selectedEntry.displayName}</b></color>");

                bool isWeaponKind = selectedEntry.kind == CatalogItemKind.Weapon || selectedEntry.kind == CatalogItemKind.CustomWeapon;
                bool isArmorKind = selectedEntry.kind == CatalogItemKind.Armor || selectedEntry.kind == CatalogItemKind.CustomArmor;

                if (isWeaponKind)
                {
                    WeaponMaterialTypes curMat = WeaponMaterials[Mathf.Clamp(selectedWeaponMatIdx, 0, WeaponMaterials.Length - 1)];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Material:", GUILayout.Width(65));
                    if (GUILayout.Button($"{curMat}  {(materialDropdownOpen ? "▲" : "▼")}", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                        materialDropdownOpen = !materialDropdownOpen;
                    GUILayout.EndHorizontal();

                    if (materialDropdownOpen)
                        DrawMaterialDropdownGrid(WeaponMaterials, ref selectedWeaponMatIdx);
                }
                else if (isArmorKind)
                {
                    ArmorMaterialTypes curMat = ArmorMaterials[Mathf.Clamp(selectedArmorMatIdx, 0, ArmorMaterials.Length - 1)];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("Material:", GUILayout.Width(65));
                    if (GUILayout.Button($"{curMat}  {(materialDropdownOpen ? "▲" : "▼")}", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                        materialDropdownOpen = !materialDropdownOpen;
                    GUILayout.EndHorizontal();

                    if (materialDropdownOpen)
                        DrawMaterialDropdownGrid(ArmorMaterials, ref selectedArmorMatIdx);
                }

                // Quantity selector
                GUILayout.BeginHorizontal();
                GUILayout.Label("Cantidad:", GUILayout.Width(65));
                int[] qtys = new int[] { 1, 2, 3, 5 };
                for (int q = 0; q < qtys.Length; q++)
                {
                    if (GUILayout.Button($"x{qtys[q]}", selectedQuantity == qtys[q] ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Width(42), GUILayout.Height(22)))
                        selectedQuantity = qtys[q];
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("+ Agregar a la Canasta", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(24)))
                {
                    AddSelectedEntryToBasket();
                }
                GUILayout.EndHorizontal();

                // Direct delivery / ground drop works for EVERY item in the catalog!
                GUILayout.Space(3);
                DrawTargetRow(mgr, ref directTargetConnId);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("⚡ Entregar Directo al Inventario", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                {
                    DeliverSelectedEntry(mgr, toInventory: true);
                }
                if (GUILayout.Button("Soltar en Suelo", GUI.skin.button, GUILayout.Width(120), GUILayout.Height(24)))
                {
                    DeliverSelectedEntry(mgr, toInventory: false);
                }
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }

            // === 3. DROP BASKET (MULTI-ITEM CONTAINER BUILDER) ===
            GUILayout.Space(8);
            GUILayout.Label($"✦ 3. CANASTA DE DROP PERSONALIZADO ({DropBasket.Count} ítem(s)) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Contenedor:", GUILayout.Width(75));
            selectedContainerStyleIdx = GUILayout.Toolbar(selectedContainerStyleIdx, ContainerStyles, GUILayout.Height(22));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Nombre:", GUILayout.Width(75));
            customContainerTitle = GUILayout.TextField(customContainerTitle ?? "Cofre del DM", GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();

            if (DropBasket.Count > 0)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                basketScrollPos = GUILayout.BeginScrollView(basketScrollPos, GUILayout.Height(80));
                for (int i = DropBasket.Count - 1; i >= 0; i--)
                {
                    StagedDropEntry st = DropBasket[i];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"• {st.quantity}x {st.label}", GUILayout.ExpandWidth(true));
                    if (GUILayout.Button("X", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(22), GUILayout.Height(18)))
                    {
                        DropBasket.RemoveAt(i);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
                GUILayout.EndVertical();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button($"✦ Spawnear {ContainerStyles[selectedContainerStyleIdx]} con la Canasta ✦", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
                {
                    SpawnBasketDrop(mgr);
                }
                if (GUILayout.Button("Vaciar", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(70), GUILayout.Height(28)))
                {
                    DropBasket.Clear();
                }
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label("<color=#888888><i>Agrega objetos desde el catálogo arriba para armar un cofre o cadáver con el botín exacto que quieras.</i></color>");
            }

            // === 4. QUICK CORPSES & CLEANUP ===
            GUILayout.Space(8);
            GUILayout.Label("✦ 4. CADÁVERES RÁPIDOS Y LIMPIEZA ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Skeleton")) mgr.SpawnCorpseInFrontOfPlayer(MobileTypes.SkeletalWarrior);
            if (GUILayout.Button("Zombie")) mgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Zombie);
            if (GUILayout.Button("Thief")) mgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Thief);
            if (GUILayout.Button("Orc")) mgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Orc);
            if (GUILayout.Button("Knight")) mgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Knight);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Despawn Last Loot", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(24)))
                mgr.DespawnLastLoot();
            if (GUILayout.Button("Despawn All Loot", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(24)))
                mgr.DespawnAllLoot();
            GUILayout.EndHorizontal();
        }

        private static void DeliverSelectedEntry(DFUNetworkManager mgr, bool toInventory)
        {
            if (selectedEntry == null) return;

            WeaponMaterialTypes wMat = WeaponMaterials[Mathf.Clamp(selectedWeaponMatIdx, 0, WeaponMaterials.Length - 1)];
            ArmorMaterialTypes aMat = ArmorMaterials[Mathf.Clamp(selectedArmorMatIdx, 0, ArmorMaterials.Length - 1)];

            StagedDropEntry tmp = new StagedDropEntry
            {
                label = selectedEntry.displayName,
                entry = selectedEntry,
                weaponMat = wMat,
                armorMat = aMat,
                quantity = Mathf.Max(1, selectedQuantity)
            };

            if (!toInventory)
            {
                List<DaggerfallUnityItem> dropList = new List<DaggerfallUnityItem>();
                for (int q = 0; q < tmp.quantity; q++)
                {
                    DaggerfallUnityItem it = BuildItemFromStaged(tmp);
                    if (it != null) dropList.Add(it);
                }
                if (dropList.Count > 0)
                    mgr.SpawnCustomLootContainer(selectedEntry.displayName, "Bolsa / Suelo", dropList);
                return;
            }

            for (int q = 0; q < tmp.quantity; q++)
            {
                DaggerfallUnityItem it = BuildItemFromStaged(tmp);
                if (it != null)
                    mgr.GrantCustomItemToTarget(it, true, directTargetConnId);
            }
        }

        private static void DrawMaterialDropdownGrid<T>(T[] materials, ref int selectedIdx)
        {
            GUILayout.BeginVertical(GUI.skin.box);
            int cols = 5;
            for (int row = 0; row < materials.Length; row += cols)
            {
                GUILayout.BeginHorizontal();
                int end = Mathf.Min(row + cols, materials.Length);
                for (int i = row; i < end; i++)
                {
                    if (GUILayout.Button(materials[i].ToString(), i == selectedIdx ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(20)))
                    {
                        selectedIdx = i;
                        materialDropdownOpen = false;
                    }
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        private static void DrawTargetRow(DFUNetworkManager mgr, ref int selectedConnId)
        {
            List<int> ids = new List<int> { 0, -1 };
            List<string> names = new List<string> { "Self (DM)", "Toda la Party" };

            HashSet<int> seen = new HashSet<int> { 0, -1 };
            foreach (var kvp in mgr.connectedPlayerProfiles)
            {
                if (kvp.Key != 0 && seen.Add(kvp.Key))
                {
                    ids.Add(kvp.Key);
                    names.Add($"{kvp.Value.playerName} (ID {kvp.Key})");
                }
            }
            if (NetworkServer.active)
            {
                foreach (var kvp in NetworkServer.connections)
                {
                    if (kvp.Key != 0 && kvp.Value != null && seen.Add(kvp.Key))
                    {
                        ids.Add(kvp.Key);
                        names.Add($"Jugador (ID {kvp.Key})");
                    }
                }
            }

            int idx = ids.IndexOf(selectedConnId);
            if (idx < 0) idx = 0;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Para:", GUILayout.Width(40));
            if (GUILayout.Button("<", GUILayout.Width(24)) && idx > 0) idx--;
            GUILayout.Label($"<color=#FFDF78><b>{names[idx]}</b></color>", GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", GUILayout.Width(24)) && idx < ids.Count - 1) idx++;
            GUILayout.EndHorizontal();

            selectedConnId = ids[idx];
        }

        private static void AddSelectedEntryToBasket()
        {
            if (selectedEntry == null) return;

            WeaponMaterialTypes wMat = WeaponMaterials[Mathf.Clamp(selectedWeaponMatIdx, 0, WeaponMaterials.Length - 1)];
            ArmorMaterialTypes aMat = ArmorMaterials[Mathf.Clamp(selectedArmorMatIdx, 0, ArmorMaterials.Length - 1)];

            string label = selectedEntry.displayName;
            if (selectedEntry.kind == CatalogItemKind.Weapon || selectedEntry.kind == CatalogItemKind.CustomWeapon)
                label = $"{wMat} {selectedEntry.displayName}";
            else if (selectedEntry.kind == CatalogItemKind.Armor || selectedEntry.kind == CatalogItemKind.CustomArmor)
                label = $"{aMat} {selectedEntry.displayName}";

            DropBasket.Add(new StagedDropEntry
            {
                label = label,
                entry = selectedEntry,
                weaponMat = wMat,
                armorMat = aMat,
                quantity = Mathf.Max(1, selectedQuantity)
            });
        }

        private static DaggerfallUnityItem BuildItemFromStaged(StagedDropEntry st)
        {
            PlayerEntity pe = GameManager.Instance != null ? GameManager.Instance.PlayerEntity : null;
            Genders gender = pe != null ? pe.Gender : Genders.Male;
            Races race = pe != null ? pe.Race : Races.Breton;
            int level = pe != null ? Mathf.Max(1, pe.Level) : 5;

            try
            {
                switch (st.entry.kind)
                {
                    case CatalogItemKind.Weapon:
                        DaggerfallUnityItem w = ItemBuilder.CreateWeapon(st.entry.weapon, st.weaponMat);
                        if (st.entry.weapon == Weapons.Arrow && w != null)
                            w.stackCount = 20;
                        return w;

                    case CatalogItemKind.CustomWeapon:
                        DaggerfallUnityItem cw = ItemBuilder.CreateItem(ItemGroups.Weapons, st.entry.templateOrKey);
                        if (cw != null)
                            ItemBuilder.ApplyWeaponMaterial(cw, st.weaponMat);
                        return cw;

                    case CatalogItemKind.Armor:
                        return ItemBuilder.CreateArmor(gender, race, st.entry.armor, st.armorMat);

                    case CatalogItemKind.CustomArmor:
                        DaggerfallUnityItem ca = ItemBuilder.CreateItem(ItemGroups.Armor, st.entry.templateOrKey);
                        if (ca != null)
                        {
                            ItemBuilder.SetRace(ca, race);
                            ItemBuilder.ApplyArmorMaterial(ca, st.armorMat);
                        }
                        return ca;

                    case CatalogItemKind.Artifact:
                        return new DaggerfallUnityItem(ItemGroups.Artifacts, st.entry.templateOrKey);

                    case CatalogItemKind.RandomMagicItem:
                        return ItemBuilder.CreateRandomMagicItem(level, gender, race);

                    case CatalogItemKind.FilledSoulTrap:
                        return ItemBuilder.CreateRandomlyFilledSoulTrap();

                    case CatalogItemKind.Gold:
                        return ItemBuilder.CreateGoldPieces(st.entry.templateOrKey);

                    case CatalogItemKind.RandomPotion:
                        return ItemBuilder.CreateRandomPotion();

                    case CatalogItemKind.SpecificPotion:
                        return ItemBuilder.CreatePotion(st.entry.templateOrKey);

                    case CatalogItemKind.RandomRecipe:
                        return ItemBuilder.CreateRandomRecipe();

                    case CatalogItemKind.RandomBook:
                        return ItemBuilder.CreateRandomBook();

                    case CatalogItemKind.SpecificBook:
                        return ItemBuilder.CreateBook(st.entry.templateOrKey);

                    case CatalogItemKind.ClothingMale:
                        return ItemBuilder.CreateMensClothing((MensClothing)st.entry.templateOrKey, race);

                    case CatalogItemKind.ClothingFemale:
                        return ItemBuilder.CreateWomensClothing((WomensClothing)st.entry.templateOrKey, race);

                    case CatalogItemKind.GenericTemplate:
                        return ItemBuilder.CreateItem(st.entry.itemGroup, st.entry.templateOrKey);

                    default:
                        return null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DM Loot Forge] Could not build item '{st.entry.displayName}': {ex.Message}");
                return null;
            }
        }

        private static void SpawnBasketDrop(DFUNetworkManager mgr)
        {
            List<DaggerfallUnityItem> built = new List<DaggerfallUnityItem>();
            for (int i = 0; i < DropBasket.Count; i++)
            {
                StagedDropEntry st = DropBasket[i];
                for (int q = 0; q < st.quantity; q++)
                {
                    DaggerfallUnityItem item = BuildItemFromStaged(st);
                    if (item != null)
                        built.Add(item);
                }
            }

            if (built.Count == 0)
                return;

            string style = ContainerStyles[Mathf.Clamp(selectedContainerStyleIdx, 0, ContainerStyles.Length - 1)];
            mgr.SpawnCustomLootContainer(customContainerTitle, style, built);
        }

        private static void SpawnRandomSurpriseLoot(DFUNetworkManager mgr, int tier)
        {
            PlayerEntity pe = GameManager.Instance.PlayerEntity;
            Genders gender = pe != null ? pe.Gender : Genders.Male;
            Races race = pe != null ? pe.Race : Races.Breton;

            Weapons[] poolWeapons = new Weapons[]
            {
                Weapons.Dagger, Weapons.Shortsword, Weapons.Broadsword, Weapons.Longsword,
                Weapons.Katana, Weapons.Claymore, Weapons.Battle_Axe, Weapons.War_Axe,
                Weapons.Mace, Weapons.Warhammer, Weapons.Long_Bow
            };
            Armor[] poolArmors = new Armor[]
            {
                Armor.Helm, Armor.Cuirass, Armor.Greaves, Armor.Gauntlets, Armor.Boots,
                Armor.Left_Pauldron, Armor.Right_Pauldron, Armor.Kite_Shield, Armor.Tower_Shield
            };
            Gems[] poolGems = new Gems[] { Gems.Ruby, Gems.Emerald, Gems.Sapphire, Gems.Diamond };

            WeaponMaterialTypes wMat;
            ArmorMaterialTypes aMat;
            int goldAmount;
            int potionCount;
            int gemCount;
            string title;
            string style;

            switch (tier)
            {
                case 0: // Low
                    wMat = WeaponMaterials[UnityEngine.Random.Range(0, 2)]; // Iron/Steel
                    aMat = ArmorMaterials[UnityEngine.Random.Range(0, 3)];  // Leather/Chain/Iron
                    goldAmount = UnityEngine.Random.Range(50, 181);
                    potionCount = 1;
                    gemCount = 1;
                    title = "Botín Sorpresa (Común)";
                    style = "Cofre";
                    break;

                case 1: // Medium
                    wMat = WeaponMaterials[UnityEngine.Random.Range(2, 5)]; // Silver/Elven/Dwarven
                    aMat = ArmorMaterials[UnityEngine.Random.Range(4, 7)];
                    goldAmount = UnityEngine.Random.Range(200, 551);
                    potionCount = 2;
                    gemCount = 1;
                    title = "Botín Sorpresa (Raro)";
                    style = "Cofre";
                    break;

                case 2: // High
                    wMat = WeaponMaterials[UnityEngine.Random.Range(5, 8)]; // Mithril/Adamantium/Ebony
                    aMat = ArmorMaterials[UnityEngine.Random.Range(7, 10)];
                    goldAmount = UnityEngine.Random.Range(600, 1401);
                    potionCount = 3;
                    gemCount = 2;
                    title = "Tesoro Épico Sorpresa";
                    style = "Tesoro Mágico";
                    break;

                default: // Legendary
                    wMat = WeaponMaterials[UnityEngine.Random.Range(8, 10)]; // Orcish/Daedric
                    aMat = ArmorMaterials[UnityEngine.Random.Range(10, 12)];
                    goldAmount = UnityEngine.Random.Range(1500, 4001);
                    potionCount = 3;
                    gemCount = 3;
                    title = "Tesoro Legendario del DM";
                    style = "Tesoro Mágico";
                    break;
            }

            List<DaggerfallUnityItem> items = new List<DaggerfallUnityItem>();
            items.Add(ItemBuilder.CreateGoldPieces(goldAmount));
            items.Add(ItemBuilder.CreateWeapon(poolWeapons[UnityEngine.Random.Range(0, poolWeapons.Length)], wMat));
            items.Add(ItemBuilder.CreateArmor(gender, race, poolArmors[UnityEngine.Random.Range(0, poolArmors.Length)], aMat));

            if (tier >= 2)
                items.Add(ItemBuilder.CreateArmor(gender, race, poolArmors[UnityEngine.Random.Range(0, poolArmors.Length)], aMat));

            for (int p = 0; p < potionCount; p++)
                items.Add(ItemBuilder.CreateRandomPotion());

            for (int g = 0; g < gemCount; g++)
                items.Add(ItemBuilder.CreateItem(ItemGroups.Gems, (int)poolGems[UnityEngine.Random.Range(0, poolGems.Length)]));

            if (UnityEngine.Random.value < 0.5f)
                items.Add(ItemBuilder.CreateRandomBook());

            mgr.SpawnCustomLootContainer(title, style, items);
        }
    }
}
