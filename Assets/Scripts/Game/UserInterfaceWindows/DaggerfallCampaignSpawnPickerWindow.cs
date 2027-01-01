using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Game.Networking;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Utility;
using DaggerfallWorkshop.Utility.AssetInjection;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// Split-screen DM Starting Location Picker for New Campaigns.
    /// Left half: Same-for-all vs Per-character tabs, Region & Settlement dropdowns, assignment summary.
    /// Right half: Interactive Iliac Bay / Region map showing all exterior cities/towns/villages and party markers;
    /// clicking the map directly selects regions or settlements and keeps dropdowns synchronized.
    /// </summary>
    public class DaggerfallCampaignSpawnPickerWindow : DaggerfallPopupWindow
    {
        #region Constants & Data Types

        private const int MainWidth = 312;
        private const int MainHeight = 192;
        private const int BetonyRegionIndex = 19;
        private const string OverworldImgName = "TRAV0I00.IMG";
        private const string RegionPickerImgName = "TRAV0I01.IMG";

        private static readonly Color32[] PlayerMarkerColors =
        {
            new Color32(255, 220, 90, 255),  // Gold (Host/DM)
            new Color32(95, 235, 255, 255),  // Cyan
            new Color32(115, 240, 130, 255), // Emerald
            new Color32(255, 130, 215, 255), // Magenta
            new Color32(255, 155, 85, 255),  // Orange
            new Color32(180, 150, 255, 255), // Violet
        };

        private class SettlementInfo
        {
            public int regionIndex;
            public string regionName;
            public int mapIndex;
            public string locationName;
            public DFRegion.LocationTypes locationType;
            public int mapPixelX;
            public int mapPixelY;

            public string TypeShortTag
            {
                get
                {
                    switch (locationType)
                    {
                        case DFRegion.LocationTypes.TownCity: return "City";
                        case DFRegion.LocationTypes.TownHamlet: return "Town";
                        default: return "Village";
                    }
                }
            }
        }

        private class RegionEntry
        {
            public int regionIndex;
            public string regionName;
            public List<SettlementInfo> settlements = new List<SettlementInfo>();
        }

        private enum DropdownOpenState
        {
            None,
            Region,
            Settlement
        }

        #endregion

        #region Fields

        private readonly Action<CampaignStartConfigDTO, bool> onConfirmed;
        private readonly List<LobbyPlayerDTO> lobbyPlayers = new List<LobbyPlayerDTO>();

        private bool sameLocationForAll = true;
        private int selectedPlayerTabIndex = 0;
        private int playerTabPage = 0;
        private DropdownOpenState openDropdown = DropdownOpenState.None;

        // Per-connectionId assignments (plus shared assignment)
        private CampaignSpawnAssignmentDTO sharedAssignment;
        private readonly Dictionary<int, CampaignSpawnAssignmentDTO> perPlayerAssignments = new Dictionary<int, CampaignSpawnAssignmentDTO>();

        // World data cache
        private readonly List<RegionEntry> availableRegions = new List<RegionEntry>();
        private readonly Dictionary<int, RegionEntry> regionsByIndex = new Dictionary<int, RegionEntry>();
        private readonly Dictionary<string, Vector2> regionOffsetLookup = new Dictionary<string, Vector2>();

        // Map view state
        private bool isRegionZoomView = false;
        private int mapRegionIndex = 17; // Daggerfall default
        private int mapTileIndex = 0;
        private string[] currentRegionMapNames = new string[0];

        private Texture2D overworldTexture;
        private DFBitmap regionPickerBitmap;
        private readonly Dictionary<string, Texture2D> regionTextureCache = new Dictionary<string, Texture2D>();
        private Texture2D mapOverlayTexture;
        private Color32[] mapOverlayBuffer;

        // UI components
        private Panel mainPanel = new Panel();
        private Panel leftHalfPanel = new Panel();
        private Panel rightHalfPanel = new Panel();
        private Panel mapBasePanel = new Panel();
        private Panel mapOverlayPanel = new Panel();
        private TextLabel mapHoverLabel;
        private TextLabel mapHeaderLabel;

        // Theme textures
        private Texture2D bgMenuTex;
        private Texture2D mainFrameTex;
        private Texture2D leftPanelTex;
        private Texture2D rightPanelTex;
        private Texture2D parchmentTex;
        private Texture2D goldBtnTex;
        private Texture2D emeraldBtnTex;
        private Texture2D crimsonBtnTex;
        private Texture2D ironBtnTex;

        private float pulseTimer = 0f;
        private int lastPulsePhase = -1;

        #endregion

        #region Constructor

        public DaggerfallCampaignSpawnPickerWindow(
            IUserInterfaceManager uiManager,
            IUserInterfaceWindow previousWindow,
            List<LobbyPlayerDTO> players,
            CampaignStartConfigDTO existingConfig,
            Action<CampaignStartConfigDTO, bool> onConfirmed)
            : base(uiManager, previousWindow)
        {
            this.onConfirmed = onConfirmed;
            this.AllowCancel = true;

            if (players != null && players.Count > 0)
            {
                lobbyPlayers.AddRange(players);
            }
            else
            {
                lobbyPlayers.Add(new LobbyPlayerDTO
                {
                    connectionId = 0,
                    playerName = "Host / DM",
                    characterName = DFUNetworkManager.Instance != null && !string.IsNullOrEmpty(DFUNetworkManager.Instance.localLobbyCharacterName)
                        ? DFUNetworkManager.Instance.localLobbyCharacterName
                        : "Host",
                    isHost = true,
                    isDm = true,
                    isReady = true
                });
            }

            PopulateRegionOffsets();
            LoadPlayableRegionsAndSettlements();
            InitializeAssignmentsFromConfig(existingConfig);
        }

        #endregion

        #region Lifecycle

        protected override void Setup()
        {
            base.Setup();

            LoadTextures();

            if (bgMenuTex != null)
            {
                ParentPanel.BackgroundTexture = bgMenuTex;
                ParentPanel.BackgroundTextureLayout = BackgroundLayout.ScaleToFit;
            }
            else
            {
                ParentPanel.BackgroundColor = new Color(0.03f, 0.02f, 0.04f, 0.92f);
            }

            mainPanel.HorizontalAlignment = HorizontalAlignment.Center;
            mainPanel.VerticalAlignment = VerticalAlignment.Middle;
            mainPanel.Size = new Vector2(MainWidth, MainHeight);
            mainPanel.BackgroundTexture = mainFrameTex;
            NativePanel.Components.Add(mainPanel);

            // Title bar
            TextLabel title = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 5), mainPanel);
            title.Text = "NEW CAMPAIGN - STARTING LOCATIONS (DM)";
            title.TextColor = DarkFantasyPixelArtTheme.TextGold;
            title.TextScale = 0.90f;
            title.HorizontalAlignment = HorizontalAlignment.Center;

            // Left Half: Selection Menu (x=6..153, w=147, h=154)
            leftHalfPanel.Position = new Vector2(6, 17);
            leftHalfPanel.Size = new Vector2(147, 154);
            leftHalfPanel.BackgroundTexture = leftPanelTex;
            mainPanel.Components.Add(leftHalfPanel);

            // Right Half: Interactive Map (x=156..306, w=150, h=154)
            rightHalfPanel.Position = new Vector2(156, 17);
            rightHalfPanel.Size = new Vector2(150, 154);
            rightHalfPanel.BackgroundTexture = rightPanelTex;
            mainPanel.Components.Add(rightHalfPanel);

            // Bottom Action Bar
            BuildBottomActionBar();

            // Sync initial map view to active assignment
            SyncMapToActiveAssignment(zoomIntoRegion: true);
            RebuildLeftHalfUI();
            RebuildRightHalfUI();
        }

        public override void Update()
        {
            base.Update();
            InputManager.Instance.CursorVisible = true;

            // Subtle pulsing animation for active marker on map
            pulseTimer += Time.deltaTime;
            int phase = ((int)(pulseTimer * 2.5f)) % 2;
            if (phase != lastPulsePhase)
            {
                lastPulsePhase = phase;
                RedrawMapOverlay(phase == 0);
            }

            UpdateMapHoverReadout();
        }

        #endregion

        #region World Data & Offsets

        private void PopulateRegionOffsets()
        {
            regionOffsetLookup.Clear();
            regionOffsetLookup["FMAPAI00.IMG"] = new Vector2(212, 340);
            regionOffsetLookup["FMAPBI00.IMG"] = new Vector2(322, 340);
            regionOffsetLookup["FMAPAI01.IMG"] = new Vector2(583, 279);
            regionOffsetLookup["FMAPBI01.IMG"] = new Vector2(680, 279);
            regionOffsetLookup["FMAPCI01.IMG"] = new Vector2(583, 340);
            regionOffsetLookup["FMAPDI01.IMG"] = new Vector2(680, 340);
            regionOffsetLookup["FMAP0I05.IMG"] = new Vector2(381, 4);
            regionOffsetLookup["FMAP0I09.IMG"] = new Vector2(525, 114);
            regionOffsetLookup["FMAP0I11.IMG"] = new Vector2(437, 340);
            regionOffsetLookup["FMAPAI16.IMG"] = new Vector2(578, 0);
            regionOffsetLookup["FMAPBI16.IMG"] = new Vector2(680, 0);
            regionOffsetLookup["FMAPCI16.IMG"] = new Vector2(578, 52);
            regionOffsetLookup["FMAPDI16.IMG"] = new Vector2(680, 52);
            regionOffsetLookup["FMAP0I17.IMG"] = new Vector2(39, 106);
            regionOffsetLookup["FMAP0I18.IMG"] = new Vector2(20, 29);
            regionOffsetLookup["FMAP0I19.IMG"] = new Vector2(80, 123);
            regionOffsetLookup["FMAP0I20.IMG"] = new Vector2(217, 293);
            regionOffsetLookup["FMAP0I21.IMG"] = new Vector2(263, 79);
            regionOffsetLookup["FMAP0I22.IMG"] = new Vector2(548, 219);
            regionOffsetLookup["FMAP0I23.IMG"] = new Vector2(680, 146);
            regionOffsetLookup["FMAP0I26.IMG"] = new Vector2(680, 80);
            regionOffsetLookup["FMAP0I32.IMG"] = new Vector2(41, 0);
            regionOffsetLookup["FMAP0I33.IMG"] = new Vector2(660, 101);
            regionOffsetLookup["FMAP0I34.IMG"] = new Vector2(578, 40);
            regionOffsetLookup["FMAP0I35.IMG"] = new Vector2(525, 3);
            regionOffsetLookup["FMAP0I36.IMG"] = new Vector2(440, 40);
            regionOffsetLookup["FMAP0I37.IMG"] = new Vector2(448, 0);
            regionOffsetLookup["FMAP0I38.IMG"] = new Vector2(366, 0);
            regionOffsetLookup["FMAP0I39.IMG"] = new Vector2(300, 8);
            regionOffsetLookup["FMAP0I40.IMG"] = new Vector2(202, 0);
            regionOffsetLookup["FMAP0I41.IMG"] = new Vector2(223, 6);
            regionOffsetLookup["FMAP0I42.IMG"] = new Vector2(148, 76);
            regionOffsetLookup["FMAP0I43.IMG"] = new Vector2(15, 340);
            regionOffsetLookup["FMAP0I44.IMG"] = new Vector2(61, 340);
            regionOffsetLookup["FMAP0I45.IMG"] = new Vector2(86, 338);
            regionOffsetLookup["FMAP0I46.IMG"] = new Vector2(132, 340);
            regionOffsetLookup["FMAP0I47.IMG"] = new Vector2(344, 309);
            regionOffsetLookup["FMAP0I48.IMG"] = new Vector2(381, 251);
            regionOffsetLookup["FMAP0I49.IMG"] = new Vector2(553, 255);
            regionOffsetLookup["FMAP0I50.IMG"] = new Vector2(661, 217);
            regionOffsetLookup["FMAP0I51.IMG"] = new Vector2(672, 275);
            regionOffsetLookup["FMAP0I52.IMG"] = new Vector2(680, 256);
            regionOffsetLookup["FMAP0I53.IMG"] = new Vector2(680, 340);
            regionOffsetLookup["FMAP0I54.IMG"] = new Vector2(491, 340);
            regionOffsetLookup["FMAP0I55.IMG"] = new Vector2(293, 340);
            regionOffsetLookup["FMAP0I56.IMG"] = new Vector2(263, 340);
            regionOffsetLookup["FMAP0I57.IMG"] = new Vector2(680, 157);
            regionOffsetLookup["FMAP0I58.IMG"] = new Vector2(17, 53);
            regionOffsetLookup["FMAP0I59.IMG"] = new Vector2(0, 0);
            regionOffsetLookup["FMAP0I60.IMG"] = new Vector2(107, 11);
            regionOffsetLookup["FMAP0I61.IMG"] = new Vector2(255, 275);
        }

        private void LoadPlayableRegionsAndSettlements()
        {
            availableRegions.Clear();
            regionsByIndex.Clear();

            var mapReader = DaggerfallUnity.Instance?.ContentReader?.MapFileReader;
            if (mapReader == null)
                return;

            int regionCount = mapReader.RegionCount;
            for (int r = 0; r < regionCount; r++)
            {
                DFRegion region = mapReader.GetRegion(r);
                if (region.LocationCount <= 0 || region.MapTable == null || region.MapNames == null)
                    continue;

                string rName = TextManager.Instance != null
                    ? TextManager.Instance.GetLocalizedRegionName(r)
                    : region.Name;
                if (string.IsNullOrWhiteSpace(rName))
                    rName = region.Name;

                RegionEntry entry = new RegionEntry
                {
                    regionIndex = r,
                    regionName = rName
                };

                for (int i = 0; i < region.LocationCount && i < region.MapTable.Length && i < region.MapNames.Length; i++)
                {
                    DFRegion.LocationTypes locType = region.MapTable[i].LocationType;
                    if (locType != DFRegion.LocationTypes.TownCity &&
                        locType != DFRegion.LocationTypes.TownHamlet &&
                        locType != DFRegion.LocationTypes.TownVillage)
                    {
                        continue;
                    }

                    DFPosition pos = MapsFile.LongitudeLatitudeToMapPixel(
                        (int)region.MapTable[i].Longitude,
                        (int)region.MapTable[i].Latitude);

                    entry.settlements.Add(new SettlementInfo
                    {
                        regionIndex = r,
                        regionName = rName,
                        mapIndex = i,
                        locationName = region.MapNames[i],
                        locationType = locType,
                        mapPixelX = pos.X,
                        mapPixelY = pos.Y
                    });
                }

                if (entry.settlements.Count > 0)
                {
                    // Sort Cities first, then Hamlets, then Villages, alphabetically within each tier
                    entry.settlements.Sort((a, b) =>
                    {
                        int cmp = a.locationType.CompareTo(b.locationType);
                        return cmp != 0 ? cmp : string.Compare(a.locationName, b.locationName, StringComparison.OrdinalIgnoreCase);
                    });
                    availableRegions.Add(entry);
                    regionsByIndex[r] = entry;
                }
            }

            // Sort regions with iconic starting capitals first (Daggerfall=17, Wayrest=23, Sentinel=20), then alphabetically
            availableRegions.Sort((a, b) =>
            {
                int prioA = GetRegionSortPriority(a.regionIndex);
                int prioB = GetRegionSortPriority(b.regionIndex);
                if (prioA != prioB) return prioA.CompareTo(prioB);
                return string.Compare(a.regionName, b.regionName, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static int GetRegionSortPriority(int regionIndex)
        {
            if (regionIndex == 17) return 0; // Daggerfall
            if (regionIndex == 23) return 1; // Wayrest
            if (regionIndex == 20) return 2; // Sentinel
            return 10;
        }

        private CampaignSpawnAssignmentDTO CreateDefaultAssignment(int connId)
        {
            // Prefer Daggerfall City (Region 17) as classic default exterior spawn
            if (regionsByIndex.TryGetValue(17, out RegionEntry dfReg) && dfReg.settlements.Count > 0)
            {
                SettlementInfo city = dfReg.settlements.FirstOrDefault(s => string.Equals(s.locationName, "Daggerfall", StringComparison.OrdinalIgnoreCase))
                    ?? dfReg.settlements[0];
                return ToAssignment(connId, city);
            }

            if (availableRegions.Count > 0 && availableRegions[0].settlements.Count > 0)
                return ToAssignment(connId, availableRegions[0].settlements[0]);

            return new CampaignSpawnAssignmentDTO
            {
                connectionId = connId,
                regionIndex = 17,
                regionName = "Daggerfall",
                mapIndex = 0,
                locationName = "Daggerfall",
                mapPixelX = 207,
                mapPixelY = 213
            };
        }

        private static CampaignSpawnAssignmentDTO ToAssignment(int connId, SettlementInfo s)
        {
            return new CampaignSpawnAssignmentDTO
            {
                connectionId = connId,
                regionIndex = s.regionIndex,
                regionName = s.regionName,
                mapIndex = s.mapIndex,
                locationName = s.locationName,
                mapPixelX = s.mapPixelX,
                mapPixelY = s.mapPixelY
            };
        }

        private void InitializeAssignmentsFromConfig(CampaignStartConfigDTO config)
        {
            if (config != null)
            {
                sameLocationForAll = config.sameLocationForAll;
                sharedAssignment = config.sharedSpawn != null
                    ? CloneAssignment(config.sharedSpawn, -1)
                    : CreateDefaultAssignment(-1);

                if (config.campaignMode == 2 && config.sharedSpawn == null)
                    sharedAssignment.useSaveLocation = true;

                if (config.perPlayerSpawns != null)
                {
                    foreach (var sp in config.perPlayerSpawns)
                    {
                        if (sp != null)
                            perPlayerAssignments[sp.connectionId] = CloneAssignment(sp, sp.connectionId);
                    }
                }
            }
            else
            {
                sameLocationForAll = true;
                sharedAssignment = CreateDefaultAssignment(-1);
            }

            foreach (var p in lobbyPlayers)
            {
                if (!perPlayerAssignments.ContainsKey(p.connectionId))
                    perPlayerAssignments[p.connectionId] = CloneAssignment(sharedAssignment, p.connectionId);

                // Newly created characters have no prior savegame position; always assign a map town.
                if (p.selectionMode == 1)
                    perPlayerAssignments[p.connectionId].useSaveLocation = false;
            }
        }

        private static CampaignSpawnAssignmentDTO CloneAssignment(CampaignSpawnAssignmentDTO src, int connId)
        {
            return new CampaignSpawnAssignmentDTO
            {
                connectionId = connId,
                useSaveLocation = src.useSaveLocation,
                regionIndex = src.regionIndex,
                regionName = src.regionName,
                mapIndex = src.mapIndex,
                locationName = src.locationName,
                mapPixelX = src.mapPixelX,
                mapPixelY = src.mapPixelY
            };
        }

        private CampaignSpawnAssignmentDTO GetActiveAssignment()
        {
            if (sameLocationForAll)
                return sharedAssignment;

            selectedPlayerTabIndex = Mathf.Clamp(selectedPlayerTabIndex, 0, Mathf.Max(0, lobbyPlayers.Count - 1));
            int connId = lobbyPlayers[selectedPlayerTabIndex].connectionId;
            if (!perPlayerAssignments.TryGetValue(connId, out CampaignSpawnAssignmentDTO dto) || dto == null)
            {
                dto = CreateDefaultAssignment(connId);
                perPlayerAssignments[connId] = dto;
            }
            return dto;
        }

        private void SetActiveAssignment(SettlementInfo settlement)
        {
            if (settlement == null) return;

            if (sameLocationForAll)
            {
                sharedAssignment = ToAssignment(-1, settlement);
                foreach (var p in lobbyPlayers)
                    perPlayerAssignments[p.connectionId] = ToAssignment(p.connectionId, settlement);
            }
            else
            {
                int connId = lobbyPlayers[selectedPlayerTabIndex].connectionId;
                perPlayerAssignments[connId] = ToAssignment(connId, settlement);
            }
        }

        #endregion

        #region Textures

        private void LoadTextures()
        {
            bgMenuTex = Resources.Load<Texture2D>("Screens/background_menu");
            if (bgMenuTex != null) bgMenuTex.filterMode = FilterMode.Point;

            mainFrameTex = DarkFantasyPixelArtTheme.CreateOrnateWindowTexture(MainWidth, MainHeight, new Color32(15, 13, 19, 238), false);
            leftPanelTex = DarkFantasyPixelArtTheme.CreateRecessedPanelTexture(147, 154, false);
            rightPanelTex = DarkFantasyPixelArtTheme.CreateRecessedPanelTexture(150, 154, false);
            parchmentTex = DarkFantasyPixelArtTheme.CreateOrnateWindowTexture(139, 64, DarkFantasyPixelArtTheme.ParchmentBase, true);

            goldBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(120, 13, new Color32(126, 90, 34, 248), DarkFantasyPixelArtTheme.GoldBright, new Color32(60, 40, 14, 255));
            emeraldBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(120, 13, DarkFantasyPixelArtTheme.EmeraldBase, DarkFantasyPixelArtTheme.EmeraldHighlight, DarkFantasyPixelArtTheme.EmeraldShadow);
            crimsonBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(120, 13, DarkFantasyPixelArtTheme.CrimsonBase, DarkFantasyPixelArtTheme.CrimsonHighlight, DarkFantasyPixelArtTheme.CrimsonShadow);
            ironBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(120, 13, DarkFantasyPixelArtTheme.IronButtonBase, DarkFantasyPixelArtTheme.IronButtonHighlight, DarkFantasyPixelArtTheme.IronButtonShadow);

            try
            {
                overworldTexture = ImageReader.GetTexture(OverworldImgName);
                if (overworldTexture != null) overworldTexture.filterMode = FilterMode.Point;
                regionPickerBitmap = DaggerfallUI.GetImgBitmap(RegionPickerImgName);
            }
            catch (Exception ex)
            {
                DaggerfallUnity.LogMessage($"[DFU SpawnPicker] Failed loading overworld map textures: {ex.Message}");
            }

            mapOverlayBuffer = new Color32[144 * 116];
            mapOverlayTexture = new Texture2D(144, 116, TextureFormat.ARGB32, false);
            mapOverlayTexture.filterMode = FilterMode.Point;
        }

        private string[] GetRegionMapNames(int region)
        {
            if (region == 0)
                return new[] { "FMAPAI00.IMG", "FMAPBI00.IMG" };
            if (region == 1)
                return new[] { "FMAPAI01.IMG", "FMAPBI01.IMG", "FMAPCI01.IMG", "FMAPDI01.IMG" };
            if (region == 16)
                return new[] { "FMAPAI16.IMG", "FMAPBI16.IMG", "FMAPCI16.IMG", "FMAPDI16.IMG" };
            return new[] { string.Format("FMAP0I{0:00}.IMG", region) };
        }

        private Texture2D GetRegionTexture(string mapName)
        {
            if (regionTextureCache.TryGetValue(mapName, out Texture2D cached))
                return cached;

            Texture2D tex = null;
            try
            {
                if (!TextureReplacement.TryImportImage(mapName, false, out tex))
                    tex = ImageReader.GetTexture(mapName);
                if (tex != null) tex.filterMode = FilterMode.Point;
            }
            catch { }

            regionTextureCache[mapName] = tex;
            return tex;
        }

        #endregion

        #region Left Half UI (Mode, Player Tabs, Dropdowns, Summary)

        private void RebuildLeftHalfUI()
        {
            leftHalfPanel.Components.Clear();

            float y = 4f;

            // Mode Toggle: Same Location For All vs Individual Per Character
            Button modeBtn = DaggerfallUI.AddButton(new Vector2(4, y), new Vector2(139, 12), leftHalfPanel);
            modeBtn.BackgroundTexture = sameLocationForAll ? goldBtnTex : emeraldBtnTex;
            TextLabel modeLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), modeBtn);
            modeLbl.Text = sameLocationForAll ? "SPAWN: ALL AT SAME ORIGIN" : "SPAWN: PER CHARACTER";
            modeLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            modeLbl.TextScale = 0.74f;
            modeLbl.HorizontalAlignment = HorizontalAlignment.Center;
            modeBtn.OnMouseClick += (s, e) =>
            {
                sameLocationForAll = !sameLocationForAll;
                openDropdown = DropdownOpenState.None;
                SyncMapToActiveAssignment(zoomIntoRegion: isRegionZoomView);
                RebuildLeftHalfUI();
                RebuildRightHalfUI();
            };
            y += 14f;

            // Character Tabs (one tab per party member)
            if (sameLocationForAll)
            {
                Panel sharedBanner = new Panel();
                sharedBanner.Position = new Vector2(4, y);
                sharedBanner.Size = new Vector2(139, 12);
                sharedBanner.BackgroundColor = new Color32(28, 22, 16, 240);
                sharedBanner.Outline.Enabled = true;
                sharedBanner.Outline.Color = DarkFantasyPixelArtTheme.GoldHighlight;
                leftHalfPanel.Components.Add(sharedBanner);

                TextLabel sbLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), sharedBanner);
                sbLbl.Text = $"ALL PARTY ({lobbyPlayers.Count} HEROES)";
                sbLbl.TextColor = DarkFantasyPixelArtTheme.TextGold;
                sbLbl.TextScale = 0.74f;
                sbLbl.HorizontalAlignment = HorizontalAlignment.Center;
                y += 14f;
            }
            else
            {
                int tabsPerPage = 3;
                int totalPages = Mathf.Max(1, (lobbyPlayers.Count + tabsPerPage - 1) / tabsPerPage);
                playerTabPage = Mathf.Clamp(playerTabPage, 0, totalPages - 1);
                int start = playerTabPage * tabsPerPage;
                int count = Mathf.Min(tabsPerPage, lobbyPlayers.Count - start);

                float tabAreaW = totalPages > 1 ? 117f : 139f;
                float tabW = (tabAreaW - (count - 1) * 2f) / Mathf.Max(1, count);
                float tx = 4f;

                for (int i = 0; i < count; i++)
                {
                    int pIdx = start + i;
                    LobbyPlayerDTO p = lobbyPlayers[pIdx];
                    bool active = pIdx == selectedPlayerTabIndex;
                    bool playerUsesSave = p.selectionMode != 1
                        && perPlayerAssignments.TryGetValue(p.connectionId, out CampaignSpawnAssignmentDTO pAssign)
                        && pAssign != null && pAssign.useSaveLocation;
                    string labelName = !string.IsNullOrEmpty(p.characterName) ? p.characterName : p.playerName;
                    if (string.IsNullOrEmpty(labelName)) labelName = $"P{pIdx + 1}";

                    Button pTab = DaggerfallUI.AddButton(new Vector2(tx, y), new Vector2(tabW, 12), leftHalfPanel);
                    pTab.BackgroundTexture = active ? goldBtnTex : ironBtnTex;

                    // Color swatch matching map pin (bright emerald for Savegame)
                    Panel dot = new Panel();
                    dot.Position = new Vector2(3, 4);
                    dot.Size = new Vector2(4, 4);
                    dot.BackgroundColor = playerUsesSave
                        ? new Color32(90, 235, 130, 255)
                        : PlayerMarkerColors[pIdx % PlayerMarkerColors.Length];
                    pTab.Components.Add(dot);

                    TextLabel pLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(9, 2), pTab);
                    string tabText = Truncate(labelName, count >= 3 ? 6 : 9);
                    if (playerUsesSave)
                        tabText = count >= 3 ? Truncate(labelName, 4) + "[S]" : tabText + " [S]";
                    pLbl.Text = tabText;
                    pLbl.TextScale = 0.68f;
                    pLbl.TextColor = active ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;

                    pTab.OnMouseClick += (s, e) =>
                    {
                        selectedPlayerTabIndex = pIdx;
                        openDropdown = DropdownOpenState.None;
                        SyncMapToActiveAssignment(zoomIntoRegion: true);
                        RebuildLeftHalfUI();
                        RebuildRightHalfUI();
                    };

                    tx += tabW + 2f;
                }

                if (totalPages > 1)
                {
                    Button nextPageTab = DaggerfallUI.AddButton(new Vector2(123, y), new Vector2(20, 12), leftHalfPanel);
                    nextPageTab.BackgroundTexture = ironBtnTex;
                    TextLabel npL = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), nextPageTab);
                    npL.Text = ">>";
                    npL.TextScale = 0.70f;
                    npL.HorizontalAlignment = HorizontalAlignment.Center;
                    nextPageTab.OnMouseClick += (s, e) =>
                    {
                        playerTabPage = (playerTabPage + 1) % totalPages;
                        RebuildLeftHalfUI();
                    };
                }
                y += 14f;
            }

            CampaignSpawnAssignmentDTO activeAssign = GetActiveAssignment();
            LobbyPlayerDTO activePlayer = (!sameLocationForAll && lobbyPlayers.Count > 0)
                ? lobbyPlayers[Mathf.Clamp(selectedPlayerTabIndex, 0, lobbyPlayers.Count - 1)]
                : null;
            bool isSelectedNewChar = activePlayer != null && activePlayer.selectionMode == 1;
            if (isSelectedNewChar && activeAssign.useSaveLocation)
                activeAssign.useSaveLocation = false;

            // Origin Toggle: Map Town vs Character Savegame
            Button originBtn = DaggerfallUI.AddButton(new Vector2(4, y), new Vector2(139, 12), leftHalfPanel);
            if (isSelectedNewChar)
            {
                originBtn.BackgroundTexture = ironBtnTex;
                TextLabel origLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), originBtn);
                origLbl.Text = "ORIGIN: MAP TOWN (NEW CHAR)";
                origLbl.TextColor = DarkFantasyPixelArtTheme.TextMuted;
                origLbl.TextScale = 0.70f;
                origLbl.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else
            {
                originBtn.BackgroundTexture = activeAssign.useSaveLocation ? emeraldBtnTex : goldBtnTex;
                TextLabel origLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), originBtn);
                origLbl.Text = sameLocationForAll
                    ? (activeAssign.useSaveLocation ? "ORIGIN: SAVEGAME (SAVED)" : "ORIGIN: MAP TOWN (ALL)")
                    : (activeAssign.useSaveLocation ? "ORIGIN: SAVEGAME [SWAP]" : "ORIGIN: MAP TOWN [SWAP]");
                origLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
                origLbl.TextScale = 0.72f;
                origLbl.HorizontalAlignment = HorizontalAlignment.Center;
                originBtn.OnMouseClick += (s, e) =>
                {
                    bool nextUseSave = !activeAssign.useSaveLocation;
                    activeAssign.useSaveLocation = nextUseSave;
                    if (sameLocationForAll)
                    {
                        foreach (var p in lobbyPlayers)
                        {
                            if (perPlayerAssignments.TryGetValue(p.connectionId, out CampaignSpawnAssignmentDTO dto) && dto != null)
                                dto.useSaveLocation = p.selectionMode == 1 ? false : nextUseSave;
                        }
                    }
                    openDropdown = DropdownOpenState.None;
                    DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
                    RebuildLeftHalfUI();
                    RedrawMapOverlay(true);
                };
            }
            y += 14f;

            if (activeAssign.useSaveLocation)
            {
                // Savegame Origin Summary Card
                Panel saveCard = new Panel();
                saveCard.Position = new Vector2(4, y);
                saveCard.Size = new Vector2(139, 68);
                saveCard.BackgroundTexture = parchmentTex;
                saveCard.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
                leftHalfPanel.Components.Add(saveCard);

                string targetLabel = sameLocationForAll
                    ? "Target: Saved Heroes"
                    : $"Hero: {Truncate(!string.IsNullOrEmpty(activePlayer.characterName) ? activePlayer.characterName : activePlayer.playerName, 18)}";

                bool anyNewCharInParty = false;
                if (sameLocationForAll)
                {
                    foreach (var p in lobbyPlayers)
                    {
                        if (p.selectionMode == 1) { anyNewCharInParty = true; break; }
                    }
                }

                AddParchmentText(targetLabel, new Vector2(6, 5), saveCard, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);
                AddParchmentText("Origin: Character Savegame", new Vector2(6, 15), saveCard, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);
                AddParchmentText("Resumes last saved position", new Vector2(6, 26), saveCard, 0.70f, DarkFantasyPixelArtTheme.ParchmentBorder);
                if (sameLocationForAll && anyNewCharInParty)
                    AddParchmentText($"New chars: {Truncate(activeAssign.locationName, 15)}", new Vector2(6, 37), saveCard, 0.68f, DarkFantasyPixelArtTheme.ParchmentInk);
                else
                    AddParchmentText("No map teleport on launch.", new Vector2(6, 37), saveCard, 0.68f, DarkFantasyPixelArtTheme.ParchmentBorder);
                AddParchmentText("Tip: Click any town on the", new Vector2(6, 48), saveCard, 0.66f, DarkFantasyPixelArtTheme.ParchmentBorder);
                AddParchmentText("map to assign a map spawn.", new Vector2(6, 56), saveCard, 0.66f, DarkFantasyPixelArtTheme.ParchmentBorder);

                Button pickMapBtn = DaggerfallUI.AddButton(new Vector2(4, y + 72f), new Vector2(139, 13), leftHalfPanel);
                pickMapBtn.BackgroundTexture = goldBtnTex;
                TextLabel pmLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), pickMapBtn);
                pmLbl.Text = "ASSIGN MAP TOWN INSTEAD";
                pmLbl.TextScale = 0.72f;
                pmLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
                pmLbl.HorizontalAlignment = HorizontalAlignment.Center;
                pickMapBtn.OnMouseClick += (s, e) =>
                {
                    activeAssign.useSaveLocation = false;
                    if (sameLocationForAll)
                    {
                        foreach (var p in lobbyPlayers)
                        {
                            if (perPlayerAssignments.TryGetValue(p.connectionId, out CampaignSpawnAssignmentDTO dto) && dto != null)
                                dto.useSaveLocation = false;
                        }
                    }
                    RebuildLeftHalfUI();
                    RedrawMapOverlay(true);
                };
                return;
            }

            // REGION Dropdown Button
            TextLabel regHeader = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(5, y), "REGION:", leftHalfPanel);
            regHeader.TextColor = DarkFantasyPixelArtTheme.TextGold;
            regHeader.TextScale = 0.72f;
            y += 7f;

            Button regionDropBtn = DaggerfallUI.AddButton(new Vector2(4, y), new Vector2(139, 12), leftHalfPanel);
            regionDropBtn.BackgroundTexture = openDropdown == DropdownOpenState.Region ? goldBtnTex : ironBtnTex;
            TextLabel regValLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(5, 2), regionDropBtn);
            regValLbl.Text = $"{Truncate(activeAssign.regionName, 20)}   {(openDropdown == DropdownOpenState.Region ? "^" : "v")}";
            regValLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            regValLbl.TextScale = 0.76f;
            regionDropBtn.OnMouseClick += (s, e) =>
            {
                openDropdown = openDropdown == DropdownOpenState.Region ? DropdownOpenState.None : DropdownOpenState.Region;
                RebuildLeftHalfUI();
            };
            y += 14f;

            if (openDropdown == DropdownOpenState.Region)
            {
                BuildRegionDropdownList(y, activeAssign.regionIndex);
                return;
            }

            // SETTLEMENT (City / Town / Village) Dropdown Button
            TextLabel townHeader = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(5, y), "CITY / TOWN (EXTERIOR):", leftHalfPanel);
            townHeader.TextColor = DarkFantasyPixelArtTheme.TextGold;
            townHeader.TextScale = 0.72f;
            y += 7f;

            Button townDropBtn = DaggerfallUI.AddButton(new Vector2(4, y), new Vector2(139, 12), leftHalfPanel);
            townDropBtn.BackgroundTexture = openDropdown == DropdownOpenState.Settlement ? goldBtnTex : ironBtnTex;
            TextLabel townValLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(5, 2), townDropBtn);
            townValLbl.Text = $"{Truncate(activeAssign.locationName, 20)}   {(openDropdown == DropdownOpenState.Settlement ? "^" : "v")}";
            townValLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            townValLbl.TextScale = 0.76f;
            townDropBtn.OnMouseClick += (s, e) =>
            {
                openDropdown = openDropdown == DropdownOpenState.Settlement ? DropdownOpenState.None : DropdownOpenState.Settlement;
                RebuildLeftHalfUI();
            };
            y += 14f;

            if (openDropdown == DropdownOpenState.Settlement)
            {
                BuildSettlementDropdownList(y, activeAssign);
                return;
            }

            // Parchment Summary Card for Active Assignment
            Panel summaryCard = new Panel();
            summaryCard.Position = new Vector2(4, y);
            summaryCard.Size = new Vector2(139, 46);
            summaryCard.BackgroundTexture = parchmentTex;
            summaryCard.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
            leftHalfPanel.Components.Add(summaryCard);

            string mapTargetLabel = sameLocationForAll
                ? "Target: Entire Party"
                : $"Hero: {Truncate(!string.IsNullOrEmpty(activePlayer.characterName) ? activePlayer.characterName : activePlayer.playerName, 18)}";

            AddParchmentText(mapTargetLabel, new Vector2(6, 4), summaryCard, 0.72f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentText($"Region: {Truncate(activeAssign.regionName, 18)}", new Vector2(6, 13), summaryCard, 0.72f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentText($"Town:   {Truncate(activeAssign.locationName, 18)}", new Vector2(6, 22), summaryCard, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentText($"Coords: ({activeAssign.mapPixelX}, {activeAssign.mapPixelY}) Ext.", new Vector2(6, 33), summaryCard, 0.68f, DarkFantasyPixelArtTheme.ParchmentBorder);

            // Quick Random Town Button below summary card
            Button randTownBtn = DaggerfallUI.AddButton(new Vector2(4, 138), new Vector2(139, 12), leftHalfPanel);
            randTownBtn.BackgroundTexture = ironBtnTex;
            TextLabel rtLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), randTownBtn);
            rtLbl.Text = "RANDOM TOWN IN REGION";
            rtLbl.TextScale = 0.72f;
            rtLbl.TextColor = DarkFantasyPixelArtTheme.TextGold;
            rtLbl.HorizontalAlignment = HorizontalAlignment.Center;
            randTownBtn.OnMouseClick += (s, e) =>
            {
                if (regionsByIndex.TryGetValue(activeAssign.regionIndex, out RegionEntry reg) && reg.settlements.Count > 0)
                {
                    SettlementInfo pick = reg.settlements[UnityEngine.Random.Range(0, reg.settlements.Count)];
                    SetActiveAssignment(pick);
                    SyncMapToActiveAssignment(zoomIntoRegion: true);
                    RebuildLeftHalfUI();
                    RebuildRightHalfUI();
                }
            };
        }

        private void BuildRegionDropdownList(float y, int currentRegionIdx)
        {
            Panel dropBox = new Panel();
            dropBox.Position = new Vector2(4, y);
            dropBox.Size = new Vector2(139, 150 - y);
            dropBox.BackgroundColor = new Color32(10, 9, 14, 248);
            dropBox.Outline.Enabled = true;
            dropBox.Outline.Color = DarkFantasyPixelArtTheme.GoldHighlight;
            leftHalfPanel.Components.Add(dropBox);

            ListBox lb = new ListBox();
            lb.Position = new Vector2(3, 3);
            lb.Size = new Vector2(133, dropBox.Size.y - 6);
            lb.RowsDisplayed = Mathf.Max(6, (int)((dropBox.Size.y - 6) / 8f));
            lb.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            lb.SelectedTextColor = DarkFantasyPixelArtTheme.GoldBright;
            dropBox.Components.Add(lb);

            int selIdx = 0;
            for (int i = 0; i < availableRegions.Count; i++)
            {
                lb.AddItem($"{availableRegions[i].regionName} ({availableRegions[i].settlements.Count})");
                if (availableRegions[i].regionIndex == currentRegionIdx)
                    selIdx = i;
            }
            if (availableRegions.Count > 0)
                lb.SelectIndex(selIdx);

            lb.OnSelectItem += () =>
            {
                int idx = lb.SelectedIndex;
                if (idx >= 0 && idx < availableRegions.Count)
                {
                    RegionEntry chosen = availableRegions[idx];
                    if (chosen.settlements.Count > 0)
                    {
                        SetActiveAssignment(chosen.settlements[0]);
                        openDropdown = DropdownOpenState.None;
                        SyncMapToActiveAssignment(zoomIntoRegion: true);
                        RebuildLeftHalfUI();
                        RebuildRightHalfUI();
                    }
                }
            };
        }

        private void BuildSettlementDropdownList(float y, CampaignSpawnAssignmentDTO activeAssign)
        {
            Panel dropBox = new Panel();
            dropBox.Position = new Vector2(4, y);
            dropBox.Size = new Vector2(139, 150 - y);
            dropBox.BackgroundColor = new Color32(10, 9, 14, 248);
            dropBox.Outline.Enabled = true;
            dropBox.Outline.Color = DarkFantasyPixelArtTheme.GoldHighlight;
            leftHalfPanel.Components.Add(dropBox);

            ListBox lb = new ListBox();
            lb.Position = new Vector2(3, 3);
            lb.Size = new Vector2(133, dropBox.Size.y - 6);
            lb.RowsDisplayed = Mathf.Max(5, (int)((dropBox.Size.y - 6) / 8f));
            lb.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            lb.SelectedTextColor = DarkFantasyPixelArtTheme.GoldBright;
            dropBox.Components.Add(lb);

            if (!regionsByIndex.TryGetValue(activeAssign.regionIndex, out RegionEntry reg))
                return;

            int selIdx = 0;
            for (int i = 0; i < reg.settlements.Count; i++)
            {
                SettlementInfo s = reg.settlements[i];
                lb.AddItem($"{s.locationName} [{s.TypeShortTag}]");
                if (s.mapIndex == activeAssign.mapIndex)
                    selIdx = i;
            }
            if (reg.settlements.Count > 0)
                lb.SelectIndex(selIdx);

            lb.OnSelectItem += () =>
            {
                int idx = lb.SelectedIndex;
                if (idx >= 0 && idx < reg.settlements.Count)
                {
                    SetActiveAssignment(reg.settlements[idx]);
                    openDropdown = DropdownOpenState.None;
                    SyncMapToActiveAssignment(zoomIntoRegion: true);
                    RebuildLeftHalfUI();
                    RebuildRightHalfUI();
                }
            };
        }

        #endregion

        #region Right Half UI (Interactive Map)

        private void SyncMapToActiveAssignment(bool zoomIntoRegion)
        {
            CampaignSpawnAssignmentDTO assign = GetActiveAssignment();
            mapRegionIndex = assign.regionIndex;
            currentRegionMapNames = GetRegionMapNames(mapRegionIndex);
            mapTileIndex = FindBestTileForCoordinates(mapRegionIndex, assign.mapPixelX, assign.mapPixelY);
            isRegionZoomView = zoomIntoRegion;
        }

        private int FindBestTileForCoordinates(int regionIdx, int mapX, int mapY)
        {
            string[] names = GetRegionMapNames(regionIdx);
            if (names.Length <= 1) return 0;

            float scale = regionIdx == BetonyRegionIndex ? 4f : 1f;
            for (int i = 0; i < names.Length; i++)
            {
                if (regionOffsetLookup.TryGetValue(names[i], out Vector2 origin))
                {
                    float lx = (mapX - origin.x) * scale;
                    float ly = (mapY - origin.y) * scale;
                    if (lx >= 0 && lx < 320 && ly >= 0 && ly < 160)
                        return i;
                }
            }
            return 0;
        }

        private void RebuildRightHalfUI()
        {
            rightHalfPanel.Components.Clear();

            // Map mode toggle buttons
            Button worldBtn = DaggerfallUI.AddButton(new Vector2(3, 4), new Vector2(56, 12), rightHalfPanel);
            worldBtn.BackgroundTexture = !isRegionZoomView ? goldBtnTex : ironBtnTex;
            TextLabel wLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), worldBtn);
            wLbl.Text = "ILIAC BAY";
            wLbl.TextScale = 0.70f;
            wLbl.TextColor = !isRegionZoomView ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            wLbl.HorizontalAlignment = HorizontalAlignment.Center;
            worldBtn.OnMouseClick += (s, e) =>
            {
                isRegionZoomView = false;
                RebuildRightHalfUI();
            };

            Button regBtn = DaggerfallUI.AddButton(new Vector2(61, 4), new Vector2(56, 12), rightHalfPanel);
            regBtn.BackgroundTexture = isRegionZoomView ? goldBtnTex : ironBtnTex;
            TextLabel rLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), regBtn);
            rLbl.Text = "REGION MAP";
            rLbl.TextScale = 0.70f;
            rLbl.TextColor = isRegionZoomView ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            rLbl.HorizontalAlignment = HorizontalAlignment.Center;
            regBtn.OnMouseClick += (s, e) =>
            {
                SyncMapToActiveAssignment(zoomIntoRegion: true);
                RebuildRightHalfUI();
            };

            // Multi-tile switcher for large regions
            if (isRegionZoomView && currentRegionMapNames.Length > 1)
            {
                Button tileBtn = DaggerfallUI.AddButton(new Vector2(119, 4), new Vector2(28, 12), rightHalfPanel);
                tileBtn.BackgroundTexture = ironBtnTex;
                TextLabel tLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), tileBtn);
                tLbl.Text = $"{mapTileIndex + 1}/{currentRegionMapNames.Length}>";
                tLbl.TextScale = 0.66f;
                tLbl.HorizontalAlignment = HorizontalAlignment.Center;
                tileBtn.OnMouseClick += (s, e) =>
                {
                    mapTileIndex = (mapTileIndex + 1) % currentRegionMapNames.Length;
                    RebuildRightHalfUI();
                };
            }

            // Current map header label
            string regTitle = regionsByIndex.TryGetValue(mapRegionIndex, out RegionEntry re) ? re.regionName : "Iliac Bay";
            mapHeaderLabel = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(4, 18),
                isRegionZoomView ? $"Map: {regTitle} (Click town)" : "Map: Iliac Bay (Click region)", rightHalfPanel);
            mapHeaderLabel.TextColor = DarkFantasyPixelArtTheme.TextGold;
            mapHeaderLabel.TextScale = 0.72f;

            // Interactive map frame
            mapBasePanel = new Panel();
            mapBasePanel.Position = new Vector2(3, 27);
            mapBasePanel.Size = new Vector2(144, 116);
            mapBasePanel.Outline.Enabled = true;
            mapBasePanel.Outline.Color = DarkFantasyPixelArtTheme.GoldHighlight;
            mapBasePanel.BackgroundColor = new Color32(12, 16, 26, 255);
            mapBasePanel.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
            rightHalfPanel.Components.Add(mapBasePanel);

            if (isRegionZoomView && currentRegionMapNames.Length > 0)
            {
                string mapName = currentRegionMapNames[Mathf.Clamp(mapTileIndex, 0, currentRegionMapNames.Length - 1)];
                mapBasePanel.BackgroundTexture = GetRegionTexture(mapName) ?? overworldTexture;
            }
            else
            {
                mapBasePanel.BackgroundTexture = overworldTexture;
            }

            // Transparent pixel overlay for settlement dots & party markers
            mapOverlayPanel = new Panel();
            mapOverlayPanel.Position = Vector2.zero;
            mapOverlayPanel.Size = new Vector2(144, 116);
            mapOverlayPanel.BackgroundTexture = mapOverlayTexture;
            mapOverlayPanel.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
            mapOverlayPanel.OnMouseClick += OnInteractiveMapClicked;
            mapBasePanel.Components.Add(mapOverlayPanel);

            // Hover / Legend line
            mapHoverLabel = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(4, 145),
                "Gold=City  Amber=Town  White=Village", rightHalfPanel);
            mapHoverLabel.TextColor = DarkFantasyPixelArtTheme.TextMuted;
            mapHoverLabel.TextScale = 0.68f;

            RedrawMapOverlay(true);
        }

        private void OnInteractiveMapClicked(BaseScreenComponent sender, Vector2 localPos)
        {
            float nx = Mathf.Clamp01(localPos.x / Mathf.Max(1f, mapOverlayPanel.Size.x));
            float ny = Mathf.Clamp01(localPos.y / Mathf.Max(1f, mapOverlayPanel.Size.y));

            if (!isRegionZoomView)
            {
                // Click on Iliac Bay overworld map -> resolve region from regionPickerBitmap (320x200)
                if (regionPickerBitmap != null && regionPickerBitmap.Data != null)
                {
                    int bx = Mathf.Clamp((int)(nx * regionPickerBitmap.Width), 0, regionPickerBitmap.Width - 1);
                    int by = Mathf.Clamp((int)(ny * regionPickerBitmap.Height), 0, regionPickerBitmap.Height - 1);
                    int offset = by * regionPickerBitmap.Width + bx;
                    if (offset >= 0 && offset < regionPickerBitmap.Data.Length)
                    {
                        int pickedRegion = regionPickerBitmap.Data[offset] - 128;
                        if (regionsByIndex.TryGetValue(pickedRegion, out RegionEntry reg) && reg.settlements.Count > 0)
                        {
                            SetActiveAssignment(reg.settlements[0]);
                            openDropdown = DropdownOpenState.None;
                            SyncMapToActiveAssignment(zoomIntoRegion: true);
                            DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
                            RebuildLeftHalfUI();
                            RebuildRightHalfUI();
                        }
                    }
                }
                return;
            }

            // Click on Region Map -> find nearest exterior settlement dot
            if (!regionsByIndex.TryGetValue(mapRegionIndex, out RegionEntry region))
                return;

            SettlementInfo nearest = FindNearestSettlementOnCurrentTile(region, nx, ny, 14f);
            if (nearest != null)
            {
                SetActiveAssignment(nearest);
                openDropdown = DropdownOpenState.None;
                DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
                RebuildLeftHalfUI();
                RedrawMapOverlay(true);
            }
        }

        private void UpdateMapHoverReadout()
        {
            if (mapHoverLabel == null || mapOverlayPanel == null)
                return;

            Vector2 mp = mapOverlayPanel.ScaledMousePosition;
            if (mp.x < 0 || mp.y < 0 || mp.x > mapOverlayPanel.Size.x || mp.y > mapOverlayPanel.Size.y)
                return;

            float nx = mp.x / Mathf.Max(1f, mapOverlayPanel.Size.x);
            float ny = mp.y / Mathf.Max(1f, mapOverlayPanel.Size.y);

            if (!isRegionZoomView)
            {
                if (regionPickerBitmap != null && regionPickerBitmap.Data != null)
                {
                    int bx = Mathf.Clamp((int)(nx * regionPickerBitmap.Width), 0, regionPickerBitmap.Width - 1);
                    int by = Mathf.Clamp((int)(ny * regionPickerBitmap.Height), 0, regionPickerBitmap.Height - 1);
                    int offset = by * regionPickerBitmap.Width + bx;
                    if (offset >= 0 && offset < regionPickerBitmap.Data.Length)
                    {
                        int rIdx = regionPickerBitmap.Data[offset] - 128;
                        if (regionsByIndex.TryGetValue(rIdx, out RegionEntry re))
                        {
                            mapHoverLabel.Text = $"Click to zoom: {re.regionName} ({re.settlements.Count} towns)";
                            mapHoverLabel.TextColor = DarkFantasyPixelArtTheme.TextGold;
                            return;
                        }
                    }
                }
                mapHoverLabel.Text = "Click any region on the Iliac Bay map";
                mapHoverLabel.TextColor = DarkFantasyPixelArtTheme.TextMuted;
            }
            else if (regionsByIndex.TryGetValue(mapRegionIndex, out RegionEntry reg))
            {
                SettlementInfo nearest = FindNearestSettlementOnCurrentTile(reg, nx, ny, 12f);
                if (nearest != null)
                {
                    mapHoverLabel.Text = $"Click: {nearest.locationName} [{nearest.TypeShortTag}]";
                    mapHoverLabel.TextColor = DarkFantasyPixelArtTheme.TextReadyGreen;
                }
                else
                {
                    mapHoverLabel.Text = "Gold=City  Amber=Town  White=Village";
                    mapHoverLabel.TextColor = DarkFantasyPixelArtTheme.TextMuted;
                }
            }
        }

        private SettlementInfo FindNearestSettlementOnCurrentTile(RegionEntry reg, float nx, float ny, float maxOverlayDistPx)
        {
            if (reg == null || currentRegionMapNames.Length == 0)
                return null;

            string mapName = currentRegionMapNames[Mathf.Clamp(mapTileIndex, 0, currentRegionMapNames.Length - 1)];
            if (!regionOffsetLookup.TryGetValue(mapName, out Vector2 origin))
                return null;

            float scale = reg.regionIndex == BetonyRegionIndex ? 4f : 1f;
            float clickX = nx * 144f;
            float clickY = ny * 116f;

            SettlementInfo best = null;
            float bestDistSq = maxOverlayDistPx * maxOverlayDistPx;

            foreach (SettlementInfo s in reg.settlements)
            {
                float fx = (s.mapPixelX - origin.x) * scale;
                float fy = (s.mapPixelY - origin.y) * scale;
                if (fx < 0 || fx >= 320 || fy < 0 || fy >= 160)
                    continue;

                float ox = (fx / 320f) * 144f;
                float oy = (fy / 160f) * 116f;
                float dx = ox - clickX;
                float dy = oy - clickY;
                float dSq = dx * dx + dy * dy;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = s;
                }
            }

            return best;
        }

        private void RedrawMapOverlay(bool pulseBright)
        {
            if (mapOverlayTexture == null || mapOverlayBuffer == null)
                return;

            Array.Clear(mapOverlayBuffer, 0, mapOverlayBuffer.Length);

            int w = 144;
            int h = 116;

            if (!isRegionZoomView)
            {
                // Draw party pins on Iliac Bay overworld (1000 x 500 map pixels)
                DrawPartyMarkers(w, h, (int mapX, int mapY, out int ox, out int oy) =>
                {
                    ox = Mathf.Clamp((int)((mapX / (float)MapsFile.MaxMapPixelX) * w), 2, w - 3);
                    oy = Mathf.Clamp((int)((mapY / (float)MapsFile.MaxMapPixelY) * h), 2, h - 3);
                    return true;
                }, pulseBright);
            }
            else if (regionsByIndex.TryGetValue(mapRegionIndex, out RegionEntry reg) && currentRegionMapNames.Length > 0)
            {
                string mapName = currentRegionMapNames[Mathf.Clamp(mapTileIndex, 0, currentRegionMapNames.Length - 1)];
                if (regionOffsetLookup.TryGetValue(mapName, out Vector2 origin))
                {
                    float scale = reg.regionIndex == BetonyRegionIndex ? 4f : 1f;

                    // Plot all exterior settlements in this region tile
                    foreach (SettlementInfo s in reg.settlements)
                    {
                        float fx = (s.mapPixelX - origin.x) * scale;
                        float fy = (s.mapPixelY - origin.y) * scale;
                        if (fx < 0 || fx >= 320 || fy < 0 || fy >= 160)
                            continue;

                        int ox = Mathf.Clamp((int)((fx / 320f) * w), 1, w - 2);
                        int oy = Mathf.Clamp((int)((fy / 160f) * h), 1, h - 2);

                        Color32 dotCol;
                        int radius;
                        if (s.locationType == DFRegion.LocationTypes.TownCity)
                        {
                            dotCol = new Color32(255, 215, 95, 255);
                            radius = 1;
                        }
                        else if (s.locationType == DFRegion.LocationTypes.TownHamlet)
                        {
                            dotCol = new Color32(235, 145, 70, 255);
                            radius = 1;
                        }
                        else
                        {
                            dotCol = new Color32(215, 210, 195, 255);
                            radius = 0;
                        }

                        DrawOutlinedDot(w, h, ox, oy, radius, dotCol);
                    }

                    // Plot party markers located in this region tile
                    DrawPartyMarkers(w, h, (int mapX, int mapY, out int ox, out int oy) =>
                    {
                        float fx = (mapX - origin.x) * scale;
                        float fy = (mapY - origin.y) * scale;
                        if (fx < 0 || fx >= 320 || fy < 0 || fy >= 160)
                        {
                            ox = 0; oy = 0;
                            return false;
                        }
                        ox = Mathf.Clamp((int)((fx / 320f) * w), 3, w - 4);
                        oy = Mathf.Clamp((int)((fy / 160f) * h), 3, h - 4);
                        return true;
                    }, pulseBright);
                }
            }

            mapOverlayTexture.SetPixels32(mapOverlayBuffer);
            mapOverlayTexture.Apply();
        }

        private delegate bool MapProjector(int mapX, int mapY, out int ox, out int oy);

        private void DrawPartyMarkers(int w, int h, MapProjector projector, bool pulseBright)
        {
            if (sameLocationForAll)
            {
                if (sharedAssignment != null && !sharedAssignment.useSaveLocation && projector(sharedAssignment.mapPixelX, sharedAssignment.mapPixelY, out int ox, out int oy))
                {
                    DrawPinMarker(w, h, ox, oy, PlayerMarkerColors[0], isSelected: true, pulseBright: pulseBright);
                }
                return;
            }

            // Draw non-selected heroes first, then active hero on top (skip heroes using their Savegame location)
            for (int i = 0; i < lobbyPlayers.Count; i++)
            {
                if (i == selectedPlayerTabIndex) continue;
                if (perPlayerAssignments.TryGetValue(lobbyPlayers[i].connectionId, out CampaignSpawnAssignmentDTO dto) && dto != null)
                {
                    if (dto.useSaveLocation && lobbyPlayers[i].selectionMode != 1) continue;
                    if (projector(dto.mapPixelX, dto.mapPixelY, out int ox, out int oy))
                        DrawPinMarker(w, h, ox, oy, PlayerMarkerColors[i % PlayerMarkerColors.Length], isSelected: false, pulseBright: false);
                }
            }

            CampaignSpawnAssignmentDTO active = GetActiveAssignment();
            bool activeUsesSave = active != null && active.useSaveLocation
                && (lobbyPlayers.Count == 0 || lobbyPlayers[Mathf.Clamp(selectedPlayerTabIndex, 0, lobbyPlayers.Count - 1)].selectionMode != 1);
            if (active != null && !activeUsesSave && projector(active.mapPixelX, active.mapPixelY, out int aox, out int aoy))
            {
                Color32 col = PlayerMarkerColors[selectedPlayerTabIndex % PlayerMarkerColors.Length];
                DrawPinMarker(w, h, aox, aoy, col, isSelected: true, pulseBright: pulseBright);
            }
        }

        private void DrawOutlinedDot(int w, int h, int cx, int cy, int r, Color32 color)
        {
            Color32 outline = new Color32(10, 8, 12, 220);
            for (int dy = -r - 1; dy <= r + 1; dy++)
            {
                for (int dx = -r - 1; dx <= r + 1; dx++)
                {
                    int x = cx + dx;
                    int y = cy + dy;
                    if (x < 0 || x >= w || y < 0 || y >= h) continue;
                    bool isInner = Mathf.Abs(dx) <= r && Mathf.Abs(dy) <= r;
                    SetOverlayPixelTopDown(w, h, x, y, isInner ? color : outline);
                }
            }
        }

        private void DrawPinMarker(int w, int h, int cx, int cy, Color32 color, bool isSelected, bool pulseBright)
        {
            Color32 dark = new Color32(10, 8, 12, 255);
            Color32 ring = (isSelected && pulseBright) ? new Color32(255, 255, 255, 255) : color;
            int outerR = isSelected ? 4 : 3;

            for (int dy = -outerR; dy <= outerR; dy++)
            {
                for (int dx = -outerR; dx <= outerR; dx++)
                {
                    int dist = Mathf.Abs(dx) + Mathf.Abs(dy);
                    if (dist > outerR) continue;
                    int x = cx + dx;
                    int y = cy + dy;
                    if (x < 0 || x >= w || y < 0 || y >= h) continue;

                    if (dist == outerR)
                        SetOverlayPixelTopDown(w, h, x, y, dark);
                    else if (dist == outerR - 1)
                        SetOverlayPixelTopDown(w, h, x, y, ring);
                    else
                        SetOverlayPixelTopDown(w, h, x, y, color);
                }
            }
        }

        private void SetOverlayPixelTopDown(int w, int h, int x, int yTopDown, Color32 col)
        {
            int yTex = h - 1 - yTopDown;
            if (yTex < 0 || yTex >= h || x < 0 || x >= w) return;
            mapOverlayBuffer[yTex * w + x] = col;
        }

        #endregion

        #region Bottom Bar & Confirmation

        private void BuildBottomActionBar()
        {
            Button cancelBtn = DaggerfallUI.AddButton(new Vector2(6, 174), new Vector2(72, 13), mainPanel);
            cancelBtn.BackgroundTexture = crimsonBtnTex;
            TextLabel cLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), cancelBtn);
            cLbl.Text = "CANCEL";
            cLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            cLbl.TextScale = 0.80f;
            cLbl.HorizontalAlignment = HorizontalAlignment.Center;
            cancelBtn.OnMouseClick += (s, e) => CloseWindow();

            Button saveBackBtn = DaggerfallUI.AddButton(new Vector2(82, 174), new Vector2(106, 13), mainPanel);
            saveBackBtn.BackgroundTexture = goldBtnTex;
            TextLabel sbLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), saveBackBtn);
            sbLbl.Text = "SAVE SPAWN PLAN";
            sbLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            sbLbl.TextScale = 0.80f;
            sbLbl.HorizontalAlignment = HorizontalAlignment.Center;
            saveBackBtn.OnMouseClick += (s, e) =>
            {
                onConfirmed?.Invoke(BuildFinalConfig(), false);
                CloseWindow();
            };

            bool allReady = DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.AreAllLobbyPlayersReady(out _);
            Button launchBtn = DaggerfallUI.AddButton(new Vector2(192, 174), new Vector2(114, 13), mainPanel);
            launchBtn.BackgroundTexture = allReady ? emeraldBtnTex : ironBtnTex;
            TextLabel lLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), launchBtn);
            lLbl.Text = allReady ? "LAUNCH CAMPAIGN" : "WAIT FOR READY...";
            lLbl.TextColor = allReady ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextMuted;
            lLbl.TextScale = 0.80f;
            lLbl.HorizontalAlignment = HorizontalAlignment.Center;
            launchBtn.OnMouseClick += (s, e) =>
            {
                if (DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.AreAllLobbyPlayersReady(out _))
                {
                    onConfirmed?.Invoke(BuildFinalConfig(), true);
                    CloseWindow();
                }
            };
        }

        private CampaignStartConfigDTO BuildFinalConfig()
        {
            CampaignSpawnAssignmentDTO shared = sharedAssignment != null ? CloneAssignment(sharedAssignment, -1) : CreateDefaultAssignment(-1);
            List<CampaignSpawnAssignmentDTO> perPlayer = new List<CampaignSpawnAssignmentDTO>();
            bool allUseSave = lobbyPlayers.Count > 0;

            foreach (var p in lobbyPlayers)
            {
                CampaignSpawnAssignmentDTO sp = sameLocationForAll
                    ? CloneAssignment(shared, p.connectionId)
                    : (perPlayerAssignments.TryGetValue(p.connectionId, out CampaignSpawnAssignmentDTO existing) && existing != null
                        ? CloneAssignment(existing, p.connectionId)
                        : CloneAssignment(shared, p.connectionId));

                if (p.selectionMode == 1)
                    sp.useSaveLocation = false;

                if (!sp.useSaveLocation)
                    allUseSave = false;

                perPlayer.Add(sp);
            }

            if (lobbyPlayers.Count == 0)
                allUseSave = shared.useSaveLocation;

            return new CampaignStartConfigDTO
            {
                campaignMode = allUseSave ? 2 : 1,
                sameLocationForAll = sameLocationForAll,
                sharedSpawn = shared,
                perPlayerSpawns = perPlayer
            };
        }

        #endregion

        #region Helpers

        private void AddParchmentText(string text, Vector2 pos, Panel parent, float scale, Color color)
        {
            TextLabel lbl = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, pos, text, parent);
            lbl.TextColor = color;
            lbl.ShadowPosition = Vector2.zero;
            lbl.TextScale = scale;
        }

        private static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            if (s.Length <= max) return s;
            return s.Substring(0, Math.Max(1, max - 2)) + "..";
        }

        #endregion
    }
}
