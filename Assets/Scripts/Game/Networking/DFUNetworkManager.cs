// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity

using System;
using System.Collections.Generic;
using UnityEngine;
using Mirror;
using kcp2k;
using Wenzil.Console;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Utility;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.Serialization;
using DaggerfallWorkshop.Game.Weather;
using DaggerfallWorkshop.Game.Formulas;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Game.Questing;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallConnect.Save;
using DaggerfallConnect.FallExe;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Native NetworkManager for Daggerfall Unity.
    /// Manages server/client lifecycle, KCP transport configuration, and connected peer sessions.
    /// </summary>
    public class DFUNetworkManager : NetworkManager
    {
        #region Fields & Properties

        public static DFUNetworkManager Instance
        {
            get { return singleton as DFUNetworkManager; }
        }

        public static int LastCrimeConnId = 0;

        [Header("DFU Native Network Settings")]
        [Tooltip("Default port for KCP transport")]
        public ushort defaultPort = 7777;

        [Tooltip("Unified TTRPG Master Suite overlay (toggle via Ctrl+F11 or console command ttrpg_gui / dm_gui)")]
        public bool showTtrpgSuite = false;
        private Rect ttrpgSuiteRect = new Rect(140, 20, 780, 620);
        public int ttrpgSelectedTab = 0;
        public readonly string[] ttrpgTabNames = new string[]
        {
            "Red & Sesión",
            "Spawns & NPCs",
            "Mundo & Clima",
            "Quests & Diálogos",
            "Loot & Forja",
            "Party & DM",
            "Eventos & Justicia",
            "Clima & Calorías"
        };
        private Vector2 ttrpgSuiteScrollPos = Vector2.zero;

        [Tooltip("Show in-game network debug overlay (toggle via console command net_gui)")]
        public bool showDebugGui = false;

        [Tooltip("Show Dungeon Master (DM) enemy spawner overlay (toggle via console command dm_gui)")]
        public bool showDmGui = false;

        [Tooltip("Show DM Loot Spawner overlay (toggle via Ctrl+F12 or console command loot_gui)")]
        public bool showLootGui = false;
        private Rect lootWindowRect = new Rect(680, 10, 360, 560);
        private readonly List<DaggerfallLoot> spawnedLootContainers = new List<DaggerfallLoot>();

        [Tooltip("Show Quest Creator / Test Menu overlay (toggle via Ctrl+F7 or console command quest_gui)")]
        public bool showQuestGui = false;
        private Rect questWindowRect = new Rect(650, 20, 480, 650);
        private Vector2 questScrollPos = Vector2.zero;
        private string questInputName = "M0B00Y00";
        private string questInputFaction = "0";

        // Phase 10: Quest Creator Geolocation & Deterministic Seed state
        private int questCreatorMode = 0; // 0 = Cercanía (Local Town), 1 = Destino Remoto (Remote Province & Settlement)
        private int questSelectedRegionIndex = 17; // Default 17 = Daggerfall
        private string questTownSearchFilter = "";
        private string questCustomSeedText = "0";
        private int questSelectedSettlementIndex = 0;

        public struct SettlementItem
        {
            public string name;
            public DFRegion.LocationTypes type;
            public int locationIndex;
            public int mapPixelX;
            public int mapPixelY;
        }
        private readonly List<SettlementItem> cachedSettlements = new List<SettlementItem>();
        private int cachedSettlementRegionIndex = -1;

        private int selectedLootEnemyIndex = 0;
        private readonly MobileTypes[] lootEnemies = new MobileTypes[]
        {
            MobileTypes.Rat,
            MobileTypes.GiantBat,
            MobileTypes.SkeletalWarrior,
            MobileTypes.Zombie,
            MobileTypes.GrizzlyBear,
            MobileTypes.Thief,
            MobileTypes.Orc,
            MobileTypes.Giant,
            MobileTypes.Mummy,
            MobileTypes.Vampire,
            MobileTypes.Daedroth,
            MobileTypes.Knight_CityWatch
        };

        // P2P Interactive Player Menu & Map Sharing
        public bool showPlayerInteractionWindow = false;
        private Rect playerInteractionWindowRect = new Rect((Screen.width - 440) * 0.5f, (Screen.height - 340) * 0.5f, 440, 340);
        private NativePlayerPuppet interactionTargetPuppet = null;

        // Party Reputation Inspector state
        private int selectedRepPlayerIndex = 0;
        private readonly Dictionary<int, Dictionary<int, int>> remotePlayerReputations = new Dictionary<int, Dictionary<int, int>>();

        // Bilateral Trading System State
        public bool showTradeWindow = false;
        public bool showTradeInvitePrompt = false;
        private Rect tradeWindowRect = new Rect((Screen.width - 720) * 0.5f, (Screen.height - 560) * 0.5f, 720, 560);
        private Rect tradeInviteRect = new Rect((Screen.width - 420) * 0.5f, 120, 420, 185);
        private int activeTradePartnerConnId = -1;
        private string activeTradePartnerName = "";
        private NativePlayerPuppet activeTradePartnerPuppet = null;
        private float tradeInviteTimeout = 0f;
        private int pendingTradeInviteSenderConnId = -1;
        private string pendingTradeInviteSenderName = "";

        // DM Spell Teaching State
        private int selectedDmSpellTargetIndex = 0;
        private string dmSpellFilter = "";
        private Vector2 dmSpellListScrollPos;

        // Local trade offer state
        private int localTradeGold = 0;
        private readonly List<DaggerfallUnityItem> localTradeItems = new List<DaggerfallUnityItem>();
        private bool localTradeLocked = false;
        private bool localTradeAccepted = false;
        private Vector2 localOfferScrollPos;
        private Vector2 inventoryPickerScrollPos;
        private bool showInventoryPicker = false;

        // Remote partner trade offer state
        private int remoteTradeGold = 0;
        private readonly List<TradeItemDTO> remoteTradeItems = new List<TradeItemDTO>();
        private bool remoteTradeLocked = false;
        private bool remoteTradeAccepted = false;
        private Vector2 remoteOfferScrollPos;

        // Server authoritative pending commits
        private readonly Dictionary<int, MsgTradeCommit> serverPendingTradeCommits = new Dictionary<int, MsgTradeCommit>();

        /// <summary>
        /// True if any network, DM, loot, quest, player interaction, or trade debug overlay is open.
        /// </summary>
        public bool IsAnyGuiOpen => showTtrpgSuite || showDebugGui || showDmGui || showLootGui || showQuestGui || showPlayerInteractionWindow || showTradeWindow || showTradeInvitePrompt || showPrisonDilemmaWindow || showInfectionWindow || dmPendingEscapePrompt || (DMChatController.Instance != null && DMChatController.Instance.IsChatOpen) || (DMDiceTrayController.Instance != null && DMDiceTrayController.Instance.IsTrayOpen);

        private KcpTransport kcpTransport;

        /// <summary>
        /// Track active player connections on the server.
        /// </summary>
        public readonly HashSet<NetworkConnection> connectedClients = new HashSet<NetworkConnection>();
        private readonly HashSet<int> pendingArrestPrompts = new HashSet<int>();
        private readonly HashSet<int> clientLocallyKilledCivilians = new HashSet<int>();
        private readonly HashSet<int> activeCrimeConnections = new HashSet<int>();

        public bool HasActiveCrimes()
        {
            return activeCrimeConnections.Count > 0;
        }

        public void RegisterCrimeConnection(int connId)
        {
            activeCrimeConnections.Add(connId);
        }

        public void ClearCrimeConnection(int connId)
        {
            activeCrimeConnections.Remove(connId);
        }

        public void MarkCivilianLocallyKilled(int poolIndex)
        {
            if (poolIndex >= 0)
            {
                clientLocallyKilledCivilians.Add(poolIndex);
            }
        }

        /// <summary>
        /// Local player connection ID assigned by the server (Host is always 0).
        /// </summary>
        public int localConnectionId = 0;

        /// <summary>
        /// True if there are multiple active players in the session (host with clients or connected client).
        /// </summary>
        public bool HasMultiplePlayers => NetworkSession.IsActive && ((NetworkServer.active && (connectedPlayerProfiles.Count > 1 || connectedClients.Count > 0)) || (NetworkClient.active && !NetworkServer.active));

        [Header("Party Decision & Voting State")]
        private bool isVoteActive = false;
        private PartyVoteType currentVoteType = PartyVoteType.Rest;
        private VoteConsensusPolicy currentVotePolicy = VoteConsensusPolicy.Unanimous;
        private string currentVoteTitle = "";
        private string currentVoteDetails = "";
        private string currentVoteInitiator = "";
        private int currentVoteInitiatorConnId = -1;
        private float currentVoteTimer = 0f;
        private const float DefaultVoteTimeout = 60f;
        public bool isDmInvisible = false;
        private int dmEconomySelectedConnId = -1;
        private int dmForgeSelectedConnId = 0;
        public DMEntityMode currentDmEntityMode = DMEntityMode.PhysicalAvatar;
        public DMEntityMode CurrentDmEntityMode => currentDmEntityMode;
        public bool IsSpectatorSpirit => currentDmEntityMode == DMEntityMode.SpectatorSpirit;
        private readonly HashSet<ulong> expandedQuestDetails = new HashSet<ulong>();
        private readonly HashSet<int> currentVoteApprovedClients = new HashSet<int>();
        private DaggerfallPartyVoteWindow partyVoteWindow = null;
        private Dictionary<int, string> currentVoteMemberStatuses = new Dictionary<int, string>(); // connId -> "Yes" | "Pending" | "No"
        private bool localClientHasVoted = false;
        private int lastPartyVoteHotkeyFrame = -1;
        private float currentVoteBroadcastTimer = 0f;
        private const float VoteBroadcastInterval = 0.5f;

        public bool IsAwaitingLocalPartyVote => partyVoteWindow != null && !localClientHasVoted;

        public void NotifyPartyVoteHotkeyConsumed()
        {
            lastPartyVoteHotkeyFrame = Time.frameCount;
        }

        public bool HasActiveUnvotedPartyPrompt()
        {
            return IsAwaitingLocalPartyVote ||
                   Time.frameCount == lastPartyVoteHotkeyFrame ||
                   (DaggerfallUI.UIManager != null && DaggerfallUI.UIManager.TopWindow is DaggerfallPartyVoteWindow);
        }

        // Custom vote payload
        private int voteIntParam1 = 0;
        private int voteIntParam2 = 0;
        private bool voteBoolParam1 = false;
        private bool voteBoolParam2 = false;
        private string voteStringParam = "";
        private int currentVoteRequiredGold = 0;

        // Backwards compatibility aliases for legacy rest code
        private bool isRestVoteActive { get => isVoteActive; set => isVoteActive = value; }
        private int restVoteHours { get => voteIntParam1; set => voteIntParam1 = value; }
        private bool restVoteIsLoiter { get => voteBoolParam1; set => voteBoolParam1 = value; }
        private string restVoteInitiator { get => currentVoteInitiator; set => currentVoteInitiator = value; }
        private int restVoteInitiatorConnId { get => currentVoteInitiatorConnId; set => currentVoteInitiatorConnId = value; }
        private float restVoteTimer { get => currentVoteTimer; set => currentVoteTimer = value; }
        private float restVoteBroadcastTimer { get => currentVoteBroadcastTimer; set => currentVoteBroadcastTimer = value; }
        private HashSet<int> restVoteApprovedClients => currentVoteApprovedClients;
        private Dictionary<int, string> restVoteMemberStatuses => currentVoteMemberStatuses;

        private bool isPartyResting = false;
        public bool IsPartyResting => isPartyResting;
        private bool isPartyRestingBlackout = false;
        private int partyRestHours = 0;
        private bool partyRestIsLoiter = false;
        private GUIStyle blackoutStyle;

        [Header("World Time & Weather Sync")]
        private float worldTimeSyncTimer = 0f;
        private const float WorldTimeSyncInterval = 3.0f;
        private ulong lastBroadcastTimeInSeconds = 0;
        private Vector2 dmScrollPosition = Vector2.zero;
        private Vector2 dmLootScrollPosition = Vector2.zero;

        [Header("Town Population Sync")]
        private float populationSyncTimer = 0f;
        private const float PopulationSyncInterval = 0.35f;

        [Header("Magic & PvP Settings")]
        public static bool isPvpAllowed = false;

        [Header("Nametags & Visibility Settings")]
        public float nametagMaxDistance = 35f;

        #endregion

        #region Events

        public event Action OnServerStartedEvent;
        public event Action OnServerStoppedEvent;
        public event Action<NetworkConnection> OnClientConnectedToServerEvent;
        public event Action<NetworkConnection> OnClientDisconnectedFromServerEvent;
        public event Action OnClientConnectedToHostEvent;
        public event Action OnClientDisconnectedFromHostEvent;

        #endregion

        #region Initialization

        public override void Awake()
        {
            DFUNetworkSerializerBootstrap.EnsureInitialized();
            autoCreatePlayer = false;
            EnsureTransportConfigured();
            if (GetComponent<FreeCamController>() == null)
            {
                gameObject.AddComponent<FreeCamController>();
            }
            if (GetComponent<DMNpcController>() == null)
            {
                gameObject.AddComponent<DMNpcController>();
            }
            if (GetComponent<DMRtsPlacementController>() == null)
            {
                gameObject.AddComponent<DMRtsPlacementController>();
            }
            if (GetComponent<DMDiceTrayController>() == null)
            {
                gameObject.AddComponent<DMDiceTrayController>();
            }
            if (GetComponent<DMChatController>() == null)
            {
                gameObject.AddComponent<DMChatController>();
            }
            if (GetComponent<DFUModSyncController>() == null)
            {
                gameObject.AddComponent<DFUModSyncController>();
            }
            if (GetComponent<DFUPlayerLifecycleController>() == null)
            {
                gameObject.AddComponent<DFUPlayerLifecycleController>();
            }
            if (GetComponent<DFUWorldPropSyncController>() == null)
            {
                gameObject.AddComponent<DFUWorldPropSyncController>();
            }
            if (GetComponent<DMModAbilitiesController>() == null)
            {
                gameObject.AddComponent<DMModAbilitiesController>();
            }
            if (GetComponent<HandheldLightController>() == null)
            {
                gameObject.AddComponent<HandheldLightController>();
            }
            DMDiceTrayController.OnDiceRollCompleted += HandleDiceRollCompleted;
            DaggerfallActionDoor.OnDoorStateChanged += OnLocalDoorStateChanged;
            DaggerfallActionDoorSpecial.OnDoorStateChanged += OnLocalSpecialDoorStateChanged;
            PlayerEnterExit.OnPreTransition += HandleOnPreTransition;
            PlayerEnterExit.OnTransitionInterior += HandleOnTransitionInterior;
            PlayerEnterExit.OnTransitionExterior += HandleOnTransitionExterior;
            PlayerEnterExit.OnTransitionDungeonInterior += HandleOnTransitionDungeonInterior;
            PlayerEnterExit.OnTransitionDungeonExterior += HandleOnTransitionDungeonExterior;
            SaveLoadManager.OnLoad += HandleSaveLoadManagerOnLoad;
            StartGameBehaviour.OnStartGame += HandleStartGameBehaviourOnStartGame;
            base.Awake();
        }

        public override void OnDestroy()
        {
            DMDiceTrayController.OnDiceRollCompleted -= HandleDiceRollCompleted;
            DaggerfallActionDoor.OnDoorStateChanged -= OnLocalDoorStateChanged;
            DaggerfallActionDoorSpecial.OnDoorStateChanged -= OnLocalSpecialDoorStateChanged;
            PlayerEnterExit.OnPreTransition -= HandleOnPreTransition;
            PlayerEnterExit.OnTransitionInterior -= HandleOnTransitionInterior;
            PlayerEnterExit.OnTransitionExterior -= HandleOnTransitionExterior;
            PlayerEnterExit.OnTransitionDungeonInterior -= HandleOnTransitionDungeonInterior;
            PlayerEnterExit.OnTransitionDungeonExterior -= HandleOnTransitionDungeonExterior;
            SaveLoadManager.OnLoad -= HandleSaveLoadManagerOnLoad;
            StartGameBehaviour.OnStartGame -= HandleStartGameBehaviourOnStartGame;
            base.OnDestroy();
        }

        private void Update()
        {
            bool ctrlHeld = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                            Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand);
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool dmChord = ctrlHeld && shiftHeld;

            // DM Suite Toggle: Ctrl + Shift + F10 (or F11)
            if (dmChord && (Input.GetKeyDown(KeyCode.F10) || Input.GetKeyDown(KeyCode.F11)))
            {
                showTtrpgSuite = !showTtrpgSuite;
            }

            if (dmChord && Input.GetKeyDown(KeyCode.F12))
            {
                if (NetworkSession.IsServer || localLobbyIsDm)
                {
                    if (showTtrpgSuite && ttrpgSelectedTab == 4)
                        showTtrpgSuite = false;
                    else
                    {
                        showTtrpgSuite = true;
                        ttrpgSelectedTab = 4;
                    }
                }
            }

            if (dmChord && Input.GetKeyDown(KeyCode.F7))
            {
                if (NetworkSession.IsServer || localLobbyIsDm)
                {
                    if (showTtrpgSuite && ttrpgSelectedTab == 3)
                        showTtrpgSuite = false;
                    else
                    {
                        showTtrpgSuite = true;
                        ttrpgSelectedTab = 3;
                    }
                }
            }

            // DM Entity Mode / FreeCam Toggle: Ctrl + Shift + F8
            if (dmChord && Input.GetKeyDown(KeyCode.F8))
            {
                if (NetworkSession.IsServer || localLobbyIsDm)
                {
                    ToggleDmEntityMode();
                }
                else if (FreeCamController.Instance != null)
                {
                    FreeCamController.Instance.ToggleFreeCam();
                }
            }

            // DM Quick Tactical RTS Placement: Ctrl + Shift + R
            if (NetworkSession.IsServer || localLobbyIsDm || NetworkSession.IsSinglePlayer)
            {
                if (dmChord && Input.GetKeyDown(KeyCode.R))
                {
                    if (DMRtsPlacementController.Instance != null)
                    {
                        if (DMRtsPlacementController.Instance.IsPlacing)
                        {
                            DMRtsPlacementController.Instance.CancelPlacement();
                        }
                        else
                        {
                            if (showTtrpgSuite)
                                showTtrpgSuite = false;

                            MobileTypes curEnemy = GetCurrentSelectedDmEnemy();
                            DMRtsPlacementController.Instance.StartPlacement(curEnemy, dmSpawnHpMultiplier);
                        }
                    }
                }
            }

            // DM Quick Possess / Inhabit NPC under crosshair: Ctrl + Shift + H
            if (NetworkSession.IsServer || localLobbyIsDm || NetworkSession.IsSinglePlayer)
            {
                if (dmChord && Input.GetKeyDown(KeyCode.H))
                {
                    if (DMNpcController.Instance != null)
                    {
                        if (DMNpcController.Instance.IsPossessing)
                        {
                            DMNpcController.Instance.ReleasePossession();
                        }
                        else
                        {
                            if (showTtrpgSuite)
                                showTtrpgSuite = false;
                            DMNpcController.Instance.PossessTargetUnderCrosshair();
                        }
                    }
                }
            }

            // DM Quick Teleport in Physical Avatar mode: Ctrl + Shift + Left Click
            if ((NetworkSession.IsServer || localLobbyIsDm) && (FreeCamController.Instance == null || !FreeCamController.Instance.IsActive))
            {
                if (dmChord && Input.GetMouseButtonDown(0))
                {
                    if (GameManager.Instance != null && GameManager.Instance.MainCamera != null)
                    {
                        Ray ray = new Ray(GameManager.Instance.MainCamera.transform.position, GameManager.Instance.MainCamera.transform.forward);
                        if (Physics.Raycast(ray, out RaycastHit hit, 2000f))
                        {
                            Vector3 targetPos = hit.point + Vector3.up * 0.15f;
                            RelocateLocalPlayerToCamera(targetPos, GameManager.Instance.MainCamera.transform.eulerAngles.y);
                            DaggerfallUI.AddHUDText($"[DM Teleport] Teleported to ({hit.point.x:F1}, {hit.point.y:F1}, {hit.point.z:F1})");
                        }
                    }
                }
            }

            // Local Roleplay Sit Toggle: press 'X' in 3D world when no UI/chat/console is open
            UpdateLocalPlayerSitInput();

            if (showTtrpgSuite || showDebugGui || showDmGui || showLootGui || showQuestGui || showPlayerInteractionWindow || showTradeWindow || showTradeInvitePrompt)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (showTtrpgSuite && Input.GetKeyDown(KeyCode.Escape))
            {
                showTtrpgSuite = false;
            }

            if (showTradeInvitePrompt)
            {
                tradeInviteTimeout -= Time.deltaTime;
                if (tradeInviteTimeout <= 0f)
                {
                    showTradeInvitePrompt = false;
                    DaggerfallUI.AddHUDText("[Comercio] La solicitud de comercio ha expirado.");
                }
            }

            if (showTradeWindow)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    CancelTrade("Comercio cancelado por el jugador.");
                }
                else if (activeTradePartnerPuppet != null && activeTradePartnerPuppet.gameObject != null && GameManager.Instance.PlayerObject != null)
                {
                    float dist = Vector3.Distance(GameManager.Instance.PlayerObject.transform.position, activeTradePartnerPuppet.transform.position);
                    if (dist > 6.0f)
                    {
                        CancelTrade("Cancelado: El compañero se alejó demasiado.");
                    }
                }
            }

            if (showPlayerInteractionWindow)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.F))
                {
                    showPlayerInteractionWindow = false;
                }
                else if (interactionTargetPuppet == null || interactionTargetPuppet.gameObject == null)
                {
                    showPlayerInteractionWindow = false;
                }
                else if (GameManager.Instance.PlayerObject != null &&
                         Vector3.Distance(GameManager.Instance.PlayerObject.transform.position, interactionTargetPuppet.transform.position) > 4.5f)
                {
                    showPlayerInteractionWindow = false;
                }
            }
            else if (NetworkSession.IsActive && Input.GetKeyDown(KeyCode.F))
            {
                if (!IsAnyGuiOpen && (DaggerfallUI.UIManager == null || DaggerfallUI.UIManager.WindowCount == 0) && GUIUtility.keyboardControl == 0)
                {
                    TryInteractWithNearbyPlayer();
                }
            }

            UpdateDialogueBubbles(Time.deltaTime);

            if (NetworkSession.IsActive)
            {
                bool inWorld = IsInActive3DWorld();
                if (!inWorld)
                {
                    wasInActive3DWorld = false;
                    // In pre-game lobby (Title Screen), keep reliable lobby heartbeats active without spamming 3D transforms.
                    lobbyHeartbeatTimer += Time.deltaTime;
                    if (lobbyHeartbeatTimer >= 2.0f)
                    {
                        lobbyHeartbeatTimer = 0f;
                        if (NetworkServer.active)
                        {
                            BroadcastLobbyState();
                        }
                        else if (NetworkClient.isConnected)
                        {
                            SendLocalLobbyUpdate(includeManifestReport: false);
                        }
                    }
                }
                else
                {
                    if (!wasInActive3DWorld)
                    {
                        wasInActive3DWorld = true;
                        RefreshLocalAndRemotePuppetsAfterWorldLoad();
                    }
                    StreamLocalPlayerTransform();
                }

                if (NetworkServer.active && DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
                {
                    worldTimeSyncTimer += Time.deltaTime;
                    ulong currentSec = DaggerfallUnity.Instance.WorldTime.Now.ToSeconds();
                    long deltaSec = (long)currentSec - (long)lastBroadcastTimeInSeconds;
                    bool timeJump = lastBroadcastTimeInSeconds != 0 && (deltaSec < 0 || deltaSec > 15);

                    if (worldTimeSyncTimer >= WorldTimeSyncInterval || timeJump)
                    {
                        BroadcastWorldTime(timeJump);
                    }
                }

                if (NetworkServer.active)
                {
                    SyncTownPopulation(Time.deltaTime);
                }
            }

            if (isVoteActive && NetworkServer.active)
            {
                currentVoteTimer -= Time.deltaTime;
                if (currentVoteTimer <= 0)
                {
                    HandleVoteTimeout();
                }
                else
                {
                    currentVoteBroadcastTimer -= Time.deltaTime;
                    if (currentVoteBroadcastTimer <= 0f)
                    {
                        currentVoteBroadcastTimer = VoteBroadcastInterval;
                        BroadcastVoteUpdate();
                    }
                }
            }
        }

        private bool wasInActive3DWorld = false;

        /// <summary>
        /// Returns true only when the player is actively inside the loaded 3D world (not on the Title Screen / Pre-Game Lobby).
        /// </summary>
        public bool IsInActive3DWorld()
        {
            return GameManager.Instance != null &&
                   GameManager.Instance.PlayerObject != null &&
                   GameManager.Instance.IsPlayingGame();
        }

        /// <summary>
        /// Normalizes a local Unity scene exterior position into a floating-origin-invariant wire coordinate
        /// anchored to global map pixel (500, 250) with WorldCompensation removed. Interior/dungeon positions pass through unchanged.
        /// </summary>
        public static Vector3 NormalizeExteriorPositionForWire(Vector3 localPos, bool isInside, DFPosition mapOrigin, Vector3 worldCompensation)
        {
            if (isInside || mapOrigin == null || (mapOrigin.X == 0 && mapOrigin.Y == 0))
                return localPos;
            double scale = (double)(DaggerfallConnect.Arena2.MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale);
            double shiftX = (mapOrigin.X - 500) * scale;
            double shiftZ = -(mapOrigin.Y - 250) * scale;
            return new Vector3(
                (float)((double)localPos.x - worldCompensation.x + shiftX),
                (float)((double)localPos.y - worldCompensation.y),
                (float)((double)localPos.z - worldCompensation.z + shiftZ));
        }

        /// <summary>
        /// Denormalizes a floating-origin-invariant wire coordinate back into the receiving peer's local Unity scene space
        /// using the receiver's StreamingWorld.MapOrigin and StreamingWorld.WorldCompensation.
        /// </summary>
        public static Vector3 DenormalizeExteriorPositionFromWire(Vector3 wirePos, bool isInside, DFPosition mapOrigin, Vector3 worldCompensation)
        {
            if (isInside || mapOrigin == null || (mapOrigin.X == 0 && mapOrigin.Y == 0))
                return wirePos;
            double scale = (double)(DaggerfallConnect.Arena2.MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale);
            double shiftX = (mapOrigin.X - 500) * scale;
            double shiftZ = -(mapOrigin.Y - 250) * scale;
            return new Vector3(
                (float)((double)wirePos.x - shiftX + worldCompensation.x),
                (float)((double)wirePos.y + worldCompensation.y),
                (float)((double)wirePos.z - shiftZ + worldCompensation.z));
        }

        public static Vector3 ToWirePosition(Vector3 localPos, bool isInside)
        {
            if (isInside || !GameManager.HasInstance || GameManager.Instance.StreamingWorld == null)
                return localPos;

            StreamingWorld sw = GameManager.Instance.StreamingWorld;
            DFPosition origin = sw.MapOrigin;
            if (origin == null || (origin.X == 0 && origin.Y == 0))
                return localPos;

            return NormalizeExteriorPositionForWire(localPos, false, origin, sw.WorldCompensation);
        }

        public static Vector3 FromWirePosition(Vector3 wirePos, bool isInside)
        {
            if (isInside || !GameManager.HasInstance || GameManager.Instance.StreamingWorld == null)
                return wirePos;

            StreamingWorld sw = GameManager.Instance.StreamingWorld;
            DFPosition origin = sw.MapOrigin;
            if (origin == null || (origin.X == 0 && origin.Y == 0))
                return wirePos;

            return DenormalizeExteriorPositionFromWire(wirePos, false, origin, sw.WorldCompensation);
        }

        private static MsgPlayerProfile ToLocalPlayerProfile(MsgPlayerProfile wireProfile)
        {
            wireProfile.position = FromWirePosition(wireProfile.position, wireProfile.isInside || wireProfile.isInsideDungeon);
            return wireProfile;
        }

        /// <summary>
        /// Ensures a Transport (defaulting to KcpTransport) is attached, assigned, and configured
        /// with a generous timeout that survives heavy modded 3D world loads (Tier 1/2/3 .dfmod packs).
        /// </summary>
        public void EnsureTransportConfigured()
        {
            const int ModdedLoadSafeTimeoutMs = 180000; // 3 minutes for heavy modded terrain/city loading
            const uint ModdedLoadSafeMaxRetransmit = 80; // 4x default DEADLINK

            if (transport == null)
            {
                kcpTransport = GetComponent<KcpTransport>();
                if (kcpTransport == null)
                {
                    kcpTransport = gameObject.AddComponent<KcpTransport>();
                }
                kcpTransport.Port = defaultPort;
                transport = kcpTransport;
            }
            else if (transport is KcpTransport kt)
            {
                kcpTransport = kt;
            }

            if (kcpTransport != null)
            {
                kcpTransport.Timeout = ModdedLoadSafeTimeoutMs;
                kcpTransport.MaxRetransmit = ModdedLoadSafeMaxRetransmit;

                // KcpTransport.Awake() creates KcpServer immediately during AddComponent() with its default Timeout.
                // Propagate the extended timeout directly onto the already-instantiated KcpServer instance as well.
                try
                {
                    var serverField = typeof(KcpTransport).GetField("server", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                    if (serverField != null && serverField.GetValue(kcpTransport) is KcpServer kcpServer)
                    {
                        kcpServer.Timeout = ModdedLoadSafeTimeoutMs;
                        kcpServer.MaxRetransmits = ModdedLoadSafeMaxRetransmit;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DFU Network] Could not update KcpServer timeout dynamically: {ex.Message}");
                }
            }
        }

        #region Logging Filters & Helpers

        public static bool LogTimeEnabled = false; // default false
        public static bool LogWeatherEnabled = true;
        public static bool LogEntitiesEnabled = true;
        public static bool LogSpawnsEnabled = true;
        public static bool LogLootEnabled = true;
        public static bool LogTransitionsEnabled = true;

        public void LogTime(string msg) { if (LogTimeEnabled) LogNetwork(msg); }
        public void LogWeather(string msg) { if (LogWeatherEnabled) LogNetwork(msg); }
        public void LogSpawn(string msg) { if (LogSpawnsEnabled) LogNetwork(msg); }
        public void LogLoot(string msg) { if (LogLootEnabled) LogNetwork(msg); }
        public void LogTransition(string msg) { if (LogTransitionsEnabled) LogNetwork(msg); }
        public void LogEntity(string msg) { if (LogEntitiesEnabled) LogNetwork(msg); }

        #endregion

        private void LogNetwork(string message)
        {
            DaggerfallUnity.LogMessage(message, true);
            try
            {
                Wenzil.Console.Console.Log(message);
            }
            catch {}
        }

        #endregion

        #region Session Lifecycle Control

        /// <summary>
        /// Explicit host address specified by user or resolved at launch for lobby and client advertisement.
        /// </summary>
        public string configuredHostAddress = "";

        /// <summary>
        /// Starts hosting a game session (authoritative server + local client).
        /// </summary>
        public bool StartHosting(ushort port = 7777, string hostAddress = null)
        {
            if (NetworkServer.active || NetworkClient.active)
            {
                DisconnectSession();
            }
            DFUNetworkSerializerBootstrap.EnsureInitialized();
            EnsureTransportConfigured();
            defaultPort = port;
            if (kcpTransport != null)
                kcpTransport.Port = port;

            string resolvedHostIp = !string.IsNullOrWhiteSpace(hostAddress) ? hostAddress.Trim() : GetLocalIpAddress();
            configuredHostAddress = resolvedHostIp;
            networkAddress = resolvedHostIp;
            LogNetwork($"[DFU Network] Starting Host at {resolvedHostIp}:{port} (KCP Transport listening on 0.0.0.0:{port})...");
            StartHost();
            // Re-assign networkAddress because Mirror's internal StartHostClient() overrides networkAddress = "localhost"
            networkAddress = resolvedHostIp;
            return NetworkServer.active;
        }

        public override void OnStartHost()
        {
            base.OnStartHost();
            if (!string.IsNullOrEmpty(configuredHostAddress))
                networkAddress = configuredHostAddress;
        }

        /// <summary>
        /// Connects to a remote host as a pure client.
        /// </summary>
        public void ConnectToServer(string hostAddress, ushort port = 7777)
        {
            if (NetworkServer.active || NetworkClient.active)
            {
                DisconnectSession();
            }
            DFUNetworkSerializerBootstrap.EnsureInitialized();
            EnsureTransportConfigured();
            defaultPort = port;
            if (kcpTransport != null)
                kcpTransport.Port = port;

            if (string.IsNullOrEmpty(hostAddress))
                hostAddress = "127.0.0.1";

            networkAddress = hostAddress;
            LogNetwork($"[DFU Network] Connecting to {hostAddress}:{port} (KCP Transport)...");
            StartClient();
        }

        /// <summary>
        /// Returns the active KCP UDP port for the current session.
        /// </summary>
        public ushort GetActivePort()
        {
            return kcpTransport != null ? kcpTransport.Port : defaultPort;
        }

        /// <summary>
        /// Returns the advertised IP address of the host session for UI and clients.
        /// </summary>
        public string GetAdvertisedHostAddress()
        {
            if (!string.IsNullOrWhiteSpace(configuredHostAddress))
                return configuredHostAddress;
            if (!string.IsNullOrWhiteSpace(networkAddress) && networkAddress != "localhost" && networkAddress != "127.0.0.1")
                return networkAddress;
            return GetLocalIpAddress();
        }

        /// <summary>
        /// Detects the primary non-loopback IPv4 address of this machine (LAN / VPN), falling back to 127.0.0.1.
        /// Prioritizes standard local area networks (192.168.x.x, 10.x.x.x) over VPN adapters.
        /// </summary>
        public static string GetLocalIpAddress()
        {
            try
            {
                var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
                List<string> candidates = new List<string>();
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(ip))
                    {
                        string s = ip.ToString();
                        if (!s.StartsWith("169.254.")) // Exclude APIPA
                            candidates.Add(s);
                    }
                }

                // 1. Prioritize standard local private networks (192.168.x.x, 10.x.x.x)
                foreach (string c in candidates)
                {
                    if (c.StartsWith("192.168.") || c.StartsWith("10."))
                        return c;
                }

                // 2. Otherwise pick first valid adapter
                if (candidates.Count > 0)
                    return candidates[0];
            }
            catch { }
            return "127.0.0.1";
        }

        /// <summary>
        /// Returns a concise summary of all non-loopback IPv4 addresses on this machine with adapter tags.
        /// </summary>
        public static string GetAllLocalIpAddressesSummary()
        {
            try
            {
                List<string> ips = new List<string>();
                var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(ip))
                    {
                        string s = ip.ToString();
                        if (s.StartsWith("169.254.")) continue;

                        string label = s;
                        if (s.StartsWith("192.168.") || s.StartsWith("10.")) label += " (LAN)";
                        else if (s.StartsWith("26.")) label += " (Radmin)";
                        else if (s.StartsWith("100.")) label += " (Tailscale/VPN)";
                        else if (s.StartsWith("172.")) label += " (Virtual/LAN)";

                        if (!ips.Contains(label))
                            ips.Add(label);
                    }
                }
                if (ips.Count > 0)
                    return string.Join(" | ", ips.ToArray());
            }
            catch { }
            return "127.0.0.1";
        }

        /// <summary>
        /// Disconnects from current session (stops host, server, or client).
        /// </summary>
        public void DisconnectSession()
        {
            LogNetwork($"[DFU Network] Disconnecting session ({NetworkSession.GetStatusString()})...");

            if (NetworkServer.active && NetworkClient.isConnected)
            {
                StopHost();
            }
            else
            {
                if (NetworkClient.active)
                {
                    StopClient();
                }
                if (NetworkServer.active)
                {
                    StopServer();
                }
            }

            if (currentDmEntityMode == DMEntityMode.SpectatorSpirit)
            {
                SetDmEntityMode(DMEntityMode.PhysicalAvatar);
            }

            connectedClients.Clear();
        }

        #endregion

        #region Mirror Server Callbacks

        public override void OnStartServer()
        {
            base.OnStartServer();
            connectedClients.Clear();
            ClearPlayerEntities();
            if (GameManager.Instance != null && GameManager.Instance.PlayerEntityBehaviour != null)
            {
                RegisterPlayerEntity(GameManager.Instance.PlayerEntityBehaviour);
            }
            NetworkServer.RegisterHandler<MsgPlayerProfile>(OnServerReceivePlayerProfile);
            NetworkServer.RegisterHandler<MsgPlayerTransform>(OnServerReceivePlayerTransform);
            NetworkServer.RegisterHandler<MsgPlayerTransition>(OnServerReceivePlayerTransition);
            NetworkServer.RegisterHandler<MsgAttackEntity>(OnServerReceiveAttackEntity);
            NetworkServer.RegisterHandler<MsgRequestLootSync>(OnServerReceiveRequestLootSync);
            NetworkServer.RegisterHandler<MsgLootTakeItem>(OnServerReceiveLootTakeItem);
            NetworkServer.RegisterHandler<MsgLootDropItem>(OnServerReceiveLootDropItem);
            NetworkServer.RegisterHandler<MsgSpawnLoot>(OnServerReceiveSpawnLoot);
            NetworkServer.RegisterHandler<MsgDespawnLoot>(OnServerReceiveDespawnLoot);
            NetworkServer.RegisterHandler<MsgWorldImpactVfx>(OnServerReceiveWorldImpactVfx);
            NetworkServer.RegisterHandler<MsgClientRequestAllySpawn>(OnServerReceiveAllySpawnRequest);
            NetworkServer.RegisterHandler<MsgPartyRestVoteRequest>(OnServerReceivePartyRestVoteRequest);
            NetworkServer.RegisterHandler<MsgPartyRestVoteResponse>(OnServerReceivePartyRestVoteResponse);
            NetworkServer.RegisterHandler<MsgPartyVoteRequest>(OnServerReceivePartyVoteRequest);
            NetworkServer.RegisterHandler<MsgPartyVoteResponse>(OnServerReceivePartyVoteResponse);
            NetworkServer.RegisterHandler<MsgPlayerCrime>(OnServerReceivePlayerCrime);
            NetworkServer.RegisterHandler<MsgPlayerSurrender>(OnServerReceivePlayerSurrender);
            NetworkServer.RegisterHandler<MsgDialogueSpeech>(OnServerReceiveDialogueSpeech);
            NetworkServer.RegisterHandler<MsgDialogueEnded>(OnServerReceiveDialogueEnded);
            NetworkServer.RegisterHandler<MsgShareMapData>(OnServerReceiveShareMapData);
            NetworkServer.RegisterHandler<MsgClientReputationReport>(OnServerReceiveClientReputationReport);
            NetworkServer.RegisterHandler<MsgTradeInvite>(OnServerReceiveTradeInvite);
            NetworkServer.RegisterHandler<MsgTradeInviteResponse>(OnServerReceiveTradeInviteResponse);
            NetworkServer.RegisterHandler<MsgTradeStateSync>(OnServerReceiveTradeStateSync);
            NetworkServer.RegisterHandler<MsgTradeCancel>(OnServerReceiveTradeCancel);
            NetworkServer.RegisterHandler<MsgTradeCommit>(OnServerReceiveTradeCommit);
            NetworkServer.RegisterHandler<MsgCastSpell>(OnServerReceiveCastSpell);
            NetworkServer.RegisterHandler<MsgApplySpellBundle>(OnServerReceiveApplySpellBundle);
            NetworkServer.RegisterHandler<MsgArrowShot>(OnServerReceiveArrowShot);
            NetworkServer.RegisterHandler<MsgLobbyClientUpdate>(OnServerReceiveLobbyClientUpdate);
            NetworkServer.RegisterHandler<MsgPlayerDowned>(OnServerReceivePlayerDowned);
            NetworkServer.RegisterHandler<MsgPlayerRevive>(OnServerReceivePlayerRevive);
            NetworkServer.RegisterHandler<MsgPlayerPermaDeath>(OnServerReceivePlayerPermaDeath);
            NetworkServer.RegisterHandler<MsgPartySupportAction>(OnServerReceivePartySupportAction);
            NetworkServer.RegisterHandler<MsgTriggerJusticeEvent>(OnServerReceiveTriggerJusticeEvent);
            NetworkServer.RegisterHandler<MsgRequestEscapeChallenge>(OnServerReceiveRequestEscapeChallenge);
            NetworkServer.RegisterHandler<MsgDoorToggle>(OnServerReceiveDoorToggle);
            NetworkServer.RegisterHandler<MsgRequestDoorSync>(OnServerReceiveRequestDoorSync);
            GameManager.OnEnemySpawn += OnServerEnemySpawned;
            WeatherManager.OnWeatherChange += OnServerWeatherChanged;
            NetworkServer.RegisterHandler<MsgWeatherSync>(OnServerReceiveClientWeatherRequest);
            worldTimeSyncTimer = 0f;
            if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
                lastBroadcastTimeInSeconds = DaggerfallUnity.Instance.WorldTime.Now.ToSeconds();

            RegisterExistingSceneEnemies();
            DMDiceTrayController.Instance?.RegisterNetworkHandlers();
            DMChatController.Instance?.RegisterNetworkHandlers();
            DFUModSyncController.Instance?.RegisterNetworkHandlers();
            DFUWorldPropSyncController.Instance?.RegisterNetworkHandlers();
            DMModAbilitiesController.Instance?.RegisterNetworkHandlers();
            HandheldLightController.Instance?.RegisterNetworkHandlers();

            MsgPlayerProfile hostProfile = BuildLocalPlayerProfile(0);
            connectedPlayerProfiles[0] = hostProfile;
            InitializeServerLobbyHost();

            LogNetwork("[DFU Network] Authoritative Server started.");
            OnServerStartedEvent?.Invoke();
        }

        public override void OnStopServer()
        {
            GameManager.OnEnemySpawn -= OnServerEnemySpawned;
            WeatherManager.OnWeatherChange -= OnServerWeatherChanged;
            NetworkServer.UnregisterHandler<MsgWeatherSync>();
            NetworkServer.UnregisterHandler<MsgPlayerProfile>();
            NetworkServer.UnregisterHandler<MsgPlayerTransform>();
            NetworkServer.UnregisterHandler<MsgPlayerTransition>();
            NetworkServer.UnregisterHandler<MsgAttackEntity>();
            NetworkServer.UnregisterHandler<MsgRequestLootSync>();
            NetworkServer.UnregisterHandler<MsgLootTakeItem>();
            DMDiceTrayController.Instance?.UnregisterNetworkHandlers();
            DMChatController.Instance?.UnregisterNetworkHandlers();
            DFUModSyncController.Instance?.UnregisterNetworkHandlers();
            DFUWorldPropSyncController.Instance?.UnregisterNetworkHandlers();
            DMModAbilitiesController.Instance?.UnregisterNetworkHandlers();
            HandheldLightController.Instance?.UnregisterNetworkHandlers();
            NetworkServer.UnregisterHandler<MsgLootDropItem>();
            NetworkServer.UnregisterHandler<MsgSpawnLoot>();
            NetworkServer.UnregisterHandler<MsgDespawnLoot>();
            NetworkServer.UnregisterHandler<MsgWorldImpactVfx>();
            NetworkServer.UnregisterHandler<MsgClientRequestAllySpawn>();
            NetworkServer.UnregisterHandler<MsgPartyRestVoteRequest>();
            NetworkServer.UnregisterHandler<MsgPartyRestVoteResponse>();
            NetworkServer.UnregisterHandler<MsgPartyVoteRequest>();
            NetworkServer.UnregisterHandler<MsgPartyVoteResponse>();
            NetworkServer.UnregisterHandler<MsgPlayerCrime>();
            NetworkServer.UnregisterHandler<MsgPlayerSurrender>();
            NetworkServer.UnregisterHandler<MsgDialogueSpeech>();
            NetworkServer.UnregisterHandler<MsgDialogueEnded>();
            NetworkServer.UnregisterHandler<MsgShareMapData>();
            NetworkServer.UnregisterHandler<MsgClientReputationReport>();
            NetworkServer.UnregisterHandler<MsgTradeInvite>();
            NetworkServer.UnregisterHandler<MsgTradeInviteResponse>();
            NetworkServer.UnregisterHandler<MsgTradeStateSync>();
            NetworkServer.UnregisterHandler<MsgTradeCancel>();
            NetworkServer.UnregisterHandler<MsgTradeCommit>();
            NetworkServer.UnregisterHandler<MsgCastSpell>();
            NetworkServer.UnregisterHandler<MsgApplySpellBundle>();
            NetworkServer.UnregisterHandler<MsgArrowShot>();
            NetworkServer.UnregisterHandler<MsgLobbyClientUpdate>();
            NetworkServer.UnregisterHandler<MsgPlayerDowned>();
            NetworkServer.UnregisterHandler<MsgPlayerRevive>();
            NetworkServer.UnregisterHandler<MsgPlayerPermaDeath>();
            NetworkServer.UnregisterHandler<MsgPartySupportAction>();
            NetworkServer.UnregisterHandler<MsgTriggerJusticeEvent>();
            NetworkServer.UnregisterHandler<MsgRequestEscapeChallenge>();
            NetworkServer.UnregisterHandler<MsgDoorToggle>();
            NetworkServer.UnregisterHandler<MsgRequestDoorSync>();
            serverDoorStates.Clear();
            DFUNetworkDoorRegistry.Clear();
            serverLobbyPlayers.Clear();
            pendingArrestPrompts.Clear();
            activeCrimeConnections.Clear();
            serverPendingTradeCommits.Clear();
            activeDialogueBubbles.Clear();
            remotePlayerReputations.Clear();
            isVoteActive = false;
            currentVoteApprovedClients.Clear();
            currentVoteMemberStatuses.Clear();
            ClosePartyVoteWindow();
            showTradeWindow = false;
            showTradeInvitePrompt = false;
            ResetTradeOfferState();
            DestroyAllRemotePlayerPuppets();
            nextPuppetRecoveryLogTime.Clear();
            ClearPlayerEntities();
            DFUNetworkRegistry.Clear();
            DFUNetworkLootRegistry.Clear();
            spawnedLootContainers.Clear();
            base.OnStopServer();
            connectedClients.Clear();
            LogNetwork("[DFU Network] Server stopped.");
            OnServerStoppedEvent?.Invoke();
        }

        public override void OnServerConnect(NetworkConnection conn)
        {
            base.OnServerConnect(conn);
            connectedClients.Add(conn);
            LogNetwork($"[DFU Network] Client connected to server: connectionId={conn.connectionId}, address={conn.address}");

            // Inform client of its assigned connection ID
            conn.Send(new MsgPlayerInit { assignedConnectionId = conn.connectionId });

            // Synchronize existing authoritative entities, loot, and Tier 3 world props to newly connected client
            SyncExistingEntitiesToClient(conn);
            DFUWorldPropSyncController.Instance?.SendAllPropsToClient(conn);
            DMModAbilitiesController.Instance?.OnClientConnectedToServer(conn);
            HandheldLightController.Instance?.OnClientConnectedToServer(conn);

            // Send all registered player profiles to newly connected client
            foreach (var kvp in connectedPlayerProfiles)
            {
                conn.Send(kvp.Value);
            }

            // Synchronize authoritative world time and weather to newly connected client
            if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
            {
                conn.Send(new MsgWorldTimeSync
                {
                    timeInSeconds = DaggerfallUnity.Instance.WorldTime.Now.ToSeconds(),
                    timeScale = DaggerfallUnity.Instance.WorldTime.TimeScale,
                    isImmediate = true
                });
            }
            if (GameManager.Instance != null && GameManager.Instance.WeatherManager != null)
            {
                conn.Send(new MsgWeatherSync
                {
                    weatherType = (byte)GameManager.Instance.WeatherManager.CurrentWeather,
                    isImmediate = true
                });
            }

            // Register placeholder lobby player so lobby roster immediately reflects the new client
            if (!serverLobbyPlayers.ContainsKey(conn.connectionId))
            {
                serverLobbyPlayers[conn.connectionId] = new LobbyPlayerDTO
                {
                    connectionId = conn.connectionId,
                    playerName = $"Jugador #{conn.connectionId}",
                    isHost = false,
                    isDm = false,
                    selectionMode = 0,
                    isReady = false,
                    modsCompatible = true,
                    modMismatchSummary = "Sincronizando...",
                    activeMods = new string[0]
                };
            }

            // Immediately broadcast lobby state so both Host and newly joined Client have an active roster
            BroadcastLobbyState();

            OnClientConnectedToServerEvent?.Invoke(conn);
        }

        private void SyncExistingEntitiesToClient(NetworkConnection conn)
        {
            // Synchronize existing authoritative entities to newly connected client
            int syncedCount = 0;
            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value != null)
                {
                    NativeNetworkEntity netEntity = kvp.Value.GetComponent<NativeNetworkEntity>();
                    if (netEntity != null && !netEntity.isClientProxy)
                    {
                        conn.Send(netEntity.ToSpawnMessage());
                        syncedCount++;
                    }
                }
            }
            if (syncedCount > 0)
            {
                LogSpawn($"[DFU Spawn] Synchronized {syncedCount} existing entities to client {conn.connectionId}.");
            }

            // Synchronize existing spawned loot containers to newly connected client
            int syncedLootCount = 0;
            foreach (var loot in spawnedLootContainers)
            {
                if (loot != null)
                {
                    conn.Send(CreateSpawnLootMessage(loot));
                    syncedLootCount++;
                }
            }
            if (syncedLootCount > 0)
            {
                LogLoot($"[DFU Loot] Synchronized {syncedLootCount} spawned loot containers to client {conn.connectionId}.");
            }

            conn.Send(new MsgPvpStateSync { isPvpAllowed = isPvpAllowed });
        }

        public override void OnServerDisconnect(NetworkConnection conn)
        {
            connectedClients.Remove(conn);
            nextPuppetRecoveryLogTime.Remove(conn.connectionId);
            DFUModSyncController.Instance?.OnClientDisconnectedFromServer(conn.connectionId);
            DMModAbilitiesController.Instance?.OnClientDisconnectedFromServer(conn.connectionId);
            pendingArrestPrompts.Remove(conn.connectionId);
            ClearCrimeConnection(conn.connectionId);
            if (isRestVoteActive)
            {
                restVoteApprovedClients.Remove(conn.connectionId);
                restVoteMemberStatuses.Remove(conn.connectionId);
                BroadcastRestVoteUpdate();
                CheckVoteConsensus();
            }
            LogNetwork($"[DFU Network] Client disconnected from server: connectionId={conn.connectionId}");
            serverLobbyPlayers.Remove(conn.connectionId);
            BroadcastLobbyState();
            DespawnRemotePlayerPuppet(conn.connectionId);
            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(new MsgPlayerDespawn { connectionId = conn.connectionId });
            }
            OnClientDisconnectedFromServerEvent?.Invoke(conn);
            base.OnServerDisconnect(conn);
        }

        public override void OnServerAddPlayer(NetworkConnection conn)
        {
            if (playerPrefab != null)
            {
                base.OnServerAddPlayer(conn);
            }
        }

        #endregion

        #region Mirror Client Callbacks

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (NetworkServer.active && !string.IsNullOrEmpty(configuredHostAddress))
            {
                networkAddress = configuredHostAddress;
            }
            NetworkClient.RegisterHandler<MsgSpawnEnemy>(OnClientReceiveSpawnEnemy);
            NetworkClient.RegisterHandler<MsgDespawnEnemy>(OnClientReceiveDespawnEnemy);
            NetworkClient.RegisterHandler<MsgEntityTransform>(OnClientReceiveEntityTransform);
            NetworkClient.RegisterHandler<MsgPlayerInit>(OnClientReceivePlayerInit);
            NetworkClient.RegisterHandler<MsgPlayerProfile>(OnClientReceivePlayerProfile);
            NetworkClient.RegisterHandler<MsgPlayerTransform>(OnClientReceivePlayerTransform);
            NetworkClient.RegisterHandler<MsgPlayerTransition>(OnClientReceivePlayerTransition);
            NetworkClient.RegisterHandler<MsgPlayerDespawn>(OnClientReceivePlayerDespawn);
            NetworkClient.RegisterHandler<MsgEntityDamaged>(OnClientReceiveEntityDamaged);
            NetworkClient.RegisterHandler<MsgEntityDeath>(OnClientReceiveEntityDeath);
            NetworkClient.RegisterHandler<MsgLootSync>(OnClientReceiveLootSync);
            NetworkClient.RegisterHandler<MsgSpawnLoot>(OnClientReceiveSpawnLoot);
            NetworkClient.RegisterHandler<MsgDespawnLoot>(OnClientReceiveDespawnLoot);
            NetworkClient.RegisterHandler<MsgWorldImpactVfx>(OnClientReceiveWorldImpactVfx);
            NetworkClient.RegisterHandler<MsgWorldTimeSync>(OnClientReceiveWorldTimeSync);
            NetworkClient.RegisterHandler<MsgWeatherSync>(OnClientReceiveWeatherSync);
            WeatherManager.OnWeatherChange -= OnClientLocalWeatherChanged;
            WeatherManager.OnWeatherChange += OnClientLocalWeatherChanged;
            NetworkClient.RegisterHandler<MsgPartyRestNotification>(OnClientReceivePartyRestNotification);
            NetworkClient.RegisterHandler<MsgPartyRestVotePrompt>(OnClientReceivePartyRestVotePrompt);
            NetworkClient.RegisterHandler<MsgPartyRestVoteResult>(OnClientReceivePartyRestVoteResult);
            NetworkClient.RegisterHandler<MsgPartyRestVoteUpdate>(OnClientReceivePartyRestVoteUpdate);
            NetworkClient.RegisterHandler<MsgPartyVoteUpdate>(OnClientReceivePartyVoteUpdate);
            NetworkClient.RegisterHandler<MsgPartyVoteResult>(OnClientReceivePartyVoteResult);
            NetworkClient.RegisterHandler<MsgPartyTravelExecute>(OnClientReceivePartyTravelExecute);
            NetworkClient.RegisterHandler<MsgPartyQuestStart>(OnClientReceivePartyQuestStart);
            NetworkClient.RegisterHandler<MsgPartyQuestComplete>(OnClientReceivePartyQuestComplete);
            NetworkClient.RegisterHandler<MsgFactionRepSync>(OnClientReceiveFactionRepSync);
            NetworkClient.RegisterHandler<MsgRequestReputationReport>(OnClientReceiveRequestReputationReport);
            NetworkClient.RegisterHandler<MsgShareMapData>(OnClientReceiveShareMapData);
            NetworkClient.RegisterHandler<MsgDialogueSpeech>(OnClientReceiveDialogueSpeech);
            NetworkClient.RegisterHandler<MsgDialogueEnded>(OnClientReceiveDialogueEnded);
            NetworkClient.ReplaceHandler<MsgPlayerDamaged>(OnClientReceivePlayerDamaged);
            NetworkClient.RegisterHandler<MsgTradeInvite>(OnClientReceiveTradeInvite);
            NetworkClient.RegisterHandler<MsgTradeInviteResponse>(OnClientReceiveTradeInviteResponse);
            NetworkClient.RegisterHandler<MsgTradeStateSync>(OnClientReceiveTradeStateSync);
            NetworkClient.RegisterHandler<MsgTradeCancel>(OnClientReceiveTradeCancel);
            NetworkClient.RegisterHandler<MsgTradeCompleted>(OnClientReceiveTradeCompleted);
            NetworkClient.RegisterHandler<MsgPopulationSync>(OnClientReceivePopulationSync);
            NetworkClient.RegisterHandler<MsgGuardArrestPrompt>(OnClientReceiveGuardArrestPrompt);
            NetworkClient.RegisterHandler<MsgCastSpell>(OnClientReceiveCastSpell);
            NetworkClient.RegisterHandler<MsgApplySpellBundle>(OnClientReceiveApplySpellBundle);
            NetworkClient.RegisterHandler<MsgPvpStateSync>(OnClientReceivePvpStateSync);
            NetworkClient.RegisterHandler<MsgArrowShot>(OnClientReceiveArrowShot);
            NetworkClient.RegisterHandler<MsgTeachSpell>(OnClientReceiveTeachSpell);
            NetworkClient.RegisterHandler<MsgLobbyStateSync>(OnClientReceiveLobbyStateSync);
            NetworkClient.RegisterHandler<MsgLobbyLaunchSession>(OnClientReceiveLobbyLaunchSession);
            NetworkClient.RegisterHandler<MsgEarthquake>(OnClientReceiveEarthquake);
            NetworkClient.RegisterHandler<MsgPlayWorldSound>(OnClientReceivePlayWorldSound);
            NetworkClient.RegisterHandler<MsgGrantGold>(OnClientReceiveGrantGold);
            NetworkClient.RegisterHandler<MsgPardonCrimes>(OnClientReceivePardonCrimes);
            NetworkClient.RegisterHandler<MsgGrantForgedItem>(OnClientReceiveGrantForgedItem);
            NetworkClient.RegisterHandler<MsgPlayerDowned>(OnClientReceivePlayerDowned);
            NetworkClient.RegisterHandler<MsgPlayerRevive>(OnClientReceivePlayerRevive);
            NetworkClient.RegisterHandler<MsgPlayerPermaDeath>(OnClientReceivePlayerPermaDeath);
            NetworkClient.RegisterHandler<MsgPartySupportAction>(OnClientReceivePartySupportAction);
            NetworkClient.RegisterHandler<MsgTriggerJusticeEvent>(OnClientReceiveTriggerJusticeEvent);
            NetworkClient.RegisterHandler<MsgJusticeStasisSync>(OnClientReceiveJusticeStasisSync);
            NetworkClient.RegisterHandler<MsgStartEscapeRollChallenge>(OnClientReceiveStartEscapeRollChallenge);
            NetworkClient.RegisterHandler<MsgEscapeRollResolution>(OnClientReceiveEscapeRollResolution);
            NetworkClient.RegisterHandler<MsgDoorToggle>(OnClientReceiveDoorToggle);
            DMDiceTrayController.Instance?.RegisterNetworkHandlers();
            DMChatController.Instance?.RegisterNetworkHandlers();
            DFUModSyncController.Instance?.RegisterNetworkHandlers();
            DFUWorldPropSyncController.Instance?.RegisterNetworkHandlers();
            DMModAbilitiesController.Instance?.RegisterNetworkHandlers();
            HandheldLightController.Instance?.RegisterNetworkHandlers();
        }

        public override void OnStopClient()
        {
            NetworkClient.UnregisterHandler<MsgSpawnEnemy>();
            NetworkClient.UnregisterHandler<MsgDespawnEnemy>();
            NetworkClient.UnregisterHandler<MsgEntityTransform>();
            NetworkClient.UnregisterHandler<MsgPlayerInit>();
            NetworkClient.UnregisterHandler<MsgPlayerProfile>();
            NetworkClient.UnregisterHandler<MsgPlayerTransform>();
            NetworkClient.UnregisterHandler<MsgPlayerTransition>();
            NetworkClient.UnregisterHandler<MsgPlayerDespawn>();
            NetworkClient.UnregisterHandler<MsgEntityDamaged>();
            NetworkClient.UnregisterHandler<MsgEntityDeath>();
            NetworkClient.UnregisterHandler<MsgPlayerDamaged>();
            NetworkClient.UnregisterHandler<MsgLootSync>();
            NetworkClient.UnregisterHandler<MsgSpawnLoot>();
            NetworkClient.UnregisterHandler<MsgDespawnLoot>();
            NetworkClient.UnregisterHandler<MsgWorldImpactVfx>();
            NetworkClient.UnregisterHandler<MsgWorldTimeSync>();
            NetworkClient.UnregisterHandler<MsgWeatherSync>();
            WeatherManager.OnWeatherChange -= OnClientLocalWeatherChanged;
            NetworkClient.UnregisterHandler<MsgPartyRestNotification>();
            NetworkClient.UnregisterHandler<MsgPartyRestVotePrompt>();
            NetworkClient.UnregisterHandler<MsgPartyRestVoteResult>();
            NetworkClient.UnregisterHandler<MsgPartyRestVoteUpdate>();
            NetworkClient.UnregisterHandler<MsgPartyVoteUpdate>();
            NetworkClient.UnregisterHandler<MsgPartyVoteResult>();
            NetworkClient.UnregisterHandler<MsgPartyTravelExecute>();
            NetworkClient.UnregisterHandler<MsgPartyQuestStart>();
            NetworkClient.UnregisterHandler<MsgPartyQuestComplete>();
            NetworkClient.UnregisterHandler<MsgFactionRepSync>();
            NetworkClient.UnregisterHandler<MsgRequestReputationReport>();
            NetworkClient.UnregisterHandler<MsgShareMapData>();
            NetworkClient.UnregisterHandler<MsgDialogueSpeech>();
            NetworkClient.UnregisterHandler<MsgDialogueEnded>();
            NetworkClient.UnregisterHandler<MsgTradeInvite>();
            NetworkClient.UnregisterHandler<MsgTradeInviteResponse>();
            NetworkClient.UnregisterHandler<MsgTradeStateSync>();
            NetworkClient.UnregisterHandler<MsgTradeCancel>();
            NetworkClient.UnregisterHandler<MsgTradeCompleted>();
            NetworkClient.UnregisterHandler<MsgPopulationSync>();
            NetworkClient.UnregisterHandler<MsgGuardArrestPrompt>();
            NetworkClient.UnregisterHandler<MsgCastSpell>();
            NetworkClient.UnregisterHandler<MsgApplySpellBundle>();
            NetworkClient.UnregisterHandler<MsgPvpStateSync>();
            NetworkClient.UnregisterHandler<MsgArrowShot>();
            NetworkClient.UnregisterHandler<MsgTeachSpell>();
            NetworkClient.UnregisterHandler<MsgLobbyStateSync>();
            NetworkClient.UnregisterHandler<MsgLobbyLaunchSession>();
            NetworkClient.UnregisterHandler<MsgEarthquake>();
            NetworkClient.UnregisterHandler<MsgPlayWorldSound>();
            NetworkClient.UnregisterHandler<MsgGrantGold>();
            NetworkClient.UnregisterHandler<MsgPardonCrimes>();
            NetworkClient.UnregisterHandler<MsgGrantForgedItem>();
            NetworkClient.UnregisterHandler<MsgPlayerDowned>();
            NetworkClient.UnregisterHandler<MsgPlayerRevive>();
            NetworkClient.UnregisterHandler<MsgPlayerPermaDeath>();
            NetworkClient.UnregisterHandler<MsgPartySupportAction>();
            NetworkClient.UnregisterHandler<MsgTriggerJusticeEvent>();
            NetworkClient.UnregisterHandler<MsgJusticeStasisSync>();
            NetworkClient.UnregisterHandler<MsgStartEscapeRollChallenge>();
            NetworkClient.UnregisterHandler<MsgEscapeRollResolution>();
            NetworkClient.UnregisterHandler<MsgDoorToggle>();
            DFUPlayerLifecycleController.Instance?.ResetLifecycleState();
            DMDiceTrayController.Instance?.UnregisterNetworkHandlers();
            DMChatController.Instance?.UnregisterNetworkHandlers();
            DFUModSyncController.Instance?.UnregisterNetworkHandlers();
            DFUWorldPropSyncController.Instance?.UnregisterNetworkHandlers();
            DMModAbilitiesController.Instance?.UnregisterNetworkHandlers();
            HandheldLightController.Instance?.UnregisterNetworkHandlers();
            DFUModSyncController.Instance?.RestoreLocalModSettings();
            activeDialogueBubbles.Clear();
            ClosePartyVoteWindow();
            showPlayerInteractionWindow = false;
            interactionTargetPuppet = null;
            showTradeWindow = false;
            showTradeInvitePrompt = false;
            ResetTradeOfferState();
            remotePlayerReputations.Clear();
            selectedRepPlayerIndex = 0;
            isPartyRestingBlackout = false;
            partyRestHours = 0;
            DestroyClientProxies();
            DestroyAllRemotePlayerPuppets();
            nextPuppetRecoveryLogTime.Clear();
            DFUNetworkLootRegistry.Clear();
            DFUNetworkDoorRegistry.Clear();
            clientLocallyKilledCivilians.Clear();
            wasInActive3DWorld = false;
            localConnectionId = NetworkSession.IsHost ? 0 : -1;
            base.OnStopClient();
        }

        public override void OnClientConnect()
        {
            if (!autoCreatePlayer)
            {
                if (!NetworkClient.ready)
                    NetworkClient.Ready();
            }
            else
            {
                base.OnClientConnect();
            }

            LogNetwork($"[DFU Network] Successfully connected to server at {networkAddress}.");
            
            // Pure clients must never retain local offline single-player enemies
            if (!NetworkSession.IsHost)
            {
                localConnectionId = -1; // Wait for server MsgPlayerInit assignment before sending profile or lobby updates
                PurgeLocalSceneEnemies();
                if (NetworkClient.isConnected && NetworkClient.connection != null && IsInActive3DWorld())
                {
                    RequestDoorStateCatchup();
                }
            }

            OnClientConnectedToHostEvent?.Invoke();
        }

        public override void OnClientDisconnect()
        {
            LogNetwork("[DFU Network] Disconnected from server.");
            OnClientDisconnectedFromHostEvent?.Invoke();
            base.OnClientDisconnect();
        }

        public override void OnClientError(Exception exception)
        {
            LogNetwork($"[DFU Network] Client error: {exception.Message}");
            base.OnClientError(exception);
        }

        #endregion

        #region Authoritative Entity Synchronization

        private void OnServerEnemySpawned(GameObject go)
        {
            if (!NetworkSession.IsServer || go == null)
                return;

            NativeNetworkEntity netEntity = go.GetComponent<NativeNetworkEntity>();
            if (netEntity == null)
            {
                netEntity = go.AddComponent<NativeNetworkEntity>();
            }
            else if (netEntity.entityId != Guid.Empty && DFUNetworkRegistry.TryGetEntity(netEntity.entityId, out _))
            {
                // Already registered & broadcasted (e.g., via GameObjectHelper.CreateEnemy -> RaiseOnEnemySpawnEvent)
                return;
            }

            SetupDemoEnemy setup = go.GetComponent<SetupDemoEnemy>();
            DaggerfallEnemy dfEnemy = go.GetComponent<DaggerfallEnemy>();
            MobileTypes mobileType = setup != null ? setup.EnemyType : MobileTypes.None;
            MobileGender mobileGender = setup != null ? setup.EnemyGender : MobileGender.Unspecified;
            MobileReactions reaction = setup != null ? setup.EnemyReaction : MobileReactions.Hostile;
            ulong loadID = dfEnemy != null ? dfEnemy.LoadID : 0;

            if (!netEntity.cellContextAssigned)
            {
                if (DaggerfallWorkshop.Game.Entity.PlayerEntity.HasPendingGuardContext)
                {
                    netEntity.isInside = DaggerfallWorkshop.Game.Entity.PlayerEntity.PendingGuardInside;
                    netEntity.isInsideDungeon = DaggerfallWorkshop.Game.Entity.PlayerEntity.PendingGuardDungeon;
                    netEntity.buildingKey = DaggerfallWorkshop.Game.Entity.PlayerEntity.PendingGuardBuildingKey;
                    netEntity.cellContextAssigned = true;
                }
                else
                {
                    PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
                    netEntity.isInside = pee != null && pee.IsPlayerInside;
                    netEntity.isInsideDungeon = pee != null && pee.IsPlayerInsideDungeon;
                    netEntity.buildingKey = (pee != null && pee.BuildingDiscoveryData.buildingKey != 0) ? pee.BuildingDiscoveryData.buildingKey : 0;
                }
            }
            bool isQuest = (dfEnemy != null && dfEnemy.QuestSpawn);

            if (netEntity.entityId == Guid.Empty)
            {
                netEntity.Initialize(Guid.NewGuid(), go.name, mobileType, mobileGender, reaction, loadID, proxy: false, netEntity.isInside, netEntity.isInsideDungeon, netEntity.buildingKey, isQuest);
            }
            else
            {
                netEntity.entityName = go.name;
                netEntity.mobileType = mobileType;
                netEntity.mobileGender = mobileGender;
                netEntity.reaction = reaction;
                netEntity.loadID = loadID;
                netEntity.isQuestSpawn = isQuest;
                netEntity.isClientProxy = false;
                DFUNetworkRegistry.RegisterEntity(netEntity.entityId, go);
            }

            // Attach and configure NativeNetworkTransform for server transform streaming
            NativeNetworkTransform netTrans = go.GetComponent<NativeNetworkTransform>();
            if (netTrans == null)
                netTrans = go.AddComponent<NativeNetworkTransform>();
            netTrans.netEntity = netEntity;
            netTrans.isClientProxy = false;

            if (NetworkServer.active)
            {
                LogSpawn($"[DFU Spawn] Server broadcasting spawn for {netEntity.entityName} (GUID: {netEntity.entityId})");
                NetworkServer.SendToAll(netEntity.ToSpawnMessage());
            }
        }

        private void RegisterExistingSceneEnemies()
        {
            DaggerfallEnemy[] enemies = FindObjectsOfType<DaggerfallEnemy>();
            if (enemies == null || enemies.Length == 0)
                return;

            int registered = 0;
            foreach (var enemy in enemies)
            {
                if (enemy != null && enemy.gameObject != null)
                {
                    OnServerEnemySpawned(enemy.gameObject);
                    registered++;
                }
            }

            if (registered > 0)
            {
                LogSpawn($"[DFU Spawn] Server registered {registered} pre-existing scene enemies.");
            }
        }

        private void PurgeLocalSceneEnemies()
        {
            if (NetworkSession.IsHost)
                return;

            DaggerfallEnemy[] enemies = FindObjectsOfType<DaggerfallEnemy>();
            if (enemies == null || enemies.Length == 0)
                return;

            int purged = 0;
            foreach (var enemy in enemies)
            {
                if (enemy != null && enemy.gameObject != null)
                {
                    NativeNetworkEntity netEntity = enemy.GetComponent<NativeNetworkEntity>();
                    if (netEntity == null || !netEntity.isClientProxy)
                    {
                        Destroy(enemy.gameObject);
                        purged++;
                    }
                }
            }

            if (purged > 0)
            {
                LogSpawn($"[DFU Spawn] Purged {purged} pre-existing offline local enemies on client connect.");
            }
        }

        private void OnClientReceiveSpawnEnemy(MsgSpawnEnemy msg)
        {
            // Host already possesses the authoritative entity locally. Never spawn a proxy on Host!
            if (NetworkSession.IsHost)
                return;

            if (DFUNetworkRegistry.TryGetEntity(msg.entityId, out GameObject existing))
            {
                if (existing != null)
                {
                    NativeNetworkEntity netEnt = existing.GetComponent<NativeNetworkEntity>();
                    if (netEnt != null)
                    {
                        netEnt.loadID = msg.loadID;
                        netEnt.isInside = msg.isInside;
                        netEnt.isInsideDungeon = msg.isInsideDungeon;
                        netEnt.buildingKey = msg.buildingKey;
                        netEnt.isQuestSpawn = msg.isQuestSpawn;
                        if (msg.loadID != 0)
                        {
                            DFUNetworkRegistry.Register(msg.loadID, netEnt);
                        }
                    }
                    DaggerfallEnemy enemy = existing.GetComponent<DaggerfallEnemy>();
                    if (enemy != null && msg.loadID != 0)
                    {
                        enemy.LoadID = msg.loadID;
                        enemy.QuestSpawn = msg.isQuestSpawn;
                    }
                    RefreshAllClientEnemyProxies();
                    return;
                }
            }

            LogSpawn($"[DFU Spawn] Client received MsgSpawnEnemy: {msg.entityName} (GUID: {msg.entityId})");
            msg.position = FromWirePosition(msg.position, msg.isInside || msg.isInsideDungeon);
            GameObject proxy = GameObjectHelper.CreateClientEnemyProxy(msg);
            if (proxy != null)
            {
                DFUNetworkRegistry.RegisterEntity(msg.entityId, proxy);
                RefreshAllClientEnemyProxies();
            }
        }

        private void OnClientReceiveDespawnEnemy(MsgDespawnEnemy msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (DFUNetworkRegistry.TryGetEntity(msg.entityId, out GameObject go))
            {
                DFUNetworkRegistry.UnregisterEntity(msg.entityId);
                if (go != null)
                {
                    LogSpawn($"[DFU Spawn] Client despawning proxy (GUID: {msg.entityId})");
                    Destroy(go);
                }
            }
        }

        private void DestroyClientProxies()
        {
            List<Guid> toRemove = new List<Guid>();
            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value != null)
                {
                    NativeNetworkEntity netEntity = kvp.Value.GetComponent<NativeNetworkEntity>();
                    if (netEntity != null && netEntity.isClientProxy)
                    {
                        Destroy(kvp.Value);
                        toRemove.Add(kvp.Key);
                    }
                }
            }

            foreach (var guid in toRemove)
            {
                DFUNetworkRegistry.UnregisterEntity(guid);
            }
        }

        public void RefreshAllClientEnemyProxies()
        {
            if (NetworkSession.IsHost)
                return;

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            bool localInside = pee != null && pee.IsPlayerInside;
            bool localDungeon = pee != null && pee.IsPlayerInsideDungeon;
            int localBuildingKey = (pee != null && pee.IsPlayerInsideBuilding) ? pee.BuildingDiscoveryData.buildingKey : 0;

            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value == null) continue;
                NativeNetworkEntity netEnt = kvp.Value.GetComponent<NativeNetworkEntity>();
                if (netEnt == null || !netEnt.isClientProxy) continue;

                bool sameCell = false;
                Transform bestParent = null;

                if (!localInside && !netEnt.isInside)
                {
                    sameCell = true;
                    bestParent = GameObjectHelper.GetBestParent();
                }
                else if (localDungeon && netEnt.isInsideDungeon)
                {
                    sameCell = true;
                    bestParent = (pee != null && pee.Dungeon != null) ? pee.Dungeon.transform : GameObjectHelper.GetBestParent();
                }
                else if (localInside && !localDungeon && netEnt.isInside && !netEnt.isInsideDungeon)
                {
                    sameCell = (localBuildingKey == netEnt.buildingKey);
                    bestParent = (pee != null && pee.Interior != null) ? pee.Interior.transform : GameObjectHelper.GetBestParent();
                }

                if (bestParent != null && kvp.Value.transform.parent != bestParent)
                {
                    kvp.Value.transform.SetParent(bestParent, true);
                }

                kvp.Value.SetActive(sameCell);
            }
        }

        #endregion

        #region Player Registry for Multi-Target AI

        private static readonly List<DaggerfallEntityBehaviour> connectedPlayerEntities = new List<DaggerfallEntityBehaviour>();

        /// <summary>
        /// Read-only list of all currently connected player entities on the server (Host + Client puppets).
        /// </summary>
        public static IReadOnlyList<DaggerfallEntityBehaviour> ConnectedPlayers => connectedPlayerEntities;

        /// <summary>
        /// Registers a player entity in the server's multi-target registry.
        /// </summary>
        public static void RegisterPlayerEntity(DaggerfallEntityBehaviour entity)
        {
            if (entity != null && !connectedPlayerEntities.Contains(entity))
            {
                connectedPlayerEntities.Add(entity);
            }
        }

        /// <summary>
        /// Unregisters a player entity from the server's multi-target registry.
        /// </summary>
        public static void UnregisterPlayerEntity(DaggerfallEntityBehaviour entity)
        {
            if (entity != null)
            {
                connectedPlayerEntities.Remove(entity);
            }
        }

        /// <summary>
        /// Clears all registered players.
        /// </summary>
        public static void ClearPlayerEntities()
        {
            connectedPlayerEntities.Clear();
        }

        /// <summary>
        /// Checks if the given entity behaviour belongs to any player (Host or remote client puppet).
        /// </summary>
        public static bool IsAnyPlayer(DaggerfallEntityBehaviour entity)
        {
            if (entity == null) return false;
            if (GameManager.Instance != null && entity == GameManager.Instance.PlayerEntityBehaviour) return true;
            if (entity.GetComponent<NativePlayerPuppet>() != null) return true;
            return connectedPlayerEntities.Contains(entity);
        }

        /// <summary>
        /// Clears enemy aggro and target references across all active enemies for the specified downed/dead entity.
        /// </summary>
        public static void ClearEnemyTargetsFor(DaggerfallEntityBehaviour downedEntity)
        {
            if (downedEntity == null)
                return;

            foreach (DaggerfallEntityBehaviour enemy in ActiveGameObjectDatabase.GetActiveEnemyBehaviours())
            {
                if (enemy == null)
                    continue;

                EnemySenses senses = enemy.GetComponent<EnemySenses>();
                if (senses != null)
                {
                    if (senses.Target == downedEntity)
                    {
                        senses.Target = null;
                        senses.OldTarget = null;
                        senses.LastKnownTargetPos = EnemySenses.ResetPlayerPos;
                        senses.PredictedTargetPos = EnemySenses.ResetPlayerPos;
                    }

                    if (senses.SecondaryTarget == downedEntity)
                    {
                        senses.SecondaryTarget = null;
                    }
                }
            }
        }

        #endregion

        #region Remote Player Replication & Transform Streaming

        public readonly Dictionary<int, MsgPlayerProfile> connectedPlayerProfiles = new Dictionary<int, MsgPlayerProfile>();
        public Dictionary<int, MsgPlayerProfile> ConnectedPlayerProfiles => connectedPlayerProfiles;
        public readonly Dictionary<int, NativePlayerPuppet> remotePlayerPuppets = new Dictionary<int, NativePlayerPuppet>();
        public Dictionary<int, NativePlayerPuppet> RemotePlayerPuppets => remotePlayerPuppets;
        private readonly Dictionary<int, float> nextPuppetRecoveryLogTime = new Dictionary<int, float>();

        private float playerStreamTimer = 0f;
        private Vector3 lastLocalPlayerPos;
        private float lastLocalPlayerYaw;
        private bool lastLocalPlayerCrouching;
        private bool lastLocalPlayerSitting;
        private byte lastLocalPlayerMountState;
        private byte lastLocalPlayerWildshapeForm;
        private byte lastLocalPlayerLightSourceType;
        private bool suppressClientWeatherEcho = false;
        private bool? cachedWeathermancerEnabled;
        public bool localPlayerIsSitting = false;
        private float sitCameraOffset = 0f;

        /// <summary>
        /// Toggles seated roleplay posture for the local player (synchronized to all remote puppets).
        /// Automatically cancels upon moving, jumping, crouching, attacking, or mounting.
        /// </summary>
        public void ToggleLocalPlayerSit()
        {
            if (!IsInActive3DWorld())
                return;

            if (DFUPlayerLifecycleController.Instance != null && DFUPlayerLifecycleController.Instance.IsDowned)
                return;

            if (FreeCamController.Instance != null && FreeCamController.Instance.IsActive)
                return;

            PlayerMotor motor = GameManager.Instance != null ? GameManager.Instance.PlayerMotor : null;
            if (motor == null)
                return;

            if (!localPlayerIsSitting)
            {
                if (motor.IsRiding || motor.IsSwimming || motor.IsClimbing || motor.IsLevitating || !motor.IsGrounded)
                {
                    DaggerfallUI.AddHUDText("You must be standing on solid ground to sit.");
                    return;
                }
                if (motor.IsCrouching)
                    motor.IsCrouching = false;

                localPlayerIsSitting = true;
                DaggerfallUI.AddHUDText("Sitting down. (Press X or move to stand up)");
            }
            else
            {
                localPlayerIsSitting = false;
                DaggerfallUI.AddHUDText("Standing up.");
            }
        }

        private void UpdateLocalPlayerSitInput()
        {
            if (!IsInActive3DWorld())
            {
                localPlayerIsSitting = false;
                return;
            }

            bool uiBlocking =
                (DaggerfallUI.UIManager != null && DaggerfallUI.UIManager.WindowCount > 0) ||
                (DMChatController.Instance != null && DMChatController.Instance.IsChatOpen) ||
                GameManager.IsGamePaused ||
                showTtrpgSuite || showDebugGui || showDmGui || showLootGui || showQuestGui || showPlayerInteractionWindow || showTradeWindow;

            if (!uiBlocking && Input.GetKeyDown(KeyCode.X) && !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl))
            {
                ToggleLocalPlayerSit();
            }

            if (localPlayerIsSitting)
            {
                PlayerMotor motor = GameManager.Instance != null ? GameManager.Instance.PlayerMotor : null;
                bool movedOrActed =
                    (InputManager.Instance != null && (
                        Mathf.Abs(InputManager.Instance.Horizontal) > 0.1f ||
                        Mathf.Abs(InputManager.Instance.Vertical) > 0.1f ||
                        InputManager.Instance.ActionStarted(InputManager.Actions.Jump) ||
                        InputManager.Instance.ActionStarted(InputManager.Actions.Crouch))) ||
                    (motor != null && (motor.IsCrouching || motor.IsRiding || motor.IsSwimming || motor.IsClimbing || !motor.IsGrounded)) ||
                    (GameManager.Instance.WeaponManager != null && GameManager.Instance.WeaponManager.ScreenWeapon != null && GameManager.Instance.WeaponManager.ScreenWeapon.IsAttacking()) ||
                    (DFUPlayerLifecycleController.Instance != null && DFUPlayerLifecycleController.Instance.IsDowned);

                if (movedOrActed)
                {
                    localPlayerIsSitting = false;
                }
            }
        }

        public override void LateUpdate()
        {
            base.LateUpdate();

            // Smoothly adjust local first-person camera eye height by exact delta while sitting
            // (zero drift whether HeadBobber is enabled or disabled, and never fights PlayerHeightChanger)
            float targetOffset = localPlayerIsSitting ? -0.42f : 0f;
            if (Mathf.Abs(sitCameraOffset - targetOffset) > 0.001f)
            {
                float prevOffset = sitCameraOffset;
                sitCameraOffset = Mathf.Lerp(sitCameraOffset, targetOffset, Time.deltaTime * 10f);
                if (Mathf.Abs(sitCameraOffset - targetOffset) < 0.002f)
                    sitCameraOffset = targetOffset;

                float delta = sitCameraOffset - prevOffset;
                if (Mathf.Abs(delta) > 0.0001f &&
                    GameManager.Instance != null &&
                    GameManager.Instance.MainCamera != null &&
                    (FreeCamController.Instance == null || !FreeCamController.Instance.IsActive))
                {
                    Transform camT = GameManager.Instance.MainCamera.transform;
                    Vector3 lp = camT.localPosition;
                    lp.y += delta;
                    camT.localPosition = lp;

                    if (GameManager.Instance.PlayerObject != null)
                    {
                        HeadBobber bobber = GameManager.Instance.PlayerObject.GetComponent<HeadBobber>();
                        if (bobber != null)
                        {
                            Vector3 rest = bobber.RestPos;
                            rest.y += delta;
                            bobber.RestPos = rest;
                        }
                    }
                }
            }
        }
        private bool lastLocalPlayerAttacking;
        private int lastLocalPlayerWeaponType;
        private bool lastLocalPlayerInside;
        private bool lastLocalPlayerInsideDungeon;
        private int lastLocalPlayerBuildingKey;
        private bool lastLocalPlayerInvisible;
        private float playerHeartbeatTimer = 0f;
        private bool isSyncingTransition = false;

        private byte DetectLocalMountState()
        {
            if (GameManager.Instance == null)
                return 0;

            TransportManager tm = GameManager.Instance.TransportManager;
            if (tm != null)
            {
                if (tm.TransportMode == TransportModes.Horse)
                    return 1;
                if (tm.TransportMode == TransportModes.Cart)
                    return 2;
                if (tm.TransportMode == TransportModes.Ship || tm.IsOnShip())
                    return 3;
            }

            // Detect Tier 3 mods directly via cached reflection (Dragon Rider, Airships, Come Sail Away)
            if (DMModAbilitiesController.Instance != null)
            {
                byte modMount = DMModAbilitiesController.Instance.DetectTier3ModMountState();
                if (modMount != 0)
                    return modMount;
            }

            // Detect Tier 3 Dragon Rider or Airships mod vehicles cleanly by player hierarchy / nearby rideable parent
            GameObject player = GameManager.Instance.PlayerObject;
            if (player != null)
            {
                Transform p = player.transform.parent;
                while (p != null)
                {
                    string pn = p.name.ToLowerInvariant();
                    if (pn.Contains("dragon"))
                        return 4;
                    if (pn.Contains("airship"))
                        return 5;
                    if (pn.Contains("ship") || pn.Contains("boat") || pn.Contains("sail"))
                        return 3;
                    p = p.parent;
                }
            }

            return 0;
        }

        private void StreamLocalPlayerTransform()
        {
            GameObject player = GameManager.Instance.PlayerObject;
            if (player == null)
                return;

            playerStreamTimer += Time.deltaTime;
            playerHeartbeatTimer += Time.deltaTime;
            if (playerStreamTimer < 0.05f) // 20 Hz
                return;

            playerStreamTimer = 0f;

            Vector3 currentPos = player.transform.position;
            float currentYaw = player.transform.eulerAngles.y;

            bool isCrouching = GameManager.Instance.PlayerMotor != null && GameManager.Instance.PlayerMotor.IsCrouching;
            bool isSitting = localPlayerIsSitting && !isCrouching;
            byte mountState = DetectLocalMountState();
            byte wildshapeForm = DMModAbilitiesController.Instance != null ? DMModAbilitiesController.Instance.DetectLocalWildshapeForm() : (byte)0;
            byte lightSourceType = HandheldLightController.DetectLocalLightSourceKind();
            bool isAttacking = GameManager.Instance.WeaponManager != null && GameManager.Instance.WeaponManager.ScreenWeapon != null && GameManager.Instance.WeaponManager.ScreenWeapon.IsAttacking();
            int weaponType = (int)(GameManager.Instance.WeaponManager != null && GameManager.Instance.WeaponManager.ScreenWeapon != null ? GameManager.Instance.WeaponManager.ScreenWeapon.WeaponType : WeaponTypes.None);

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            bool isInside = pee != null && pee.IsPlayerInside;
            bool isInsideDungeon = pee != null && pee.IsPlayerInsideDungeon;
            int buildingKey = (pee != null && pee.IsPlayerInsideBuilding) ? pee.BuildingDiscoveryData.buildingKey : 0;
            bool isInvisible = isDmInvisible || (GameManager.Instance.PlayerEntity != null && (GameManager.Instance.PlayerEntity.MagicalConcealmentFlags.HasFlag(MagicalConcealmentFlags.InvisibleTrue) || GameManager.Instance.PlayerEntity.IsInvisible));

            bool posChanged = Vector3.Distance(currentPos, lastLocalPlayerPos) > 0.02f;
            bool rotChanged = Mathf.Abs(Mathf.DeltaAngle(currentYaw, lastLocalPlayerYaw)) > 1.5f;
            bool actionChanged = (isCrouching != lastLocalPlayerCrouching) || (isSitting != lastLocalPlayerSitting) || (mountState != lastLocalPlayerMountState) || (wildshapeForm != lastLocalPlayerWildshapeForm) || (lightSourceType != lastLocalPlayerLightSourceType) || (isAttacking != lastLocalPlayerAttacking);
            bool cellChanged = (isInside != lastLocalPlayerInside) || (isInsideDungeon != lastLocalPlayerInsideDungeon) || (buildingKey != lastLocalPlayerBuildingKey);
            bool invisChanged = (isInvisible != lastLocalPlayerInvisible);
            bool heartbeat = playerHeartbeatTimer >= 0.5f;

            if (posChanged || rotChanged || actionChanged || cellChanged || invisChanged || heartbeat)
            {
                playerHeartbeatTimer = 0f;
                lastLocalPlayerPos = currentPos;
                lastLocalPlayerYaw = currentYaw;
                lastLocalPlayerCrouching = isCrouching;
                lastLocalPlayerSitting = isSitting;
                lastLocalPlayerMountState = mountState;
                lastLocalPlayerWildshapeForm = wildshapeForm;
                lastLocalPlayerLightSourceType = lightSourceType;
                lastLocalPlayerAttacking = isAttacking;
                lastLocalPlayerWeaponType = weaponType;
                lastLocalPlayerInside = isInside;
                lastLocalPlayerInsideDungeon = isInsideDungeon;
                lastLocalPlayerBuildingKey = buildingKey;
                lastLocalPlayerInvisible = isInvisible;

                bool isMoving = posChanged;

                MsgPlayerTransform msg = new MsgPlayerTransform
                {
                    connectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                    position = ToWirePosition(currentPos, isInside || isInsideDungeon),
                    yaw = currentYaw,
                    isMoving = isMoving,
                    isCrouching = isCrouching,
                    isSitting = isSitting,
                    mountState = mountState,
                    wildshapeForm = wildshapeForm,
                    lightSourceType = lightSourceType,
                    isAttacking = isAttacking,
                    weaponType = weaponType,
                    isInside = isInside,
                    isInsideDungeon = isInsideDungeon,
                    buildingKey = buildingKey,
                    isInvisible = isInvisible
                };

                if (NetworkSession.IsHost)
                {
                    NetworkServer.SendToAll(msg);
                }
                else if (NetworkClient.isConnected && NetworkClient.connection != null)
                {
                    NetworkClient.Send(msg);
                }
            }
        }

        public MsgPlayerProfile BuildLocalPlayerProfile(int connId)
        {
            GameObject player = GameManager.Instance.PlayerObject;
            Vector3 pos = player != null ? player.transform.position : Vector3.zero;
            float yaw = player != null ? player.transform.eulerAngles.y : 0f;

            string pName = "Adventurer";
            int gender = 0;
            string career = "Warrior";
            string race = "Breton";

            if (GameManager.Instance.PlayerEntity != null)
            {
                pName = GameManager.Instance.PlayerEntity.Name;
                gender = GameManager.Instance.PlayerEntity.Gender == DaggerfallWorkshop.Game.Entity.Genders.Male ? 0 : 1;
                if (GameManager.Instance.PlayerEntity.Career != null)
                    career = GameManager.Instance.PlayerEntity.Career.Name;
                race = GameManager.Instance.PlayerEntity.Race.ToString();
            }

            bool isDm = (connId == 0 && (NetworkSession.IsServer || localLobbyIsDm)) || (localConnectionId == connId && localLobbyIsDm);

            // If the entity still has the default engine placeholder 'Nameless', resolve to character or lobby nickname
            if (string.IsNullOrEmpty(pName) || pName == "Nameless" || pName == "Adventurer")
            {
                if (!string.IsNullOrEmpty(localLobbyCharacterName) && localLobbyCharacterName != "Nameless")
                    pName = localLobbyCharacterName;
                else if (!string.IsNullOrEmpty(localLobbyPlayerName))
                    pName = localLobbyPlayerName;
                else
                {
                    string pref = PlayerPrefs.GetString("DFU_LastPlayerName", "");
                    if (!string.IsNullOrEmpty(pref) && pref != "Nameless")
                        pName = pref;
                }

                if (string.IsNullOrEmpty(pName) || pName == "Nameless" || pName == "Adventurer")
                {
                    pName = isDm ? "Dungeon Master" : (connId == 0 ? "Host" : $"Jugador_{connId}");
                }

                if (GameManager.Instance.PlayerEntity != null && !string.IsNullOrEmpty(pName))
                    GameManager.Instance.PlayerEntity.Name = pName;
            }

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            bool isInside = pee != null && pee.IsPlayerInside;
            bool isInsideDungeon = pee != null && pee.IsPlayerInsideDungeon;
            int bKey = (pee != null && pee.BuildingDiscoveryData.buildingKey != 0) ? pee.BuildingDiscoveryData.buildingKey : 0;

            return new MsgPlayerProfile
            {
                connectionId = connId,
                playerName = pName,
                gender = gender,
                careerName = career,
                raceName = race,
                position = ToWirePosition(pos, isInside || isInsideDungeon),
                yaw = yaw,
                isInside = isInside,
                isInsideDungeon = isInsideDungeon,
                buildingKey = bKey,
                isDm = isDm
            };
        }

        private void SpawnRemotePlayerPuppet(MsgPlayerProfile profile)
        {
            int selfConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (profile.connectionId == selfConnId || (selfConnId != -1 && profile.connectionId == selfConnId))
                return;

            if (!IsInActive3DWorld())
            {
                // Defer avatar instantiation until the player is actually inside the loaded 3D world
                return;
            }

            MsgPlayerProfile localProfile = ToLocalPlayerProfile(profile);

            if (remotePlayerPuppets.ContainsKey(profile.connectionId))
            {
                NativePlayerPuppet existing = remotePlayerPuppets[profile.connectionId];
                if (existing != null)
                {
                    bool visualIdentityChanged =
                        !string.Equals(existing.careerName ?? string.Empty, localProfile.careerName ?? string.Empty, StringComparison.OrdinalIgnoreCase) ||
                        existing.gender != localProfile.gender;

                    if (!visualIdentityChanged)
                    {
                        existing.Initialize(localProfile);
                        Transform existingBestParent = GameObjectHelper.GetBestPuppetParent();
                        if (existingBestParent != null && existing.transform.parent != existingBestParent)
                            existing.transform.SetParent(existingBestParent, true);
                        existing.gameObject.SetActive(true);
                        return;
                    }

                    // Class or gender changed since initial lobby/placeholder spawn: rebuild proxy so standing + crouch/sit sprites match!
                    DaggerfallEntityBehaviour oldEntity = existing.GetComponent<DaggerfallEntityBehaviour>();
                    if (oldEntity != null)
                        UnregisterPlayerEntity(oldEntity);
                    Destroy(existing.gameObject);
                }
                remotePlayerPuppets.Remove(profile.connectionId);
            }

            LogEntity($"[DFU Player] Spawning remote player avatar for '{profile.playerName}' (ConnId: {profile.connectionId})");
            GameObject puppetGo = GameObjectHelper.CreateRemotePlayerProxy(localProfile);
            if (puppetGo != null)
            {
                NativePlayerPuppet puppet = puppetGo.GetComponent<NativePlayerPuppet>();
                remotePlayerPuppets[profile.connectionId] = puppet;

                DaggerfallEntityBehaviour entity = puppetGo.GetComponent<DaggerfallEntityBehaviour>();
                if (entity != null)
                {
                    RegisterPlayerEntity(entity);
                }
            }
        }

        private void DespawnRemotePlayerPuppet(int connectionId)
        {
            nextPuppetRecoveryLogTime.Remove(connectionId);
            if (remotePlayerPuppets.TryGetValue(connectionId, out NativePlayerPuppet puppet))
            {
                remotePlayerPuppets.Remove(connectionId);
                if (puppet != null && puppet.gameObject != null)
                {
                    DaggerfallEntityBehaviour entity = puppet.GetComponent<DaggerfallEntityBehaviour>();
                    if (entity != null)
                    {
                        UnregisterPlayerEntity(entity);
                    }
                    LogEntity($"[DFU Player] Despawning avatar for connection {connectionId}.");
                    Destroy(puppet.gameObject);
                }
            }
            connectedPlayerProfiles.Remove(connectionId);
        }

        private void DestroyAllRemotePlayerPuppets()
        {
            foreach (var kvp in remotePlayerPuppets)
            {
                if (kvp.Value != null && kvp.Value.gameObject != null)
                {
                    DaggerfallEntityBehaviour entity = kvp.Value.GetComponent<DaggerfallEntityBehaviour>();
                    if (entity != null)
                    {
                        UnregisterPlayerEntity(entity);
                    }
                    Destroy(kvp.Value.gameObject);
                }
            }
            remotePlayerPuppets.Clear();
            connectedPlayerProfiles.Clear();
            nextPuppetRecoveryLogTime.Clear();
        }

        // Server handlers
        private void OnServerReceivePlayerProfile(NetworkConnection conn, MsgPlayerProfile msg)
        {
            msg.connectionId = conn.connectionId;
            connectedPlayerProfiles[conn.connectionId] = msg;
            LogEntity($"[DFU Player] Server registered profile for '{msg.playerName}' (ConnId: {conn.connectionId})");

            conn.Send(new MsgPlayerInit { assignedConnectionId = conn.connectionId });

            if (conn != null && conn.connectionId != 0)
            {
                if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
                {
                    conn.Send(new MsgWorldTimeSync
                    {
                        timeInSeconds = DaggerfallUnity.Instance.WorldTime.Now.ToSeconds(),
                        timeScale = DaggerfallUnity.Instance.WorldTime.TimeScale,
                        isImmediate = true
                    });
                }
                if (GameManager.HasInstance && GameManager.Instance.WeatherManager != null)
                {
                    conn.Send(new MsgWeatherSync
                    {
                        weatherType = (byte)GameManager.Instance.WeatherManager.CurrentWeather,
                        isImmediate = true
                    });
                }
            }

            if (NetworkSession.IsHost)
            {
                SpawnRemotePlayerPuppet(msg);
            }

            foreach (var client in connectedClients)
            {
                if (client.connectionId != conn.connectionId)
                    client.Send(msg);
            }

            foreach (var kvp in connectedPlayerProfiles)
            {
                if (kvp.Key != conn.connectionId)
                    conn.Send(kvp.Value);
            }

            // Synchronize all existing active server entities to new connecting client
            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value != null && kvp.Value.activeInHierarchy)
                {
                    NativeNetworkEntity netEnt = kvp.Value.GetComponent<NativeNetworkEntity>();
                    if (netEnt != null && !netEnt.isClientProxy)
                    {
                        conn.Send(netEnt.ToSpawnMessage());
                    }
                }
            }
        }

        private void UpdatePuppetCellVisibility(NativePlayerPuppet puppet, MsgPlayerTransform msg)
        {
            if (puppet == null) return;

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            bool localInside = pee != null && pee.IsPlayerInside;
            bool localDungeon = pee != null && pee.IsPlayerInsideDungeon;
            int localBuildingKey = (pee != null && pee.IsPlayerInsideBuilding) ? pee.BuildingDiscoveryData.buildingKey : 0;

            bool sameContext = false;
            if (!localInside && !msg.isInside)
            {
                sameContext = true; // Both in exterior
            }
            else if (localDungeon && msg.isInsideDungeon)
            {
                sameContext = true; // Both in dungeon
            }
            else if (localInside && !localDungeon && msg.isInside && !msg.isInsideDungeon)
            {
                sameContext = (localBuildingKey == msg.buildingKey); // Both in same interior building
            }

            puppet.SetCellVisibility(sameContext && !msg.isInvisible);
        }

        private void OnServerReceivePlayerTransform(NetworkConnection conn, MsgPlayerTransform msg)
        {
            msg.connectionId = conn.connectionId;

            if (connectedPlayerProfiles.TryGetValue(conn.connectionId, out MsgPlayerProfile cachedProfile))
            {
                cachedProfile.position = msg.position;
                cachedProfile.yaw = msg.yaw;
                cachedProfile.isInside = msg.isInside;
                cachedProfile.isInsideDungeon = msg.isInsideDungeon;
                cachedProfile.buildingKey = msg.buildingKey;
                connectedPlayerProfiles[conn.connectionId] = cachedProfile;
            }

            if (IsInActive3DWorld())
            {
                if (!remotePlayerPuppets.TryGetValue(conn.connectionId, out NativePlayerPuppet puppet) || puppet == null || puppet.gameObject == null)
                {
                    float now = Time.realtimeSinceStartup;
                    if (connectedPlayerProfiles.TryGetValue(conn.connectionId, out MsgPlayerProfile profile) &&
                        (!nextPuppetRecoveryLogTime.TryGetValue(conn.connectionId, out float nextLogTime) || now >= nextLogTime))
                    {
                        nextPuppetRecoveryLogTime[conn.connectionId] = now + 3.0f;
                        LogEntity($"[DFU Puppet] Auto-recovering missing puppet for connection {conn.connectionId} ({profile.playerName}).");
                        SpawnRemotePlayerPuppet(profile);
                    }
                    remotePlayerPuppets.TryGetValue(conn.connectionId, out puppet);
                }

                if (puppet != null)
                {
                    Vector3 localPos = FromWirePosition(msg.position, msg.isInside || msg.isInsideDungeon);
                    puppet.ApplyTransform(localPos, msg.yaw, msg.isMoving, msg.isCrouching, msg.isAttacking, msg.weaponType, msg.isSitting, msg.mountState, msg.wildshapeForm, msg.lightSourceType);
                    UpdatePuppetCellVisibility(puppet, msg);
                }
            }

            foreach (var client in connectedClients)
            {
                if (client.connectionId != conn.connectionId)
                    client.Send(msg);
            }
        }

        // Client handlers
        private void OnClientReceiveEntityTransform(MsgEntityTransform msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (DFUNetworkRegistry.TryGetEntity(msg.entityId, out GameObject go) && go != null)
            {
                NativeNetworkTransform netTrans = go.GetComponent<NativeNetworkTransform>();
                if (netTrans != null)
                {
                    NativeNetworkEntity netEnt = netTrans.netEntity != null ? netTrans.netEntity : go.GetComponent<NativeNetworkEntity>();
                    bool isInside = netEnt != null && (netEnt.isInside || netEnt.isInsideDungeon);
                    Vector3 localPos = FromWirePosition(msg.position, isInside);
                    netTrans.ApplySnapshot(localPos, msg.yaw, msg.animState);
                }
            }
        }

        private void HandleSaveLoadManagerOnLoad(SaveData_v1 saveData)
        {
            if (NetworkSession.IsActive)
            {
                RefreshLocalAndRemotePuppetsAfterWorldLoad();

                // If DM launched a New Campaign and this player brought a previously saved character,
                // warp them cleanly to their DM-assigned exterior settlement outskirts after the save settles.
                if (pendingNewCampaignSpawnAfterLoad != null)
                {
                    CampaignSpawnAssignmentDTO spawn = pendingNewCampaignSpawnAfterLoad;
                    pendingNewCampaignSpawnAfterLoad = null;
                    StartCoroutine(ApplyPendingCampaignSpawnAfterLoadCoroutine(spawn));
                }
            }
        }

        private System.Collections.IEnumerator ApplyPendingCampaignSpawnAfterLoadCoroutine(CampaignSpawnAssignmentDTO spawn)
        {
            yield return null;
            yield return new WaitForSeconds(0.25f);
            if (spawn == null || (spawn.mapPixelX == 0 && spawn.mapPixelY == 0))
                yield break;

            LogNetwork($"[DFU Campaign] Warping loaded character to New Campaign starting town: {spawn.locationName} ({spawn.regionName}) at ({spawn.mapPixelX}, {spawn.mapPixelY})");
            TeleportLocalPlayer(spawn.mapPixelX, spawn.mapPixelY);

            string msg = $"[Campaign] Starting outside {spawn.locationName} ({spawn.regionName}).";
            DaggerfallUI.AddHUDText(msg);
            if (DMChatController.Instance != null)
                DMChatController.Instance.AddLocalSystemMessage(msg);
        }

        private void HandleStartGameBehaviourOnStartGame(object sender, EventArgs e)
        {
            if (NetworkSession.IsActive)
            {
                RefreshLocalAndRemotePuppetsAfterWorldLoad();
            }
        }

        private void RefreshLocalAndRemotePuppetsAfterWorldLoad()
        {
            if (IsInActive3DWorld())
            {
                wasInActive3DWorld = true;
            }

            if (InputManager.Instance != null)
            {
                InputManager.Instance.ClearAllActions();
                InputManager.Instance.ToggleAutorun = false;
            }
            if (GameManager.Instance != null && GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.CancelMovement = true;
            }

            // Rebuild and broadcast our local character profile now that the character/save is loaded in the 3D world
            int myConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            MsgPlayerProfile updatedProfile = BuildLocalPlayerProfile(myConnId);
            connectedPlayerProfiles[myConnId] = updatedProfile;

            if (NetworkSession.IsHost)
            {
                if (GameManager.Instance != null && GameManager.Instance.PlayerEntityBehaviour != null)
                {
                    RegisterPlayerEntity(GameManager.Instance.PlayerEntityBehaviour);
                }
                RegisterExistingSceneEnemies();
                NetworkServer.SendToAll(updatedProfile);
            }
            else if (NetworkClient.isConnected)
            {
                PurgeLocalSceneEnemies();
                NetworkClient.Send(updatedProfile);
            }

            // Re-spawn or re-parent all remote player puppets so they appear in the active 3D cell
            RefreshAllRemotePlayerPuppets();
            lastLocalPlayerPos = (GameManager.Instance != null && GameManager.Instance.PlayerObject != null)
                ? GameManager.Instance.PlayerObject.transform.position
                : Vector3.zero;
            playerHeartbeatTimer = 1.0f;
            playerStreamTimer = 1.0f;
            StreamLocalPlayerTransform();
        }

        private void OnClientReceivePlayerInit(MsgPlayerInit msg)
        {
            int previousConnectionId = localConnectionId;
            localConnectionId = msg.assignedConnectionId;
            LogEntity($"[DFU Player] Assigned local connection ID: {localConnectionId}");

            // Safety cleanup: If an avatar was spawned for this connection before ID assignment, despawn it
            if (remotePlayerPuppets.ContainsKey(localConnectionId))
            {
                DespawnRemotePlayerPuppet(localConnectionId);
            }

            if (!NetworkSession.IsHost && previousConnectionId != localConnectionId)
            {
                if (NetworkClient.isConnected && NetworkClient.connection != null)
                {
                    NetworkClient.Send(BuildLocalPlayerProfile(localConnectionId));
                }
                SendLocalLobbyUpdate();
                SendReputationReportToHost();
            }
        }

        private void OnClientReceivePlayerProfile(MsgPlayerProfile msg)
        {
            // Always cache the profile on client so auto-recovery and world-load refresh can spawn the puppet
            connectedPlayerProfiles[msg.connectionId] = msg;

            // Never spawn an avatar for our own local connection
            int selfConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.connectionId == selfConnId || (selfConnId != -1 && msg.connectionId == selfConnId))
                return;

            // If we already have a puppet for this peer, rebuild if class/gender changed so both standing & pose sprites update
            if (remotePlayerPuppets.TryGetValue(msg.connectionId, out NativePlayerPuppet existingPuppet) && existingPuppet != null && existingPuppet.gameObject != null)
            {
                MsgPlayerProfile localProf = ToLocalPlayerProfile(msg);
                bool visualIdentityChanged =
                    !string.Equals(existingPuppet.careerName ?? string.Empty, localProf.careerName ?? string.Empty, StringComparison.OrdinalIgnoreCase) ||
                    existingPuppet.gender != localProf.gender;

                if (visualIdentityChanged)
                {
                    SpawnRemotePlayerPuppet(msg);
                }
                else
                {
                    existingPuppet.Initialize(localProf);
                    Transform bestParent = GameObjectHelper.GetBestPuppetParent();
                    if (bestParent != null && existingPuppet.transform.parent != bestParent)
                        existingPuppet.transform.SetParent(bestParent, true);
                    existingPuppet.gameObject.SetActive(true);
                }
            }
            else
            {
                SpawnRemotePlayerPuppet(msg);
            }

            // Do not force-transition if client is currently loading a save, respawning, or launched from the pre-game lobby
            if (msg.connectionId == 0 && !NetworkSession.IsHost && localLobbySelectionMode == 0)
            {
                PlayerEnterExit pee = GameManager.Instance != null ? GameManager.Instance.PlayerEnterExit : null;
                bool isBusyLoading = pee == null || pee.IsRespawning || (GameManager.Instance.SaveLoadManager != null && GameManager.Instance.SaveLoadManager.LoadInProgress);
                if (!isBusyLoading && GameManager.Instance.StateManager.CurrentState == StateManager.StateTypes.Game)
                {
                    if (msg.isInsideDungeon && !pee.IsPlayerInsideDungeon)
                    {
                        LogTransition("[DFU Transition] Synchronizing client into host's dungeon on join.");
                        pee.TransitionDungeonInterior(null, new StaticDoor(), GameManager.Instance.PlayerGPS.CurrentLocation, false);
                        ReparentAllPuppets();
                    }
                    else if (msg.isInside && !msg.isInsideDungeon && !pee.IsPlayerInsideBuilding && msg.buildingKey != 0)
                    {
                        LogTransition($"[DFU Transition] Synchronizing client into host's building interior ({msg.buildingKey}) on join.");
                        TransitionToBuildingByKey(msg.buildingKey);
                        ReparentAllPuppets();
                    }
                }
            }
        }

        private void OnClientReceivePlayerTransform(MsgPlayerTransform msg)
        {
            int selfConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.connectionId == selfConnId || (selfConnId != -1 && msg.connectionId == selfConnId))
                return;

            if (!connectedPlayerProfiles.TryGetValue(msg.connectionId, out MsgPlayerProfile profile))
            {
                // Fallback profile if transform arrived before or without profile packet
                profile = new MsgPlayerProfile
                {
                    connectionId = msg.connectionId,
                    playerName = msg.connectionId == 0 ? "Host" : $"Player {msg.connectionId}",
                    gender = 0,
                    careerName = "Warrior",
                    raceName = "Breton",
                    position = msg.position,
                    yaw = msg.yaw,
                    isInside = msg.isInside,
                    isInsideDungeon = msg.isInsideDungeon,
                    buildingKey = msg.buildingKey,
                    isDm = (msg.connectionId == 0)
                };
            }
            else
            {
                profile.position = msg.position;
                profile.yaw = msg.yaw;
                profile.isInside = msg.isInside;
                profile.isInsideDungeon = msg.isInsideDungeon;
                profile.buildingKey = msg.buildingKey;
            }
            connectedPlayerProfiles[msg.connectionId] = profile;

            if (!IsInActive3DWorld())
                return;

            if (!remotePlayerPuppets.TryGetValue(msg.connectionId, out NativePlayerPuppet puppet) || puppet == null || puppet.gameObject == null)
            {
                float now = Time.realtimeSinceStartup;
                if (!nextPuppetRecoveryLogTime.TryGetValue(msg.connectionId, out float nextLogTime) || now >= nextLogTime)
                {
                    nextPuppetRecoveryLogTime[msg.connectionId] = now + 3.0f;
                    LogEntity($"[DFU Puppet] Auto-recovering missing puppet for connection {msg.connectionId} ({profile.playerName}).");
                    SpawnRemotePlayerPuppet(profile);
                }
                remotePlayerPuppets.TryGetValue(msg.connectionId, out puppet);
            }

            if (puppet != null)
            {
                Transform bestParent = GameObjectHelper.GetBestPuppetParent();
                if (bestParent != null && puppet.transform.parent != bestParent)
                {
                    puppet.transform.SetParent(bestParent, true);
                }
                Vector3 localPos = FromWirePosition(msg.position, msg.isInside || msg.isInsideDungeon);
                puppet.ApplyTransform(localPos, msg.yaw, msg.isMoving, msg.isCrouching, msg.isAttacking, msg.weaponType, msg.isSitting, msg.mountState, msg.wildshapeForm);
                UpdatePuppetCellVisibility(puppet, msg);
            }
        }

        private void OnClientReceivePlayerDespawn(MsgPlayerDespawn msg)
        {
            DespawnRemotePlayerPuppet(msg.connectionId);
        }

        private void OnServerReceiveAttackEntity(NetworkConnection conn, MsgAttackEntity msg)
        {
            NativeNetworkEntity targetNet = DFUNetworkRegistry.Get(msg.entityId);
            if (targetNet == null || targetNet.gameObject == null || !targetNet.gameObject.activeInHierarchy)
                return;

            if (!remotePlayerPuppets.TryGetValue(conn.connectionId, out NativePlayerPuppet puppet) || puppet == null)
                return;

            // Distance reach check (ranged magic/dragon breath uses weaponType == -1 and allows long range)
            bool isRangedMagic = (msg.weaponType == -1);
            float maxReach = isRangedMagic ? 140.0f : 6.0f;
            float dist = Vector3.Distance(puppet.transform.position, targetNet.transform.position);
            if (dist > maxReach)
            {
                LogEntity($"[DFU Combat] Attack rejected from conn {conn.connectionId}: target out of reach ({dist:F1}m)");
                return;
            }

            DaggerfallEntityBehaviour targetBehaviour = targetNet.GetComponent<DaggerfallEntityBehaviour>();
            if (targetBehaviour == null || !(targetBehaviour.Entity is EnemyEntity targetEntity))
                return;

            int damage = msg.damage;
            // Metal material check (skip for elemental magic / dragon breath)
            if (!isRangedMagic && targetEntity.MinMetalToHit > (WeaponMaterialTypes)msg.weaponMaterial)
            {
                damage = 0;
            }

            damage = Mathf.Clamp(damage, 0, 150);

            // Apply authoritative damage
            targetEntity.DecreaseHealth(damage);

            // Switch aggro to attacking player puppet
            DaggerfallEntityBehaviour puppetBehaviour = puppet.GetComponent<DaggerfallEntityBehaviour>();
            if (puppetBehaviour != null)
            {
                EnemySenses senses = targetNet.GetComponent<EnemySenses>();
                if (senses != null)
                {
                    senses.Target = puppetBehaviour;
                    senses.SecondaryTarget = puppetBehaviour;
                    senses.OldTarget = puppetBehaviour;
                }

                EnemyMotor motor = targetNet.GetComponent<EnemyMotor>();
                if (motor != null)
                {
                    motor.MakeEnemyHostileToAttacker(puppetBehaviour);
                }
            }

            // Show blood and play hit sound on host
            if (damage > 0)
            {
                EnemyBlood blood = targetNet.GetComponent<EnemyBlood>();
                if (blood != null)
                    blood.ShowBloodSplash(targetEntity.MobileEnemy.BloodIndex, msg.hitPosition);

                EnemySounds sounds = targetNet.GetComponent<EnemySounds>();
                if (sounds != null)
                    sounds.PlayHitSound(null);
            }

            // Broadcast damage effect to all clients
            MsgEntityDamaged dmgMsg = new MsgEntityDamaged
            {
                entityId = targetNet.EntityId,
                damage = damage,
                hitPosition = msg.hitPosition,
                bloodIndex = targetEntity.MobileEnemy.BloodIndex
            };
            NetworkServer.SendToAll(dmgMsg);

            LogEntity($"[DFU Combat] Client {conn.connectionId} damaged entity {msg.entityId} for {damage} HP (Remaining: {targetEntity.CurrentHealth})");
        }

        private void OnClientReceiveEntityDamaged(MsgEntityDamaged msg)
        {
            if (NetworkSession.IsHost)
                return;

            NativeNetworkEntity netEnt = DFUNetworkRegistry.Get(msg.entityId);
            if (netEnt == null || netEnt.gameObject == null)
                return;

            if (msg.damage > 0)
            {
                EnemyBlood blood = netEnt.GetComponent<EnemyBlood>();
                if (blood != null)
                    blood.ShowBloodSplash(msg.bloodIndex, msg.hitPosition);

                EnemySounds sounds = netEnt.GetComponent<EnemySounds>();
                if (sounds != null)
                    sounds.PlayHitSound(null);
            }

            DaggerfallEntityBehaviour behaviour = netEnt.GetComponent<DaggerfallEntityBehaviour>();
            if (behaviour != null && behaviour.Entity is EnemyEntity enemy)
            {
                enemy.DecreaseHealth(msg.damage);
            }
        }

        /// <summary>
        /// Routes damage to a player across the network. If host (connId == 0), applies locally.
        /// If client (connId > 0), sends authoritative MsgPlayerDamaged to that client.
        /// </summary>
        public void SendPlayerDamage(int connId, int damage)
        {
            if (connId == 0)
            {
                if (GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.PlayerEntity.DecreaseHealth(damage);
                }
            }
            else if (NetworkServer.active)
            {
                MsgPlayerDamaged msg = new MsgPlayerDamaged
                {
                    connectionId = connId,
                    damage = damage
                };
                foreach (var client in connectedClients)
                {
                    if (client.connectionId == connId)
                    {
                        client.Send(msg);
                        break;
                    }
                }
            }
        }

        private void OnClientReceivePlayerDamaged(MsgPlayerDamaged msg)
        {
            if (msg.connectionId == localConnectionId || (!NetworkServer.active && msg.connectionId != 0))
            {
                if (GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.PlayerEntity.DecreaseHealth(msg.damage);
                }
            }
        }

        private void OnClientReceiveEntityDeath(MsgEntityDeath msg)
        {
            if (NetworkSession.IsHost)
                return;

            NativeNetworkEntity proxyNet = DFUNetworkRegistry.Get(msg.entityId);
            if (proxyNet == null)
            {
                foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
                {
                    if (kvp.Value != null)
                    {
                        NativeNetworkEntity ne = kvp.Value.GetComponent<NativeNetworkEntity>();
                        if (ne != null && (ne.EntityId == msg.entityId || (ne.loadID != 0 && ne.loadID == msg.entityId) || (msg.lootLoadID != 0 && ne.loadID == msg.lootLoadID)))
                        {
                            proxyNet = ne;
                            break;
                        }
                    }
                }
            }
            if (proxyNet == null)
            {
                float closestDist = float.MaxValue;
                foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
                {
                    if (kvp.Value != null && kvp.Value.activeInHierarchy)
                    {
                        NativeNetworkEntity ne = kvp.Value.GetComponent<NativeNetworkEntity>();
                        if (ne != null && ne.isClientProxy)
                        {
                            float d = Vector3.Distance(ne.transform.position, msg.position);
                            if (d < 3.5f && d < closestDist)
                            {
                                closestDist = d;
                                proxyNet = ne;
                            }
                        }
                    }
                }
            }
            if (proxyNet == null || proxyNet.gameObject == null)
                return;

            LogEntity($"[DFU Combat] Client received death for entity {msg.entityId} (Loot LoadID: {msg.lootLoadID})");

            // Play body fall sound at death position
            if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.DaggerfallAudioSource != null)
            {
                DaggerfallUI.Instance.DaggerfallAudioSource.PlayClipAtPoint(SoundClips.BodyFall, msg.position, 1f);
            }

            // Spawn corpse marker billboard so body rests on floor
            try
            {
                ulong assignedLoadID = msg.lootLoadID != 0 ? msg.lootLoadID : DaggerfallUnity.NextUID;
                DaggerfallLoot corpseLoot = GameObjectHelper.CreateLootableCorpseMarker(
                    GameManager.Instance.PlayerObject,
                    proxyNet.gameObject,
                    proxyNet.GetComponent<DaggerfallEntityBehaviour>()?.Entity as EnemyEntity,
                    msg.corpseTexture,
                    assignedLoadID);

                if (corpseLoot != null)
                {
                    corpseLoot.LoadID = assignedLoadID;
                    if (!string.IsNullOrEmpty(msg.itemsJson))
                    {
                        ItemData_v1[] itemArray = (ItemData_v1[])SaveLoadManager.Deserialize(typeof(ItemData_v1[]), msg.itemsJson);
                        if (itemArray != null)
                        {
                            corpseLoot.Items.DeserializeItems(itemArray);
                        }
                    }
                    DFUNetworkLootRegistry.Register(corpseLoot.LoadID, corpseLoot);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DFU Combat] Could not create client corpse marker for entity {msg.entityId}: {ex.Message}");
            }

            // If proxy is linked to a quest foe, increment kills on client quest
            QuestResourceBehaviour qrb = proxyNet.GetComponent<QuestResourceBehaviour>();
            if (qrb != null && qrb.TargetResource is Foe questFoe)
            {
                questFoe.IncrementKills();
                LogEntity($"[DFU Combat] Client quest foe killed, incremented kills for {questFoe.Symbol.Name} on quest {qrb.QuestUID}.");
            }

            // Deactivate proxy gameobject and unregister
            proxyNet.gameObject.SetActive(false);
            DFUNetworkRegistry.Unregister(msg.entityId);
            if (proxyNet.EntityId != 0 && proxyNet.EntityId != msg.entityId)
                DFUNetworkRegistry.Unregister(proxyNet.EntityId);
            if (proxyNet.entityId != Guid.Empty)
                DFUNetworkRegistry.UnregisterEntity(proxyNet.entityId);
        }

        private void OnServerReceiveRequestLootSync(NetworkConnection conn, MsgRequestLootSync msg)
        {
            DaggerfallLoot loot = DFUNetworkLootRegistry.Get(msg.loadID);
            if (loot == null || loot.Items == null)
                return;

            ItemData_v1[] itemArray = loot.Items.SerializeItems();
            string itemsJson = SaveLoadManager.Serialize(typeof(ItemData_v1[]), itemArray, false);
            conn.Send(new MsgLootSync
            {
                loadID = msg.loadID,
                itemsJson = itemsJson
            });
        }

        private void OnServerReceiveLootTakeItem(NetworkConnection conn, MsgLootTakeItem msg)
        {
            DaggerfallLoot loot = DFUNetworkLootRegistry.Get(msg.loadID);
            if (loot == null || loot.Items == null)
                return;

            DaggerfallUnityItem targetItem = loot.Items.GetItem(msg.itemUID);
            if (targetItem == null && msg.templateIndex > 0)
            {
                // Fallback for gold or split stacks where UID differed
                targetItem = loot.Items.GetItem((ItemGroups)msg.itemGroup, msg.templateIndex);
            }

            if (targetItem != null)
            {
                if (msg.stackCount > 0 && targetItem.stackCount > msg.stackCount)
                {
                    targetItem.stackCount -= msg.stackCount;
                }
                else
                {
                    loot.Items.RemoveItem(targetItem);
                }
                LogLoot($"[DFU Loot] Conn {conn.connectionId} took item '{GetSafeItemName(targetItem)}' from container {msg.loadID}. Remaining: {loot.Items.Count}");
            }
            else
            {
                LogLoot($"[DFU Loot] Item UID {msg.itemUID} not found in container {msg.loadID}.");
            }

            // Refresh Host UI if Host has this container open
            if (DaggerfallUI.Instance != null &&
                DaggerfallUI.Instance.InventoryWindow != null &&
                DaggerfallUI.Instance.InventoryWindow.IsOpen &&
                DaggerfallUI.Instance.InventoryWindow.LootTarget == loot)
            {
                DaggerfallUI.Instance.InventoryWindow.Refresh(false);
            }

            // Broadcast updated container state to all peers
            ItemData_v1[] itemArray = loot.Items.SerializeItems();
            string itemsJson = SaveLoadManager.Serialize(typeof(ItemData_v1[]), itemArray, false);
            NetworkServer.SendToAll(new MsgLootSync
            {
                loadID = loot.LoadID,
                itemsJson = itemsJson
            });
        }

        private void OnServerReceiveLootDropItem(NetworkConnection conn, MsgLootDropItem msg)
        {
            DaggerfallLoot loot = DFUNetworkLootRegistry.Get(msg.loadID);
            if (loot == null || loot.Items == null)
                return;

            if (!string.IsNullOrEmpty(msg.itemJson))
            {
                ItemData_v1 itemData = (ItemData_v1)SaveLoadManager.Deserialize(typeof(ItemData_v1), msg.itemJson);
                if (itemData != null)
                {
                    DaggerfallUnityItem droppedItem = new DaggerfallUnityItem(itemData);
                    loot.Items.AddItem(droppedItem);
                    LogLoot($"[DFU Loot] Conn {conn.connectionId} placed item '{GetSafeItemName(droppedItem)}' (UID: {droppedItem.UID}) into container {msg.loadID}. Total: {loot.Items.Count}");
                }
            }

            // Refresh Host UI if Host has this container open
            if (DaggerfallUI.Instance != null &&
                DaggerfallUI.Instance.InventoryWindow != null &&
                DaggerfallUI.Instance.InventoryWindow.IsOpen &&
                DaggerfallUI.Instance.InventoryWindow.LootTarget == loot)
            {
                DaggerfallUI.Instance.InventoryWindow.Refresh(false);
            }

            // Broadcast updated container state to all peers
            ItemData_v1[] itemArray = loot.Items.SerializeItems();
            string itemsJson = SaveLoadManager.Serialize(typeof(ItemData_v1[]), itemArray, false);
            NetworkServer.SendToAll(new MsgLootSync
            {
                loadID = loot.LoadID,
                itemsJson = itemsJson
            });
        }

        private void OnClientReceiveLootSync(MsgLootSync msg)
        {
            if (NetworkSession.IsHost)
                return;

            DaggerfallLoot loot = DFUNetworkLootRegistry.Get(msg.loadID);
            if (loot == null)
                return;

            if (!string.IsNullOrEmpty(msg.itemsJson))
            {
                ItemData_v1[] itemArray = (ItemData_v1[])SaveLoadManager.Deserialize(typeof(ItemData_v1[]), msg.itemsJson);
                if (itemArray != null)
                {
                    loot.Items.DeserializeItems(itemArray);
                }
            }
            else
            {
                loot.Items.Clear();
            }

            // Refresh open inventory window if inspecting this container
            if (DaggerfallUI.Instance != null &&
                DaggerfallUI.Instance.InventoryWindow != null &&
                DaggerfallUI.Instance.InventoryWindow.IsOpen &&
                DaggerfallUI.Instance.InventoryWindow.LootTarget == loot)
            {
                DaggerfallUI.Instance.InventoryWindow.Refresh(false);
            }
        }

        private float suppressLootDespawnUntilRealtime = 0f;

        public void SuppressLootDespawnBroadcastBriefly(float seconds = 2.5f)
        {
            float target = Time.realtimeSinceStartup + seconds;
            if (target > suppressLootDespawnUntilRealtime)
                suppressLootDespawnUntilRealtime = target;
        }

        public void NotifyLocalLootDestroyed(ulong loadID, Vector3 worldPos, bool isCorpse)
        {
            if (loadID == 0 || !NetworkSession.IsActive || !IsInActive3DWorld())
                return;
            if (Time.realtimeSinceStartup < suppressLootDespawnUntilRealtime)
                return;
            if (GameManager.Instance != null && GameManager.Instance.SaveLoadManager != null && GameManager.Instance.SaveLoadManager.LoadInProgress)
                return;

            bool isInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            MsgDespawnLoot msg = new MsgDespawnLoot
            {
                loadID = loadID,
                position = ToWirePosition(worldPos, isInside),
                isInside = isInside,
                isCorpse = isCorpse
            };

            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(msg);
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        public void ScheduleLocalLootSpawnSync(DaggerfallLoot loot)
        {
            if (loot == null || !NetworkSession.IsActive || !IsInActive3DWorld())
                return;
            StartCoroutine(SyncLocalLootSpawnNextFrame(loot));
        }

        private System.Collections.IEnumerator SyncLocalLootSpawnNextFrame(DaggerfallLoot loot)
        {
            yield return null;
            if (loot == null || !loot.gameObject.activeInHierarchy || loot.LoadID == 0 || !NetworkSession.IsActive)
                yield break;

            // Avoid syncing empty bags that are about to self-destruct unless it's a corpse
            if (loot.ContainerType == LootContainerTypes.DroppedLoot && (loot.Items == null || loot.Items.Count == 0))
                yield break;

            MsgSpawnLoot msg = CreateSpawnLootMessage(loot);
            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(msg);
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        public void ScheduleLocalImpactVfxSync(GameObject vfxGo, int archive, int record, int soundClip)
        {
            if (vfxGo == null || !NetworkSession.IsActive || !IsInActive3DWorld())
                return;
            StartCoroutine(SyncLocalImpactVfxNextFrame(vfxGo, archive, record, soundClip));
        }

        private System.Collections.IEnumerator SyncLocalImpactVfxNextFrame(GameObject vfxGo, int archive, int record, int soundClip)
        {
            yield return null;
            if (vfxGo == null || !NetworkSession.IsActive)
                yield break;

            bool isInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            MsgWorldImpactVfx msg = new MsgWorldImpactVfx
            {
                position = ToWirePosition(vfxGo.transform.position, isInside),
                isInside = isInside,
                archive = archive,
                record = record,
                soundClip = soundClip
            };

            if (NetworkServer.active)
            {
                foreach (var kv in NetworkServer.connections)
                {
                    if (kv.Value != null && kv.Value.connectionId != 0 && kv.Value.isReady)
                        kv.Value.Send(msg);
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        public void RequestAllySpawnFromServer(MobileTypes foeType, Vector3 worldPos, MobileReactions reaction)
        {
            if (!NetworkClient.isConnected || NetworkSession.IsHost || !IsInActive3DWorld())
                return;

            bool isInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            NetworkClient.Send(new MsgClientRequestAllySpawn
            {
                foeType = (int)foeType,
                position = ToWirePosition(worldPos, isInside),
                reaction = (int)reaction,
                isInside = isInside
            });
        }

        private void OnServerReceiveAllySpawnRequest(NetworkConnection conn, MsgClientRequestAllySpawn msg)
        {
            if (conn == null || !NetworkSession.ShouldHandleSpawns)
                return;

            bool hostInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            if (hostInside != msg.isInside)
                return;

            Vector3 localPos = FromWirePosition(msg.position, msg.isInside);
            GameObject[] spawned = GameObjectHelper.CreateFoeGameObjects(
                localPos,
                (MobileTypes)msg.foeType,
                1,
                (MobileReactions)msg.reaction,
                null,
                alliedToPlayer: true);

            if (spawned == null || spawned.Length == 0 || spawned[0] == null)
                return;

            GameObject ally = spawned[0];
            CharacterController cc = ally.GetComponent<CharacterController>();
            if (cc != null)
                GameObjectHelper.AlignControllerToGround(cc);

            DaggerfallEntityBehaviour deb = ally.GetComponent<DaggerfallEntityBehaviour>();
            if (deb != null && deb.Entity is EnemyEntity ee)
                ee.Items.Clear();

            // If Astrid's Guide to Necromancy is active, attach its AllyCombatController so the raised undead fights for the party
            try
            {
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type allyCtrlType = asm.GetType("VoxsNecromancyMod.AI.AllyCombatController");
                    if (allyCtrlType != null && typeof(Component).IsAssignableFrom(allyCtrlType))
                    {
                        if (ally.GetComponent(allyCtrlType) == null)
                            ally.AddComponent(allyCtrlType);
                        break;
                    }
                }
            }
            catch { }

            ally.SetActive(true);
            LogNetwork($"[DFU Ally] Authoritatively spawned allied {(MobileTypes)msg.foeType} requested by conn {conn.connectionId} at {localPos}.");
        }

        private void OnServerReceiveWorldImpactVfx(NetworkConnection conn, MsgWorldImpactVfx msg)
        {
            if (conn == null) return;
            SpawnRemoteImpactVfx(msg);
            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveWorldImpactVfx(MsgWorldImpactVfx msg)
        {
            if (NetworkSession.IsHost) return;
            SpawnRemoteImpactVfx(msg);
        }

        private void SpawnRemoteImpactVfx(MsgWorldImpactVfx msg)
        {
            bool localInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            if (localInside != msg.isInside)
                return;

            Vector3 localPos = FromWirePosition(msg.position, msg.isInside);
            bool prevSuppress = GameObjectHelper.SuppressNextVfxSync;
            GameObjectHelper.SuppressNextVfxSync = true;
            try
            {
                GameObject go = GameObjectHelper.CreateDaggerfallBillboardGameObject(msg.archive, msg.record, null);
                if (go != null)
                {
                    go.transform.position = localPos;
                    Billboard bb = go.GetComponent<Billboard>();
                    if (bb != null)
                    {
                        bb.FramesPerSecond = 12;
                        bb.FaceY = true;
                        bb.OneShot = true;
                    }
                    MeshRenderer mr = go.GetComponent<MeshRenderer>();
                    if (mr != null)
                        mr.receiveShadows = false;
                }
                if (msg.soundClip != 0 && DaggerfallUI.Instance != null && DaggerfallUI.Instance.DaggerfallAudioSource != null)
                    DaggerfallUI.Instance.DaggerfallAudioSource.PlayClipAtPoint((SoundClips)msg.soundClip, localPos, 1f);
            }
            finally
            {
                GameObjectHelper.SuppressNextVfxSync = prevSuppress;
            }
        }

        private void OnServerReceiveSpawnLoot(NetworkConnection conn, MsgSpawnLoot msg)
        {
            if (conn == null) return;
            SpawnLootFromNetworkMessage(msg);
            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveSpawnLoot(MsgSpawnLoot msg)
        {
            if (NetworkSession.IsHost)
                return;

            SpawnLootFromNetworkMessage(msg);
        }

        private void SpawnLootFromNetworkMessage(MsgSpawnLoot msg)
        {
            bool localInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            if (localInside != msg.isInside)
                return;

            DaggerfallLoot existing = DFUNetworkLootRegistry.Get(msg.loadID);
            if (existing != null)
                return;

            Vector3 localPos = FromWirePosition(msg.position, msg.isInside);
            Transform parent = GameManager.Instance.IsPlayerInside ?
                (GameManager.Instance.IsPlayerInsideDungeon ? GameManager.Instance.PlayerEnterExit.Dungeon?.transform : GameManager.Instance.PlayerEnterExit.Interior?.transform) :
                GameManager.Instance.StreamingTarget?.transform;

            bool prevSuppress = GameObjectHelper.SuppressNextLootSpawnSync;
            GameObjectHelper.SuppressNextLootSpawnSync = true;
            try
            {
                DaggerfallLoot loot = GameObjectHelper.CreateLootContainer(
                    (LootContainerTypes)msg.containerType,
                    (InventoryContainerImages)msg.containerImage,
                    localPos,
                    parent,
                    msg.textureArchive,
                    msg.textureRecord,
                    msg.loadID);

                if (loot != null)
                {
                    loot.LoadID = msg.loadID;
                    loot.entityName = msg.entityName;
                    loot.isEnemyClass = msg.isEnemyClass;
                    loot.customDrop = true;
                    loot.WorldContext = GameManager.Instance.PlayerEnterExit != null ? GameManager.Instance.PlayerEnterExit.WorldContext : WorldContext.Exterior;
                    if (!GameManager.Instance.IsPlayerInside && GameManager.Instance.StreamingWorld != null)
                        GameManager.Instance.StreamingWorld.TrackLooseObject(loot.gameObject, true);

                    if (!string.IsNullOrEmpty(msg.itemsJson))
                    {
                        ItemData_v1[] itemArray = (ItemData_v1[])SaveLoadManager.Deserialize(typeof(ItemData_v1[]), msg.itemsJson);
                        if (itemArray != null)
                            loot.Items.DeserializeItems(itemArray);
                    }
                    DFUNetworkLootRegistry.Register(msg.loadID, loot);
                }
            }
            finally
            {
                GameObjectHelper.SuppressNextLootSpawnSync = prevSuppress;
            }
        }

        private void OnServerReceiveDespawnLoot(NetworkConnection conn, MsgDespawnLoot msg)
        {
            if (conn == null) return;
            ApplyDespawnLootLocal(msg);
            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveDespawnLoot(MsgDespawnLoot msg)
        {
            if (NetworkSession.IsHost)
                return;

            ApplyDespawnLootLocal(msg);
        }

        private void ApplyDespawnLootLocal(MsgDespawnLoot msg)
        {
            DaggerfallLoot loot = DFUNetworkLootRegistry.Get(msg.loadID);

            // Proximity fallback for corpses/bags whose LoadID wasn't matched in registry (e.g. pre-existing scene corpse)
            if (loot == null && msg.isCorpse)
            {
                bool localInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
                if (localInside == msg.isInside)
                {
                    Vector3 localPos = FromWirePosition(msg.position, msg.isInside);
                    float bestDist = 3.0f;
                    foreach (DaggerfallLoot candidate in ActiveGameObjectDatabase.GetActiveLoot())
                    {
                        if (candidate == null || candidate.ContainerType != LootContainerTypes.CorpseMarker)
                            continue;
                        float d = Vector3.Distance(candidate.transform.position, localPos);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            loot = candidate;
                        }
                    }
                }
            }

            if (loot != null)
            {
                loot.suppressedNetworkDespawn = true;
                DFUNetworkLootRegistry.Unregister(loot.LoadID);
                if (msg.loadID != 0)
                    DFUNetworkLootRegistry.Unregister(msg.loadID);
                Destroy(loot.gameObject);
            }
        }

        #endregion

        #region Door Synchronization

        private struct ServerDoorStateRecord
        {
            public ulong loadID;
            public Vector3 position;
            public bool isOpen;
        }

        private readonly Dictionary<string, ServerDoorStateRecord> serverDoorStates = new Dictionary<string, ServerDoorStateRecord>();

        private static string GetDoorStateKey(ulong loadID, Vector3 pos)
        {
            if (loadID != 0)
                return loadID.ToString();
            return $"{Mathf.RoundToInt(pos.x * 2f)}_{Mathf.RoundToInt(pos.y * 2f)}_{Mathf.RoundToInt(pos.z * 2f)}";
        }

        private void RecordServerDoorState(MsgDoorToggle msg)
        {
            string key = GetDoorStateKey(msg.loadID, msg.position);
            serverDoorStates[key] = new ServerDoorStateRecord
            {
                loadID = msg.loadID,
                position = msg.position,
                isOpen = msg.isOpen
            };
        }

        private void OnLocalDoorStateChanged(DaggerfallActionDoor door, bool isOpen, bool instant)
        {
            if (door == null) return;
            BroadcastOrSendDoorToggle(door.LoadID, door.transform.position, isOpen, instant);
        }

        private void OnLocalSpecialDoorStateChanged(DaggerfallActionDoorSpecial door, bool isOpen, bool instant)
        {
            if (door == null) return;
            BroadcastOrSendDoorToggle(door.LoadID, door.transform.position, isOpen, instant);
        }

        public void BroadcastOrSendDoorToggle(ulong loadID, Vector3 position, bool isOpen, bool instant)
        {
            MsgDoorToggle msg = new MsgDoorToggle
            {
                loadID = loadID,
                position = position,
                isOpen = isOpen,
                instant = instant
            };

            if (NetworkServer.active)
            {
                RecordServerDoorState(msg);
                foreach (var client in connectedClients)
                {
                    if (client != null)
                        client.Send(msg);
                }
            }
            else if (NetworkClient.active && NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        private void OnServerReceiveDoorToggle(NetworkConnection conn, MsgDoorToggle msg)
        {
            RecordServerDoorState(msg);

            // Forward to all clients except sender
            foreach (var client in connectedClients)
            {
                if (client != null && client.connectionId != conn.connectionId)
                {
                    client.Send(msg);
                }
            }

            // Apply locally on host server
            if (NetworkClient.active)
            {
                ApplyDoorToggleLocally(msg);
            }
        }

        private void OnServerReceiveRequestDoorSync(NetworkConnection conn, MsgRequestDoorSync msg)
        {
            foreach (var kvp in serverDoorStates)
            {
                if (kvp.Value.isOpen)
                {
                    conn.Send(new MsgDoorToggle
                    {
                        loadID = kvp.Value.loadID,
                        position = kvp.Value.position,
                        isOpen = true,
                        instant = true
                    });
                }
            }
        }

        private void OnClientReceiveDoorToggle(MsgDoorToggle msg)
        {
            if (NetworkSession.IsHost)
                return;

            ApplyDoorToggleLocally(msg);
        }

        private void ApplyDoorToggleLocally(MsgDoorToggle msg)
        {
            DaggerfallActionDoor door = DFUNetworkDoorRegistry.FindDoor(msg.loadID, msg.position);
            if (door != null)
            {
                DaggerfallActionDoor.IsApplyingNetworkSync = true;
                try
                {
                    if (msg.isOpen)
                        door.CurrentLockValue = 0;
                    door.SetOpen(msg.isOpen, msg.instant, ignoreLocks: true);
                }
                finally
                {
                    DaggerfallActionDoor.IsApplyingNetworkSync = false;
                }
                return;
            }

            DaggerfallActionDoorSpecial special = DFUNetworkDoorRegistry.FindSpecialDoor(msg.loadID, msg.position);
            if (special != null)
            {
                DaggerfallActionDoorSpecial.IsApplyingNetworkSync = true;
                try
                {
                    special.SetOpen(msg.isOpen, msg.instant, ignoreLocks: true);
                }
                finally
                {
                    DaggerfallActionDoorSpecial.IsApplyingNetworkSync = false;
                }
            }
        }

        public void RequestDoorStateCatchup()
        {
            if (NetworkClient.active && NetworkClient.isConnected && !NetworkSession.IsHost)
            {
                StartCoroutine(CoRequestDoorStateCatchup());
            }
        }

        private System.Collections.IEnumerator CoRequestDoorStateCatchup()
        {
            // Wait 2 frames to allow new interior/dungeon block doors to finish instantiation
            yield return null;
            yield return null;

            if (NetworkClient.active && NetworkClient.isConnected)
            {
                NetworkClient.Send(new MsgRequestDoorSync());
            }
        }

        #endregion

        #region DM World & Economy Helpers & Handlers

        private void DrawPartyMemberSelector(ref int selectedConnId)
        {
            GUILayout.BeginHorizontal();
            bool allSel = (selectedConnId == -1);
            if (GUILayout.Button("✦ Todos (Party) ✦", allSel ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(24)))
            {
                selectedConnId = -1;
            }
            bool dmSel = (selectedConnId == 0);
            if (GUILayout.Button("DM (Tú)", dmSel ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(24)))
            {
                selectedConnId = 0;
            }

            foreach (var kvp in connectedPlayerProfiles)
            {
                if (kvp.Key == 0) continue;
                string pName = !string.IsNullOrEmpty(kvp.Value.playerName) ? kvp.Value.playerName : $"Jugador {kvp.Key}";
                bool isSel = (selectedConnId == kvp.Key);
                if (GUILayout.Button(pName, isSel ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(24)))
                {
                    selectedConnId = kvp.Key;
                }
            }
            GUILayout.EndHorizontal();

            string targetLabel = selectedConnId == -1 ? "Todos los miembros de la party" : (selectedConnId == 0 ? "DM (Tú)" : (connectedPlayerProfiles.TryGetValue(selectedConnId, out var p) ? p.playerName : $"ID {selectedConnId}"));
            GUILayout.Label($"<color=#AAAAAA>Destinatario:</color> <color=#FFDF78><b>{targetLabel}</b></color>");
        }

        private void OnClientReceiveEarthquake(MsgEarthquake msg)
        {
            if (NetworkSession.IsHost) return;
            StartCoroutine(EarthquakeCoroutine(msg.duration, msg.magnitude));
        }

        private void OnClientReceivePlayWorldSound(MsgPlayWorldSound msg)
        {
            if (NetworkSession.IsHost) return;
            DaggerfallUI.Instance?.PlayOneShot((SoundClips)msg.soundClip);
        }

        private void OnClientReceiveGrantGold(MsgGrantGold msg)
        {
            if (NetworkSession.IsHost) return;
            if (msg.targetConnectionId != -1 && msg.targetConnectionId != localConnectionId) return;

            if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.GoldPieces += msg.amount;
                DaggerfallUI.AddHUDText($"[DM Fortuna] ¡El Dungeon Master te ha otorgado {msg.amount:N0} piezas de oro!");
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.GoldPieces);
            }
        }

        private void OnClientReceivePardonCrimes(MsgPardonCrimes msg)
        {
            if (NetworkSession.IsHost) return;
            if (msg.targetConnectionId != -1 && msg.targetConnectionId != localConnectionId) return;

            if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.CrimeCommitted = PlayerEntity.Crimes.None;
                int region = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentRegionIndex : -1;
                if (region >= 0 && region < GameManager.Instance.PlayerEntity.RegionData.Length)
                {
                    GameManager.Instance.PlayerEntity.RegionData[region].LegalRep = 50;
                }
                DaggerfallUI.AddHUDText("[DM Indulto] ¡El Dungeon Master ha perdonado todos tus crímenes y restaurado tu reputación legal!");
            }
        }

        private void OnClientReceiveGrantForgedItem(MsgGrantForgedItem msg)
        {
            if (NetworkSession.IsHost) return;
            if (msg.targetConnectionId != -1 && msg.targetConnectionId != localConnectionId) return;

            if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
            {
                DaggerfallUnityItem item = null;
                if (!string.IsNullOrEmpty(msg.serializedItemJson))
                {
                    try
                    {
                        ItemData_v1 data = (ItemData_v1)SaveLoadManager.Deserialize(typeof(ItemData_v1), msg.serializedItemJson);
                        if (data != null)
                            item = new DaggerfallUnityItem(data);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[DM Loot Forge] Failed deserializing custom granted item: {ex.Message}");
                    }
                }
                else if (msg.isWeapon)
                {
                    item = ItemBuilder.CreateWeapon((Weapons)msg.itemType, (WeaponMaterialTypes)msg.materialType);
                }
                else
                {
                    item = ItemBuilder.CreateArmor(GameManager.Instance.PlayerEntity.Gender, GameManager.Instance.PlayerEntity.Race, (Armor)msg.itemType, (ArmorMaterialTypes)msg.materialType);
                }

                if (item != null)
                {
                    GameManager.Instance.PlayerEntity.Items.AddItem(item);
                    DaggerfallUI.AddHUDText($"[DM Loot Forge] ¡El Dungeon Master te ha entregado: {item.LongName}!");
                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
                }
            }
        }

        public void GrantCustomItemToTarget(DaggerfallUnityItem item, bool toInventory, int targetConnId)
        {
            if (item == null || !NetworkSession.ShouldHandleSpawns)
                return;

            if (!toInventory)
            {
                SpawnCustomLootContainer(item.LongName, "Bolsa / Suelo", new List<DaggerfallUnityItem> { item });
                return;
            }

            if (targetConnId == 0 || targetConnId == -1)
            {
                if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
                {
                    ItemData_v1 cloneData = item.GetSaveData();
                    DaggerfallUnityItem localCopy = new DaggerfallUnityItem(cloneData);
                    GameManager.Instance.PlayerEntity.Items.AddItem(localCopy);
                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
                }
            }

            if (NetworkServer.active && targetConnId != 0)
            {
                ItemData_v1 data = item.GetSaveData();
                string json = SaveLoadManager.Serialize(typeof(ItemData_v1), data, false);
                MsgGrantForgedItem msg = new MsgGrantForgedItem
                {
                    targetConnectionId = targetConnId,
                    serializedItemJson = json
                };

                if (targetConnId == -1)
                {
                    NetworkServer.SendToAll(msg);
                    DaggerfallUI.AddHUDText($"[DM Loot Forge] Entregado '{item.LongName}' a TODA la party.");
                }
                else if (NetworkServer.connections.TryGetValue(targetConnId, out var conn) && conn != null)
                {
                    conn.Send(msg);
                    string tName = connectedPlayerProfiles.TryGetValue(targetConnId, out var p) ? p.playerName : $"ID {targetConnId}";
                    DaggerfallUI.AddHUDText($"[DM Loot Forge] Entregado '{item.LongName}' a {tName}.");
                }
            }
            else if (targetConnId == 0)
            {
                DaggerfallUI.AddHUDText($"[DM Loot Forge] Añadido '{item.LongName}' a tu inventario.");
            }
        }

        #endregion

        #region Cell Transition Coordination

        public void ReparentAllPuppets()
        {
            Transform bestParent = GameObjectHelper.GetBestPuppetParent();
            foreach (var kvp in remotePlayerPuppets)
            {
                if (kvp.Value != null && kvp.Value.gameObject != null)
                {
                    kvp.Value.transform.SetParent(bestParent, true);
                }
            }
            RefreshAllClientEnemyProxies();
        }

        public void RefreshAllRemotePlayerPuppets()
        {
            Transform bestParent = GameObjectHelper.GetBestPuppetParent();
            foreach (var kvp in connectedPlayerProfiles)
            {
                int connId = kvp.Key;
                int selfConnId = NetworkSession.IsHost ? 0 : localConnectionId;
                if (connId == selfConnId || (selfConnId != -1 && connId == selfConnId))
                    continue;

                if (!remotePlayerPuppets.TryGetValue(connId, out NativePlayerPuppet puppet) || puppet == null || puppet.gameObject == null)
                {
                    LogEntity($"[DFU Puppet] Refreshing missing puppet for connection {connId} ({kvp.Value.playerName}).");
                    SpawnRemotePlayerPuppet(kvp.Value);
                }
                else
                {
                    puppet.transform.SetParent(bestParent, true);
                    puppet.gameObject.SetActive(true);
                }
            }
            RefreshAllClientEnemyProxies();
        }

        /// <summary>
        /// Transitions local player into a building interior matching the buildingKey using the authentic scene StaticDoor.
        /// Ensures interior is instantiated at the exact world coordinates with populated ExteriorDoors.
        /// </summary>
        public static bool TransitionToBuildingByKey(int buildingKey)
        {
            if (buildingKey == 0) return false;

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            if (pee == null) return false;

            DaggerfallLocation dfLocation = GameManager.Instance.StreamingWorld.CurrentPlayerLocationObject;
            if (dfLocation == null) return false;

            DaggerfallStaticDoors[] allDoors = dfLocation.gameObject.GetComponentsInChildren<DaggerfallStaticDoors>();
            if (allDoors == null || allDoors.Length == 0) return false;

            Transform doorOwner = null;
            StaticDoor targetDoor = new StaticDoor();
            bool found = false;

            foreach (DaggerfallStaticDoors dfStaticDoors in allDoors)
            {
                if (dfStaticDoors.Doors == null) continue;
                for (int i = 0; i < dfStaticDoors.Doors.Length; i++)
                {
                    if (dfStaticDoors.Doors[i].buildingKey == buildingKey)
                    {
                        targetDoor = dfStaticDoors.Doors[i];
                        doorOwner = dfStaticDoors.transform;
                        found = true;
                        break;
                    }
                }
                if (found) break;
            }

            if (!found)
            {
                Debug.LogWarning($"[DFU Transition] Could not find static door for buildingKey {buildingKey} in location {dfLocation.Summary.LocationName}.");
                return false;
            }

            // Discover and populate discovery data
            GameManager.Instance.PlayerGPS.DiscoverBuilding(buildingKey);
            if (GameManager.Instance.PlayerGPS.GetDiscoveredBuilding(buildingKey, out PlayerGPS.DiscoveredBuilding db))
            {
                pee.BuildingDiscoveryData = db;
                pee.IsPlayerInsideOpenShop = RMBLayout.IsShop(db.buildingType) && PlayerActivate.IsBuildingOpen(db.buildingType);
                pee.IsPlayerInsideTavern = RMBLayout.IsTavern(db.buildingType);
                pee.IsPlayerInsideResidence = RMBLayout.IsResidence(db.buildingType);
            }

            pee.TransitionInterior(doorOwner, targetDoor, true, false);
            return true;
        }

        private void HandleOnPreTransition(PlayerEnterExit.TransitionEventArgs args)
        {
            SuppressLootDespawnBroadcastBriefly(2.5f);

            foreach (var kvp in remotePlayerPuppets)
            {
                if (kvp.Value != null && kvp.Value.gameObject != null)
                {
                    kvp.Value.transform.SetParent(null, true);
                }
            }
        }

        private void HandleOnTransitionInterior(PlayerEnterExit.TransitionEventArgs args)
        {
            if (!IsInActive3DWorld() || isCreatingCharacterForLobby)
                return;

            ReparentAllPuppets();
            RefreshAllClientEnemyProxies();
            RequestDoorStateCatchup();
        }

        private void HandleOnTransitionExterior(PlayerEnterExit.TransitionEventArgs args)
        {
            if (!IsInActive3DWorld() || isCreatingCharacterForLobby)
                return;

            ReparentAllPuppets();
            RefreshAllClientEnemyProxies();
            lastLocalPlayerPos = (GameManager.Instance != null && GameManager.Instance.PlayerObject != null)
                ? GameManager.Instance.PlayerObject.transform.position
                : Vector3.zero;
            playerHeartbeatTimer = 1.0f;
            playerStreamTimer = 1.0f;
            StreamLocalPlayerTransform();
        }

        private void HandleOnTransitionDungeonInterior(PlayerEnterExit.TransitionEventArgs args)
        {
            if (!IsInActive3DWorld() || isCreatingCharacterForLobby)
                return;

            ReparentAllPuppets();
            RefreshAllClientEnemyProxies();
            RequestDoorStateCatchup();
            PlayerEnterExit pee = GameManager.Instance != null ? GameManager.Instance.PlayerEnterExit : null;
            bool isBusyLoading = (pee != null && pee.IsRespawning) || (GameManager.Instance != null && GameManager.Instance.SaveLoadManager != null && GameManager.Instance.SaveLoadManager.LoadInProgress);
            if (!isSyncingTransition && !isBusyLoading && NetworkSession.IsActive && IsInActive3DWorld() && !isCreatingCharacterForLobby)
            {
                BroadcastTransition(PlayerEnterExit.TransitionType.ToDungeonInterior, 0, false);
            }
        }

        private void HandleOnTransitionDungeonExterior(PlayerEnterExit.TransitionEventArgs args)
        {
            if (!IsInActive3DWorld() || isCreatingCharacterForLobby)
                return;

            ReparentAllPuppets();
            RefreshAllClientEnemyProxies();
            PlayerEnterExit pee = GameManager.Instance != null ? GameManager.Instance.PlayerEnterExit : null;
            bool isBusyLoading = (pee != null && pee.IsRespawning) || (GameManager.Instance != null && GameManager.Instance.SaveLoadManager != null && GameManager.Instance.SaveLoadManager.LoadInProgress);
            if (!isSyncingTransition && !isBusyLoading && NetworkSession.IsActive && IsInActive3DWorld() && !isCreatingCharacterForLobby)
            {
                BroadcastTransition(PlayerEnterExit.TransitionType.ToDungeonExterior, 0, false);
            }
        }

        private void BroadcastTransition(PlayerEnterExit.TransitionType type, int buildingKey, bool isGatherParty = false)
        {
            if (!IsInActive3DWorld() || isCreatingCharacterForLobby)
                return;

            GameObject player = GameManager.Instance.PlayerObject;
            Vector3 pos = player != null ? player.transform.position : Vector3.zero;
            float yaw = player != null ? player.transform.eulerAngles.y : 0f;
            bool isTargetInside = (type == PlayerEnterExit.TransitionType.ToBuildingInterior ||
                                   type == PlayerEnterExit.TransitionType.ToDungeonInterior);
            Vector3 wirePos = (player != null) ? ToWirePosition(pos, isTargetInside) : Vector3.zero;

            DFPosition mapPixel = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentMapPixel : new DFPosition();

            MsgPlayerTransition msg = new MsgPlayerTransition
            {
                connectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                transitionType = (int)type,
                buildingKey = buildingKey,
                mapPixelX = mapPixel.X,
                mapPixelY = mapPixel.Y,
                playerPosition = wirePos,
                playerYaw = yaw,
                isGatherParty = isGatherParty
            };

            if (NetworkSession.IsHost)
            {
                NetworkServer.SendToAll(msg);
            }
            else if (NetworkClient.isConnected && NetworkClient.connection != null)
            {
                NetworkClient.Send(msg);
            }
        }

        private void OnServerReceivePlayerTransition(NetworkConnection conn, MsgPlayerTransition msg)
        {
            msg.connectionId = conn.connectionId;
            if (!IsInActive3DWorld())
            {
                LogTransition($"[DFU Transition] Skipping party transition {((PlayerEnterExit.TransitionType)msg.transitionType)} from client {conn.connectionId} while server is not in active 3D world.");
                return;
            }

            LogTransition($"[DFU Transition] Server received party transition {((PlayerEnterExit.TransitionType)msg.transitionType)} (Gather: {msg.isGatherParty}) from client {conn.connectionId}");

            foreach (var client in connectedClients)
            {
                if (client.connectionId != conn.connectionId)
                    client.Send(msg);
            }

            SyncEnemiesInCellToClient(conn, msg.transitionType, msg.buildingKey);
            ExecuteNetworkTransition(msg);
        }

        private void SyncEnemiesInCellToClient(NetworkConnection conn, int transitionType, int buildingKey)
        {
            if (!NetworkServer.active || conn == null) return;

            PlayerEnterExit.TransitionType type = (PlayerEnterExit.TransitionType)transitionType;
            bool targetInside = (type == PlayerEnterExit.TransitionType.ToBuildingInterior || type == PlayerEnterExit.TransitionType.ToDungeonInterior);
            bool targetDungeon = (type == PlayerEnterExit.TransitionType.ToDungeonInterior);

            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value == null || !kvp.Value.activeInHierarchy) continue;
                NativeNetworkEntity netEnt = kvp.Value.GetComponent<NativeNetworkEntity>();
                if (netEnt == null || netEnt.isClientProxy) continue;

                bool match = false;
                if (!targetInside && !netEnt.isInside)
                {
                    match = true;
                }
                else if (targetDungeon && netEnt.isInsideDungeon)
                {
                    match = true;
                }
                else if (targetInside && !targetDungeon && netEnt.isInside && !netEnt.isInsideDungeon)
                {
                    match = (buildingKey == 0 || netEnt.buildingKey == buildingKey);
                }

                if (match)
                {
                    conn.Send(netEnt.ToSpawnMessage());
                }
            }
        }

        private void OnClientReceivePlayerTransition(MsgPlayerTransition msg)
        {
            int selfConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.connectionId == selfConnId)
                return;

            if (!IsInActive3DWorld() || isCreatingCharacterForLobby)
            {
                LogTransition($"[DFU Transition] Skipping party transition {((PlayerEnterExit.TransitionType)msg.transitionType)} from peer {msg.connectionId} while local client is not in active 3D world.");
                return;
            }

            LogTransition($"[DFU Transition] Client received party transition {((PlayerEnterExit.TransitionType)msg.transitionType)} (Gather: {msg.isGatherParty}) from peer {msg.connectionId}");
            ExecuteNetworkTransition(msg);
        }

        public void ExecuteNetworkTransition(MsgPlayerTransition msg)
        {
            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            if (pee == null) return;

            bool isBusyLoading = pee.IsRespawning || (GameManager.Instance.SaveLoadManager != null && GameManager.Instance.SaveLoadManager.LoadInProgress);
            if (isBusyLoading && !msg.isGatherParty)
                return;

            isSyncingTransition = true;
            try
            {
                PlayerEnterExit.TransitionType type = (PlayerEnterExit.TransitionType)msg.transitionType;

                if (msg.isGatherParty)
                {
                    bool wasInDungeon = pee.IsPlayerInsideDungeon;
                    bool wasInBuilding = pee.IsPlayerInsideBuilding;

                    // Step 1: Cross-pixel synchronization if peer is in another map pixel
                    DFPosition currentMapPixel = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentMapPixel : new DFPosition();
                    bool needsMapWarp = (msg.mapPixelX != 0 || msg.mapPixelY != 0) &&
                                        (currentMapPixel.X != msg.mapPixelX || currentMapPixel.Y != msg.mapPixelY);

                    if (needsMapWarp)
                    {
                        LogTransition($"[DFU Party] Gather Party cross-pixel warp from ({currentMapPixel.X}, {currentMapPixel.Y}) to ({msg.mapPixelX}, {msg.mapPixelY}).");
                        if (wasInDungeon)
                            pee.TransitionDungeonExteriorImmediate();
                        else if (wasInBuilding)
                            pee.TransitionExterior(false);

                        GameManager.Instance.StreamingWorld.RestoreWorldCompensationHeight(0);
                        GameManager.Instance.StreamingWorld.TeleportToCoordinates(msg.mapPixelX, msg.mapPixelY, StreamingWorld.RepositionMethods.None);
                        pee.EnableExteriorParent();

                        if (wasInDungeon && (type == PlayerEnterExit.TransitionType.ToBuildingExterior || type == PlayerEnterExit.TransitionType.ToDungeonExterior))
                        {
                            pee.NotifyNetworkExteriorTransition(true);
                        }
                    }

                    // Step 2: Interior/Dungeon cell transitions
                    if (type == PlayerEnterExit.TransitionType.ToDungeonInterior)
                    {
                        if (pee.IsPlayerInsideBuilding)
                            pee.TransitionExterior(false);

                        if (!pee.IsPlayerInsideDungeon)
                        {
                            pee.TransitionDungeonInterior(null, new StaticDoor(), GameManager.Instance.PlayerGPS.CurrentLocation, false);
                        }
                    }
                    else if (type == PlayerEnterExit.TransitionType.ToBuildingInterior)
                    {
                        if (pee.IsPlayerInsideDungeon)
                            pee.TransitionDungeonExteriorImmediate();

                        if (!pee.IsPlayerInsideBuilding || pee.BuildingDiscoveryData.buildingKey != msg.buildingKey)
                        {
                            TransitionToBuildingByKey(msg.buildingKey);
                        }
                    }
                    else if (!needsMapWarp && (type == PlayerEnterExit.TransitionType.ToBuildingExterior || type == PlayerEnterExit.TransitionType.ToDungeonExterior))
                    {
                        if (pee.IsPlayerInsideDungeon)
                            pee.TransitionDungeonExterior(false);
                        else if (pee.IsPlayerInsideBuilding)
                            pee.TransitionExterior(false);
                        else
                            pee.EnableExteriorParent();
                    }

                    // Step 3: Reposition player to host with elevation safeguard
                    if (msg.playerPosition != Vector3.zero)
                    {
                        CharacterController cc = GameManager.Instance.PlayerController;
                        if (cc != null) cc.enabled = false;

                        bool targetIsInside = pee != null && pee.IsPlayerInside;
                        Vector3 localHostPos = FromWirePosition(msg.playerPosition, targetIsInside);
                        Vector3 offset = Quaternion.Euler(0, msg.playerYaw, 0) * Vector3.right * 0.9f;
                        Vector3 targetPos = localHostPos + offset;

                        // On exterior terrain, raycast from above to align to ground surface
                        if (pee != null && !pee.IsPlayerInside)
                        {
                            Ray ray = new Ray(targetPos + Vector3.up * 100f, Vector3.down);
                            if (Physics.Raycast(ray, out RaycastHit hit, 200f))
                            {
                                targetPos.y = hit.point.y + (cc != null ? cc.height * 0.52f : 1.1f);
                            }
                        }

                        GameManager.Instance.PlayerObject.transform.position = targetPos;
                        GameManager.Instance.PlayerObject.transform.rotation = Quaternion.Euler(0, msg.playerYaw, 0);

                        if (cc != null) cc.enabled = true;
                        if (GameManager.Instance.AcrobatMotor != null)
                            GameManager.Instance.AcrobatMotor.ClearFallingDamage();

                        LogTransition($"[DFU Party] Gather Party repositioned local player to {targetPos}.");

                        // Schedule elevation ground check if outdoors
                        if (pee != null && !pee.IsPlayerInside)
                        {
                            StartCoroutine(EnsurePlayerGroundedCoroutine());
                        }
                    }
                }
                else
                {
                    switch (type)
                    {
                        case PlayerEnterExit.TransitionType.ToDungeonInterior:
                            if (!pee.IsPlayerInsideDungeon)
                            {
                                pee.TransitionDungeonInterior(null, new StaticDoor(), GameManager.Instance.PlayerGPS.CurrentLocation, true);
                            }
                            break;

                        case PlayerEnterExit.TransitionType.ToDungeonExterior:
                            if (pee.IsPlayerInsideDungeon)
                            {
                                pee.TransitionDungeonExterior(true);
                            }
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DFU Transition] Error during party cell transition: {ex.Message}");
            }
            finally
            {
                isSyncingTransition = false;
                RefreshAllRemotePlayerPuppets();
            }

            if (remotePlayerPuppets.TryGetValue(msg.connectionId, out NativePlayerPuppet puppet) && puppet != null && msg.playerPosition != Vector3.zero)
            {
                bool isTargetInside = (msg.transitionType == (int)PlayerEnterExit.TransitionType.ToBuildingInterior ||
                                       msg.transitionType == (int)PlayerEnterExit.TransitionType.ToDungeonInterior);
                Vector3 localPeerPos = FromWirePosition(msg.playerPosition, isTargetInside);
                puppet.ApplyTransform(localPeerPos, msg.playerYaw, false, false, false, (int)WeaponTypes.None);
            }
        }

        public void GatherPartyToHost()
        {
            if (!NetworkSession.IsHost) return;

            RefreshAllRemotePlayerPuppets();

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            if (pee == null) return;

            PlayerEnterExit.TransitionType type = PlayerEnterExit.TransitionType.ToBuildingExterior;
            int bKey = 0;

            if (pee.IsPlayerInsideDungeon)
                type = PlayerEnterExit.TransitionType.ToDungeonInterior;
            else if (pee.IsPlayerInsideBuilding)
            {
                type = PlayerEnterExit.TransitionType.ToBuildingInterior;
                bKey = pee.BuildingDiscoveryData.buildingKey;
            }

            BroadcastTransition(type, bKey, true);
            LogTransition($"[DFU Party] Host issued 'Gather Party' command to all connected peers (Type: {type}, BuildingKey: {bKey}).");
        }

        #endregion

        #region Debug GUI & DM Spawner

        /// <summary>
        /// Authoritatively spawns an enemy 2 meters in front of the local player.
        /// Broadcasts spawn message to all connected clients.
        /// </summary>
        public GameObject SpawnEnemyInFrontOfPlayer(MobileTypes enemyType, float hpMultiplier = 1.0f)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogSpawn("[DM Tool] Only the Server / Host can spawn authoritative enemies.");
                return null;
            }

            GameObject player = GameManager.Instance.PlayerObject;
            if (player == null)
            {
                LogSpawn("[DM Tool] PlayerObject not found.");
                return null;
            }

            Transform playerTrans = player.transform;
            // Place 2 meters forward in front of the player (in Unity, 1 unit = 1 meter)
            Vector3 spawnPos = playerTrans.position + (playerTrans.forward * 2.0f);
            Transform parent = GameObjectHelper.GetBestParent();

            GameObject go = GameObjectHelper.CreateEnemy(
                enemyType.ToString(),
                enemyType,
                spawnPos,
                MobileGender.Unspecified,
                parent,
                MobileReactions.Hostile
            );

            if (go != null)
            {
                go.transform.position = spawnPos;
                Vector3 lookDirection = playerTrans.position - go.transform.position;
                lookDirection.y = 0;
                if (lookDirection != Vector3.zero)
                    go.transform.rotation = Quaternion.LookRotation(lookDirection);

                SetupDemoEnemy setupEnemy = go.GetComponent<SetupDemoEnemy>();
                if (setupEnemy != null)
                {
                    MobileUnit mobileUnit = setupEnemy.GetMobileBillboardChild();
                    if (mobileUnit != null && mobileUnit.Enemy.Behaviour != MobileBehaviour.Flying)
                    {
                        GameObjectHelper.AlignControllerToGround(go.GetComponent<CharacterController>());
                    }
                }

                if (hpMultiplier > 1.05f)
                {
                    DaggerfallEntityBehaviour behaviour = go.GetComponent<DaggerfallEntityBehaviour>();
                    if (behaviour != null && behaviour.Entity is EnemyEntity enemyEntity)
                    {
                        enemyEntity.MaxHealth = (int)(enemyEntity.MaxHealth * hpMultiplier);
                        enemyEntity.CurrentHealth = enemyEntity.MaxHealth;
                    }
                }

                // Authoritatively raise spawn event so NativeNetworkEntity is initialized and broadcast to all clients
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.RaiseOnEnemySpawnEvent(go);
                }

                NativeNetworkEntity netEntity = go.GetComponent<NativeNetworkEntity>();
                if (netEntity != null && netEntity.entityId != Guid.Empty)
                {
                    spawnedEnemyHistory.Add(netEntity.entityId);
                }

                LogSpawn($"[DM Tool] Authoritatively spawned {enemyType} ({hpMultiplier:F1}x HP) 2m in front of player at {go.transform.position}.");
            }

            return go;
        }

        public GameObject SpawnEnemyAtCursor(MobileTypes enemyType, float hpMultiplier = 1.0f)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogSpawn("[DM Tool] Only the Server / Host can spawn authoritative enemies.");
                return null;
            }

            Camera mainCam = GameManager.Instance != null ? GameManager.Instance.MainCamera : null;
            if (mainCam == null)
                return SpawnEnemyInFrontOfPlayer(enemyType, hpMultiplier);

            Ray ray;
            if (Cursor.lockState != CursorLockMode.Locked)
                ray = mainCam.ScreenPointToRay(Input.mousePosition);
            else
                ray = new Ray(mainCam.transform.position, mainCam.transform.forward);

            if (Physics.Raycast(ray, out RaycastHit hit, 500f))
            {
                Vector3 spawnPos = hit.point + Vector3.up * 0.15f;
                Transform parent = GameObjectHelper.GetBestParent();

                GameObject go = GameObjectHelper.CreateEnemy(
                    enemyType.ToString(),
                    enemyType,
                    spawnPos,
                    MobileGender.Unspecified,
                    parent,
                    MobileReactions.Hostile
                );

                if (go != null)
                {
                    go.transform.position = spawnPos;
                    if (GameManager.Instance != null && GameManager.Instance.PlayerObject != null)
                    {
                        Vector3 lookDirection = GameManager.Instance.PlayerObject.transform.position - go.transform.position;
                        lookDirection.y = 0;
                        if (lookDirection != Vector3.zero)
                            go.transform.rotation = Quaternion.LookRotation(lookDirection);
                    }

                    SetupDemoEnemy setupEnemy = go.GetComponent<SetupDemoEnemy>();
                    if (setupEnemy != null)
                    {
                        MobileUnit mobileUnit = setupEnemy.GetMobileBillboardChild();
                        if (mobileUnit != null && mobileUnit.Enemy.Behaviour != MobileBehaviour.Flying)
                        {
                            GameObjectHelper.AlignControllerToGround(go.GetComponent<CharacterController>());
                        }
                    }

                    if (hpMultiplier > 1.05f)
                    {
                        DaggerfallEntityBehaviour behaviour = go.GetComponent<DaggerfallEntityBehaviour>();
                        if (behaviour != null && behaviour.Entity is EnemyEntity enemyEntity)
                        {
                            enemyEntity.MaxHealth = (int)(enemyEntity.MaxHealth * hpMultiplier);
                            enemyEntity.CurrentHealth = enemyEntity.MaxHealth;
                        }
                    }

                    // Authoritatively raise spawn event so NativeNetworkEntity is initialized and broadcast to all clients
                    if (GameManager.Instance != null)
                    {
                        GameManager.Instance.RaiseOnEnemySpawnEvent(go);
                    }

                    NativeNetworkEntity netEntity = go.GetComponent<NativeNetworkEntity>();
                    if (netEntity != null && netEntity.entityId != Guid.Empty)
                        spawnedEnemyHistory.Add(netEntity.entityId);

                    DaggerfallUI.AddHUDText($"[DM Spawner] Invocado {enemyType} ({hpMultiplier:F1}x HP) en terreno ({spawnPos.x:F1}, {spawnPos.y:F1}, {spawnPos.z:F1}).");
                }
                return go;
            }

            return SpawnEnemyInFrontOfPlayer(enemyType, hpMultiplier);
        }

        public GameObject SpawnEnemyAtPlacement(MobileTypes enemyType, Vector3 spawnPos, Quaternion rotation, float hpMultiplier = 1.0f)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogSpawn("[DM Tool] Only the Server / Host can spawn authoritative enemies.");
                return null;
            }

            Transform parent = GameObjectHelper.GetBestParent();

            GameObject go = GameObjectHelper.CreateEnemy(
                enemyType.ToString(),
                enemyType,
                spawnPos,
                MobileGender.Unspecified,
                parent,
                MobileReactions.Hostile
            );

            if (go != null)
            {
                go.transform.position = spawnPos;
                go.transform.rotation = rotation;

                SetupDemoEnemy setupEnemy = go.GetComponent<SetupDemoEnemy>();
                if (setupEnemy != null)
                {
                    MobileUnit mobileUnit = setupEnemy.GetMobileBillboardChild();
                    if (mobileUnit != null && mobileUnit.Enemy.Behaviour != MobileBehaviour.Flying)
                    {
                        GameObjectHelper.AlignControllerToGround(go.GetComponent<CharacterController>());
                    }
                }

                if (hpMultiplier > 1.05f)
                {
                    DaggerfallEntityBehaviour behaviour = go.GetComponent<DaggerfallEntityBehaviour>();
                    if (behaviour != null && behaviour.Entity is EnemyEntity enemyEntity)
                    {
                        enemyEntity.MaxHealth = (int)(enemyEntity.MaxHealth * hpMultiplier);
                        enemyEntity.CurrentHealth = enemyEntity.MaxHealth;
                    }
                }

                // Authoritatively raise spawn event so NativeNetworkEntity is initialized and broadcast to all clients
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.RaiseOnEnemySpawnEvent(go);
                }

                NativeNetworkEntity netEntity = go.GetComponent<NativeNetworkEntity>();
                if (netEntity != null && netEntity.entityId != Guid.Empty)
                    spawnedEnemyHistory.Add(netEntity.entityId);

                DaggerfallUI.AddHUDText($"[RTS Spawner] Invocado {enemyType} ({hpMultiplier:F1}x HP) en ({spawnPos.x:F1}, {spawnPos.y:F1}, {spawnPos.z:F1}).");
            }
            return go;
        }

        public void TriggerEarthquake(float duration = 4.0f, float magnitude = 0.35f)
        {
            StartCoroutine(EarthquakeCoroutine(duration, magnitude));
            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(new MsgEarthquake { duration = duration, magnitude = magnitude });
            }
        }

        public void TriggerAmbientSound(SoundClips clip)
        {
            DaggerfallUI.Instance?.PlayOneShot(clip);
            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(new MsgPlayWorldSound { soundClip = (int)clip });
            }
        }

        private System.Collections.IEnumerator EarthquakeCoroutine(float duration, float magnitude)
        {
            Camera cam = GameManager.Instance != null ? GameManager.Instance.MainCamera : null;
            if (cam == null) yield break;

            DaggerfallUI.AddHUDText("[DM World Event] ¡TERREMOTO EN CURSO!");
            if (DaggerfallUI.Instance != null)
                DaggerfallUI.Instance.PlayOneShot(SoundClips.StormThunderRoll);

            Transform camTransform = cam.transform;
            Vector3 originalPos = camTransform.localPosition;
            float timer = 0f;

            while (timer < duration)
            {
                timer += Time.unscaledDeltaTime;
                float strength = Mathf.Lerp(magnitude, 0f, timer / duration);
                Vector3 offset = UnityEngine.Random.insideUnitSphere * strength;
                camTransform.localPosition = originalPos + offset;
                yield return null;
            }

            camTransform.localPosition = originalPos;
            DaggerfallUI.AddHUDText("[DM World Event] El terremoto ha cesado.");
        }

        public void ForgeCustomWeapon(Weapons weaponType, WeaponMaterialTypes material, bool directToInventory, int targetConnId = 0)
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null) return;
            DaggerfallUnityItem item = ItemBuilder.CreateWeapon(weaponType, material);
            if (item == null) return;

            if (directToInventory)
            {
                if (targetConnId == 0 || targetConnId == -1)
                {
                    GameManager.Instance.PlayerEntity.Items.AddItem(item);
                    DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y guardado en tu inventario.");
                }

                if (targetConnId != 0 && NetworkServer.active)
                {
                    MsgGrantForgedItem msg = new MsgGrantForgedItem
                    {
                        targetConnectionId = targetConnId,
                        isWeapon = true,
                        itemType = (int)weaponType,
                        materialType = (int)material
                    };

                    if (targetConnId == -1)
                    {
                        NetworkServer.SendToAll(msg);
                        DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y enviado a TODA la party.");
                    }
                    else if (NetworkServer.connections.TryGetValue(targetConnId, out var conn) && conn != null)
                    {
                        conn.Send(msg);
                        string tName = connectedPlayerProfiles.TryGetValue(targetConnId, out var p) ? p.playerName : $"ID {targetConnId}";
                        DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y enviado al inventario de {tName}.");
                    }
                }
            }
            else
            {
                DaggerfallLoot container = GameObjectHelper.CreateDroppedLootContainer(GameManager.Instance.PlayerObject, DaggerfallUnity.NextUID);
                if (container != null && container.Items != null)
                {
                    Vector3 dropPos = GameManager.Instance.PlayerObject.transform.position + GameManager.Instance.PlayerObject.transform.forward * 1.5f;
                    container.transform.position = new Vector3(dropPos.x, container.transform.position.y, dropPos.z);
                    container.Items.AddItem(item);

                    DFUNetworkLootRegistry.Register(container.LoadID, container);
                    spawnedLootContainers.Add(container);
                    BroadcastLootSpawn(container);

                    DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y soltado en el suelo (visible y sincronizado para todos).");
                }
            }
        }

        public void ForgeCustomArmor(Armor armorType, ArmorMaterialTypes material, bool directToInventory, int targetConnId = 0)
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null) return;
            DaggerfallUnityItem item = ItemBuilder.CreateArmor(GameManager.Instance.PlayerEntity.Gender, GameManager.Instance.PlayerEntity.Race, armorType, material);
            if (item == null) return;

            if (directToInventory)
            {
                if (targetConnId == 0 || targetConnId == -1)
                {
                    GameManager.Instance.PlayerEntity.Items.AddItem(item);
                    DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y guardado en tu inventario.");
                }

                if (targetConnId != 0 && NetworkServer.active)
                {
                    MsgGrantForgedItem msg = new MsgGrantForgedItem
                    {
                        targetConnectionId = targetConnId,
                        isWeapon = false,
                        itemType = (int)armorType,
                        materialType = (int)material
                    };

                    if (targetConnId == -1)
                    {
                        NetworkServer.SendToAll(msg);
                        DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y enviado a TODA la party.");
                    }
                    else if (NetworkServer.connections.TryGetValue(targetConnId, out var conn) && conn != null)
                    {
                        conn.Send(msg);
                        string tName = connectedPlayerProfiles.TryGetValue(targetConnId, out var p) ? p.playerName : $"ID {targetConnId}";
                        DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y enviado al inventario de {tName}.");
                    }
                }
            }
            else
            {
                DaggerfallLoot container = GameObjectHelper.CreateDroppedLootContainer(GameManager.Instance.PlayerObject, DaggerfallUnity.NextUID);
                if (container != null && container.Items != null)
                {
                    Vector3 dropPos = GameManager.Instance.PlayerObject.transform.position + GameManager.Instance.PlayerObject.transform.forward * 1.5f;
                    container.transform.position = new Vector3(dropPos.x, container.transform.position.y, dropPos.z);
                    container.Items.AddItem(item);

                    DFUNetworkLootRegistry.Register(container.LoadID, container);
                    spawnedLootContainers.Add(container);
                    BroadcastLootSpawn(container);

                    DaggerfallUI.AddHUDText($"[DM Loot Forge] Forjado {item.ItemName} y soltado en el suelo (visible y sincronizado para todos).");
                }
            }
        }

        public void GrantGold(int targetConnId, int amount)
        {
            if (targetConnId == 0 || targetConnId == -1)
            {
                if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.PlayerEntity.GoldPieces += amount;
                    DaggerfallUI.AddHUDText($"[DM Oro] +{amount:N0} piezas de oro añadidas a tu inventario.");
                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.GoldPieces);
                }
            }

            if (targetConnId != 0 && NetworkServer.active)
            {
                MsgGrantGold msg = new MsgGrantGold
                {
                    targetConnectionId = targetConnId,
                    amount = amount
                };

                if (targetConnId == -1)
                {
                    NetworkServer.SendToAll(msg);
                    DaggerfallUI.AddHUDText($"[DM Oro] +{amount:N0} piezas de oro otorgadas a TODA la party.");
                }
                else if (NetworkServer.connections.TryGetValue(targetConnId, out var conn) && conn != null)
                {
                    conn.Send(msg);
                    string tName = connectedPlayerProfiles.TryGetValue(targetConnId, out var p) ? p.playerName : $"ID {targetConnId}";
                    DaggerfallUI.AddHUDText($"[DM Oro] +{amount:N0} piezas de oro enviadas a {tName}.");
                }
            }
        }

        public void PardonCrimes(int targetConnId)
        {
            if (targetConnId == 0 || targetConnId == -1)
            {
                if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.PlayerEntity.CrimeCommitted = PlayerEntity.Crimes.None;
                    int region = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentRegionIndex : -1;
                    if (region >= 0 && region < GameManager.Instance.PlayerEntity.RegionData.Length)
                    {
                        GameManager.Instance.PlayerEntity.RegionData[region].LegalRep = 50;
                    }
                }
            }

            if (targetConnId != 0 && NetworkServer.active)
            {
                MsgPardonCrimes msg = new MsgPardonCrimes
                {
                    targetConnectionId = targetConnId
                };

                if (targetConnId == -1)
                {
                    activeCrimeConnections.Clear();
                    NetworkServer.SendToAll(msg);
                }
                else if (NetworkServer.connections.TryGetValue(targetConnId, out var conn) && conn != null)
                {
                    activeCrimeConnections.Remove(targetConnId);
                    conn.Send(msg);
                }
            }

            DespawnAllSpawnedEnemies();

            string tName = targetConnId == -1 ? "Toda la party" : (targetConnId == 0 ? "DM (Tú)" : (connectedPlayerProfiles.TryGetValue(targetConnId, out var p) ? p.playerName : $"ID {targetConnId}"));
            DaggerfallUI.AddHUDText($"[DM Ley] Crímenes perdonados y reputación legal restaurada para {tName}.");
        }

        public void PardonAllCrimes()
        {
            PardonCrimes(-1);
        }

        private readonly List<Guid> spawnedEnemyHistory = new List<Guid>();

        /// <summary>
        /// Authoritatively despawns the most recently spawned enemy on Server/Host.
        /// Broadcasts MsgDespawnEnemy to all connected clients.
        /// </summary>
        public bool DespawnLastEnemy()
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogSpawn("[DM Tool] Only the Server / Host can despawn authoritative enemies.");
                return false;
            }

            // 1. Check spawned history first
            while (spawnedEnemyHistory.Count > 0)
            {
                Guid targetId = spawnedEnemyHistory[spawnedEnemyHistory.Count - 1];
                spawnedEnemyHistory.RemoveAt(spawnedEnemyHistory.Count - 1);

                if (DFUNetworkRegistry.TryGetEntity(targetId, out GameObject go) && go != null)
                {
                    LogSpawn($"[DM Tool] Despawning enemy {go.name} (GUID: {targetId}).");
                    Destroy(go);
                    return true;
                }
            }

            // 2. Fall back to any authoritative enemy in registry
            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value != null)
                {
                    NativeNetworkEntity netEnt = kvp.Value.GetComponent<NativeNetworkEntity>();
                    if (netEnt != null && !netEnt.isClientProxy)
                    {
                        LogSpawn($"[DM Tool] Despawning authoritative enemy {kvp.Value.name} (GUID: {kvp.Key}).");
                        Destroy(kvp.Value);
                        return true;
                    }
                }
            }

            LogSpawn("[DM Tool] No authoritative enemies found to despawn.");
            return false;
        }

        /// <summary>
        /// Despawns all tracked authoritative enemies spawned by DM / scene.
        /// </summary>
        public int DespawnAllSpawnedEnemies()
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogSpawn("[DM Tool] Only the Server / Host can despawn authoritative enemies.");
                return 0;
            }

            int count = 0;
            while (spawnedEnemyHistory.Count > 0)
            {
                Guid targetId = spawnedEnemyHistory[spawnedEnemyHistory.Count - 1];
                spawnedEnemyHistory.RemoveAt(spawnedEnemyHistory.Count - 1);

                if (DFUNetworkRegistry.TryGetEntity(targetId, out GameObject go) && go != null)
                {
                    Destroy(go);
                    count++;
                }
            }

            List<GameObject> toDestroy = new List<GameObject>();
            foreach (var kvp in DFUNetworkRegistry.GetAllEntities())
            {
                if (kvp.Value != null)
                {
                    NativeNetworkEntity netEnt = kvp.Value.GetComponent<NativeNetworkEntity>();
                    if (netEnt != null && !netEnt.isClientProxy)
                    {
                        toDestroy.Add(kvp.Value);
                    }
                }
            }

            foreach (var go in toDestroy)
            {
                if (go != null)
                {
                    Destroy(go);
                    count++;
                }
            }

            LogSpawn($"[DM Tool] Despawned {count} enemies.");
            return count;
        }

        private string guiAddress = "127.0.0.1";
        private string guiPort = "7777";

        private Rect windowRect = new Rect(20, 20, 280, 420);
        private Rect dmWindowRect = new Rect(340, 10, 320, 620);
        private int selectedDmIndex = 0;
        private string dmTpInputX = "109";
        private string dmTpInputY = "158";
        private static readonly MobileTypes[] dmEnemies = new MobileTypes[]
        {
            MobileTypes.Rat,
            MobileTypes.GiantBat,
            MobileTypes.SkeletalWarrior,
            MobileTypes.Zombie,
            MobileTypes.Orc,
            MobileTypes.Thief,
            MobileTypes.GrizzlyBear,
            MobileTypes.Spider,
            MobileTypes.Werewolf,
            MobileTypes.Spellsword,
            MobileTypes.Daedroth
        };

        // Phase 15: Bestiary Catalog
        private string dmBestiarySearchFilter = "";
        private int dmBestiaryCategoryIndex = 0;
        private static readonly string[] dmBestiaryCategories = new string[]
        {
            "Todos", "No-Muertos", "Monstruos", "Daedra", "Humanoides", "Fauna", "Mods (DEE)"
        };
        private float dmSpawnHpMultiplier = 1.0f;
        private Vector2 dmBestiaryScrollPos = Vector2.zero;

        private static readonly MobileTypes[] dmUndead = new MobileTypes[]
        {
            MobileTypes.SkeletalWarrior, MobileTypes.Zombie, MobileTypes.Ghost,
            MobileTypes.Mummy, MobileTypes.Wraith, MobileTypes.Vampire,
            MobileTypes.VampireAncient, MobileTypes.Lich, MobileTypes.AncientLich
        };

        private static readonly MobileTypes[] dmMonsters = new MobileTypes[]
        {
            MobileTypes.Spriggan, MobileTypes.Gargoyle, MobileTypes.Centaur,
            MobileTypes.Harpy, MobileTypes.Werewolf, MobileTypes.Wereboar,
            MobileTypes.Spider, MobileTypes.GiantScorpion, MobileTypes.Giant,
            MobileTypes.Dragonling, MobileTypes.Dragonling_Alternate, MobileTypes.Lamia, MobileTypes.Dreugh
        };

        private static readonly MobileTypes[] dmDaedra = new MobileTypes[]
        {
            MobileTypes.Imp, MobileTypes.Daedroth, MobileTypes.FireDaedra,
            MobileTypes.FrostDaedra, MobileTypes.DaedraSeducer, MobileTypes.DaedraLord,
            MobileTypes.FireAtronach, MobileTypes.IronAtronach, MobileTypes.FleshAtronach, MobileTypes.IceAtronach
        };

        private static readonly MobileTypes[] dmHumanoids = new MobileTypes[]
        {
            MobileTypes.Knight_CityWatch, MobileTypes.Mage, MobileTypes.Spellsword,
            MobileTypes.Battlemage, MobileTypes.Sorcerer, MobileTypes.Healer,
            MobileTypes.Nightblade, MobileTypes.Bard, MobileTypes.Burglar,
            MobileTypes.Rogue, MobileTypes.Acrobat, MobileTypes.Thief,
            MobileTypes.Assassin, MobileTypes.Monk, MobileTypes.Archer,
            MobileTypes.Ranger, MobileTypes.Barbarian, MobileTypes.Warrior,
            MobileTypes.Knight, MobileTypes.Orc, MobileTypes.OrcSergeant,
            MobileTypes.OrcShaman, MobileTypes.OrcWarlord
        };

        private static readonly MobileTypes[] dmFauna = new MobileTypes[]
        {
            MobileTypes.Rat, MobileTypes.GiantBat, MobileTypes.GrizzlyBear,
            MobileTypes.SabertoothTiger, MobileTypes.Slaughterfish
        };

        /// <summary>
        /// Resolves a human-readable display name for both vanilla MobileTypes and runtime-registered
        /// custom mod enemies (e.g., Daggerfall Enemy Expansion IDs in GameObjectHelper.EnemyDict).
        /// </summary>
        public static string GetEnemyDisplayName(MobileTypes enemyType)
        {
            int id = (int)enemyType;
            try
            {
                if (TextManager.Instance != null)
                {
                    string localized = TextManager.Instance.GetLocalizedEnemyName(id);
                    if (!string.IsNullOrWhiteSpace(localized) && !string.Equals(localized, id.ToString(), StringComparison.Ordinal))
                        return localized;
                }
            }
            catch { }

            if (Enum.IsDefined(typeof(MobileTypes), enemyType))
                return enemyType.ToString();

            return $"Mod Enemy #{id}";
        }

        /// <summary>
        /// Discovers all custom enemy IDs dynamically injected into GameObjectHelper.EnemyDict
        /// by mods such as Daggerfall Enemy Expansion (DEE).
        /// </summary>
        public static MobileTypes[] GetModCustomEnemies()
        {
            List<MobileTypes> customList = new List<MobileTypes>();
            if (GameObjectHelper.EnemyDict != null)
            {
                foreach (var kv in GameObjectHelper.EnemyDict)
                {
                    if (!Enum.IsDefined(typeof(MobileTypes), kv.Key))
                    {
                        customList.Add((MobileTypes)kv.Key);
                    }
                }
            }
            customList.Sort((a, b) => string.Compare(GetEnemyDisplayName(a), GetEnemyDisplayName(b), StringComparison.OrdinalIgnoreCase));
            return customList.ToArray();
        }

        public MobileTypes GetCurrentSelectedDmEnemy()
        {
            MobileTypes[] pool;
            switch (dmBestiaryCategoryIndex)
            {
                case 1: pool = dmUndead; break;
                case 2: pool = dmMonsters; break;
                case 3: pool = dmDaedra; break;
                case 4: pool = dmHumanoids; break;
                case 5: pool = dmFauna; break;
                case 6: pool = GetModCustomEnemies(); break;
                default:
                    List<MobileTypes> allList = new List<MobileTypes>();
                    allList.AddRange(dmUndead);
                    allList.AddRange(dmMonsters);
                    allList.AddRange(dmDaedra);
                    allList.AddRange(dmHumanoids);
                    allList.AddRange(dmFauna);
                    allList.AddRange(GetModCustomEnemies());
                    pool = allList.ToArray();
                    break;
            }

            List<MobileTypes> filteredPool = new List<MobileTypes>();
            string filterLower = (dmBestiarySearchFilter ?? "").Trim().ToLowerInvariant();
            foreach (var m in pool)
            {
                string disp = GetEnemyDisplayName(m);
                if (string.IsNullOrEmpty(filterLower) ||
                    disp.ToLowerInvariant().Contains(filterLower) ||
                    m.ToString().ToLowerInvariant().Contains(filterLower))
                {
                    filteredPool.Add(m);
                }
            }

            if (filteredPool.Count == 0) return MobileTypes.SkeletalWarrior;
            int idx = Mathf.Clamp(selectedDmIndex, 0, filteredPool.Count - 1);
            return filteredPool[idx];
        }

        // Phase 15: Loot Forge fields
        private int dmForgeGroupIndex = 0;
        private static readonly string[] dmForgeGroups = new string[] { "Armas", "Armaduras", "Gemas", "Pociones" };
        private int dmForgeWeaponIndex = 0;
        private static readonly Weapons[] dmForgeWeapons = new Weapons[]
        {
            Weapons.Dagger, Weapons.Shortsword, Weapons.Broadsword, Weapons.Longsword, Weapons.Claymore,
            Weapons.Battle_Axe, Weapons.War_Axe, Weapons.Short_Bow, Weapons.Long_Bow,
            Weapons.Mace, Weapons.Flail, Weapons.Warhammer, Weapons.Staff, Weapons.Katana, Weapons.Dai_Katana
        };
        private int dmForgeMaterialIndex = 1;
        private static readonly WeaponMaterialTypes[] dmForgeMaterials = new WeaponMaterialTypes[]
        {
            WeaponMaterialTypes.Iron, WeaponMaterialTypes.Steel, WeaponMaterialTypes.Silver,
            WeaponMaterialTypes.Elven, WeaponMaterialTypes.Dwarven, WeaponMaterialTypes.Mithril,
            WeaponMaterialTypes.Adamantium, WeaponMaterialTypes.Ebony, WeaponMaterialTypes.Orcish, WeaponMaterialTypes.Daedric
        };
        private int dmForgeArmorIndex = 0;
        private static readonly Armor[] dmForgeArmors = new Armor[]
        {
            Armor.Cuirass, Armor.Gauntlets, Armor.Greaves, Armor.Boots, Armor.Left_Pauldron, Armor.Right_Pauldron, Armor.Helm
        };
        private static readonly ArmorMaterialTypes[] dmForgeArmorMaterials = new ArmorMaterialTypes[]
        {
            ArmorMaterialTypes.Iron, ArmorMaterialTypes.Steel, ArmorMaterialTypes.Silver,
            ArmorMaterialTypes.Elven, ArmorMaterialTypes.Dwarven, ArmorMaterialTypes.Mithril,
            ArmorMaterialTypes.Adamantium, ArmorMaterialTypes.Ebony, ArmorMaterialTypes.Orcish, ArmorMaterialTypes.Daedric
        };

        #region Managed Window System (Minimize, Expand, Close & Top-Right Dock)

        public class ManagedWindowState
        {
            public string key;
            public string icon;
            public string title;
            public bool isMinimized = false;
            public bool isMaximized = false;
            public Rect normalRect;

            public ManagedWindowState(string key, string icon, string title, Rect defaultRect)
            {
                this.key = key;
                this.icon = icon;
                this.title = title;
                this.normalRect = defaultRect;
            }
        }

        private readonly Dictionary<string, ManagedWindowState> windowStates = new Dictionary<string, ManagedWindowState>();

        public ManagedWindowState GetWindowState(string key, string icon, string title, Rect defaultRect)
        {
            if (!windowStates.TryGetValue(key, out var state))
            {
                state = new ManagedWindowState(key, icon, title, defaultRect);
                windowStates[key] = state;
            }
            return state;
        }

        private bool DrawWindowHeaderControls(string key, string icon, string title, ref bool isOpen, ref Rect currentRect, Rect defaultRect, Action onClose = null)
        {
            var state = GetWindowState(key, icon, title, defaultRect);

            float btnW = 22f;
            float btnH = 18f;
            float topY = 3f;
            float gap = 3f;
            float rightMargin = 8f;

            Rect closeRect = new Rect(currentRect.width - rightMargin - btnW, topY, btnW, btnH);
            Rect maxRect = new Rect(currentRect.width - rightMargin - (btnW * 2) - gap, topY, btnW, btnH);
            Rect minRect = new Rect(currentRect.width - rightMargin - (btnW * 3) - (gap * 2), topY, btnW, btnH);

            // Minimize [_]
            if (GUI.Button(minRect, "_", DarkFantasyPixelArtTheme.TabInactiveStyle ?? GUI.skin.button))
            {
                state.isMinimized = true;
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                return false;
            }

            // Maximize / Restore [□] / [❐]
            string maxLabel = state.isMaximized ? "❐" : "□";
            if (GUI.Button(maxRect, maxLabel, DarkFantasyPixelArtTheme.TabInactiveStyle ?? GUI.skin.button))
            {
                state.isMaximized = !state.isMaximized;
                if (state.isMaximized)
                {
                    state.normalRect = currentRect;
                    currentRect = new Rect(20, 20, Screen.width - 40, Screen.height - 40);
                }
                else
                {
                    currentRect = state.normalRect;
                }
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
            }

            // Close [✕]
            if (GUI.Button(closeRect, "✕", DarkFantasyPixelArtTheme.CrimsonButtonStyle ?? GUI.skin.button))
            {
                isOpen = false;
                state.isMinimized = false;
                if (state.isMaximized)
                {
                    currentRect = state.normalRect;
                    state.isMaximized = false;
                }
                onClose?.Invoke();
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                return false;
            }

            return true;
        }

        private bool IsWindowActive(string key)
        {
            switch (key)
            {
                case "TtrpgSuite": return showTtrpgSuite;
                case "PrisonDilemma": return showPrisonDilemmaWindow || isLocalPlayerInPrison;
                case "Infection": return showInfectionWindow;
                case "DmEscapePrompt": return dmPendingEscapePrompt;
                case "Trade": return showTradeWindow;
                case "PlayerInteraction": return showPlayerInteractionWindow;
                case "Multiplayer": return showDebugGui;
                case "DmTool": return showDmGui;
                case "LootTool": return showLootGui;
                case "QuestTool": return showQuestGui;
                case "TradeInvite": return showTradeInvitePrompt;
                default: return false;
            }
        }

        private void SetWindowActive(string key, bool active)
        {
            switch (key)
            {
                case "TtrpgSuite": showTtrpgSuite = active; break;
                case "PrisonDilemma": showPrisonDilemmaWindow = active; break;
                case "Infection": showInfectionWindow = active; break;
                case "DmEscapePrompt": dmPendingEscapePrompt = active; break;
                case "Trade": showTradeWindow = active; break;
                case "PlayerInteraction": showPlayerInteractionWindow = active; break;
                case "Multiplayer": showDebugGui = active; break;
                case "DmTool": showDmGui = active; break;
                case "LootTool": showLootGui = active; break;
                case "QuestTool": showQuestGui = active; break;
                case "TradeInvite": showTradeInvitePrompt = active; break;
            }
        }

        private void DrawTopRightMinimizedDock()
        {
            float badgeW = 150f;
            float badgeH = 26f;
            float gap = 6f;
            float rightMargin = 12f;
            float topY = 6f;

            int index = 0;
            foreach (var kvp in windowStates)
            {
                var state = kvp.Value;
                if (state.isMinimized && IsWindowActive(state.key))
                {
                    float x = Screen.width - rightMargin - (index + 1) * badgeW - index * gap;
                    Rect badgeRect = new Rect(x, topY, badgeW, badgeH);

                    string label = $"{state.icon} {state.title}";
                    if (GUI.Button(badgeRect, label, DarkFantasyPixelArtTheme.TabActiveStyle ?? GUI.skin.button))
                    {
                        state.isMinimized = false;
                        SetWindowActive(state.key, true);
                        DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                    }
                    index++;
                }
            }
        }

        #endregion

        private void OnGUI()
        {
            GUISkin prevSkin = GUI.skin;
            GUISkin darkFantasySkin = DarkFantasyPixelArtTheme.GetOrCreateImGuiSkin(prevSkin);
            if (darkFantasySkin != null)
                GUI.skin = darkFantasySkin;

            try
            {
                bool isAnyDaggerfallModalOpen = false;
                if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.UserInterfaceManager != null)
                {
                    var top = DaggerfallUI.Instance.UserInterfaceManager.TopWindow;
                    if (top != null && !(top is DaggerfallHUD))
                    {
                        isAnyDaggerfallModalOpen = true;
                    }
                    if (DaggerfallUI.Instance.DfCourtWindow != null && DaggerfallUI.Instance.UserInterfaceManager.ContainsWindow(DaggerfallUI.Instance.DfCourtWindow))
                    {
                        isAnyDaggerfallModalOpen = true;
                    }
                }
                if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.Arrested)
                {
                    isAnyDaggerfallModalOpen = true;
                }

                // 1. Fullscreen Prison Cell Background Overlay (Drawn first, BEHIND all windows & modals)
                if (isLocalPlayerInPrison && !isAnyDaggerfallModalOpen)
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        Color prevCol = GUI.color;
                        if (prisonCellTexture != null)
                        {
                            GUI.color = Color.white;
                            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), prisonCellTexture, ScaleMode.StretchToFill);
                        }
                        else
                        {
                            // Atmospheric semi-transparent overlay (prevents blocking windows or blinding the player)
                            GUI.color = new Color(0.05f, 0.05f, 0.08f, 0.70f);
                            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                            GUI.color = new Color(0.85f, 0.75f, 0.5f, 0.9f);
                            GUI.Label(new Rect(0, Screen.height - 35, Screen.width, 25), "✦ Celda del Calabozo Municipal ✦", DarkFantasyPixelArtTheme.SectionBannerStyle ?? GUI.skin.label);
                        }
                        GUI.color = prevCol;
                    }

                    // Floating reopen button if dilemma menu is minimized or closed while imprisoned
                    var pState = GetWindowState("PrisonDilemma", "🗝", "Calabozo", prisonDilemmaRect);
                    if (!showPrisonDilemmaWindow || pState.isMinimized)
                    {
                        float btnW = 320f;
                        float btnH = 34f;
                        Rect reOpenRect = new Rect((Screen.width - btnW) * 0.5f, Screen.height - btnH - 24f, btnW, btnH);
                        if (GUI.Button(reOpenRect, $"🗝 Calabozo: Abrir Menú de Fuga ({prisonSentenceDays} d)", DarkFantasyPixelArtTheme.GoldButtonStyle ?? GUI.skin.button))
                        {
                            showPrisonDilemmaWindow = true;
                            pState.isMinimized = false;
                            DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                        }
                    }
                }

                // 2. Party Resting Blackout (Drawn BEHIND modals)
                if (isPartyRestingBlackout && !isAnyDaggerfallModalOpen)
                {
                    if (Event.current.type == EventType.Repaint)
                    {
                        Color prevColor = GUI.color;
                        GUI.color = new Color(0f, 0f, 0f, 0.85f);
                        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                        GUI.color = Color.white;
                        if (blackoutStyle == null)
                        {
                            blackoutStyle = new GUIStyle(GUI.skin.label);
                            blackoutStyle.alignment = TextAnchor.MiddleCenter;
                            blackoutStyle.fontSize = 22;
                            blackoutStyle.normal.textColor = DarkFantasyPixelArtTheme.GoldHighlight;
                        }
                        string actionText = partyRestIsLoiter ? "Loitering" : "Resting";
                        GUI.Label(new Rect(0, Screen.height / 2 - 30, Screen.width, 60), $"{actionText} with the party... ({partyRestHours} hours)", blackoutStyle);
                        GUI.color = prevColor;
                    }
                }

                // 3. IMGUI Windows (Drawn on top of background)
                var ttrpgState = GetWindowState("TtrpgSuite", "👑", "TTRPG Suite", ttrpgSuiteRect);
                if (showTtrpgSuite && !ttrpgState.isMinimized)
                {
                    ttrpgSuiteRect = GUI.Window(987653, ttrpgSuiteRect, DrawTtrpgMasterWindow, "✦ DFU TTRPG MASTER SUITE (Ctrl+F11) ✦");
                }

                var mpState = GetWindowState("Multiplayer", "🛠", "Multiplayer", windowRect);
                if (showDebugGui && !mpState.isMinimized)
                {
                    windowRect = GUI.Window(987654, windowRect, DrawNetworkWindow, "✦ DFU Native Multiplayer (Ctrl+F10) ✦");
                }

                var dmState = GetWindowState("DmTool", "⚡", "DM Spawns", dmWindowRect);
                if (showDmGui && !dmState.isMinimized)
                {
                    dmWindowRect = GUI.Window(987655, dmWindowRect, DrawDmWindow, "✦ DM Tool (Spawns, Teleport & Weather) ✦");
                }

                var lootState = GetWindowState("LootTool", "💰", "Loot Tool", lootWindowRect);
                if (showLootGui && !lootState.isMinimized)
                {
                    lootWindowRect = GUI.Window(987656, lootWindowRect, DrawLootWindow, "✦ DM Loot Tool (Ctrl+F12) ✦");
                }

                var questState = GetWindowState("QuestTool", "📜", "Quests", questWindowRect);
                if (showQuestGui && !questState.isMinimized)
                {
                    questWindowRect = GUI.Window(987657, questWindowRect, DrawQuestWindow, "✦ Quest Creator / Test Menu (Ctrl+F7) ✦");
                }

                var interactState = GetWindowState("PlayerInteraction", "👤", "Interacción", playerInteractionWindowRect);
                if (showPlayerInteractionWindow && !interactState.isMinimized && interactionTargetPuppet != null && interactionTargetPuppet.gameObject != null)
                {
                    playerInteractionWindowRect = GUI.Window(987658, playerInteractionWindowRect, DrawPlayerInteractionWindow, $"✦ Aventurero: {interactionTargetPuppet.playerName} ✦");
                }

                var tradeInviteState = GetWindowState("TradeInvite", "✉", "Invitación", tradeInviteRect);
                if (showTradeInvitePrompt && !tradeInviteState.isMinimized)
                {
                    tradeInviteRect = GUI.Window(987659, tradeInviteRect, DrawTradeInvitePromptWindow, "✦ Solicitud de Comercio ✦");
                }

                var tradeState = GetWindowState("Trade", "🤝", "Comercio", tradeWindowRect);
                if (showTradeWindow && !tradeState.isMinimized)
                {
                    tradeWindowRect = GUI.Window(987660, tradeWindowRect, DrawTradeWindow, $"✦ Comercio Bilateral — {activeTradePartnerName} ✦");
                }

                var prisonState = GetWindowState("PrisonDilemma", "🗝", "Calabozo", prisonDilemmaRect);
                if (showPrisonDilemmaWindow && !prisonState.isMinimized)
                {
                    prisonDilemmaRect = GUI.Window(987665, prisonDilemmaRect, DrawPrisonDilemmaWindow, "✦ Calabozo Municipal: Dilema del Condenado ✦");
                }

                var infectState = GetWindowState("Infection", "🐺", "Transmutación", infectionWindowRect);
                if (showInfectionWindow && !infectState.isMinimized)
                {
                    infectionWindowRect = GUI.Window(987666, infectionWindowRect, DrawInfectionWindow, "✦ Transmutación en Progreso ✦");
                }

                var dmEscapeState = GetWindowState("DmEscapePrompt", "⚖", "Tirada DM", dmPendingEscapeRect);
                if (dmPendingEscapePrompt && !dmEscapeState.isMinimized)
                {
                    dmPendingEscapeRect = GUI.Window(987670, dmPendingEscapeRect, DrawDmEscapePromptWindow, "⚖ El Dungeon Master Exige una Tirada ⚖");
                }

                // Dock in top-right for all minimized menus
                DrawTopRightMinimizedDock();

                DrawDialogueBubbles();
            }
            finally
            {
                GUI.skin = prevSkin;
            }
        }

        private void DrawTtrpgMasterWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("TtrpgSuite", "👑", "TTRPG Suite", ref showTtrpgSuite, ref ttrpgSuiteRect, new Rect(140, 20, 780, 620)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();

            bool canUseDm = NetworkSession.IsServer || localLobbyIsDm;
            if (!canUseDm && ttrpgSelectedTab != 0)
            {
                ttrpgSelectedTab = 0;
            }

            // Tab bar with Dark Fantasy Pixel-Art beveled tabs (2 clean rows of 4 tabs)
            int tabsPerRow = 4;
            for (int rowStart = 0; rowStart < ttrpgTabNames.Length; rowStart += tabsPerRow)
            {
                GUILayout.BeginHorizontal();
                int rowEnd = Mathf.Min(rowStart + tabsPerRow, ttrpgTabNames.Length);
                for (int i = rowStart; i < rowEnd; i++)
                {
                    bool isDmTab = (i > 0);
                    bool isTabEnabled = canUseDm || !isDmTab;
                    bool isSelected = (ttrpgSelectedTab == i);

                    GUIStyle tabStyle = isSelected ? DarkFantasyPixelArtTheme.TabActiveStyle : DarkFantasyPixelArtTheme.TabInactiveStyle;
                    string tabTitle = isSelected ? $"✦ {ttrpgTabNames[i]}" : ttrpgTabNames[i];
                    if (!isTabEnabled)
                    {
                        tabTitle = $"{ttrpgTabNames[i]} <color=#706050>(DM)</color>";
                    }

                    bool prevEnabled = GUI.enabled;
                    if (!isTabEnabled)
                        GUI.enabled = false;

                    if (GUILayout.Button(tabTitle, tabStyle, GUILayout.Height(28)))
                    {
                        if (isTabEnabled)
                        {
                            ttrpgSelectedTab = i;
                        }
                    }

                    GUI.enabled = prevEnabled;
                }
                GUILayout.EndHorizontal();
            }

            DarkFantasyPixelArtTheme.DrawImGuiDivider();

            // Recessed Dark Fantasy container for tab content
            GUILayout.BeginVertical(GUI.skin.box);
            ttrpgSuiteScrollPos = GUILayout.BeginScrollView(ttrpgSuiteScrollPos);

            switch (ttrpgSelectedTab)
            {
                case 0:
                    DrawNetworkWindowContent();
                    break;
                case 1:
                    DrawSpawnsTabContent();
                    break;
                case 2:
                    DrawWorldTabContent();
                    break;
                case 3:
                    DrawQuestWindowContent();
                    break;
                case 4:
                    DrawLootWindowContent();
                    break;
                case 5:
                    DrawPartyDmTabContent();
                    break;
                case 6:
                    DrawJusticeTabContent();
                    break;
                case 7:
                    DMModAbilitiesController.Instance?.DrawClimatesCaloriesTabContent();
                    break;
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#C6AC71><b>Rol:</b> {NetworkSession.GetStatusString()}</color>", GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Cerrar (Esc / Ctrl+F11)", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(175), GUILayout.Height(26)))
            {
                showTtrpgSuite = false;
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow();
        }

        private void DrawNetworkWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("Multiplayer", "🛠", "Multiplayer", ref showDebugGui, ref windowRect, new Rect(20, 20, 360, 450)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            DrawNetworkWindowContent();
            GUILayout.Space(8);
            if (GUILayout.Button("Quest Creator / Test Menu (Ctrl+F7)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                showQuestGui = !showQuestGui;
            }
            GUI.DragWindow();
        }

        private void DrawNetworkWindowContent()
        {
            GUILayout.Space(4);
            GUILayout.Label("✦ ESTADO DE CONEXIÓN & SESIÓN ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            GUILayout.Label($"<b>Estado actual:</b> <color=#FFDF78>{NetworkSession.GetStatusString()}</color>");

            if (NetworkSession.IsSinglePlayer)
            {
                GUILayout.Space(5);
                GUILayout.BeginHorizontal();
                GUILayout.Label("IP:", GUILayout.Width(40));
                guiAddress = GUILayout.TextField(guiAddress);
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label("Port:", GUILayout.Width(40));
                guiPort = GUILayout.TextField(guiPort);
                GUILayout.EndHorizontal();

                GUILayout.Space(5);
                ushort.TryParse(guiPort, out ushort port);
                if (port == 0) port = defaultPort;

                if (GUILayout.Button("Start Host (Server + Client)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
                {
                    StartHosting(port, guiAddress);
                }

                if (GUILayout.Button("Connect as Client", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
                {
                    ConnectToServer(guiAddress, port);
                }
            }
            else
            {
                GUILayout.Space(5);
                if (NetworkSession.IsServer)
                {
                    GUILayout.Label($"Host Address: <b>{networkAddress}:{GetActivePort()}</b>");
                    GUILayout.Label($"Local IPs: <b>{GetAllLocalIpAddressesSummary()}</b>");
                    GUILayout.Label($"Connected Peers: <b>{connectedClients.Count}</b>");
                }

                if (GUILayout.Button("Disconnect Session", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(28)))
                {
                    DisconnectSession();
                }
            }

            GUILayout.Space(10);
            GUILayout.Label("✦ FILTROS DE REGISTRO (CONSOLA) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            LogTimeEnabled = GUILayout.Toggle(LogTimeEnabled, " Time Sync ([DFU Time])");
            LogWeatherEnabled = GUILayout.Toggle(LogWeatherEnabled, " Weather ([DFU Weather])");
            LogEntitiesEnabled = GUILayout.Toggle(LogEntitiesEnabled, " Entities / Puppets");
            LogSpawnsEnabled = GUILayout.Toggle(LogSpawnsEnabled, " Spawns / Despawns");
            LogLootEnabled = GUILayout.Toggle(LogLootEnabled, " Loot Containers");
            LogTransitionsEnabled = GUILayout.Toggle(LogTransitionsEnabled, " Transitions");
        }

        public void PacifySceneEnemies()
        {
            EnemyMotor[] enemyMotors = UnityEngine.Object.FindObjectsOfType<EnemyMotor>();
            if (enemyMotors != null)
            {
                foreach (var motor in enemyMotors)
                {
                    if (motor != null)
                        motor.ClearTarget();
                }
            }
        }

        public void ToggleDmInvisibility()
        {
            isDmInvisible = !isDmInvisible;

            if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.NoTargetMode = isDmInvisible;
                if (isDmInvisible)
                    GameManager.Instance.PlayerEntity.MagicalConcealmentFlags |= MagicalConcealmentFlags.InvisibleTrue;
                else
                    GameManager.Instance.PlayerEntity.MagicalConcealmentFlags &= ~MagicalConcealmentFlags.InvisibleTrue;
            }

            // Pacify any currently targeting enemies if becoming invisible
            if (isDmInvisible)
            {
                PacifySceneEnemies();
            }

            if (FreeCamController.Instance != null)
            {
                FreeCamController.Instance.UpdatePuppetVisibility();
            }

            // Immediately broadcast new invisibility state across the network
            lastLocalPlayerPos = Vector3.zero;
            StreamLocalPlayerTransform();

            DaggerfallUI.AddHUDText(isDmInvisible ? "[DM] Invisibility: ON (True Invisible)" : "[DM] Invisibility: OFF");
            LogNetwork($"[DFU DM] Invisibility toggled: {isDmInvisible}");
        }

        /// <summary>
        /// Toggles between Spectator Spirit Mode (Zeus 6-DOF noclip flight, intangible, invisible)
        /// and Physical Admin Avatar Mode (visible in 3D world, physical collider, golden DM nametag).
        /// </summary>
        public void ToggleDmEntityMode()
        {
            if (currentDmEntityMode == DMEntityMode.PhysicalAvatar)
                SetDmEntityMode(DMEntityMode.SpectatorSpirit);
            else
                SetDmEntityMode(DMEntityMode.PhysicalAvatar);
        }

        /// <summary>
        /// Sets the operational DM entity mode cleanly, configuring colliders, motor, invisibility, and network sync.
        /// </summary>
        public void SetDmEntityMode(DMEntityMode newMode)
        {
            currentDmEntityMode = newMode;

            if (newMode == DMEntityMode.SpectatorSpirit)
            {
                isDmInvisible = true;
                if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.PlayerEntity.NoTargetMode = true;
                    GameManager.Instance.PlayerEntity.MagicalConcealmentFlags |= MagicalConcealmentFlags.InvisibleTrue;
                    GameManager.Instance.PlayerEntity.GodMode = true;
                }

                PacifySceneEnemies();

                if (FreeCamController.Instance != null && !FreeCamController.Instance.IsActive)
                {
                    FreeCamController.Instance.Activate();
                }

                if (FreeCamController.Instance != null)
                {
                    FreeCamController.Instance.UpdatePuppetVisibility();
                }

                lastLocalPlayerPos = Vector3.zero;
                StreamLocalPlayerTransform();

                DaggerfallUI.AddHUDText("[DM DUAL MODE] Spectator Spirit (Zeus) ACTIVE - Invisible, Noclip Flight, No Aggro");
                LogNetwork("[DFU DM] Switched to Spectator Spirit Mode (Zeus)");
            }
            else
            {
                isDmInvisible = false;

                if (FreeCamController.Instance != null && FreeCamController.Instance.IsActive)
                {
                    Vector3 camPos = FreeCamController.Instance.CameraPosition;
                    float camYaw = FreeCamController.Instance.CameraYaw;

                    RelocateLocalPlayerToCamera(camPos, camYaw);

                    FreeCamController.Instance.Deactivate();
                }

                if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.PlayerEntity.NoTargetMode = false;
                    GameManager.Instance.PlayerEntity.MagicalConcealmentFlags &= ~MagicalConcealmentFlags.InvisibleTrue;

                    if (GameManager.Instance.PlayerController != null)
                    {
                        GameManager.Instance.PlayerController.enabled = true;
                        GameManager.Instance.PlayerController.detectCollisions = true;
                    }

                    if (GameManager.Instance.PlayerMotor != null)
                    {
                        GameManager.Instance.PlayerMotor.FreezeMotor = 0f;
                        GameManager.Instance.PlayerMotor.CancelMovement = true;
                    }
                }

                if (FreeCamController.Instance != null)
                {
                    FreeCamController.Instance.UpdatePuppetVisibility();
                }

                lastLocalPlayerPos = Vector3.zero;
                StreamLocalPlayerTransform();

                DaggerfallUI.AddHUDText("[DM DUAL MODE] Physical Admin Avatar ACTIVE - Visible, Physical Collider Restored");
                LogNetwork("[DFU DM] Switched to Physical Admin Avatar Mode");
            }
        }

        public void RelocateLocalPlayerToCamera(Vector3 camPos, float camYaw)
        {
            GameObject player = GameManager.Instance.PlayerObject;
            if (player == null)
                return;

            CharacterController cc = GameManager.Instance.PlayerController;
            if (cc != null)
                cc.enabled = false;

            // Raycast downward to locate safe ground surface
            Vector3 targetPos = camPos;
            if (Physics.Raycast(camPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 50f))
            {
                targetPos = hit.point + Vector3.up * 0.05f;
            }

            player.transform.position = targetPos;
            player.transform.rotation = Quaternion.Euler(0, camYaw, 0);

            if (GameManager.Instance.PlayerMouseLook != null)
            {
                GameManager.Instance.PlayerMouseLook.SetFacing(camYaw, 0f);
            }

            if (cc != null)
            {
                cc.enabled = true;
                GameObjectHelper.AlignControllerToGround(cc);
            }
        }

        public void ToggleDmGodMode()
        {
            if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.GodMode = !GameManager.Instance.PlayerEntity.GodMode;
                bool isGod = GameManager.Instance.PlayerEntity.GodMode;
                DaggerfallUI.AddHUDText($"[DM Tool] God Mode: {(isGod ? "ENABLED (Invincible)" : "DISABLED")}");
                LogNetwork($"[DFU DM] God Mode toggled: {isGod}");
            }
        }

        public void TeleportLocalPlayer(int mapPixelX, int mapPixelY)
        {
            LogNetwork($"[DFU Teleport] Teleporting local player to ({mapPixelX}, {mapPixelY})");

            // Transition out of interior or dungeon to prevent black void
            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                if (GameManager.Instance.PlayerEnterExit.IsPlayerInsideDungeon)
                {
                    GameManager.Instance.PlayerEnterExit.TransitionDungeonExteriorImmediate();
                    GameManager.Instance.PlayerEnterExit.EnableExteriorParent();
                }
                else if (GameManager.Instance.PlayerEnterExit.IsPlayerInsideBuilding)
                {
                    GameManager.Instance.PlayerEnterExit.TransitionExterior(false);
                }
                else
                {
                    GameManager.Instance.PlayerEnterExit.EnableExteriorParent();
                }
            }

            if (GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.FreezeMotor = 1.5f;
                GameManager.Instance.PlayerMotor.CancelMovement = true;
            }
            if (GameManager.Instance.PlayerController != null)
            {
                GameManager.Instance.PlayerController.enabled = false;
            }

            GameManager.Instance.StreamingWorld.RestoreWorldCompensationHeight(0);
            GameManager.Instance.StreamingWorld.TeleportToCoordinates(mapPixelX, mapPixelY, StreamingWorld.RepositionMethods.DirectionFromStartMarker);

            if (GameManager.Instance.PlayerEnterExit != null)
            {
                GameManager.Instance.PlayerEnterExit.EnableExteriorParent();
            }

            if (GameManager.Instance.AcrobatMotor != null)
            {
                GameManager.Instance.AcrobatMotor.ClearFallingDamage();
            }

            RefreshAllRemotePlayerPuppets();
            lastLocalPlayerPos = Vector3.zero;

            StartCoroutine(EnsurePlayerGroundedCoroutine());
        }

        private System.Collections.IEnumerator EnsurePlayerGroundedCoroutine()
        {
            // Wait until StreamingWorld has completed all terrain chunk updates
            while (GameManager.Instance.StreamingWorld != null && GameManager.Instance.StreamingWorld.IsTerrainUpdateRunning)
            {
                yield return null;
            }

            yield return new WaitForSeconds(0.2f);
            yield return new WaitForEndOfFrame();

            GameObject player = GameManager.Instance.PlayerObject;
            CharacterController cc = GameManager.Instance.PlayerController;
            if (player == null || cc == null) yield break;

            // Only apply when player is outdoors
            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                cc.enabled = true;
                if (GameManager.Instance.PlayerMotor != null)
                {
                    GameManager.Instance.PlayerMotor.FreezeMotor = 0f;
                    GameManager.Instance.PlayerMotor.CancelMovement = true;
                }
                yield break;
            }

            Vector3 currentPos = player.transform.position;
            // Raycast down from high altitude (1500m) to reliably catch the ground / terrain surface
            Ray ray = new Ray(new Vector3(currentPos.x, 1500f, currentPos.z), Vector3.down);
            if (Physics.Raycast(ray, out RaycastHit hit, 3000f))
            {
                float surfaceY = hit.point.y + (cc.height * 0.52f);
                cc.enabled = false;
                player.transform.position = new Vector3(currentPos.x, surfaceY, currentPos.z);
                if (GameManager.Instance.AcrobatMotor != null)
                    GameManager.Instance.AcrobatMotor.ClearFallingDamage();
                LogNetwork($"[DFU Teleport] Elevation safeguard smoothly aligned player to terrain surface: {surfaceY:F2} (hit {hit.point.y:F2}).");
            }

            // Safely re-enable controller and clear movement
            cc.enabled = true;
            if (GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.FreezeMotor = 0f;
                GameManager.Instance.PlayerMotor.CancelMovement = true;
            }
            if (GameManager.Instance.AcrobatMotor != null)
            {
                GameManager.Instance.AcrobatMotor.ClearFallingDamage();
            }
        }

        private void DrawDmWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("DmTool", "⚡", "DM Spawns", ref showDmGui, ref dmWindowRect, new Rect(390, 20, 400, 520)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            dmScrollPosition = GUILayout.BeginScrollView(dmScrollPosition);

            GUILayout.Space(5);
            GUILayout.Label($"Role: {NetworkSession.GetStatusString()}");

            if (!NetworkSession.ShouldHandleSpawns)
            {
                GUILayout.Space(5);
                GUILayout.Label("DM controls & spawning are only allowed on the Host/Server. Pure clients cannot modify world state.", GUI.skin.box);
            }
            else
            {
                DrawSpawnsTabContent();
                GUILayout.Space(10);
                DrawWorldTabContent();
                GUILayout.Space(10);
                DrawPartyDmTabContent();
            }

            GUILayout.Space(5);
            if (GUILayout.Button("Quest Creator / Test Menu (Ctrl+F7)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
            {
                showQuestGui = !showQuestGui;
            }

            GUILayout.Space(5);
            if (GUILayout.Button("Close (dm_gui)", DarkFantasyPixelArtTheme.CrimsonButtonStyle))
            {
                showDmGui = false;
            }

            GUILayout.EndScrollView();

            GUI.DragWindow();
        }

        private void DrawSpawnsTabContent()
        {
            GUILayout.Space(4);
            if (!NetworkSession.ShouldHandleSpawns)
            {
                GUILayout.Label("Spawns & NPC controls are only allowed on the Host/Server (or DM).", GUI.skin.box);
                return;
            }

            // --- PILAR 1: POSESIÓN DIRECTA DE ENTIDAD (INHABIT) ---
            GUILayout.Label("✦ POSESIÓN DIRECTA DE ENTIDAD (INHABIT) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            if (DMNpcController.Instance != null && DMNpcController.Instance.IsPossessing)
            {
                GUILayout.Label($"<color=#78FF78><b>POSESIÓN ACTIVA:</b></color> {DMNpcController.Instance.PossessedName}");
                GUILayout.Label("<color=#AAAAAA>WASD: Mover | Shift: Correr | Click Izq: Atacar | Tab: Cámara 1ª/3ª | Esc/F8/Ctrl+H: Liberar</color>");
                GUILayout.Space(4);
                if (GUILayout.Button("✦ Liberar Posesión (Esc / F8 / Ctrl+H) ✦", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(28)))
                {
                    DMNpcController.Instance.ReleasePossession();
                }
            }
            else
            {
                if (GUILayout.Button("✦ Poseer Objetivo Apuntado (Aim & Inhabit) [Ctrl+H] ✦", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
                {
                    if (DMNpcController.Instance != null)
                    {
                        showTtrpgSuite = false;
                        DMNpcController.Instance.PossessTargetUnderCrosshair();
                    }
                }
                GUILayout.Label("<color=#888888><i>Apuntá con la retícula a cualquier enemigo o NPC y pulsa el botón (o Ctrl+H) para habitarlo</i></color>");
            }

            GUILayout.Space(8);

            // --- PILAR 2: BESTIARIO COMPLETO & INVOCADOR ---
            GUILayout.Label("✦ BESTIARIO COMPLETO & INVOCADOR ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            // Category Toolbar
            dmBestiaryCategoryIndex = GUILayout.Toolbar(dmBestiaryCategoryIndex, dmBestiaryCategories);
            GUILayout.Space(4);

            // Search Filter
            GUILayout.BeginHorizontal();
            GUILayout.Label("Buscar:", GUILayout.Width(50));
            dmBestiarySearchFilter = GUILayout.TextField(dmBestiarySearchFilter ?? "", GUILayout.ExpandWidth(true));
            if (GUILayout.Button("X", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(24))) dmBestiarySearchFilter = "";
            GUILayout.EndHorizontal();

            // HP Multiplier
            GUILayout.Space(2);
            GUILayout.Label($"Escala de Vida (HP Scale): <color=#FFDF78><b>{dmSpawnHpMultiplier:F1}x</b></color>");
            dmSpawnHpMultiplier = GUILayout.HorizontalSlider(dmSpawnHpMultiplier, 1.0f, 5.0f);

            // Select active pool based on category
            MobileTypes[] pool;
            switch (dmBestiaryCategoryIndex)
            {
                case 1: pool = dmUndead; break;
                case 2: pool = dmMonsters; break;
                case 3: pool = dmDaedra; break;
                case 4: pool = dmHumanoids; break;
                case 5: pool = dmFauna; break;
                case 6: pool = GetModCustomEnemies(); break;
                default:
                    List<MobileTypes> allList = new List<MobileTypes>();
                    allList.AddRange(dmUndead);
                    allList.AddRange(dmMonsters);
                    allList.AddRange(dmDaedra);
                    allList.AddRange(dmHumanoids);
                    allList.AddRange(dmFauna);
                    allList.AddRange(GetModCustomEnemies());
                    pool = allList.ToArray();
                    break;
            }

            // Filter by search text
            List<MobileTypes> filteredPool = new List<MobileTypes>();
            string filterLower = (dmBestiarySearchFilter ?? "").Trim().ToLowerInvariant();
            foreach (var m in pool)
            {
                string disp = GetEnemyDisplayName(m);
                if (string.IsNullOrEmpty(filterLower) ||
                    disp.ToLowerInvariant().Contains(filterLower) ||
                    m.ToString().ToLowerInvariant().Contains(filterLower))
                {
                    filteredPool.Add(m);
                }
            }

            if (selectedDmIndex >= filteredPool.Count)
                selectedDmIndex = Mathf.Max(0, filteredPool.Count - 1);

            MobileTypes currentEnemy = filteredPool.Count > 0 ? filteredPool[selectedDmIndex] : MobileTypes.Rat;

            GUILayout.Space(4);
            GUILayout.Label($"Criatura Seleccionada: <color=#FFDF78><b>{GetEnemyDisplayName(currentEnemy)}</b></color> ({filteredPool.Count} disponibles)");

            // Scrollable list of matches
            dmBestiaryScrollPos = GUILayout.BeginScrollView(dmBestiaryScrollPos, GUILayout.Height(90));
            int colCount = 0;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < filteredPool.Count; i++)
            {
                bool isSel = (i == selectedDmIndex);
                if (GUILayout.Button(GetEnemyDisplayName(filteredPool[i]), isSel ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Width(130)))
                {
                    selectedDmIndex = i;
                }
                colCount++;
                if (colCount % 2 == 0 && i < filteredPool.Count - 1)
                {
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal();
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"✦ Invocación en Frente (2m) ✦", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
            {
                GameObject spawned = SpawnEnemyInFrontOfPlayer(currentEnemy, dmSpawnHpMultiplier);
            }
            if (GUILayout.Button($"✦ Invocación en Terreno ✦", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SpawnEnemyAtCursor(currentEnemy, dmSpawnHpMultiplier);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            if (GUILayout.Button("✦ Colocación Táctica (Modo RTS Ghost) [Ctrl+R] ✦", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(30)))
            {
                showTtrpgSuite = false;
                DMRtsPlacementController.Instance?.StartPlacement(currentEnemy, dmSpawnHpMultiplier);
            }

            GUILayout.Space(8);
            GUILayout.Label("✦ DESPAWN AUTORITATIVO ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Despawn Last", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(26)))
            {
                DespawnLastEnemy();
            }
            if (GUILayout.Button("Despawn All", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(26)))
            {
                DespawnAllSpawnedEnemies();
            }
            GUILayout.EndHorizontal();

            DMModAbilitiesController.Instance?.DrawMountsAndVehiclesSection();
        }

        private void DrawWorldTabContent()
        {
            GUILayout.Space(4);
            if (!NetworkSession.ShouldHandleSpawns)
            {
                GUILayout.Label("World controls & DM teleportation are only allowed on the Host/Server (or DM).", GUI.skin.box);
                return;
            }

            // World Time controls
            GUILayout.Label("✦ TIEMPO DEL MUNDO ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
            {
                var wt = DaggerfallUnity.Instance.WorldTime;
                try
                {
                    GUILayout.Label($"Time: <color=#FFDF78>{wt.Now.ShortTimeString()} {wt.Now.DateString()}</color> ({wt.TimeScale}x)");
                }
                catch
                {
                    GUILayout.Label($"Time: <color=#FFDF78>{wt.Now.Hour:D2}:{wt.Now.Minute:D2}</color> ({wt.TimeScale}x)");
                }
            }
            else
            {
                GUILayout.Label("WorldTime unavailable");
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dawn (06:00)")) SetWorldTime(6, 0);
            if (GUILayout.Button("Noon (12:00)")) SetWorldTime(12, 0);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dusk (18:00)")) SetWorldTime(18, 0);
            if (GUILayout.Button("Midnight (00:00)")) SetWorldTime(0, 0);
            GUILayout.EndHorizontal();

            GUILayout.Label("Time Scale:");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Pause (0x)")) SetWorldTimeScale(0f);
            if (GUILayout.Button("Real (1x)")) SetWorldTimeScale(1f);
            if (GUILayout.Button("Norm (12x)")) SetWorldTimeScale(12f);
            if (GUILayout.Button("Fast (60x)")) SetWorldTimeScale(60f);
            GUILayout.EndHorizontal();

            // Weather controls
            GUILayout.Space(8);
            GUILayout.Label("✦ CLIMA & ATMÓSFERA ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            WeatherManager wm = GameManager.Instance != null ? GameManager.Instance.WeatherManager : null;
            string weatherName = wm != null ? wm.CurrentWeather.ToString() : "Unknown";
            GUILayout.Label($"Current Weather: <color=#FFDF78><b>{weatherName}</b></color>");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Sunny")) SetWorldWeather(WeatherType.Sunny);
            if (GUILayout.Button("Cloudy")) SetWorldWeather(WeatherType.Cloudy);
            if (GUILayout.Button("Overcast")) SetWorldWeather(WeatherType.Overcast);
            if (GUILayout.Button("Fog")) SetWorldWeather(WeatherType.Fog);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Rain")) SetWorldWeather(WeatherType.Rain);
            if (GUILayout.Button("Thunder")) SetWorldWeather(WeatherType.Thunder);
            if (GUILayout.Button("Snow")) SetWorldWeather(WeatherType.Snow);
            GUILayout.EndHorizontal();

            // DM Teleportation
            GUILayout.Space(8);
            GUILayout.Label("✦ TELETRANSPORTE DM & PARTY ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            DFPosition curPixel = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentMapPixel : new DFPosition(0, 0);
            string curLoc = GameManager.Instance.PlayerGPS != null && GameManager.Instance.PlayerGPS.CurrentLocation.Loaded
                ? GameManager.Instance.PlayerGPS.CurrentLocation.Name
                : "Wilderness";
            GUILayout.Label($"Current: <b>({curPixel.X}, {curPixel.Y}) - {curLoc}</b>");

            GUILayout.BeginHorizontal();
            GUILayout.Label("Map X:", GUILayout.Width(45));
            dmTpInputX = GUILayout.TextField(dmTpInputX, GUILayout.Width(45));
            GUILayout.Label("Y:", GUILayout.Width(20));
            dmTpInputY = GUILayout.TextField(dmTpInputY, GUILayout.Width(45));
            if (GUILayout.Button("Here", GUILayout.Width(45)))
            {
                dmTpInputX = curPixel.X.ToString();
                dmTpInputY = curPixel.Y.ToString();
            }
            GUILayout.EndHorizontal();

            int.TryParse(dmTpInputX, out int dmTargetX);
            int.TryParse(dmTpInputY, out int dmTargetY);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"TP Me ({dmTargetX}, {dmTargetY})", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                TeleportLocalPlayer(dmTargetX, dmTargetY);
                DaggerfallUI.AddHUDText($"[DM TP] Teleported to ({dmTargetX}, {dmTargetY})");
            }
            if (GUILayout.Button($"Warp Party ({dmTargetX}, {dmTargetY})", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(26)))
            {
                if (NetworkSession.IsHost)
                {
                    ExecuteHostAuthoritativeTravel(dmTargetX, dmTargetY, false, $"Coordinates ({dmTargetX}, {dmTargetY})|Iliac Bay|0|0");
                }
                else
                {
                    InitiatePartyTravelVote($"Coords ({dmTargetX}, {dmTargetY})", "Iliac Bay", dmTargetX, dmTargetY, 0, 0, 0, false, false, false);
                }
            }
            GUILayout.EndHorizontal();

            // Quick Quest Teleports
            ulong[] activeQuests = QuestMachine.Instance != null ? QuestMachine.Instance.GetAllActiveQuests() : null;
            if (activeQuests != null && activeQuests.Length > 0)
            {
                Quest firstQuest = QuestMachine.Instance.GetQuest(activeQuests[0]);
                if (firstQuest != null)
                {
                    QuestResource[] places = firstQuest.GetAllResources(typeof(Place));
                    Place objPlace = null;
                    if (places != null)
                    {
                        foreach (var pRes in places)
                        {
                            Place p = pRes as Place;
                            if (p != null && !string.IsNullOrEmpty(p.SiteDetails.locationName))
                            {
                                objPlace = p;
                                break;
                            }
                        }
                    }

                    if (objPlace != null)
                    {
                        SiteDetails site = objPlace.SiteDetails;
                        DFLocation dfLoc = new DFLocation();
                        if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.ContentReader != null &&
                            DaggerfallUnity.Instance.ContentReader.GetLocation(site.regionName, site.locationName, out dfLoc))
                        {
                            DFPosition objCoords = MapsFile.LongitudeLatitudeToMapPixel(dfLoc.MapTableData.Longitude, dfLoc.MapTableData.Latitude);
                            GUILayout.Space(2);
                            GUILayout.BeginHorizontal();
                            if (GUILayout.Button($"TP Quest: {site.locationName}", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                            {
                                TeleportLocalPlayer(objCoords.X, objCoords.Y);
                                DaggerfallUI.AddHUDText($"[DM TP] Teleported to {site.locationName} ({objCoords.X}, {objCoords.Y})");
                            }
                            if (GUILayout.Button("Warp Party", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Width(90), GUILayout.Height(24)))
                            {
                                if (NetworkSession.IsHost)
                                {
                                    ExecuteHostAuthoritativeTravel(objCoords.X, objCoords.Y, false, $"{site.locationName}|{site.regionName}|0|0");
                                }
                                else
                                {
                                    InitiatePartyTravelVote(site.locationName, site.regionName, objCoords.X, objCoords.Y, 0, 0, 0, false, false, false);
                                }
                            }
                            GUILayout.EndHorizontal();
                        }
                    }
                }
            }

            GUILayout.Space(8);
            GUILayout.Label("✦ ENTIDAD DUAL DM & MODO DIOS ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            bool isSpectator = IsSpectatorSpirit;
            string dualModeLabel = isSpectator
                ? "✦ Modo Actual: [ESPÍRITU ESPECTADOR (ZEUS)] (Ctrl+F8)"
                : "✦ Modo Actual: [AVATAR FÍSICO ADMIN] (Ctrl+F8)";

            if (GUILayout.Button(dualModeLabel, isSpectator ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                ToggleDmEntityMode();
            }

            GUILayout.Space(4);
            bool godOn = GameManager.Instance != null && GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.GodMode;
            string godLabel = godOn ? "✦ God Mode (Invincible): [ON]" : "God Mode (Invincible): [OFF]";
            if (GUILayout.Button(godLabel, godOn ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(26)))
            {
                ToggleDmGodMode();
            }

            // --- PILAR 4: EVENTOS DEL MUNDO & CATACLISMOS ---
            GUILayout.Space(8);
            GUILayout.Label("✦ EVENTOS DEL MUNDO & CATACLISMOS ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            if (GUILayout.Button("✦ Provocar Terremoto (Earthquake) ✦", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(28)))
            {
                TriggerEarthquake(4.0f, 0.35f);
            }

            GUILayout.Space(4);
            GUILayout.Label("Disparadores de Audio Ambiental (Transmitido a todos):");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Trueno")) TriggerAmbientSound(SoundClips.StormLightningThunder);
            if (GUILayout.Button("Rugido Monstruo")) TriggerAmbientSound(SoundClips.AmbientMonsterRoar);
            if (GUILayout.Button("Aullido")) TriggerAmbientSound(SoundClips.AmbientDistantHowl);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Grito")) TriggerAmbientSound(SoundClips.HighPitchScream);
            if (GUILayout.Button("Tambores")) TriggerAmbientSound(SoundClips.AmbientDrums);
            if (GUILayout.Button("Lamento")) TriggerAmbientSound(SoundClips.ArenaGhost);
            GUILayout.EndHorizontal();

            // --- PILAR 5: ECONOMÍA & LEYES DM ---
            GUILayout.Space(8);
            GUILayout.Label("✦ ECONOMÍA & LEYES DM ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            GUILayout.Label("Destinatario de Oro y Gracia Legal:");
            DrawPartyMemberSelector(ref dmEconomySelectedConnId);
            GUILayout.Space(4);

            GUILayout.Label("Acuñar Oro (Mint Gold):");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1,000 Oro")) GrantGold(dmEconomySelectedConnId, 1000);
            if (GUILayout.Button("+10,000 Oro")) GrantGold(dmEconomySelectedConnId, 10000);
            if (GUILayout.Button("+50,000 Oro")) GrantGold(dmEconomySelectedConnId, 50000);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            if (GUILayout.Button("✦ Perdonar Crímenes & Recompensas (Pardon Bounties) ✦", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
            {
                PardonCrimes(dmEconomySelectedConnId);
            }
        }

        private void DrawPartyDmTabContent()
        {
            GUILayout.Space(4);
            GUILayout.Label("✦ ENTIDAD DUAL DM & SIGILO ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            bool isSpectator = IsSpectatorSpirit;
            string dualModeLabel = isSpectator
                ? "✦ Modo Actual: [ESPÍRITU ESPECTADOR (ZEUS)] (Ctrl+F8)"
                : "✦ Modo Actual: [AVATAR FÍSICO ADMIN] (Ctrl+F8)";

            if (GUILayout.Button(dualModeLabel, isSpectator ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                ToggleDmEntityMode();
            }

            GUILayout.Space(4);
            string invisLabel = isDmInvisible ? "✦ DM Invisibility: [ON]" : "DM Invisibility: [OFF]";
            if (GUILayout.Button(invisLabel, isDmInvisible ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(26)))
            {
                ToggleDmInvisibility();
            }

            GUILayout.Space(4);
            if (GUILayout.Button("✦ Gather Party to Host ✦", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                GatherPartyToHost();
            }

            if (FreeCamController.Instance != null && FreeCamController.Instance.IsActive)
            {
                GUILayout.Space(4);
                bool isTopDown = FreeCamController.Instance.IsTopDownView;
                string topDownLabel = isTopDown ? "✦ Vista Cenital / Top-Down: [ACTIVA] (B)" : "Vista Cenital / Top-Down: [INACTIVA] (B)";
                if (GUILayout.Button(topDownLabel, isTopDown ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : GUI.skin.button, GUILayout.Height(26)))
                {
                    FreeCamController.Instance.ToggleTopDownView();
                }
            }

            GUILayout.Space(6);
            GUILayout.Label("✦ DISTANCIA FALLOFF DE NAMETAGS ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(2);
            GUILayout.Label($"Nametag Fadeout: {nametagMaxDistance:F0}m (DM siempre visible)");
            nametagMaxDistance = GUILayout.HorizontalSlider(nametagMaxDistance, 5f, 100f);

            GUILayout.Space(8);
            GUILayout.Label("✦ COMBATE PVP & FUEGO AMIGO ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            bool newPvp = GUILayout.Toggle(isPvpAllowed, " Friendly Fire / PvP (net_pvp)");
            if (newPvp != isPvpAllowed)
            {
                SetPvpAllowed(newPvp);
            }

            GUILayout.Space(8);
            GUILayout.Label("✦ GRIMORIO DM: ENSEÑAR HECHIZOS ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            GUILayout.Label("Teach spells to yourself or connected party members:");

            List<int> targetOptions = new List<int> { 0 };
            List<string> targetNames = new List<string> { "Self (Host/DM)" };
            foreach (var kvp in connectedPlayerProfiles)
            {
                if (kvp.Key != 0)
                {
                    targetOptions.Add(kvp.Key);
                    targetNames.Add($"{kvp.Value.playerName} (ID {kvp.Key})");
                }
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Target:", GUILayout.Width(45));
            if (GUILayout.Button("<", GUILayout.Width(24)) && selectedDmSpellTargetIndex > 0)
                selectedDmSpellTargetIndex--;
            selectedDmSpellTargetIndex = Mathf.Clamp(selectedDmSpellTargetIndex, 0, targetOptions.Count - 1);
            GUILayout.Label($"<color=#FFDF78><b>{targetNames[selectedDmSpellTargetIndex]}</b></color>", GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", GUILayout.Width(24)) && selectedDmSpellTargetIndex < targetOptions.Count - 1)
                selectedDmSpellTargetIndex++;
            GUILayout.EndHorizontal();

            int targetConnId = targetOptions[selectedDmSpellTargetIndex];

            // Phase 19: DM Divine Resurrect & Party Status
            bool isTargetDowned = false;
            if (targetConnId == 0)
            {
                isTargetDowned = DFUPlayerLifecycleController.Instance != null && DFUPlayerLifecycleController.Instance.IsDowned;
            }
            else if (remotePlayerPuppets.TryGetValue(targetConnId, out NativePlayerPuppet p) && p != null)
            {
                isTargetDowned = p.IsDowned;
            }

            GUILayout.Space(2);
            GUILayout.BeginHorizontal();
            GUILayout.Label(isTargetDowned ? "Estado: <color=#FF4444><b>[INCONSCIENTE]</b></color>" : "Estado: <color=#70FF70><b>[CONSCIENTE]</b></color>", GUILayout.Width(170));
            if (GUILayout.Button("✦ Revivir / Resucitar Divino ✦", isTargetDowned ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
            {
                DmDivineResurrectPlayer(targetConnId);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.Label("Quick Spells:");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Fireball")) TeachDmSpellToTarget(targetConnId, "Fireball");
            if (GUILayout.Button("Wizard's Fire")) TeachDmSpellToTarget(targetConnId, "Wizard's Fire");
            if (GUILayout.Button("Shock")) TeachDmSpellToTarget(targetConnId, "Shock");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Ice Storm")) TeachDmSpellToTarget(targetConnId, "Ice Storm");
            if (GUILayout.Button("Toxic Cloud")) TeachDmSpellToTarget(targetConnId, "Toxic Cloud");
            if (GUILayout.Button("Levitate")) TeachDmSpellToTarget(targetConnId, "Levitate");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Free Action")) TeachDmSpellToTarget(targetConnId, "Free Action");
            if (GUILayout.Button("Heal")) TeachDmSpellToTarget(targetConnId, "Heal");
            if (GUILayout.Button("Invisibility")) TeachDmSpellToTarget(targetConnId, "Invisibility (Normal)");
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Cure Poison")) TeachDmSpellToTarget(targetConnId, "Cure Poison");
            if (GUILayout.Button("Light")) TeachDmSpellToTarget(targetConnId, "Light");
            if (GUILayout.Button("Open")) TeachDmSpellToTarget(targetConnId, "Open");
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search:", GUILayout.Width(50));
            dmSpellFilter = GUILayout.TextField(dmSpellFilter ?? "", GUILayout.ExpandWidth(true));
            if (GUILayout.Button("X", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(24))) dmSpellFilter = "";
            GUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(dmSpellFilter) && dmSpellFilter.Length >= 2 && GameManager.Instance.EntityEffectBroker != null)
            {
                dmSpellListScrollPos = GUILayout.BeginScrollView(dmSpellListScrollPos, GUILayout.Height(100));
                int matches = 0;
                foreach (var s in GameManager.Instance.EntityEffectBroker.StandardSpells)
                {
                    if (!string.IsNullOrEmpty(s.spellName) && !s.spellName.StartsWith("!") &&
                        s.spellName.IndexOf(dmSpellFilter, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matches++;
                        if (GUILayout.Button($"✦ Teach: {s.spellName}", DarkFantasyPixelArtTheme.EmeraldButtonStyle))
                        {
                            TeachDmSpellToTarget(targetConnId, s.spellName, s.index);
                        }
                        if (matches >= 20) break;
                    }
                }
                if (matches == 0)
                    GUILayout.Label("<color=#888888><i>No matching spells found.</i></color>");
                GUILayout.EndScrollView();
            }

            DMModAbilitiesController.Instance?.DrawModArchetypesSection(targetConnId);
        }

        private void DrawLootWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("LootTool", "💰", "Loot Tool", ref showLootGui, ref lootWindowRect, new Rect(400, 20, 420, 500)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            dmLootScrollPosition = GUILayout.BeginScrollView(dmLootScrollPosition);
            DrawLootWindowContent();
            GUILayout.EndScrollView();
            GUILayout.Space(8);
            if (GUILayout.Button("Close (Ctrl+F12 / loot_gui)", DarkFantasyPixelArtTheme.CrimsonButtonStyle))
            {
                showLootGui = false;
            }
            GUI.DragWindow();
        }

        private void DrawLootWindowContent()
        {
            DMLootForgeUI.DrawLootForgeContent(this);
        }

        public DaggerfallLoot SpawnCustomLootContainer(string containerTitle, string containerStyle, List<DaggerfallUnityItem> items)
        {
            if (!NetworkSession.ShouldHandleSpawns || items == null || items.Count == 0)
                return null;

            GameObject player = GameManager.Instance.PlayerObject;
            if (player == null)
                return null;

            Transform playerTrans = player.transform;
            Vector3 spawnPos = playerTrans.position + (playerTrans.forward * 2.0f);
            if (Physics.Raycast(spawnPos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 10f))
                spawnPos = hit.point;

            Transform parent = GameManager.Instance.IsPlayerInside ?
                (GameManager.Instance.IsPlayerInsideDungeon ? GameManager.Instance.PlayerEnterExit.Dungeon?.transform : GameManager.Instance.PlayerEnterExit.Interior?.transform) :
                GameManager.Instance.StreamingTarget?.transform;

            int archive = DaggerfallLootDataTables.randomTreasureArchive;
            int record = 0;
            InventoryContainerImages containerImage = InventoryContainerImages.Chest;
            LootContainerTypes containerType = LootContainerTypes.DroppedLoot;

            switch (containerStyle)
            {
                case "Bolsa / Suelo":
                    record = 20;
                    containerImage = InventoryContainerImages.Ground;
                    break;
                case "Tesoro Mágico":
                    record = 43;
                    containerImage = InventoryContainerImages.Magic;
                    break;
                case "Cadáver":
                    archive = 401;
                    record = 1;
                    containerImage = InventoryContainerImages.Corpse2;
                    containerType = LootContainerTypes.CorpseMarker;
                    break;
                case "Cofre":
                default:
                    record = 0;
                    containerImage = InventoryContainerImages.Chest;
                    break;
            }

            ulong loadID = DaggerfallUnity.NextUID;
            DaggerfallLoot loot = GameObjectHelper.CreateLootContainer(
                containerType,
                containerImage,
                spawnPos,
                parent,
                archive,
                record,
                loadID);

            if (loot != null)
            {
                loot.LoadID = loadID;
                loot.entityName = string.IsNullOrEmpty(containerTitle) ? "Tesoro DM" : containerTitle;
                loot.isEnemyClass = false;
                loot.customDrop = true;
                loot.playerOwned = false;
                loot.WorldContext = GameManager.Instance.PlayerEnterExit.WorldContext;

                if (!GameManager.Instance.IsPlayerInside && GameManager.Instance.StreamingWorld != null)
                    GameManager.Instance.StreamingWorld.TrackLooseObject(loot.gameObject, true);

                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null)
                        loot.Items.AddItem(items[i]);
                }

                DFUNetworkLootRegistry.Register(loot.LoadID, loot);
                spawnedLootContainers.Add(loot);
                BroadcastLootSpawn(loot);
                DaggerfallUI.AddHUDText($"[DM Loot] Generado '{loot.entityName}' con {items.Count} objeto(s) sincronizado para todos.");
            }

            return loot;
        }

        private void RefreshCachedSettlementsIfNeeded()
        {
            if (cachedSettlementRegionIndex == questSelectedRegionIndex && cachedSettlements.Count > 0)
                return;

            cachedSettlements.Clear();
            cachedSettlementRegionIndex = questSelectedRegionIndex;
            questSelectedSettlementIndex = 0;

            if (DaggerfallUnity.Instance == null || DaggerfallUnity.Instance.ContentReader == null || DaggerfallUnity.Instance.ContentReader.MapFileReader == null)
                return;

            DFRegion regionData = DaggerfallUnity.Instance.ContentReader.MapFileReader.GetRegion(questSelectedRegionIndex);
            if (regionData.LocationCount == 0 || regionData.MapTable == null || regionData.MapNames == null)
                return;

            for (int i = 0; i < regionData.LocationCount; i++)
            {
                var entry = regionData.MapTable[i];
                if (entry.LocationType == DFRegion.LocationTypes.TownCity ||
                    entry.LocationType == DFRegion.LocationTypes.TownHamlet ||
                    entry.LocationType == DFRegion.LocationTypes.TownVillage ||
                    entry.LocationType == DFRegion.LocationTypes.Tavern)
                {
                    DFPosition pos = MapsFile.LongitudeLatitudeToMapPixel(entry.Longitude, entry.Latitude);
                    cachedSettlements.Add(new SettlementItem
                    {
                        name = regionData.MapNames[i],
                        type = entry.LocationType,
                        locationIndex = i,
                        mapPixelX = pos.X,
                        mapPixelY = pos.Y
                    });
                }
            }
        }

        private void DrawQuestWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("QuestTool", "📜", "Quests", ref showQuestGui, ref questWindowRect, new Rect(400, 20, 450, 520)))
                return;

            GUILayout.Space(4);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            questScrollPos = GUILayout.BeginScrollView(questScrollPos);
            DrawQuestWindowContent();
            GUILayout.Space(8);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            if (GUILayout.Button("Close (Ctrl+F7 / quest_gui)", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(26)))
            {
                showQuestGui = false;
            }
            GUILayout.EndScrollView();
            GUI.DragWindow();
        }

        private void DrawQuestWindowContent()
        {
            GUILayout.Space(5);
            GUILayout.Label($"<b>Status:</b> {NetworkSession.GetStatusString()}");
            if (NetworkSession.IsActive)
            {
                GUILayout.Label("<color=#E8C266>Party Quests use Opt-In voting. Members who accept start the quest.</color>");
            }
            else
            {
                GUILayout.Label("<color=#D4C8AA>Singleplayer mode: quests start locally on your character.</color>");
            }

            // Section 1: Presets
            GUILayout.Space(8);
            GUILayout.Label("I. QUICK TEST PRESETS", DarkFantasyPixelArtTheme.SectionBannerStyle);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Fighters: Giant Hunt\n(M0B00Y00)"))
            {
                questInputName = "M0B00Y00";
                questInputFaction = "41";
            }
            if (GUILayout.Button("Fighters: Dungeon Hunt\n(M0C00Y11)"))
            {
                questInputName = "M0C00Y11";
                questInputFaction = "41";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Mages Guild: Spell\n(N0B00Y00)"))
            {
                questInputName = "N0B00Y00";
                questInputFaction = "40";
            }
            if (GUILayout.Button("Mages Guild: Errand\n(N0C00Y11)"))
            {
                questInputName = "N0C00Y11";
                questInputFaction = "40";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Thieves Guild: Job\n(T0C00Y11)"))
            {
                questInputName = "T0C00Y11";
                questInputFaction = "42";
            }
            if (GUILayout.Button("Dark Brotherhood: Kill\n(D0C00Y00)"))
            {
                questInputName = "D0C00Y00";
                questInputFaction = "67";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Commoner: Social\n(A0C00Y00)"))
            {
                questInputName = "A0C00Y00";
                questInputFaction = "0";
            }
            if (GUILayout.Button("Nobles: Court Quest\n(B0C00Y00)"))
            {
                questInputName = "B0C00Y00";
                questInputFaction = "82";
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Brisienna Letter\n(_BRISIEN)"))
            {
                questInputName = "_BRISIEN";
                questInputFaction = "0";
            }
            if (GUILayout.Button("Tutorial Quest\n(_TUTOR__)"))
            {
                questInputName = "_TUTOR__";
                questInputFaction = "0";
            }
            GUILayout.EndHorizontal();

            // Section 2: Deterministic Seed & Geolocation Targeting
            GUILayout.Space(8);
            GUILayout.Label("II. DETERMINISTIC SEED & GEOLOCATION", DarkFantasyPixelArtTheme.SectionBannerStyle);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Quest Seed:", GUILayout.Width(80));
            questCustomSeedText = GUILayout.TextField(questCustomSeedText);
            if (GUILayout.Button("Random", GUILayout.Width(60)))
            {
                questCustomSeedText = UnityEngine.Random.Range(100000, 999999).ToString();
            }
            if (GUILayout.Button("0 (Auto)", GUILayout.Width(65)))
            {
                questCustomSeedText = "0";
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("<size=10><color=#AAAAAA>Seed = 0 generates an authoritative seed synchronized to all peers.</color></size>");

            GUILayout.Space(4);
            GUILayout.Label("<b>Origin & Destination Mode:</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Cercanía (Local Town)", questCreatorMode == 0 ? DarkFantasyPixelArtTheme.TabActiveStyle : DarkFantasyPixelArtTheme.TabInactiveStyle))
                questCreatorMode = 0;
            if (GUILayout.Button("Destino Remoto", questCreatorMode == 1 ? DarkFantasyPixelArtTheme.TabActiveStyle : DarkFantasyPixelArtTheme.TabInactiveStyle))
                questCreatorMode = 1;
            GUILayout.EndHorizontal();

            if (questCreatorMode == 0)
            {
                GUILayout.Space(4);
                if (GameManager.Instance.PlayerGPS != null && GameManager.Instance.PlayerGPS.CurrentLocation.Loaded)
                {
                    GUILayout.Label($"<color=#90EE90>Settlement:</color> <b>{GameManager.Instance.PlayerGPS.CurrentLocation.Name}</b> ({GameManager.Instance.PlayerGPS.CurrentRegionName})");
                    GUILayout.Label("<size=10>Binds Emissary/Questgiver to closest Tavern/Guild in this settlement.</size>");
                }
                else
                {
                    string regionName = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentRegionName : "Wilderness";
                    GUILayout.Label($"<color=#FFA500>Wilderness / Traveling</color> ({regionName})");
                    GUILayout.Label("<size=10>Quests with local return sites require an active settlement.</size>");
                }
            }
            else
            {
                GUILayout.Space(4);
                RefreshCachedSettlementsIfNeeded();

                string currentProvinceName = (questSelectedRegionIndex >= 0 && questSelectedRegionIndex < MapsFile.RegionNames.Length)
                    ? MapsFile.RegionNames[questSelectedRegionIndex]
                    : $"Province {questSelectedRegionIndex}";

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("<", GUILayout.Width(28)))
                {
                    questSelectedRegionIndex = (questSelectedRegionIndex - 1 + MapsFile.RegionNames.Length) % MapsFile.RegionNames.Length;
                    RefreshCachedSettlementsIfNeeded();
                }
                GUILayout.Label($"<b>Province:</b> {currentProvinceName} ({questSelectedRegionIndex})", GUILayout.ExpandWidth(true));
                if (GUILayout.Button(">", GUILayout.Width(28)))
                {
                    questSelectedRegionIndex = (questSelectedRegionIndex + 1) % MapsFile.RegionNames.Length;
                    RefreshCachedSettlementsIfNeeded();
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label("Search Town:", GUILayout.Width(85));
                questTownSearchFilter = GUILayout.TextField(questTownSearchFilter);
                if (GUILayout.Button("X", GUILayout.Width(24)))
                    questTownSearchFilter = "";
                GUILayout.EndHorizontal();

                List<SettlementItem> filtered = cachedSettlements;
                if (!string.IsNullOrEmpty(questTownSearchFilter))
                    filtered = cachedSettlements.FindAll(s => s.name.IndexOf(questTownSearchFilter, StringComparison.OrdinalIgnoreCase) >= 0);

                if (filtered.Count == 0)
                {
                    GUILayout.Label("<color=#FF8888>No settlements with taverns found.</color>");
                }
                else
                {
                    if (questSelectedSettlementIndex >= filtered.Count)
                        questSelectedSettlementIndex = 0;

                    SettlementItem sel = filtered[questSelectedSettlementIndex];
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("<", GUILayout.Width(28)))
                    {
                        questSelectedSettlementIndex = (questSelectedSettlementIndex - 1 + filtered.Count) % filtered.Count;
                    }
                    GUILayout.Label($"<b>Town:</b> {sel.name} <size=10>({sel.type})</size> [{questSelectedSettlementIndex + 1}/{filtered.Count}]", GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(">", GUILayout.Width(28)))
                    {
                        questSelectedSettlementIndex = (questSelectedSettlementIndex + 1) % filtered.Count;
                    }
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button($"Warp Party to {sel.name}", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                    {
                        if (NetworkSession.IsHost)
                        {
                            ExecuteHostAuthoritativeTravel(sel.mapPixelX, sel.mapPixelY, false, $"{sel.name}|{currentProvinceName}|0|0");
                        }
                        else
                        {
                            InitiatePartyTravelVote(sel.name, currentProvinceName, sel.mapPixelX, sel.mapPixelY, 0, 0, 0, false, false, false);
                        }
                    }
                    GUILayout.EndHorizontal();
                }
            }

            // Section 3: Custom Selection & Trigger
            GUILayout.Space(8);
            GUILayout.Label("III. QUEST OFFER & START", DarkFantasyPixelArtTheme.SectionBannerStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Quest Name:", GUILayout.Width(80));
            questInputName = GUILayout.TextField(questInputName);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Faction ID:", GUILayout.Width(80));
            questInputFaction = GUILayout.TextField(questInputFaction);
            GUILayout.EndHorizontal();

            // Friendly Faction selector buttons
            GUILayout.Space(3);
            GUILayout.Label("<b>Quick Faction Selector:</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Commoner\n(0)")) questInputFaction = "0";
            if (GUILayout.Button("Fighters\n(41)")) questInputFaction = "41";
            if (GUILayout.Button("Mages\n(40)")) questInputFaction = "40";
            if (GUILayout.Button("Thieves\n(42)")) questInputFaction = "42";
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dark Bro\n(67)")) questInputFaction = "67";
            if (GUILayout.Button("Nobles\n(82)")) questInputFaction = "82";
            if (GUILayout.Button("Temples\n(88)")) questInputFaction = "88";
            GUILayout.EndHorizontal();

            int.TryParse(questInputFaction, out int parsedFactionId);
            int.TryParse(questCustomSeedText, out int customSeed);

            GUILayout.Space(5);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Offer to Party (Vote)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(30)))
            {
                if (QuestMachine.Instance != null && QuestMachine.Instance.LastNPCClicked == null)
                {
                    StaticNPC[] npcs = UnityEngine.Object.FindObjectsOfType<StaticNPC>();
                    if (npcs != null && npcs.Length > 0)
                        QuestMachine.Instance.SetLastNPCClicked(npcs[0]);
                }
                InitiatePartyQuestOffer(questInputName.Trim(), parsedFactionId, customSeed);
            }
            if (GUILayout.Button("Start Locally", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
            {
                try
                {
                    if (QuestMachine.Instance != null && QuestMachine.Instance.LastNPCClicked == null)
                    {
                        StaticNPC[] npcs = UnityEngine.Object.FindObjectsOfType<StaticNPC>();
                        if (npcs != null && npcs.Length > 0)
                            QuestMachine.Instance.SetLastNPCClicked(npcs[0]);
                    }
                    if (customSeed != 0)
                        QuestMachine.Instance.CustomQuestSeed = customSeed;

                    QuestMachine.Instance.StartQuest(questInputName.Trim(), parsedFactionId);
                    DaggerfallUI.AddHUDText($"[Quest] Started '{questInputName}' locally.");
                }
                catch (Exception ex)
                {
                    DaggerfallUI.AddHUDText($"[Quest] Error: {ex.Message}");
                }
            }
            GUILayout.EndHorizontal();

            // Section 4: Active Running Quests
            GUILayout.Space(8);
            GUILayout.Label("IV. ACTIVE RUNNING QUESTS", DarkFantasyPixelArtTheme.SectionBannerStyle);
            ulong[] activeQuestUIDs = QuestMachine.Instance != null ? QuestMachine.Instance.GetAllActiveQuests() : new ulong[0];
            if (activeQuestUIDs == null || activeQuestUIDs.Length == 0)
            {
                GUILayout.Label("<color=#888888>No quests currently running.</color>");
            }
            else
            {
                GUILayout.Label($"Running Quests: <b>{activeQuestUIDs.Length}</b>");
                foreach (ulong uid in activeQuestUIDs)
                {
                    Quest q = QuestMachine.Instance.GetQuest(uid);
                    if (q == null) continue;

                    string displayName = !string.IsNullOrEmpty(q.DisplayName) ? q.DisplayName : q.QuestName;
                    bool isExpanded = expandedQuestDetails.Contains(uid);

                    GUILayout.BeginVertical(GUI.skin.box);

                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"<b>{q.QuestName}</b> - {displayName}\n<size=9>UID: {uid} | Faction: {q.FactionId}</size>", GUILayout.ExpandWidth(true));
                    if (GUILayout.Button(isExpanded ? "Hide" : "View", GUILayout.Width(52), GUILayout.Height(28)))
                    {
                        if (isExpanded) expandedQuestDetails.Remove(uid);
                        else expandedQuestDetails.Add(uid);
                    }
                    if (GUILayout.Button("Cancel", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(72), GUILayout.Height(28)))
                    {
                        string qName = q.QuestName;
                        int fId = q.FactionId;
                        q.QuestSuccess = false;
                        q.EndQuest();
                        if (QuestMachine.Instance != null)
                            QuestMachine.Instance.TombstoneQuest(q);
                        expandedQuestDetails.Remove(uid);
                        DaggerfallUI.AddHUDText($"[Quest] Canceled '{qName}'.");
                        BroadcastPartyQuestComplete(qName, fId, false);
                    }
                    if (GUILayout.Button("Complete", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Width(84), GUILayout.Height(28)))
                    {
                        QuestResource[] items = q.GetAllResources(typeof(Item));
                        if (items != null)
                        {
                            foreach (var itmRes in items)
                            {
                                Item itm = itmRes as Item;
                                if (itm != null && itm.DaggerfallUnityItem != null && GameManager.Instance.PlayerEntity != null)
                                {
                                    GameManager.Instance.PlayerEntity.Items.AddItem(itm.DaggerfallUnityItem);
                                }
                            }
                        }
                        string qName = q.QuestName;
                        int fId = q.FactionId;
                        q.QuestSuccess = true;
                        q.EndQuest();
                        if (QuestMachine.Instance != null)
                            QuestMachine.Instance.TombstoneQuest(q);
                        expandedQuestDetails.Remove(uid);
                        DaggerfallUI.AddHUDText($"[DM] Completed '{qName}' successfully!");
                        BroadcastPartyQuestComplete(qName, fId, true);
                    }
                    GUILayout.EndHorizontal();

                    if (isExpanded)
                    {
                        GUILayout.Space(4);

                        // Time Remaining
                        QuestResource[] clocks = q.GetAllResources(typeof(Clock));
                        string timeRemainingStr = "Infinite / No timer";
                        if (clocks != null && clocks.Length > 0)
                        {
                            foreach (var clkRes in clocks)
                            {
                                Clock clk = clkRes as Clock;
                                if (clk != null && clk.Enabled && !clk.Finished)
                                {
                                    int sec = clk.RemainingTimeInSeconds;
                                    int d = sec / 86400;
                                    int h = (sec % 86400) / 3600;
                                    int m = (sec % 3600) / 60;
                                    timeRemainingStr = d > 0 ? $"{d}d {h}h {m}m remaining" : $"{h}h {m}m remaining";
                                    break;
                                }
                            }
                        }
                        GUILayout.Label($"<color=#ADD8E6>Time Remaining:</color> {timeRemainingStr}");

                        // Locations (Objective and Questor)
                        QuestResource[] places = q.GetAllResources(typeof(Place));
                        Place objectivePlace = null;
                        Place questorPlace = null;

                        if (places != null)
                        {
                            foreach (var pRes in places)
                            {
                                Place p = pRes as Place;
                                if (p != null && !string.IsNullOrEmpty(p.SiteDetails.locationName))
                                {
                                    if (p.SiteDetails.siteType == SiteTypes.Dungeon || objectivePlace == null)
                                        objectivePlace = p;
                                    if (p.SiteDetails.siteType == SiteTypes.Town || p.SiteDetails.siteType == SiteTypes.Building)
                                        questorPlace = p;
                                }
                            }
                        }

                        // Target Objective Location
                        if (objectivePlace != null)
                        {
                            SiteDetails objSite = objectivePlace.SiteDetails;
                            DFLocation loc = new DFLocation();
                            DFPosition objPos = new DFPosition(0, 0);
                            bool hasCoords = DaggerfallUnity.Instance != null &&
                                             DaggerfallUnity.Instance.ContentReader != null &&
                                             DaggerfallUnity.Instance.ContentReader.GetLocation(objSite.regionName, objSite.locationName, out loc);
                            if (hasCoords)
                                objPos = MapsFile.LongitudeLatitudeToMapPixel(loc.MapTableData.Longitude, loc.MapTableData.Latitude);

                            string locInfo = hasCoords ? $"Map: ({objPos.X}, {objPos.Y})" : "Coords: (Unknown)";
                            string bName = !string.IsNullOrEmpty(objSite.buildingName) ? $" - {objSite.buildingName}" : "";
                            GUILayout.Label($"<color=#90EE90>Objective Site:</color> <b>{objSite.locationName}</b>{bName} ({objSite.regionName}) [{objSite.siteType}]\n<size=9>{locInfo}</size>");

                            if (hasCoords)
                            {
                                if (GUILayout.Button($"TP to Objective ({objSite.locationName})", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(22)))
                                {
                                    TeleportLocalPlayer(objPos.X, objPos.Y);
                                    DaggerfallUI.AddHUDText($"[Quest TP] Teleported to {objSite.locationName} ({objPos.X}, {objPos.Y})");
                                }
                            }
                        }
                        else
                        {
                            GUILayout.Label("<color=#90EE90>Objective Site:</color> No location assigned.");
                        }

                        // Questor Details
                        QuestResource[] persons = q.GetAllResources(typeof(Person));
                        Person questorPerson = null;
                        if (persons != null)
                        {
                            foreach (var perRes in persons)
                            {
                                Person p = perRes as Person;
                                if (p != null && p.IsQuestor)
                                {
                                    questorPerson = p;
                                    break;
                                }
                            }
                            if (questorPerson == null && persons.Length > 0)
                                questorPerson = persons[0] as Person;
                        }

                        string qName = questorPerson != null ? questorPerson.DisplayName : "Unknown";
                        string qFaction = questorPerson != null ? $" (Faction: {questorPerson.FactionData.id} - {questorPerson.FactionData.name})" : "";
                        GUILayout.Label($"<color=#FFD700>Questor / Turn-in:</color> <b>{qName}</b>{qFaction}");

                        if (questorPlace != null)
                        {
                            SiteDetails qSite = questorPlace.SiteDetails;
                            DFLocation qLoc = new DFLocation();
                            if (DaggerfallUnity.Instance != null &&
                                DaggerfallUnity.Instance.ContentReader != null &&
                                DaggerfallUnity.Instance.ContentReader.GetLocation(qSite.regionName, qSite.locationName, out qLoc))
                            {
                                DFPosition qPos = MapsFile.LongitudeLatitudeToMapPixel(qLoc.MapTableData.Longitude, qLoc.MapTableData.Latitude);
                                string qBName = !string.IsNullOrEmpty(qSite.buildingName) ? $" - {qSite.buildingName}" : "";
                                GUILayout.Label($"<size=9>Location: {qSite.locationName}{qBName} ({qSite.regionName}) at ({qPos.X}, {qPos.Y})</size>");

                                if (GUILayout.Button($"TP to Questor ({qSite.locationName})", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(22)))
                                {
                                    TeleportLocalPlayer(qPos.X, qPos.Y);
                                    DaggerfallUI.AddHUDText($"[Quest TP] Teleported to Questor at {qSite.locationName} ({qPos.X}, {qPos.Y})");
                                }
                            }
                        }
                    }

                    GUILayout.EndVertical();
                }

                GUILayout.Space(4);
                if (GUILayout.Button("End All Active Quests", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(24)))
                {
                    foreach (ulong uid in activeQuestUIDs)
                    {
                        Quest q = QuestMachine.Instance.GetQuest(uid);
                        if (q != null) q.EndQuest();
                    }
                    expandedQuestDetails.Clear();
                    DaggerfallUI.AddHUDText("[Quest] Ended all active quests.");
                }
            }

            // Section 5: Guild & Faction Reputation
            GUILayout.Space(8);
            GUILayout.Label("V. GUILD & FACTION REPUTATION", DarkFantasyPixelArtTheme.SectionBannerStyle);

            // Build list of connected party members
            List<int> repPartyIds = new List<int>();
            if (NetworkSession.IsHost || connectedPlayerProfiles.ContainsKey(0))
                repPartyIds.Add(0); // Host

            foreach (var kvp in connectedPlayerProfiles)
            {
                if (kvp.Key != 0 && !repPartyIds.Contains(kvp.Key))
                    repPartyIds.Add(kvp.Key);
            }

            if (repPartyIds.Count == 0)
                repPartyIds.Add(0);

            if (selectedRepPlayerIndex >= repPartyIds.Count)
                selectedRepPlayerIndex = repPartyIds.Count - 1;
            if (selectedRepPlayerIndex < 0)
                selectedRepPlayerIndex = 0;

            int targetConnId = repPartyIds[selectedRepPlayerIndex];
            string targetPlayerName = "Host / Local";
            if (targetConnId == 0)
            {
                targetPlayerName = (GameManager.Instance.PlayerEntity != null) ? $"{GameManager.Instance.PlayerEntity.Name} (Host)" : "Host";
            }
            else if (connectedPlayerProfiles.TryGetValue(targetConnId, out var prof))
            {
                targetPlayerName = $"{prof.playerName} (Conn {targetConnId})";
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.Width(30), GUILayout.Height(24)))
            {
                selectedRepPlayerIndex = (selectedRepPlayerIndex - 1 + repPartyIds.Count) % repPartyIds.Count;
            }
            GUILayout.Label($"<b>Personaje:</b> <color=#ADD8E6>{targetPlayerName}</color> [{selectedRepPlayerIndex + 1}/{repPartyIds.Count}]", GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", GUILayout.Width(30), GUILayout.Height(24)))
            {
                selectedRepPlayerIndex = (selectedRepPlayerIndex + 1) % repPartyIds.Count;
            }
            if (NetworkSession.IsHost && GUILayout.Button("Sync", GUILayout.Width(45), GUILayout.Height(24)))
            {
                RequestPartyReputations();
            }
            GUILayout.EndHorizontal();

            var factionList = new (string name, int id)[]
            {
                ("Fighters Guild", 41),
                ("Mages Guild", 40),
                ("Thieves Guild", 42),
                ("Dark Brotherhood", 67),
                ("Temples (Generic)", 88),
                ("Nobility (Generic)", 82),
                ("Commoners (Generic)", 0)
            };

            foreach (var fac in factionList)
            {
                int curRep = 0;
                if (targetConnId == 0 || targetConnId == localConnectionId)
                {
                    if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.FactionData != null)
                        curRep = GameManager.Instance.PlayerEntity.FactionData.GetReputation(fac.id);
                }
                else
                {
                    if (remotePlayerReputations.TryGetValue(targetConnId, out var facDict) && facDict.TryGetValue(fac.id, out int r))
                        curRep = r;
                }

                string colorTag = curRep > 0 ? "#88FF88" : (curRep < 0 ? "#FF8888" : "#FFFFFF");

                GUILayout.BeginHorizontal();
                GUILayout.Label($"<b>{fac.name}:</b> <color={colorTag}>{curRep}</color>", GUILayout.Width(150));

                if (NetworkSession.IsHost)
                {
                    if (GUILayout.Button("-5", GUILayout.Width(30), GUILayout.Height(22)))
                    {
                        AdjustPlayerFactionReputation(targetConnId, fac.id, fac.name, -5);
                    }
                    if (GUILayout.Button("-1", GUILayout.Width(30), GUILayout.Height(22)))
                    {
                        AdjustPlayerFactionReputation(targetConnId, fac.id, fac.name, -1);
                    }
                    if (GUILayout.Button("+1", GUILayout.Width(30), GUILayout.Height(22)))
                    {
                        AdjustPlayerFactionReputation(targetConnId, fac.id, fac.name, 1);
                    }
                    if (GUILayout.Button("+5", GUILayout.Width(30), GUILayout.Height(22)))
                    {
                        AdjustPlayerFactionReputation(targetConnId, fac.id, fac.name, 5);
                    }
                    if (GUILayout.Button("+10", GUILayout.Width(35), GUILayout.Height(22)))
                    {
                        AdjustPlayerFactionReputation(targetConnId, fac.id, fac.name, 10);
                    }
                }
                GUILayout.EndHorizontal();
            }
        }

        public MsgSpawnLoot CreateSpawnLootMessage(DaggerfallLoot loot)
        {
            string itemsJson = string.Empty;
            if (loot != null && loot.Items != null)
            {
                ItemData_v1[] itemArray = loot.Items.SerializeItems();
                itemsJson = SaveLoadManager.Serialize(typeof(ItemData_v1[]), itemArray, false);
            }

            bool isInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
            Vector3 worldPos = loot != null ? loot.transform.position : Vector3.zero;
            return new MsgSpawnLoot
            {
                loadID = loot != null ? loot.LoadID : 0,
                containerType = loot != null ? (int)loot.ContainerType : 0,
                containerImage = loot != null ? (int)loot.ContainerImage : 0,
                position = ToWirePosition(worldPos, isInside),
                isInside = isInside,
                textureArchive = loot != null ? loot.TextureArchive : 0,
                textureRecord = loot != null ? loot.TextureRecord : 0,
                entityName = loot != null && loot.entityName != null ? loot.entityName : string.Empty,
                isEnemyClass = loot != null && loot.isEnemyClass,
                itemsJson = itemsJson
            };
        }

        public void BroadcastLootSpawn(DaggerfallLoot loot)
        {
            if (loot == null)
                return;

            if (NetworkServer.active)
            {
                MsgSpawnLoot msg = CreateSpawnLootMessage(loot);
                NetworkServer.SendToAll(msg);
            }
        }

        public DaggerfallLoot SpawnCorpseInFrontOfPlayer(MobileTypes mobileType)
        {
            GameObject player = GameManager.Instance != null ? GameManager.Instance.PlayerObject : null;
            if (player == null)
            {
                LogLoot("[DM Tool] PlayerObject not found.");
                return null;
            }

            Transform playerTrans = player.transform;
            Vector3 spawnPos = playerTrans.position + (playerTrans.forward * 2.0f);
            return SpawnCorpseAtPosition(mobileType, spawnPos);
        }

        public DaggerfallLoot SpawnCorpseAtPosition(MobileTypes mobileType, Vector3 worldPos)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogLoot("[DM Tool] Only the Server / Host can spawn corpses.");
                return null;
            }

            Vector3 spawnPos = worldPos;
            RaycastHit hit;
            if (Physics.Raycast(spawnPos + Vector3.up * 1.5f, Vector3.down, out hit, 10f))
            {
                spawnPos = hit.point;
            }

            Transform parent = GameManager.Instance.IsPlayerInside ?
                (GameManager.Instance.IsPlayerInsideDungeon ? GameManager.Instance.PlayerEnterExit.Dungeon?.transform : GameManager.Instance.PlayerEnterExit.Interior?.transform) :
                GameManager.Instance.StreamingTarget?.transform;

            int archive = 401;
            int record = 1;
            string entityName = mobileType.ToString();
            bool isEnemyClass = (int)mobileType >= 128;

            if (GameObjectHelper.EnemyDict.TryGetValue((int)mobileType, out MobileEnemy mobileEnemy))
            {
                EnemyBasics.ReverseCorpseTexture(mobileEnemy.CorpseTexture, out archive, out record);
                try
                {
                    entityName = TextManager.Instance.GetLocalizedEnemyName(mobileEnemy.ID);
                }
                catch
                {
                    entityName = mobileType.ToString();
                }
            }

            ulong loadID = DaggerfallUnity.NextUID;
            DaggerfallLoot loot = GameObjectHelper.CreateLootContainer(
                LootContainerTypes.CorpseMarker,
                InventoryContainerImages.Corpse2,
                spawnPos,
                parent,
                archive,
                record,
                loadID);

            if (loot != null)
            {
                loot.LoadID = loadID;
                loot.entityName = entityName;
                loot.isEnemyClass = isEnemyClass;
                loot.customDrop = true;
                loot.playerOwned = false;
                loot.WorldContext = GameManager.Instance.PlayerEnterExit.WorldContext;

                if (!GameManager.Instance.IsPlayerInside && GameManager.Instance.StreamingWorld != null)
                {
                    GameManager.Instance.StreamingWorld.TrackLooseObject(loot.gameObject, true);
                }

                if (GameObjectHelper.EnemyDict.TryGetValue((int)mobileType, out MobileEnemy me) && !string.IsNullOrEmpty(me.LootTableKey))
                {
                    DaggerfallLoot.GenerateItems(me.LootTableKey, loot.Items);
                }

                if (loot.Items.Count == 0)
                {
                    loot.Items.AddItem(ItemBuilder.CreateGoldPieces(UnityEngine.Random.Range(5, 50)));
                }

                spawnedLootContainers.Add(loot);
                BroadcastLootSpawn(loot);
                LogLoot($"[DM Loot] Authoritatively spawned corpse for {entityName} at {spawnPos} (LoadID: {loadID}).");
            }

            return loot;
        }

        public DaggerfallLoot SpawnChestInFrontOfPlayer(string chestType)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogLoot("[DM Tool] Only the Server / Host can spawn loot containers.");
                return null;
            }

            GameObject player = GameManager.Instance.PlayerObject;
            if (player == null)
            {
                LogLoot("[DM Tool] PlayerObject not found.");
                return null;
            }

            Transform playerTrans = player.transform;
            Vector3 spawnPos = playerTrans.position + (playerTrans.forward * 2.0f);
            RaycastHit hit;
            if (Physics.Raycast(spawnPos + Vector3.up * 1.5f, Vector3.down, out hit, 10f))
            {
                spawnPos = hit.point;
            }

            Transform parent = GameManager.Instance.IsPlayerInside ?
                (GameManager.Instance.IsPlayerInsideDungeon ? GameManager.Instance.PlayerEnterExit.Dungeon?.transform : GameManager.Instance.PlayerEnterExit.Interior?.transform) :
                GameManager.Instance.StreamingTarget?.transform;

            int archive = DaggerfallLootDataTables.randomTreasureArchive;
            int record = 0;
            InventoryContainerImages containerImage = InventoryContainerImages.Chest;
            string entityName = chestType;

            switch (chestType)
            {
                case "Gold Pile":
                    record = 20;
                    containerImage = InventoryContainerImages.Ground;
                    break;
                case "Weapon Cache":
                    record = 28;
                    containerImage = InventoryContainerImages.Chest;
                    break;
                case "Magic & Potions":
                    record = 43;
                    containerImage = InventoryContainerImages.Magic;
                    break;
                case "Dungeon Chest":
                default:
                    record = 0;
                    containerImage = InventoryContainerImages.Chest;
                    break;
            }

            ulong loadID = DaggerfallUnity.NextUID;
            DaggerfallLoot loot = GameObjectHelper.CreateLootContainer(
                LootContainerTypes.DroppedLoot,
                containerImage,
                spawnPos,
                parent,
                archive,
                record,
                loadID);

            if (loot != null)
            {
                loot.LoadID = loadID;
                loot.entityName = entityName;
                loot.isEnemyClass = false;
                loot.customDrop = true;
                loot.playerOwned = false;
                loot.WorldContext = GameManager.Instance.PlayerEnterExit.WorldContext;

                if (!GameManager.Instance.IsPlayerInside && GameManager.Instance.StreamingWorld != null)
                {
                    GameManager.Instance.StreamingWorld.TrackLooseObject(loot.gameObject, true);
                }

                switch (chestType)
                {
                    case "Gold Pile":
                        loot.Items.AddItem(ItemBuilder.CreateGoldPieces(500));
                        break;
                    case "Weapon Cache":
                        loot.Items.AddItem(ItemBuilder.CreateWeapon(Weapons.Longsword, WeaponMaterialTypes.Steel));
                        loot.Items.AddItem(ItemBuilder.CreateWeapon(Weapons.Claymore, WeaponMaterialTypes.Silver));
                        loot.Items.AddItem(ItemBuilder.CreateWeapon(Weapons.Dagger, WeaponMaterialTypes.Elven));
                        loot.Items.AddItem(ItemBuilder.CreateWeapon(Weapons.Battle_Axe, WeaponMaterialTypes.Dwarven));
                        loot.Items.AddItem(ItemBuilder.CreateWeapon(Weapons.Short_Bow, WeaponMaterialTypes.Iron));
                        loot.Items.AddItem(ItemBuilder.CreateGoldPieces(50));
                        break;
                    case "Magic & Potions":
                        loot.Items.AddItem(ItemBuilder.CreateRandomPotion());
                        loot.Items.AddItem(ItemBuilder.CreateRandomPotion());
                        loot.Items.AddItem(ItemBuilder.CreateRandomPotion());
                        loot.Items.AddItem(ItemBuilder.CreateGoldPieces(250));
                        break;
                    case "Dungeon Chest":
                    default:
                        loot.Items.AddItem(ItemBuilder.CreateGoldPieces(UnityEngine.Random.Range(100, 300)));
                        loot.Items.AddItem(ItemBuilder.CreateArmor(Genders.Male, Races.Breton, Armor.Cuirass, ArmorMaterialTypes.Iron));
                        loot.Items.AddItem(ItemBuilder.CreateWeapon(Weapons.Longsword, WeaponMaterialTypes.Steel));
                        loot.Items.AddItem(ItemBuilder.CreateRandomPotion());
                        break;
                }

                spawnedLootContainers.Add(loot);
                BroadcastLootSpawn(loot);
                LogLoot($"[DM Loot] Authoritatively spawned {entityName} at {spawnPos} (LoadID: {loadID}).");
            }

            return loot;
        }

        public bool DespawnLastLoot()
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogLoot("[DM Tool] Only the Server / Host can despawn loot containers.");
                return false;
            }

            while (spawnedLootContainers.Count > 0)
            {
                int lastIdx = spawnedLootContainers.Count - 1;
                DaggerfallLoot loot = spawnedLootContainers[lastIdx];
                spawnedLootContainers.RemoveAt(lastIdx);

                if (loot != null && loot.gameObject != null)
                {
                    ulong loadID = loot.LoadID;
                    DFUNetworkLootRegistry.Unregister(loadID);

                    loot.suppressedNetworkDespawn = true;
                    if (NetworkServer.active)
                    {
                        bool isInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
                        NetworkServer.SendToAll(new MsgDespawnLoot
                        {
                            loadID = loadID,
                            position = ToWirePosition(loot.transform.position, isInside),
                            isInside = isInside,
                            isCorpse = loot.ContainerType == LootContainerTypes.CorpseMarker
                        });
                    }

                    Destroy(loot.gameObject);
                    LogLoot($"[DM Loot] Despawned loot container {loadID}.");
                    return true;
                }
            }

            return false;
        }

        public int DespawnAllLoot()
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                LogLoot("[DM Tool] Only the Server / Host can despawn loot containers.");
                return 0;
            }

            int count = 0;
            for (int i = spawnedLootContainers.Count - 1; i >= 0; i--)
            {
                DaggerfallLoot loot = spawnedLootContainers[i];
                if (loot != null && loot.gameObject != null)
                {
                    ulong loadID = loot.LoadID;
                    DFUNetworkLootRegistry.Unregister(loadID);

                    loot.suppressedNetworkDespawn = true;
                    if (NetworkServer.active)
                    {
                        bool isInside = GameManager.Instance != null && GameManager.Instance.IsPlayerInside;
                        NetworkServer.SendToAll(new MsgDespawnLoot
                        {
                            loadID = loadID,
                            position = ToWirePosition(loot.transform.position, isInside),
                            isInside = isInside,
                            isCorpse = loot.ContainerType == LootContainerTypes.CorpseMarker
                        });
                    }

                    Destroy(loot.gameObject);
                    count++;
                }
            }
            spawnedLootContainers.Clear();
            LogLoot($"[DM Loot] Despawned all ({count}) spawned loot containers.");
            return count;
        }

        #endregion

        #region World Time & Weather Synchronization

        public void BroadcastWorldTime(bool isImmediate = false)
        {
            if (!NetworkServer.active) return;
            if (DaggerfallUnity.Instance == null || DaggerfallUnity.Instance.WorldTime == null) return;

            ulong currentSeconds = DaggerfallUnity.Instance.WorldTime.Now.ToSeconds();
            float timeScale = DaggerfallUnity.Instance.WorldTime.TimeScale;

            MsgWorldTimeSync msg = new MsgWorldTimeSync
            {
                timeInSeconds = currentSeconds,
                timeScale = timeScale,
                isImmediate = isImmediate
            };

            NetworkServer.SendToAll(msg);
            lastBroadcastTimeInSeconds = currentSeconds;
            worldTimeSyncTimer = 0f;

            if (LogTimeEnabled)
            {
                try
                {
                    LogTime($"[DFU Time] Host broadcasting authoritative world time: {DaggerfallUnity.Instance.WorldTime.Now.ShortTimeString()} {DaggerfallUnity.Instance.WorldTime.Now.DateString()} (scale: {timeScale}x, immediate: {isImmediate})");
                }
                catch
                {
                    LogTime($"[DFU Time] Host broadcasting authoritative world time: {currentSeconds}s (scale: {timeScale}x, immediate: {isImmediate})");
                }
            }
        }

        public void BroadcastWeather(WeatherType weather, bool isImmediate = false)
        {
            if (!NetworkServer.active) return;

            MsgWeatherSync msg = new MsgWeatherSync
            {
                weatherType = (byte)weather,
                isImmediate = isImmediate
            };

            NetworkServer.SendToAll(msg);
        }

        private void OnServerWeatherChanged(WeatherType weather)
        {
            if (!NetworkServer.active) return;

            LogWeather($"[DFU Weather] Host changed weather to {weather}. Broadcasting to peers.");
            BroadcastWeather(weather, false);
        }

        private void OnClientReceiveWorldTimeSync(MsgWorldTimeSync msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (DaggerfallUnity.Instance == null || DaggerfallUnity.Instance.WorldTime == null)
                return;

            WorldTime worldTime = DaggerfallUnity.Instance.WorldTime;
            ulong clientSeconds = worldTime.Now.ToSeconds();
            worldTime.TimeScale = msg.timeScale;

            long diff = (long)msg.timeInSeconds - (long)clientSeconds;

            if (msg.isImmediate || Math.Abs(diff) > 2)
            {
                worldTime.Now.FromSeconds(msg.timeInSeconds);
                try
                {
                    LogTime($"[DFU Time] Client synced authoritative world time: {worldTime.Now.ShortTimeString()} {worldTime.Now.DateString()} (drift: {diff}s, immediate: {msg.isImmediate})");
                }
                catch
                {
                    LogTime($"[DFU Time] Client synced authoritative world time: {msg.timeInSeconds}s (drift: {diff}s, immediate: {msg.isImmediate})");
                }
            }
        }

        private bool IsWeathermancerModEnabled()
        {
            if (cachedWeathermancerEnabled.HasValue)
                return cachedWeathermancerEnabled.Value;
            if (DaggerfallWorkshop.Game.Utility.ModSupport.ModManager.Instance?.Mods == null)
                return false;
            foreach (var m in DaggerfallWorkshop.Game.Utility.ModSupport.ModManager.Instance.Mods)
            {
                if (m != null && m.Enabled && !string.IsNullOrEmpty(m.FileName) && m.FileName.ToLowerInvariant().Contains("weathermancer"))
                {
                    cachedWeathermancerEnabled = true;
                    return true;
                }
            }
            cachedWeathermancerEnabled = false;
            return false;
        }

        private void OnClientLocalWeatherChanged(WeatherType weather)
        {
            // When a pure Client casts a Weathermancer spell, request authoritative weather sync from the Host
            if (NetworkSession.IsHost || !NetworkClient.isConnected || suppressClientWeatherEcho)
                return;
            if (!IsInActive3DWorld() || !IsWeathermancerModEnabled())
                return;

            LogWeather($"[DFU Weather] Client Weathermancer changed weather to {weather}. Requesting server broadcast.");
            NetworkClient.Send(new MsgWeatherSync { weatherType = (byte)weather, isImmediate = false });
        }

        private void OnServerReceiveClientWeatherRequest(NetworkConnection conn, MsgWeatherSync msg)
        {
            if (!NetworkServer.active || !IsWeathermancerModEnabled())
                return;

            WeatherType requested = (WeatherType)msg.weatherType;
            LogWeather($"[DFU Weather] Server applying Weathermancer spell from conn {conn?.connectionId}: {requested}");
            WeatherManager wm = GameManager.Instance != null ? GameManager.Instance.WeatherManager : null;
            if (wm != null)
                wm.SetWeather(requested);
            BroadcastWeather(requested, false);
        }

        private void OnClientReceiveWeatherSync(MsgWeatherSync msg)
        {
            if (NetworkSession.IsHost)
                return;

            WeatherType targetWeather = (WeatherType)msg.weatherType;
            LogWeather($"[DFU Weather] Client received authoritative weather: {targetWeather} (immediate={msg.isImmediate})");

            WeatherManager wm = GameManager.Instance != null ? GameManager.Instance.WeatherManager : null;
            if (wm != null)
            {
                suppressClientWeatherEcho = true;
                try
                {
                    wm.SetWeather(targetWeather);
                }
                finally
                {
                    suppressClientWeatherEcho = false;
                }
            }
        }

        public void SetWorldTime(int hour, int minute = 0)
        {
            if (!NetworkSession.IsHost && NetworkSession.IsActive)
            {
                LogTime("[DFU Time] Only the host can set world time.");
                return;
            }

            if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
            {
                DaggerfallDateTime dt = DaggerfallUnity.Instance.WorldTime.Now;
                dt.Hour = Mathf.Clamp(hour, 0, 23);
                dt.Minute = Mathf.Clamp(minute, 0, 59);
                dt.Second = 0f;

                BroadcastWorldTime(true);
                try
                {
                    LogTime($"[DFU Time] World time set to {dt.ShortTimeString()} {dt.DateString()}.");
                }
                catch
                {
                    LogTime($"[DFU Time] World time set to {dt.Hour:D2}:{dt.Minute:D2}.");
                }
            }
        }

        public void SetWorldTimeScale(float scale)
        {
            if (!NetworkSession.IsHost && NetworkSession.IsActive)
            {
                LogTime("[DFU Time] Only the host can set time scale.");
                return;
            }

            if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
            {
                DaggerfallUnity.Instance.WorldTime.TimeScale = Mathf.Max(0f, scale);
                BroadcastWorldTime(true);
                LogTime($"[DFU Time] World time scale set to {DaggerfallUnity.Instance.WorldTime.TimeScale}.");
            }
        }

        public void SetWorldWeather(WeatherType weather)
        {
            if (!NetworkSession.IsHost && NetworkSession.IsActive)
            {
                LogWeather("[DFU Weather] Only the host can set weather.");
                return;
            }

            WeatherManager wm = GameManager.Instance != null ? GameManager.Instance.WeatherManager : null;
            if (wm != null)
            {
                wm.SetWeather(weather);
            }
        }

        #endregion

        #region Party Decision & Voting System

        /// <summary>
        /// Initiates a party-wide vote (Rest, Loiter, Fast Travel, Quest, etc.).
        /// Works symmetrically for both Host and pure Clients.
        /// </summary>
        public bool InitiatePartyVote(PartyVoteType voteType, VoteConsensusPolicy policy, string title, string details, int intParam1, int intParam2, bool boolParam1, bool boolParam2, string stringParam)
        {
            if (!HasMultiplePlayers)
                return false;

            if (NetworkServer.active)
            {
                if (isVoteActive)
                {
                    DaggerfallUI.AddHUDText("[Party] Another vote is already active.");
                    return true;
                }

                isVoteActive = true;
                currentVoteType = voteType;
                currentVotePolicy = policy;
                currentVoteTitle = title;
                currentVoteDetails = details;
                currentVoteInitiator = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Host";
                currentVoteInitiatorConnId = 0;
                currentVoteApprovedClients.Clear();
                currentVoteApprovedClients.Add(0);
                currentVoteTimer = DefaultVoteTimeout;
                currentVoteBroadcastTimer = VoteBroadcastInterval;
                localClientHasVoted = true;

                voteIntParam1 = intParam1;
                voteIntParam2 = intParam2;
                voteBoolParam1 = boolParam1;
                voteBoolParam2 = boolParam2;
                voteStringParam = stringParam;
                currentVoteRequiredGold = 0;
                if (voteType == PartyVoteType.FastTravel && !string.IsNullOrEmpty(stringParam))
                {
                    string[] parts = stringParam.Split('|');
                    if (parts.Length > 3 && int.TryParse(parts[3], out int cost))
                        currentVoteRequiredGold = cost;
                }

                // Initialize party members: Host is already "Yes", other members are "Pending"
                currentVoteMemberStatuses.Clear();
                currentVoteMemberStatuses[0] = "Yes";
                foreach (var c in connectedClients)
                {
                    if (c != null && c.connectionId != 0)
                        currentVoteMemberStatuses[c.connectionId] = "Pending";
                }
                foreach (var kvp in connectedPlayerProfiles)
                {
                    if (kvp.Key != 0 && !currentVoteMemberStatuses.ContainsKey(kvp.Key))
                        currentVoteMemberStatuses[kvp.Key] = "Pending";
                }

                BroadcastVoteUpdate();
                DaggerfallUI.AddHUDText($"[Party] Waiting for party consensus on {title}...");
                return true;
            }

            if (NetworkClient.active && !NetworkServer.active)
            {
                localClientHasVoted = false;
                NetworkClient.Send(new MsgPartyVoteRequest
                {
                    voteType = (byte)voteType,
                    policy = (byte)policy,
                    initiatorName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player",
                    title = title,
                    details = details,
                    intParam1 = intParam1,
                    intParam2 = intParam2,
                    boolParam1 = boolParam1,
                    boolParam2 = boolParam2,
                    stringParam = stringParam
                });
                DaggerfallUI.AddHUDText($"[Party] Requested party consensus on {title}...");
                return true;
            }

            return false;
        }

        public bool InitiatePartyRestVote(int hours, bool isLoiter)
        {
            PartyVoteType type = isLoiter ? PartyVoteType.Loiter : PartyVoteType.Rest;
            string title = isLoiter ? "[ Party Loiter ]" : "[ Party Rest ]";
            string details = isLoiter ? $"Loiter {hours}h" : $"Rest {hours}h";
            return InitiatePartyVote(type, VoteConsensusPolicy.Unanimous, title, details, hours, 0, isLoiter, false, "");
        }

        public bool InitiatePartyTravelVote(string destinationName, string regionName, int mapPixelX, int mapPixelY, int travelDays, int travelMins, int totalCost, bool speedCautious, bool sleepModeInn, bool travelShip)
        {
            string title = "[ Fast Travel ]";
            string details = $"{destinationName} ({travelDays}d, {totalCost}g)";
            string packed = $"{destinationName}|{regionName}|{travelMins}|{totalCost}";
            return InitiatePartyVote(PartyVoteType.FastTravel, VoteConsensusPolicy.Unanimous, title, details, mapPixelX, mapPixelY, speedCautious, sleepModeInn, packed);
        }

        public bool InitiatePartyQuestOffer(string questName, int factionId = 0, int customSeed = 0)
        {
            if (string.IsNullOrEmpty(questName))
            {
                DaggerfallUI.AddHUDText("[Quest] No quest name specified.");
                return false;
            }

            int seed = customSeed != 0 ? customSeed : UnityEngine.Random.Range(1, int.MaxValue);

            if (!NetworkSession.IsActive || !HasMultiplePlayers)
            {
                try
                {
                    QuestMachine.Instance.CustomQuestSeed = seed;
                    QuestMachine.Instance.StartQuest(questName, factionId);
                    DaggerfallUI.AddHUDText($"[Quest] Started quest '{questName}' locally (Seed: {seed}).");
                    return true;
                }
                catch (Exception ex)
                {
                    DaggerfallUI.AddHUDText($"[Quest] Error starting quest: {ex.Message}");
                    return false;
                }
            }

            string initiator = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player";
            string title = "[ Quest Offer ]";
            string details = $"Join quest '{questName}'?";
            string packedQuest = $"{questName}|{seed}";

            int questorNameSeed = QuestMachine.Instance != null && QuestMachine.Instance.LastNPCClicked != null ? QuestMachine.Instance.LastNPCClicked.Data.nameSeed : 0;
            int questorFactionId = QuestMachine.Instance != null && QuestMachine.Instance.LastNPCClicked != null ? QuestMachine.Instance.LastNPCClicked.Data.factionID : factionId;

            if (NetworkSession.IsHost)
            {
                if (isVoteActive)
                {
                    DaggerfallUI.AddHUDText("[Party] Another vote is already active.");
                    return false;
                }

                return InitiatePartyVote(PartyVoteType.QuestOffer, VoteConsensusPolicy.OptIn, title, details, questorFactionId, questorNameSeed, false, false, packedQuest);
            }
            else
            {
                NetworkClient.Send(new MsgPartyVoteRequest
                {
                    voteType = (byte)PartyVoteType.QuestOffer,
                    policy = (byte)VoteConsensusPolicy.OptIn,
                    initiatorName = initiator,
                    title = title,
                    details = details,
                    intParam1 = questorFactionId,
                    intParam2 = questorNameSeed,
                    boolParam1 = false,
                    boolParam2 = false,
                    stringParam = packedQuest
                });
                DaggerfallUI.AddHUDText($"[Party] Proposed quest '{questName}' to party...");
                return true;
            }
        }

        private void OnServerReceivePartyVoteRequest(NetworkConnection conn, MsgPartyVoteRequest msg)
        {
            if (isVoteActive)
            {
                conn.Send(new MsgPartyVoteResult { voteType = msg.voteType, approved = false, message = "Another vote is already active." });
                return;
            }

            isVoteActive = true;
            currentVoteType = (PartyVoteType)msg.voteType;
            currentVotePolicy = (VoteConsensusPolicy)msg.policy;
            currentVoteTitle = msg.title;
            currentVoteDetails = msg.details;
            currentVoteInitiator = msg.initiatorName;
            currentVoteInitiatorConnId = conn.connectionId;
            currentVoteApprovedClients.Clear();
            currentVoteTimer = DefaultVoteTimeout;
            currentVoteBroadcastTimer = VoteBroadcastInterval;
            localClientHasVoted = false; // Host needs to vote

            voteIntParam1 = msg.intParam1;
            voteIntParam2 = msg.intParam2;
            voteBoolParam1 = msg.boolParam1;
            voteBoolParam2 = msg.boolParam2;
            voteStringParam = msg.stringParam;
            currentVoteRequiredGold = 0;
            if (currentVoteType == PartyVoteType.FastTravel && !string.IsNullOrEmpty(msg.stringParam))
            {
                string[] parts = msg.stringParam.Split('|');
                if (parts.Length > 3 && int.TryParse(parts[3], out int cost))
                    currentVoteRequiredGold = cost;
            }

            // Initialize all party members as "Pending", but initiating client is "Yes"
            currentVoteMemberStatuses.Clear();
            currentVoteMemberStatuses[conn.connectionId] = "Yes";
            currentVoteApprovedClients.Add(conn.connectionId);
            currentVoteMemberStatuses[0] = "Pending";
            foreach (var c in connectedClients)
            {
                if (c != null && c.connectionId != 0 && c.connectionId != conn.connectionId)
                    currentVoteMemberStatuses[c.connectionId] = "Pending";
            }
            foreach (var kvp in connectedPlayerProfiles)
            {
                if (!currentVoteMemberStatuses.ContainsKey(kvp.Key))
                    currentVoteMemberStatuses[kvp.Key] = "Pending";
            }

            BroadcastVoteUpdate();
        }

        private void OnServerReceivePartyVoteResponse(NetworkConnection conn, MsgPartyVoteResponse msg)
        {
            if (!isVoteActive)
                return;

            string playerName = GetPlayerNameForConnection(conn.connectionId);

            if (!msg.approved)
            {
                currentVoteMemberStatuses[conn.connectionId] = "No";
                BroadcastVoteUpdate();

                if (currentVotePolicy == VoteConsensusPolicy.Unanimous)
                {
                    isVoteActive = false;
                    ClosePartyVoteWindow();
                    NetworkServer.SendToAll(new MsgPartyVoteResult
                    {
                        voteType = (byte)currentVoteType,
                        approved = false,
                        message = $"{playerName} declined the {currentVoteTitle} proposal."
                    });
                    DaggerfallUI.AddHUDText($"[Party] {playerName} declined the proposal.");
                    return;
                }
                else
                {
                    CheckVoteConsensus();
                    return;
                }
            }

            currentVoteApprovedClients.Add(conn.connectionId);
            currentVoteMemberStatuses[conn.connectionId] = "Yes";
            BroadcastVoteUpdate();
            CheckVoteConsensus();
        }

        // Legacy handlers forwarding to generic implementation
        private void OnServerReceivePartyRestVoteRequest(NetworkConnection conn, MsgPartyRestVoteRequest msg)
        {
            InitiatePartyRestVote(msg.hours, msg.isLoiter);
        }

        private void OnServerReceivePartyRestVoteResponse(NetworkConnection conn, MsgPartyRestVoteResponse msg)
        {
            OnServerReceivePartyVoteResponse(conn, new MsgPartyVoteResponse { approved = msg.approved });
        }

        private int GetApprovedVoteCount()
        {
            int count = 0;
            foreach (var status in currentVoteMemberStatuses.Values)
            {
                if (status == "Yes")
                    count++;
            }
            return count;
        }

        private void CheckVoteConsensus()
        {
            int totalMembers = currentVoteMemberStatuses.Count > 0 ? currentVoteMemberStatuses.Count : GetTotalPartyMembers();
            if (totalMembers <= 1)
                totalMembers = 2;

            LogNetwork($"[DFU Vote] Consensus check ({currentVoteType}, {currentVotePolicy}): approved={currentVoteApprovedClients.Count}/{totalMembers}");

            if (currentVotePolicy == VoteConsensusPolicy.Unanimous)
            {
                if (currentVoteApprovedClients.Count >= totalMembers)
                {
                    isVoteActive = false;
                    ClosePartyVoteWindow();
                    LogNetwork($"[DFU Vote] Unanimous consensus achieved for {currentVoteTitle}.");

                    NetworkServer.SendToAll(new MsgPartyVoteResult
                    {
                        voteType = (byte)currentVoteType,
                        approved = true,
                        message = $"{currentVoteTitle} approved by all members!",
                        intParam1 = voteIntParam1,
                        intParam2 = voteIntParam2,
                        boolParam1 = voteBoolParam1,
                        stringParam = voteStringParam
                    });

                    ExecuteApprovedVoteAction();
                }
            }
            else if (currentVotePolicy == VoteConsensusPolicy.OptIn)
            {
                bool allResponded = true;
                foreach (var status in currentVoteMemberStatuses.Values)
                {
                    if (status == "Pending")
                    {
                        allResponded = false;
                        break;
                    }
                }

                if (allResponded)
                {
                    isVoteActive = false;
                    ClosePartyVoteWindow();
                    ExecuteOptInResolution();
                }
            }
        }

        private void HandleVoteTimeout()
        {
            isVoteActive = false;
            ClosePartyVoteWindow();

            if (currentVotePolicy == VoteConsensusPolicy.Unanimous)
            {
                NetworkServer.SendToAll(new MsgPartyVoteResult
                {
                    voteType = (byte)currentVoteType,
                    approved = false,
                    message = $"{currentVoteTitle} timed out."
                });
                DaggerfallUI.AddHUDText($"[Party] {currentVoteTitle} timed out.");
            }
            else if (currentVotePolicy == VoteConsensusPolicy.OptIn)
            {
                ExecuteOptInResolution();
            }
        }

        private void ExecuteApprovedVoteAction()
        {
            switch (currentVoteType)
            {
                case PartyVoteType.Rest:
                case PartyVoteType.RestUntilHealed:
                    StartHostAuthoritativeRest(voteIntParam1, isLoiter: false);
                    break;

                case PartyVoteType.Loiter:
                    StartHostAuthoritativeRest(voteIntParam1, isLoiter: true);
                    break;

                case PartyVoteType.FastTravel:
                    ExecuteHostAuthoritativeTravel(voteIntParam1, voteIntParam2, voteBoolParam1, voteStringParam);
                    break;

                default:
                    LogNetwork($"[DFU Vote] Unhandled approved vote action: {currentVoteType}");
                    break;
            }
        }

        private void ExecuteOptInResolution()
        {
            List<int> approvedMembers = new List<int>(currentVoteApprovedClients);
            LogNetwork($"[DFU Vote] OptIn vote finished: {approvedMembers.Count} members accepted {currentVoteTitle}.");

            NetworkServer.SendToAll(new MsgPartyVoteResult
            {
                voteType = (byte)currentVoteType,
                approved = approvedMembers.Count > 0,
                message = $"{currentVoteTitle} accepted by {approvedMembers.Count} member(s).",
                intParam1 = voteIntParam1,
                intParam2 = voteIntParam2,
                boolParam1 = voteBoolParam1,
                stringParam = voteStringParam
            });

            if (currentVoteType == PartyVoteType.QuestOffer)
            {
                string rawQuestName = voteStringParam;
                string questName = rawQuestName;
                int questSeed = 0;
                if (!string.IsNullOrEmpty(rawQuestName) && rawQuestName.Contains("|"))
                {
                    string[] parts = rawQuestName.Split('|');
                    questName = parts[0];
                    int.TryParse(parts[1], out questSeed);
                }
                if (questSeed == 0)
                    questSeed = UnityEngine.Random.Range(1, int.MaxValue);

                int factionId = voteIntParam1;
                int questorNameSeed = voteIntParam2;

                if (approvedMembers.Count == 0)
                {
                    DaggerfallUI.AddHUDText($"[Party] Quest '{questName}' was not accepted by any members.");
                }
                else
                {
                    // Start on Host if Host approved (connId 0)
                    if (approvedMembers.Contains(0))
                    {
                        try
                        {
                            if (QuestMachine.Instance.LastNPCClicked == null && (questorNameSeed != 0 || factionId != 0))
                            {
                                StaticNPC[] npcs = UnityEngine.Object.FindObjectsOfType<StaticNPC>();
                                if (npcs != null)
                                {
                                    foreach (var npc in npcs)
                                    {
                                        if (questorNameSeed != 0 && npc.Data.nameSeed == questorNameSeed)
                                        {
                                            QuestMachine.Instance.SetLastNPCClicked(npc);
                                            break;
                                        }
                                        else if (factionId != 0 && npc.Data.factionID == factionId)
                                        {
                                            QuestMachine.Instance.SetLastNPCClicked(npc);
                                            break;
                                        }
                                    }
                                }
                            }

                            QuestMachine.Instance.CustomQuestSeed = questSeed;
                            QuestMachine.Instance.StartQuest(questName, factionId);
                            DaggerfallUI.AddHUDText($"[Party Quest] Accepted quest '{questName}'!");
                            LogNetwork($"[DFU Quest] Host started party quest: {questName} (Seed: {questSeed})");
                        }
                        catch (Exception ex)
                        {
                            LogNetwork($"[DFU Quest] Host failed to start quest '{questName}': {ex.Message}");
                        }
                    }

                    // Dispatch MsgPartyQuestStart to each approved client
                    foreach (NetworkConnectionToClient conn in connectedClients)
                    {
                        if (conn != null && approvedMembers.Contains(conn.connectionId))
                        {
                            conn.Send(new MsgPartyQuestStart
                            {
                                questName = questName,
                                factionId = factionId,
                                questorNameSeed = questorNameSeed,
                                questorFactionId = factionId,
                                questSeed = questSeed
                            });
                            LogNetwork($"[DFU Quest] Dispatched MsgPartyQuestStart for '{questName}' (Seed: {questSeed}) to conn {conn.connectionId}");
                        }
                    }
                }
            }
        }

        private void ExecuteHostAuthoritativeTravel(int mapPixelX, int mapPixelY, bool speedCautious, string packedInfo)
        {
            string[] parts = packedInfo.Split('|');
            string destName = parts.Length > 0 ? parts[0] : "Destination";
            int travelTimeMins = parts.Length > 2 ? int.Parse(parts[2]) : 0;
            int totalCost = parts.Length > 3 ? int.Parse(parts[3]) : 0;

            // Deduct individual travel cost from Host
            if (totalCost > 0 && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.DeductGoldAmount(totalCost);
                DaggerfallUI.AddHUDText($"[Party] Paid {totalCost} gold for fast travel.");
            }

            NetworkServer.SendToAll(new MsgPartyTravelExecute
            {
                mapPixelX = mapPixelX,
                mapPixelY = mapPixelY,
                travelTimeMins = travelTimeMins,
                speedCautious = speedCautious,
                destinationName = destName,
                totalCost = totalCost,
                initiatorConnId = currentVoteInitiatorConnId
            });

            PerformPartyWarp(mapPixelX, mapPixelY, travelTimeMins, speedCautious, destName);
        }

        public void PerformPartyWarp(int mapPixelX, int mapPixelY, int travelTimeMins, bool speedCautious, string destinationName)
        {
            LogNetwork($"[DFU Travel] Performing party warp to '{destinationName}' ({mapPixelX}, {mapPixelY}) - {travelTimeMins} mins, cautious: {speedCautious}");
            DaggerfallUI.AddHUDText($"[Party] Traveling to {destinationName}...");

            // Smash HUD to black for transition feel
            if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.FadeBehaviour != null)
                DaggerfallUI.Instance.FadeBehaviour.SmashHUDToBlack();

            // Cache scene first if on ship
            if (GameManager.Instance.TransportManager.IsOnShip())
                SaveLoadManager.CacheScene(GameManager.Instance.StreamingWorld.SceneName);

            // Pre-warp: safely reparent all active puppets to persistent StreamingTarget so they aren't destroyed with old terrain
            Transform persistentParent = GameManager.Instance.StreamingWorld?.StreamingTarget;
            if (persistentParent != null)
            {
                foreach (var kvp in remotePlayerPuppets)
                {
                    if (kvp.Value != null && kvp.Value.gameObject != null)
                    {
                        kvp.Value.transform.SetParent(persistentParent, true);
                    }
                }
            }

            // Caso 12 fix: Transition out of interior or dungeon to prevent black void bug
            bool wasInDungeon = GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInsideDungeon;
            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                if (wasInDungeon)
                {
                    GameManager.Instance.PlayerEnterExit.TransitionDungeonExteriorImmediate();
                    GameManager.Instance.PlayerEnterExit.EnableExteriorParent();
                }
                else if (GameManager.Instance.PlayerEnterExit.IsPlayerInsideBuilding)
                {
                    GameManager.Instance.PlayerEnterExit.TransitionExterior(false);
                }
                else
                {
                    GameManager.Instance.PlayerEnterExit.EnableExteriorParent();
                }
            }

            // Freeze motor and temporarily disable CharacterController so gravity does not pull player through ungenerated terrain
            if (GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.FreezeMotor = 1.5f;
                GameManager.Instance.PlayerMotor.CancelMovement = true;
            }
            if (GameManager.Instance.PlayerController != null)
            {
                GameManager.Instance.PlayerController.enabled = false;
            }

            GameManager.Instance.StreamingWorld.RestoreWorldCompensationHeight(0);
            GameManager.Instance.StreamingWorld.TeleportToCoordinates(mapPixelX, mapPixelY, StreamingWorld.RepositionMethods.DirectionFromStartMarker);

            // Ensure exterior parent is active, exterior transition listeners are notified when leaving a dungeon, and player cleared of falling damage
            if (GameManager.Instance.PlayerEnterExit != null)
            {
                GameManager.Instance.PlayerEnterExit.EnableExteriorParent();
                if (wasInDungeon)
                {
                    GameManager.Instance.PlayerEnterExit.NotifyNetworkExteriorTransition(true);
                }
            }

            if (GameManager.Instance.AcrobatMotor != null)
            {
                GameManager.Instance.AcrobatMotor.ClearFallingDamage();
            }

            // Post-warp: ensure all party member puppets are alive, active, and parented correctly at destination
            RefreshAllRemotePlayerPuppets();
            lastLocalPlayerPos = Vector3.zero;

            StartCoroutine(EnsurePlayerGroundedCoroutine());

            // If cautious, restore vitals
            if (speedCautious && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.CurrentHealth = GameManager.Instance.PlayerEntity.MaxHealth;
                GameManager.Instance.PlayerEntity.CurrentFatigue = GameManager.Instance.PlayerEntity.MaxFatigue;
                if (!GameManager.Instance.PlayerEntity.Career.NoRegenSpellPoints)
                    GameManager.Instance.PlayerEntity.CurrentMagicka = GameManager.Instance.PlayerEntity.MaxMagicka;
            }

            // Prevent enemy spawns on arrival so party isn't overwhelmed
            if (GameManager.Instance.PlayerEntity != null)
                GameManager.Instance.PlayerEntity.PreventEnemySpawns = true;

            // On Host: advance authoritative world time and broadcast
            if (NetworkSession.IsHost && DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
            {
                DaggerfallDateTime dfDateTime = DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime;
                dfDateTime.RaiseTime(travelTimeMins * 60);

                // Sunlight / vampire adjustment
                if (GameManager.Instance.PlayerEffectManager.HasVampirism() || GameManager.Instance.PlayerEntity.Career.DamageFromSunlight)
                {
                    if (dfDateTime.IsDay)
                    {
                        dfDateTime.RaiseTime((DaggerfallDateTime.DuskHour - dfDateTime.Hour) * 3600);
                    }
                }
                else if (speedCautious)
                {
                    if ((dfDateTime.Hour < 7) || ((dfDateTime.Hour == 7) && (dfDateTime.Minute < 10)))
                    {
                        float raiseTime = (((7 - dfDateTime.Hour) * 3600)
                                            + ((10 - dfDateTime.Minute) * 60)
                                            - dfDateTime.Second);
                        dfDateTime.RaiseTime(raiseTime);
                    }
                    else if (dfDateTime.Hour > 17)
                    {
                        float raiseTime = (((31 - dfDateTime.Hour) * 3600)
                                            + ((10 - dfDateTime.Minute) * 60)
                                            - dfDateTime.Second);
                        dfDateTime.RaiseTime(raiseTime);
                    }
                }

                BroadcastWorldTime(true);
            }

            // Raise skills after travel
            if (GameManager.Instance.PlayerEntity != null)
                GameManager.Instance.PlayerEntity.RaiseSkills();

            // Fade in from black
            if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.FadeBehaviour != null)
                DaggerfallUI.Instance.FadeBehaviour.FadeHUDFromBlack();
        }

        private int GetTotalPartyMembers()
        {
            if (connectedPlayerProfiles.Count > 0)
                return connectedPlayerProfiles.Count;

            int count = 0;
            bool hasHost = false;
            foreach (var conn in connectedClients)
            {
                if (conn == null) continue;
                count++;
                if (conn.connectionId == 0)
                    hasHost = true;
            }

            if (NetworkSession.IsHost && !hasHost)
                count++;

            return Mathf.Max(count, 1);
        }

        private string GetPlayerNameForConnection(int connId)
        {
            if (connId == 0)
            {
                return (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null && !string.IsNullOrEmpty(GameManager.Instance.PlayerEntity.Name))
                    ? GameManager.Instance.PlayerEntity.Name
                    : "Host";
            }

            if (connectedPlayerProfiles.TryGetValue(connId, out var profile) && !string.IsNullOrEmpty(profile.playerName))
            {
                return profile.playerName;
            }

            return $"Player {connId}";
        }

        private string BuildVoterStatusesString()
        {
            List<string> list = new List<string>();
            foreach (var kvp in currentVoteMemberStatuses)
            {
                string name = GetPlayerNameForConnection(kvp.Key);
                list.Add($"{name}:{kvp.Value}");
            }
            return string.Join(",", list.ToArray());
        }

        private MsgPartyRestVoteUpdate BuildCurrentVoteUpdateMsg()
        {
            int total = currentVoteMemberStatuses.Count > 0 ? currentVoteMemberStatuses.Count : GetTotalPartyMembers();
            int approved = GetApprovedVoteCount();

            return new MsgPartyRestVoteUpdate
            {
                initiatorName = currentVoteInitiator,
                initiatorConnId = currentVoteInitiatorConnId,
                hours = voteIntParam1,
                isLoiter = voteBoolParam1,
                approvedCount = approved,
                totalMembers = total,
                remainingSeconds = Mathf.Max(0f, currentVoteTimer),
                voterStatuses = BuildVoterStatusesString()
            };
        }

        private void OnServerReceivePlayerCrime(NetworkConnection conn, MsgPlayerCrime msg)
        {
            Vector3 localCrimePos = FromWirePosition(msg.playerPosition, msg.isInside || msg.isInsideDungeon);
            LogNetwork($"[DFU Crime] Received crime event from client {conn.connectionId}: type={msg.crimeType} at {localCrimePos}");
            LastCrimeConnId = conn.connectionId;
            RegisterCrimeConnection(conn.connectionId);
            DeactivateAuthoritativeCivilian(msg.civilianPoolIndex, msg.mapID, localCrimePos);
            if (GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.SpawnCityGuardsAtPosition(localCrimePos, true, msg.isInside, msg.isInsideDungeon, msg.buildingKey);
            }
        }

        public void SendGuardArrestPrompt(int connId)
        {
            if (connId == 0)
                return;

            if (!NetworkServer.active)
                return;

            if (pendingArrestPrompts.Contains(connId))
                return;

            pendingArrestPrompts.Add(connId);

            MsgGuardArrestPrompt msg = new MsgGuardArrestPrompt();
            foreach (var client in connectedClients)
            {
                if (client.connectionId == connId)
                {
                    client.Send(msg);
                    LogNetwork($"[DFU Guards] Sent guard arrest prompt to client {connId}");
                    break;
                }
            }
        }

        private void OnClientReceiveGuardArrestPrompt(MsgGuardArrestPrompt msg)
        {
            LogNetwork("[DFU Guards] Received guard arrest prompt from server.");
            const int doYouSurrenderToGuardsTextID = 15;
            DaggerfallMessageBox messageBox = new DaggerfallMessageBox(DaggerfallUI.UIManager);
            messageBox.SetTextTokens(DaggerfallUnity.Instance.TextProvider.GetRSCTokens(doYouSurrenderToGuardsTextID));
            messageBox.ParentPanel.BackgroundColor = Color.clear;
            messageBox.AddButton(DaggerfallMessageBox.MessageBoxButtons.Yes);
            messageBox.AddButton(DaggerfallMessageBox.MessageBoxButtons.No);
            messageBox.OnButtonClick += (sender, button) =>
            {
                sender.CloseWindow();
                bool surrendered = (button == DaggerfallMessageBox.MessageBoxButtons.Yes);
                if (surrendered)
                {
                    if (GameManager.Instance.PlayerEntity != null)
                        GameManager.Instance.PlayerEntity.SurrenderToCityGuards(true);
                }
                if (NetworkClient.active)
                {
                    NetworkClient.Send(new MsgPlayerSurrender { surrendered = surrendered });
                }
            };
            messageBox.Show();
        }

        private void OnServerReceivePlayerSurrender(NetworkConnection conn, MsgPlayerSurrender msg)
        {
            LogNetwork($"[DFU Guards] Client {conn.connectionId} surrender response: {msg.surrendered}");
            if (msg.surrendered)
            {
                pendingArrestPrompts.Remove(conn.connectionId);
                ClearCrimeConnection(conn.connectionId);
                if (remotePlayerPuppets.TryGetValue(conn.connectionId, out NativePlayerPuppet puppet) && puppet != null)
                {
                    ClearGuardHostilityTowards(puppet.transform);
                }
            }
        }

        public void ClearGuardHostilityTowards(Transform targetTransform)
        {
            if (targetTransform == null)
                return;

            DaggerfallEntityBehaviour targetBehaviour = targetTransform.GetComponent<DaggerfallEntityBehaviour>();
            EnemySenses[] sensesList = FindObjectsOfType<EnemySenses>();
            for (int i = 0; i < sensesList.Length; i++)
            {
                EnemySenses senses = sensesList[i];
                if (senses != null)
                {
                    DaggerfallEntityBehaviour behaviour = senses.GetComponent<DaggerfallEntityBehaviour>();
                    if (behaviour != null && behaviour.Entity is EnemyEntity enemyEntity && enemyEntity.MobileEnemy.ID == (int)MobileTypes.Knight_CityWatch)
                    {
                        if (senses.Target == targetBehaviour || Vector3.Distance(senses.transform.position, targetTransform.position) < 80f)
                        {
                            Destroy(senses.gameObject);
                        }
                    }
                }
            }
        }

        private void BroadcastVoteUpdate()
        {
            if (!isVoteActive || !NetworkServer.active)
                return;

            int approved = GetApprovedVoteCount();
            int total = currentVoteMemberStatuses.Count > 0 ? currentVoteMemberStatuses.Count : GetTotalPartyMembers();
            float remaining = Mathf.Max(0f, currentVoteTimer);
            string statuses = BuildVoterStatusesString();

            MsgPartyVoteUpdate msg = new MsgPartyVoteUpdate
            {
                voteType = (byte)currentVoteType,
                policy = (byte)currentVotePolicy,
                initiatorName = currentVoteInitiator,
                initiatorConnId = currentVoteInitiatorConnId,
                title = currentVoteTitle,
                details = currentVoteDetails,
                approvedCount = approved,
                totalMembers = total,
                remainingSeconds = remaining,
                voterStatuses = statuses,
                requiredGold = currentVoteRequiredGold
            };

            NetworkServer.SendToAll(msg);

            // Also send legacy MsgPartyRestVoteUpdate for backwards compatibility
            NetworkServer.SendToAll(new MsgPartyRestVoteUpdate
            {
                initiatorName = currentVoteInitiator,
                initiatorConnId = currentVoteInitiatorConnId,
                hours = voteIntParam1,
                isLoiter = voteBoolParam1,
                approvedCount = approved,
                totalMembers = total,
                remainingSeconds = remaining,
                voterStatuses = statuses
            });

            if (NetworkSession.IsHost)
            {
                // Only show/open vote popup on Host if Host needs to vote (i.e. Client initiated vote)
                if (currentVoteInitiatorConnId != 0 || !localClientHasVoted)
                {
                    OpenOrUpdatePartyVoteWindow(currentVoteTitle, currentVoteDetails, approved, total, remaining, statuses);
                }
            }
        }

        private void BroadcastRestVoteUpdate()
        {
            BroadcastVoteUpdate();
        }

        private void ClosePartyVoteWindow()
        {
            if (partyVoteWindow != null)
            {
                try
                {
                    partyVoteWindow.CloseWindow();
                }
                catch (Exception ex)
                {
                    LogNetwork($"[DFU Vote] Error closing party vote window: {ex.Message}");
                }
                partyVoteWindow = null;
            }
            localClientHasVoted = false;
        }

        private void OpenOrUpdatePartyVoteWindow(string title, string details, int approvedCount, int totalMembers, float remainingSeconds, string voterStatuses)
        {
            IUserInterfaceManager uiMgr = DaggerfallUI.Instance != null ? DaggerfallUI.Instance.UserInterfaceManager : null;
            if (uiMgr == null)
                return;

            if (partyVoteWindow == null)
            {
                localClientHasVoted = false;

                IUserInterfaceWindow prevWin = uiMgr.TopWindow ?? DaggerfallUI.Instance.DaggerfallHUD;
                partyVoteWindow = new DaggerfallPartyVoteWindow(uiMgr, prevWin);
                partyVoteWindow.OnVoteSubmitted += (approved) =>
                {
                    localClientHasVoted = true;

                    // Solvency check: if this vote requires gold, verify player can afford their share
                    if (approved && currentVoteRequiredGold > 0)
                    {
                        int currentGold = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.GetGoldAmount() : 0;
                        if (currentGold < currentVoteRequiredGold)
                        {
                            DaggerfallUI.AddHUDText($"[Party] Cannot travel: you need {currentVoteRequiredGold} gold to pay your share (you have {currentGold} gold).");
                            approved = false;
                        }
                    }

                    if (NetworkServer.active)
                    {
                        if (!approved)
                        {
                            if (currentVotePolicy == VoteConsensusPolicy.Unanimous)
                            {
                                isVoteActive = false;
                                currentVoteMemberStatuses[0] = "No";
                                BroadcastVoteUpdate();
                                ClosePartyVoteWindow();
                                string declineReason = (currentVoteRequiredGold > 0 && (GameManager.Instance.PlayerEntity?.GetGoldAmount() ?? 0) < currentVoteRequiredGold)
                                    ? $"{currentVoteTitle} declined: Host cannot afford the travel cost."
                                    : $"{currentVoteTitle} was declined.";
                                NetworkServer.SendToAll(new MsgPartyVoteResult { voteType = (byte)currentVoteType, approved = false, message = declineReason });
                                DaggerfallUI.AddHUDText($"[Party] {currentVoteTitle} declined.");
                            }
                            else
                            {
                                currentVoteMemberStatuses[0] = "No";
                                BroadcastVoteUpdate();
                                CheckVoteConsensus();
                            }
                        }
                        else
                        {
                            currentVoteApprovedClients.Add(0);
                            currentVoteMemberStatuses[0] = "Yes";
                            BroadcastVoteUpdate();
                            CheckVoteConsensus();
                        }
                    }
                    else
                    {
                        NetworkClient.Send(new MsgPartyVoteResponse { approved = approved });
                        if (!approved && currentVotePolicy == VoteConsensusPolicy.Unanimous)
                        {
                            DaggerfallUI.AddHUDText($"[Party] You declined the {currentVoteTitle} proposal.");
                            ClosePartyVoteWindow();
                        }
                    }
                };

                uiMgr.PushWindow(partyVoteWindow);
            }

            partyVoteWindow.UpdateVoteState(
                title,
                details,
                approvedCount,
                totalMembers,
                remainingSeconds,
                voterStatuses,
                localClientHasVoted
            );
        }

        private void OpenOrUpdatePartyVoteWindow(MsgPartyRestVoteUpdate msg)
        {
            string action = msg.isLoiter ? "Loiter" : "Rest";
            string title = msg.isLoiter ? "[ Party Loiter ]" : "[ Party Rest ]";
            string details = $"{action} {msg.hours}h ({msg.initiatorName})";
            OpenOrUpdatePartyVoteWindow(title, details, msg.approvedCount, msg.totalMembers, msg.remainingSeconds, msg.voterStatuses);
        }

        private void OnClientReceivePartyVoteUpdate(MsgPartyVoteUpdate msg)
        {
            if (NetworkSession.IsHost)
                return;

            currentVoteType = (PartyVoteType)msg.voteType;
            currentVotePolicy = (VoteConsensusPolicy)msg.policy;
            currentVoteTitle = msg.title;
            currentVoteRequiredGold = msg.requiredGold;
            if (msg.initiatorConnId == localConnectionId)
                localClientHasVoted = true;

            OpenOrUpdatePartyVoteWindow(msg.title, msg.details, msg.approvedCount, msg.totalMembers, msg.remainingSeconds, msg.voterStatuses);
        }

        private void OnClientReceivePartyVoteResult(MsgPartyVoteResult msg)
        {
            if (NetworkSession.IsHost)
                return;

            ClosePartyVoteWindow();
            DaggerfallUI.AddHUDText($"[Party] {msg.message}");
        }

        private void OnClientReceivePartyTravelExecute(MsgPartyTravelExecute msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (msg.totalCost > 0 && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.DeductGoldAmount(msg.totalCost);
                DaggerfallUI.AddHUDText($"[Party] Paid {msg.totalCost} gold for fast travel.");
            }
            PerformPartyWarp(msg.mapPixelX, msg.mapPixelY, msg.travelTimeMins, msg.speedCautious, msg.destinationName);
        }

        private void OnClientReceivePartyQuestStart(MsgPartyQuestStart msg)
        {
            if (NetworkSession.IsHost)
                return;

            try
            {
                if (QuestMachine.Instance.LastNPCClicked == null && (msg.questorNameSeed != 0 || msg.questorFactionId != 0))
                {
                    StaticNPC[] npcs = UnityEngine.Object.FindObjectsOfType<StaticNPC>();
                    if (npcs != null)
                    {
                        foreach (var npc in npcs)
                        {
                            if (msg.questorNameSeed != 0 && npc.Data.nameSeed == msg.questorNameSeed)
                            {
                                QuestMachine.Instance.SetLastNPCClicked(npc);
                                break;
                            }
                            else if (msg.questorFactionId != 0 && npc.Data.factionID == msg.questorFactionId)
                            {
                                QuestMachine.Instance.SetLastNPCClicked(npc);
                                break;
                            }
                        }
                    }
                }

                if (msg.questSeed != 0)
                    QuestMachine.Instance.CustomQuestSeed = msg.questSeed;

                QuestMachine.Instance.StartQuest(msg.questName, msg.factionId);
                DaggerfallUI.AddHUDText($"[Party Quest] Accepted quest '{msg.questName}'!");
                LogNetwork($"[DFU Quest] Client started party quest: {msg.questName} (Faction: {msg.factionId}, Seed: {msg.questSeed})");
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Quest] Failed to start quest '{msg.questName}': {ex.Message}");
            }
        }

        #region Party Quest Completion & Reputation Sync

        public void BroadcastPartyQuestComplete(string questName, int factionId, bool success)
        {
            if (!NetworkSession.IsHost || connectedClients == null)
                return;

            MsgPartyQuestComplete msg = new MsgPartyQuestComplete
            {
                questName = questName,
                factionId = factionId,
                success = success
            };

            foreach (NetworkConnectionToClient conn in connectedClients)
            {
                if (conn != null && conn.connectionId != localConnectionId)
                {
                    conn.Send(msg);
                    LogNetwork($"[DFU Quest] Broadcast MsgPartyQuestComplete for '{questName}' (success={success}) to conn {conn.connectionId}");
                }
            }
        }

        private void OnClientReceivePartyQuestComplete(MsgPartyQuestComplete msg)
        {
            if (NetworkSession.IsHost)
                return;

            try
            {
                bool questFound = false;
                ulong[] activeQuests = QuestMachine.Instance != null ? QuestMachine.Instance.GetAllActiveQuests() : null;
                if (activeQuests != null)
                {
                    foreach (ulong uid in activeQuests)
                    {
                        Quest q = QuestMachine.Instance.GetQuest(uid);
                        if (q != null && string.Equals(q.QuestName, msg.questName, StringComparison.OrdinalIgnoreCase))
                        {
                            questFound = true;
                            q.QuestSuccess = msg.success;
                            q.EndQuest();
                            if (QuestMachine.Instance != null)
                                QuestMachine.Instance.TombstoneQuest(q);

                            expandedQuestDetails.Remove(uid);
                            if (msg.success)
                            {
                                if (msg.factionId > 0 && q.FactionId == 0 && GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.FactionData != null)
                                {
                                    GameManager.Instance.PlayerEntity.FactionData.ChangeReputation(msg.factionId, 5, true);
                                }
                                DaggerfallUI.AddHUDText($"[Party Quest] '{msg.questName}' completada con éxito (+reputación gremial).");
                                LogNetwork($"[DFU Quest] Client successfully completed party quest '{msg.questName}'.");
                            }
                            else
                            {
                                DaggerfallUI.AddHUDText($"[Party Quest] Misión '{msg.questName}' cancelada.");
                                LogNetwork($"[DFU Quest] Client canceled party quest '{msg.questName}'.");
                            }
                        }
                    }
                }

                if (!questFound)
                {
                    LogNetwork($"[DFU Quest] Received MsgPartyQuestComplete for '{msg.questName}', but quest not found in active list.");
                }

                SendReputationReportToHost();
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Quest] Error processing MsgPartyQuestComplete: {ex.Message}");
            }
        }

        public void AdjustPlayerFactionReputation(int targetConnId, int factionId, string factionName, int delta)
        {
            if (!NetworkSession.IsHost)
                return;

            if (targetConnId == 0 || targetConnId == localConnectionId)
            {
                if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.FactionData != null)
                {
                    var fData = GameManager.Instance.PlayerEntity.FactionData;
                    int oldRep = fData.GetReputation(factionId);
                    fData.ChangeReputation(factionId, delta, true);
                    int newRep = fData.GetReputation(factionId);

                    DaggerfallUI.AddHUDText($"[Reputación Host] {factionName}: {oldRep} -> {newRep} ({(delta >= 0 ? "+" : "")}{delta})");
                    LogNetwork($"[DFU Rep] Host adjusted local reputation for {factionName} (ID {factionId}): {oldRep} -> {newRep}");
                }
            }
            else
            {
                string pName = $"Conn {targetConnId}";
                if (connectedPlayerProfiles.TryGetValue(targetConnId, out var prof))
                    pName = prof.playerName;

                if (!remotePlayerReputations.ContainsKey(targetConnId))
                    remotePlayerReputations[targetConnId] = new Dictionary<int, int>();

                int curVal = 0;
                if (remotePlayerReputations[targetConnId].TryGetValue(factionId, out int val))
                    curVal = val;
                int nextVal = curVal + delta;
                remotePlayerReputations[targetConnId][factionId] = nextVal;

                DaggerfallUI.AddHUDText($"[Reputación {pName}] {factionName}: {curVal} -> {nextVal} ({(delta >= 0 ? "+" : "")}{delta})");
                LogNetwork($"[DFU Rep] Host adjusted remote reputation for {pName} (conn {targetConnId}) {factionName} (ID {factionId}): {curVal} -> {nextVal}");

                if (connectedClients != null)
                {
                    MsgFactionRepSync syncMsg = new MsgFactionRepSync
                    {
                        targetConnectionId = targetConnId,
                        factionId = factionId,
                        repValue = nextVal,
                        delta = delta,
                        factionName = factionName
                    };

                    foreach (NetworkConnectionToClient conn in connectedClients)
                    {
                        if (conn != null && conn.connectionId == targetConnId)
                        {
                            conn.Send(syncMsg);
                            break;
                        }
                    }
                }
            }
        }

        public void AdjustFactionReputation(int factionId, string factionName, int delta)
        {
            AdjustPlayerFactionReputation(0, factionId, factionName, delta);
        }

        public void RequestPartyReputations()
        {
            if (!NetworkSession.IsHost || connectedClients == null)
                return;

            MsgRequestReputationReport msg = new MsgRequestReputationReport();
            foreach (NetworkConnectionToClient conn in connectedClients)
            {
                if (conn != null && conn.connectionId != localConnectionId)
                {
                    conn.Send(msg);
                }
            }
            LogNetwork("[DFU Rep] Host requested reputation reports from all party members.");
        }

        public void SendReputationReportToHost()
        {
            if (NetworkSession.IsHost && !NetworkClient.isConnected)
                return;

            if (GameManager.Instance.PlayerEntity == null || GameManager.Instance.PlayerEntity.FactionData == null)
                return;

            var fData = GameManager.Instance.PlayerEntity.FactionData;
            int[] keyFactionIds = new int[] { 41, 40, 42, 67, 88, 82, 0 };

            FactionRepSnapshot snapshot = new FactionRepSnapshot();
            foreach (int fid in keyFactionIds)
            {
                snapshot.items.Add(new FactionRepPair
                {
                    factionId = fid,
                    rep = fData.GetReputation(fid)
                });
            }

            string json = SaveLoadManager.Serialize(typeof(FactionRepSnapshot), snapshot, false);
            string pName = GameManager.Instance.PlayerEntity.Name;

            MsgClientReputationReport msg = new MsgClientReputationReport
            {
                connectionId = localConnectionId,
                playerName = pName,
                reputationsJson = json
            };

            if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
                LogNetwork($"[DFU Rep] Sent reputation report to host (conn {localConnectionId}, player '{pName}').");
            }
        }

        private void OnServerReceiveClientReputationReport(NetworkConnection conn, MsgClientReputationReport msg)
        {
            if (!NetworkSession.IsHost)
                return;

            try
            {
                int connId = conn != null ? conn.connectionId : msg.connectionId;
                if (!string.IsNullOrEmpty(msg.reputationsJson))
                {
                    FactionRepSnapshot snapshot = (FactionRepSnapshot)SaveLoadManager.Deserialize(typeof(FactionRepSnapshot), msg.reputationsJson);
                    if (snapshot != null && snapshot.items != null)
                    {
                        if (!remotePlayerReputations.ContainsKey(connId))
                            remotePlayerReputations[connId] = new Dictionary<int, int>();

                        foreach (var item in snapshot.items)
                        {
                            remotePlayerReputations[connId][item.factionId] = item.rep;
                        }
                        LogNetwork($"[DFU Rep] Received reputation report from '{msg.playerName}' (conn {connId}) with {snapshot.items.Count} entries.");
                    }
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Rep] Error processing MsgClientReputationReport: {ex.Message}");
            }
        }

        private void OnClientReceiveRequestReputationReport(MsgRequestReputationReport msg)
        {
            if (NetworkSession.IsHost)
                return;

            SendReputationReportToHost();
        }

        private void OnClientReceiveFactionRepSync(MsgFactionRepSync msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (msg.targetConnectionId != -1 && msg.targetConnectionId != localConnectionId)
                return;

            if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.FactionData != null)
            {
                var fData = GameManager.Instance.PlayerEntity.FactionData;
                int oldRep = fData.GetReputation(msg.factionId);
                fData.ChangeReputation(msg.factionId, msg.delta, true);
                int newRep = fData.GetReputation(msg.factionId);
                DaggerfallUI.AddHUDText($"[Reputación Party] {msg.factionName}: {oldRep} -> {newRep} ({(msg.delta >= 0 ? "+" : "")}{msg.delta})");
                LogNetwork($"[DFU Rep] Client synced reputation for {msg.factionName} (ID {msg.factionId}): {oldRep} -> {newRep}");

                SendReputationReportToHost();
            }
        }

        #endregion

        #region P2P Interactive Player Menu & Map Sharing

        public void TryInteractWithNearbyPlayer()
        {
            if (GameManager.Instance.PlayerObject == null)
                return;

            Vector3 playerPos = GameManager.Instance.PlayerObject.transform.position;
            Transform camTransform = GameManager.Instance.MainCamera != null ? GameManager.Instance.MainCamera.transform : GameManager.Instance.PlayerObject.transform;
            Vector3 camForward = camTransform.forward;
            Vector3 camPos = camTransform.position;

            NativePlayerPuppet bestPuppet = null;
            float bestScore = float.MinValue;
            const float maxInteractionDist = 4.0f;

            foreach (var kvp in remotePlayerPuppets)
            {
                NativePlayerPuppet puppet = kvp.Value;
                if (puppet == null || puppet.gameObject == null || !puppet.gameObject.activeInHierarchy)
                    continue;

                float dist = Vector3.Distance(playerPos, puppet.transform.position);
                if (dist > maxInteractionDist)
                    continue;

                Vector3 toPuppet = (puppet.transform.position + Vector3.up * 0.9f - camPos).normalized;
                float dot = Vector3.Dot(camForward, toPuppet);

                float score = (maxInteractionDist - dist) + (dot > 0 ? dot * 3.0f : 0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPuppet = puppet;
                }
            }

            if (bestPuppet != null)
            {
                OpenPlayerInteractionMenu(bestPuppet);
            }
        }

        public void OpenPlayerInteractionMenu(NativePlayerPuppet puppet)
        {
            if (puppet == null)
                return;

            interactionTargetPuppet = puppet;
            showPlayerInteractionWindow = true;
            bool isDowned = puppet.IsDowned;
            DaggerfallUnityItem initialPotion = isDowned ? FindHealingPotionInInventory() : null;
            playerInteractionWindowRect.width = 440;
            playerInteractionWindowRect.height = isDowned ? (initialPotion != null ? 380 : 330) : 280;
            playerInteractionWindowRect.x = (Screen.width - playerInteractionWindowRect.width) * 0.5f;
            playerInteractionWindowRect.y = (Screen.height - playerInteractionWindowRect.height) * 0.5f;
        }

        private void DrawPlayerInteractionWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("PlayerInteraction", "👤", "Interacción", ref showPlayerInteractionWindow, ref playerInteractionWindowRect, new Rect((Screen.width - 440) * 0.5f, (Screen.height - 340) * 0.5f, 440, 340)))
                return;

            if (interactionTargetPuppet == null || interactionTargetPuppet.gameObject == null)
            {
                showPlayerInteractionWindow = false;
                return;
            }

            float dist = 0f;
            if (GameManager.Instance.PlayerObject != null)
                dist = Vector3.Distance(GameManager.Instance.PlayerObject.transform.position, interactionTargetPuppet.transform.position);

            float reqHeight = 280f;
            if (interactionTargetPuppet.IsDowned)
            {
                DaggerfallUnityItem checkPotion = FindHealingPotionInInventory();
                reqHeight = checkPotion != null ? 380f : 330f;
            }
            else
            {
                DaggerfallUnityItem healPotion = FindHealingPotionInInventory();
                DaggerfallUnityItem staminaPotion = FindStaminaPotionInInventory();
                DaggerfallUnityItem curePotion = FindCurePotionInInventory();
                int medSkill = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Skills.GetLiveSkillValue(DFCareer.Skills.Medical) : 0;

                int extraActions = 0;
                if (healPotion != null) extraActions++;
                if (staminaPotion != null) extraActions++;
                if (curePotion != null) extraActions++;
                if (medSkill >= 15) extraActions++;

                reqHeight = 280f + (extraActions * 34f);
            }

            if (playerInteractionWindowRect.height < reqHeight || Mathf.Abs(playerInteractionWindowRect.height - reqHeight) > 60f)
            {
                playerInteractionWindowRect.height = reqHeight;
                playerInteractionWindowRect.width = 440f;
            }

            GUILayout.Space(4);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label($"<b><color=#FFD96B>{interactionTargetPuppet.playerName}</color></b>", GUILayout.ExpandWidth(true));
            GUILayout.Label($"<size=11>Clase: <b>{interactionTargetPuppet.careerName}</b> | Distancia: <b>{dist:F1}m</b></size>");
            GUILayout.EndVertical();
            GUILayout.Space(8);

            if (interactionTargetPuppet.IsDowned)
            {
                GUILayout.Label("<color=#FF4444><b>[¡JUGADOR INCONSCIENTE!]</b></color>", DarkFantasyPixelArtTheme.SectionBannerStyle ?? GUI.skin.label);
                GUILayout.Label("<size=11>Este aliado se está desangrando. ¡Necesita reanimación urgente!</size>");
                GUILayout.Space(6);

                if (GUILayout.Button("✦ REANIMAR / PRIMEROS AUXILIOS ✦ (+15% HP)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(36)))
                {
                    ReviveTargetPuppet(interactionTargetPuppet, usePotion: false);
                }

                DaggerfallUnityItem potion = FindHealingPotionInInventory();
                if (potion != null)
                {
                    GUILayout.Space(4);
                    string potionLabel = !string.IsNullOrEmpty(potion.shortName) ? potion.shortName : "Poción de Curación";
                    if (GUILayout.Button($"✦ ADMINISTRAR: {potionLabel} ✦ (+30% HP)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(36)))
                    {
                        ReviveTargetPuppet(interactionTargetPuppet, usePotion: true);
                    }
                }
            }
            else
            {
                DaggerfallUnityItem healPotion = FindHealingPotionInInventory();
                DaggerfallUnityItem staminaPotion = FindStaminaPotionInInventory();
                DaggerfallUnityItem curePotion = FindCurePotionInInventory();
                int medSkill = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Skills.GetLiveSkillValue(DFCareer.Skills.Medical) : 0;

                if (healPotion != null)
                {
                    string pLabel = !string.IsNullOrEmpty(healPotion.shortName) ? healPotion.shortName : "Poción de Curación";
                    if (GUILayout.Button($"✦ Aplicar a Aliado: {pLabel} ✦ (+40 HP)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
                    {
                        if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.Items != null)
                            GameManager.Instance.PlayerEntity.Items.RemoveOne(healPotion);
                        SendPartySupportAction(interactionTargetPuppet.connectionId, PartySupportActionType.HealingPotion, 40, $"Poción ({pLabel})");
                    }
                    GUILayout.Space(3);
                }

                if (staminaPotion != null)
                {
                    string pLabel = !string.IsNullOrEmpty(staminaPotion.shortName) ? staminaPotion.shortName : "Poción de Vigor";
                    if (GUILayout.Button($"✦ Aplicar a Aliado: {pLabel} ✦ (+50 Fatiga)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(30)))
                    {
                        if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.Items != null)
                            GameManager.Instance.PlayerEntity.Items.RemoveOne(staminaPotion);
                        SendPartySupportAction(interactionTargetPuppet.connectionId, PartySupportActionType.StaminaPotion, 50, $"Poción de Vigor ({pLabel})");
                    }
                    GUILayout.Space(3);
                }

                if (curePotion != null)
                {
                    string pLabel = !string.IsNullOrEmpty(curePotion.shortName) ? curePotion.shortName : "Antídoto";
                    if (GUILayout.Button($"✦ Administrar Antídoto: {pLabel} ✦ (Cura Veneno)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
                    {
                        if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.Items != null)
                            GameManager.Instance.PlayerEntity.Items.RemoveOne(curePotion);
                        SendPartySupportAction(interactionTargetPuppet.connectionId, PartySupportActionType.CurePoisonPotion, 0, $"Antídoto ({pLabel})");
                    }
                    GUILayout.Space(3);
                }

                if (medSkill >= 15)
                {
                    bool canUseMedic = (Time.realtimeSinceStartup - lastMedicalFirstAidTime >= 30f);
                    string cdText = canUseMedic ? "" : $" (Espera {Mathf.CeilToInt(30f - (Time.realtimeSinceStartup - lastMedicalFirstAidTime))}s)";
                    GUI.enabled = canUseMedic;
                    if (GUILayout.Button($"✦ Primeros Auxilios (Médico: {medSkill}%){cdText} ✦ (+15 HP, +35 Fatiga)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
                    {
                        lastMedicalFirstAidTime = Time.realtimeSinceStartup;
                        SendPartySupportAction(interactionTargetPuppet.connectionId, PartySupportActionType.MedicalFirstAid, 15, "Primeros Auxilios Médicos");
                    }
                    GUI.enabled = true;
                    GUILayout.Space(3);
                }

                if (GUILayout.Button("Compartir Mapa y Descubrimientos", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(30)))
                {
                    SendMapDiscoveriesToTarget(interactionTargetPuppet);
                }

                GUILayout.Space(3);
                if (GUILayout.Button("Iniciar Comercio Bilateral (Trade)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
                {
                    InitiateTradeInvite(interactionTargetPuppet);
                }
            }

            GUILayout.Space(8);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Space(4);
            if (GUILayout.Button("Cerrar", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(28)))
            {
                showPlayerInteractionWindow = false;
            }

            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        public void SendMapDiscoveriesToTarget(NativePlayerPuppet target)
        {
            if (target == null)
                return;

            showPlayerInteractionWindow = false;

            PlayerGPS gps = GameManager.Instance.PlayerGPS;
            if (gps == null)
            {
                DaggerfallUI.AddHUDText("[Mapa] Error: PlayerGPS no disponible.");
                return;
            }

            var discDict = gps.GetDiscoverySaveData();
            SharedMapBundle bundle = new SharedMapBundle();

            int totalBuildings = 0;
            if (discDict != null)
            {
                foreach (var kvp in discDict)
                {
                    var dl = kvp.Value;
                    var locItem = new SharedLocationItem
                    {
                        mapID = dl.mapID,
                        mapPixelID = dl.mapPixelID,
                        regionName = dl.regionName,
                        locationName = dl.locationName
                    };

                    if (dl.discoveredBuildings != null)
                    {
                        foreach (var bKvp in dl.discoveredBuildings)
                        {
                            var db = bKvp.Value;
                            locItem.buildings.Add(new SharedBuildingItem
                            {
                                buildingKey = db.buildingKey,
                                displayName = db.displayName,
                                oldDisplayName = db.oldDisplayName,
                                isOverrideName = db.isOverrideName,
                                factionID = db.factionID,
                                quality = db.quality,
                                buildingType = (int)db.buildingType
                            });
                            totalBuildings++;
                        }
                    }
                    bundle.locations.Add(locItem);
                }
            }

            string json = JsonUtility.ToJson(bundle);
            string myName = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Name : "Jugador";

            MsgShareMapData msg = new MsgShareMapData
            {
                senderConnectionId = localConnectionId,
                senderName = myName,
                targetConnectionId = target.connectionId,
                discoveryDataJson = json,
                locationCount = bundle.locations.Count,
                buildingCount = totalBuildings
            };

            if (NetworkSession.IsHost)
            {
                if (target.connectionId == 0 || target.connectionId == localConnectionId)
                {
                    ApplySharedMapData(msg);
                }
                else if (connectedClients != null)
                {
                    foreach (NetworkConnectionToClient conn in connectedClients)
                    {
                        if (conn != null && conn.connectionId == target.connectionId)
                        {
                            conn.Send(msg);
                            LogNetwork($"[DFU Map] Host sent MsgShareMapData directly to conn {target.connectionId}");
                            break;
                        }
                    }
                }
            }
            else
            {
                if (NetworkClient.active)
                {
                    NetworkClient.Send(msg);
                    LogNetwork($"[DFU Map] Client sent MsgShareMapData to server for target {target.connectionId}");
                }
            }

            DaggerfallUI.AddHUDText($"[Mapa] Compartiste tus descubrimientos ({bundle.locations.Count} locaciones, {totalBuildings} edificios) con {target.playerName}.");
        }

        private void OnServerReceiveShareMapData(NetworkConnection conn, MsgShareMapData msg)
        {
            if (msg.targetConnectionId == 0 || msg.targetConnectionId == localConnectionId)
            {
                ApplySharedMapData(msg);
            }
            else
            {
                if (connectedClients != null)
                {
                    foreach (NetworkConnectionToClient clientConn in connectedClients)
                    {
                        if (clientConn != null && clientConn.connectionId == msg.targetConnectionId)
                        {
                            clientConn.Send(msg);
                            LogNetwork($"[DFU Map] Forwarded MsgShareMapData from conn {conn.connectionId} to target conn {msg.targetConnectionId}");
                            return;
                        }
                    }
                }
                LogNetwork($"[DFU Map] Target conn {msg.targetConnectionId} not found to deliver MsgShareMapData.");
            }
        }

        private void OnClientReceiveShareMapData(MsgShareMapData msg)
        {
            if (NetworkSession.IsHost && msg.targetConnectionId == localConnectionId)
                return;

            ApplySharedMapData(msg);
        }

        private void ApplySharedMapData(MsgShareMapData msg)
        {
            try
            {
                if (string.IsNullOrEmpty(msg.discoveryDataJson))
                    return;

                SharedMapBundle bundle = JsonUtility.FromJson<SharedMapBundle>(msg.discoveryDataJson);
                if (bundle == null || bundle.locations == null)
                    return;

                PlayerGPS gps = GameManager.Instance.PlayerGPS;
                if (gps == null)
                    return;

                var currentDisc = gps.GetDiscoverySaveData();
                if (currentDisc == null)
                    currentDisc = new Dictionary<int, PlayerGPS.DiscoveredLocation>();

                int newLocations = 0;
                int newBuildings = 0;

                foreach (var loc in bundle.locations)
                {
                    if (!currentDisc.TryGetValue(loc.mapPixelID, out PlayerGPS.DiscoveredLocation dl))
                    {
                        dl = new PlayerGPS.DiscoveredLocation
                        {
                            mapID = loc.mapID,
                            mapPixelID = loc.mapPixelID,
                            regionName = loc.regionName,
                            locationName = loc.locationName,
                            discoveredBuildings = new Dictionary<int, PlayerGPS.DiscoveredBuilding>()
                        };
                        currentDisc[loc.mapPixelID] = dl;
                        newLocations++;
                    }

                    if (dl.discoveredBuildings == null)
                        dl.discoveredBuildings = new Dictionary<int, PlayerGPS.DiscoveredBuilding>();

                    if (loc.buildings != null)
                    {
                        foreach (var b in loc.buildings)
                        {
                            if (!dl.discoveredBuildings.ContainsKey(b.buildingKey))
                            {
                                dl.discoveredBuildings[b.buildingKey] = new PlayerGPS.DiscoveredBuilding
                                {
                                    buildingKey = b.buildingKey,
                                    displayName = b.displayName,
                                    oldDisplayName = b.oldDisplayName,
                                    isOverrideName = b.isOverrideName,
                                    factionID = b.factionID,
                                    quality = b.quality,
                                    buildingType = (DFLocation.BuildingTypes)b.buildingType
                                };
                                newBuildings++;
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(loc.regionName) && !string.IsNullOrEmpty(loc.locationName))
                    {
                        try
                        {
                            if (!gps.HasDiscoveredLocation(loc.mapPixelID))
                                gps.DiscoverLocation(loc.regionName, loc.locationName);
                        }
                        catch
                        {
                        }
                    }
                }

                gps.RestoreDiscoveryData(currentDisc);

                DaggerfallUI.AddHUDText($"[Mapa] ¡{msg.senderName} compartió sus mapas! (+{newLocations} locaciones, +{newBuildings} edificios descubiertos)");
                LogNetwork($"[DFU Map] Applied shared map data from {msg.senderName}: +{newLocations} locs, +{newBuildings} buildings.");
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Map] Error applying shared map data: {ex.Message}");
            }
        }

        #endregion

        #region P2P Bilateral Trading System

        private void DrawTradeInvitePromptWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("TradeInvite", "✉", "Invitación", ref showTradeInvitePrompt, ref tradeInviteRect, new Rect((Screen.width - 340) * 0.5f, (Screen.height - 180) * 0.5f, 340, 180), () => RespondToTradeInvite(pendingTradeInviteSenderConnId, false)))
                return;

            GUILayout.Space(4);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Label($"<b><color=#FFD96B>{pendingTradeInviteSenderName}</color></b> desea iniciar un intercambio comercial contigo.", GUILayout.ExpandWidth(true));
            GUILayout.Space(4);
            GUILayout.Label($"<size=11>Tiempo restante: <b>{Mathf.CeilToInt(tradeInviteTimeout)}s</b></size>");
            GUILayout.Space(8);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Aceptar", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
            {
                showTradeInvitePrompt = false;
                RespondToTradeInvite(pendingTradeInviteSenderConnId, true);
            }
            if (GUILayout.Button("Rechazar", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(30)))
            {
                showTradeInvitePrompt = false;
                RespondToTradeInvite(pendingTradeInviteSenderConnId, false);
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        public static string GetSafeItemName(DaggerfallUnityItem itm)
        {
            if (itm == null)
                return "Unknown Item";

            try
            {
                ItemTemplate template = itm.ItemTemplate;
                if (!string.IsNullOrEmpty(template.name))
                    return itm.ItemName;
            }
            catch
            {
            }

            return !string.IsNullOrEmpty(itm.shortName) ? itm.shortName : "Item";
        }

        private void DrawTradeWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("Trade", "🤝", "Comercio", ref showTradeWindow, ref tradeWindowRect, new Rect((Screen.width - 560) * 0.5f, (Screen.height - 400) * 0.5f, 560, 400), () => CancelTrade("Comercio cancelado por el usuario.")))
                return;

            var playerEntity = GameManager.Instance.PlayerEntity;
            if (playerEntity == null)
            {
                CancelTrade("Error de entidad de jugador.");
                return;
            }

            int playerGold = playerEntity.GoldPieces;

            GUILayout.Space(4);
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Label($"<b>COMERCIO BILATERAL</b> — Compañero: <color=#FFD96B>{activeTradePartnerName}</color>", GUILayout.ExpandWidth(true));
            GUILayout.Space(6);

            GUILayout.BeginHorizontal();

            // ==========================================
            // LEFT COLUMN: TU OFERTA (345px)
            // ==========================================
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(345));
            GUILayout.Label("TU OFERTA", DarkFantasyPixelArtTheme.SectionBannerStyle);

            // Gold offer
            GUILayout.Label($"Oro ofrecido: <color=#FFD700>{localTradeGold} gp</color> <size=10>(Tienes: {playerGold} gp)</size>");
            if (!localTradeLocked)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("+10", GUILayout.Width(38), GUILayout.Height(20))) AddLocalTradeGold(10, playerGold);
                if (GUILayout.Button("+100", GUILayout.Width(44), GUILayout.Height(20))) AddLocalTradeGold(100, playerGold);
                if (GUILayout.Button("+1000", GUILayout.Width(50), GUILayout.Height(20))) AddLocalTradeGold(1000, playerGold);
                if (GUILayout.Button("Max", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Width(40), GUILayout.Height(20))) SetLocalTradeGold(playerGold, playerGold);
                if (GUILayout.Button("0", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(25), GUILayout.Height(20))) SetLocalTradeGold(0, playerGold);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6);
            float totalLocalWeight = 0f;
            foreach (var itm in localTradeItems) if (itm != null) totalLocalWeight += itm.weightInKg;
            GUILayout.Label($"<b>Ítems Ofertados:</b> {localTradeItems.Count} ({totalLocalWeight:F1} kg)");

            localOfferScrollPos = GUILayout.BeginScrollView(localOfferScrollPos, GUILayout.Height(130));
            if (localTradeItems.Count == 0)
            {
                GUILayout.Label("<color=#888888><i>Sin ítems ofrecidos</i></color>");
            }
            else
            {
                for (int i = 0; i < localTradeItems.Count; i++)
                {
                    var itm = localTradeItems[i];
                    if (itm == null) continue;

                    GUILayout.BeginHorizontal();
                    string safeName = GetSafeItemName(itm);
                    string itmTitle = itm.stackCount > 1 ? $"{safeName} x{itm.stackCount}" : safeName;
                    GUILayout.Label($"• {itmTitle} ({itm.weightInKg:F1}kg)", GUILayout.ExpandWidth(true));
                    if (!localTradeLocked && GUILayout.Button("X", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(22), GUILayout.Height(18)))
                    {
                        localTradeItems.RemoveAt(i);
                        localTradeLocked = false;
                        localTradeAccepted = false;
                        SyncLocalTradeStateToPartner();
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();

            if (!localTradeLocked)
            {
                if (GUILayout.Button(showInventoryPicker ? "▲ Ocultar Inventario" : "▼ + Agregar Ítems del Inventario", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                {
                    showInventoryPicker = !showInventoryPicker;
                }

                if (showInventoryPicker)
                {
                    inventoryPickerScrollPos = GUILayout.BeginScrollView(inventoryPickerScrollPos, GUILayout.Height(100));
                    var inv = playerEntity.Items;
                    int addedAny = 0;
                    if (inv != null)
                    {
                        for (int i = 0; i < inv.Count; i++)
                        {
                            DaggerfallUnityItem itm = inv.GetItem(i);
                            if (itm != null && !itm.IsEquipped && !itm.IsQuestItem && itm.ItemGroup != ItemGroups.Currency && itm.ItemGroup != ItemGroups.None && !localTradeItems.Contains(itm))
                            {
                                addedAny++;
                                GUILayout.BeginHorizontal();
                                string safeName = GetSafeItemName(itm);
                                string itmTitle = itm.stackCount > 1 ? $"{safeName} x{itm.stackCount}" : safeName;
                                if (GUILayout.Button($"+ {itmTitle} ({itm.weightInKg:F1}kg)", GUILayout.Height(20)))
                                {
                                    localTradeItems.Add(itm);
                                    localTradeLocked = false;
                                    localTradeAccepted = false;
                                    SyncLocalTradeStateToPartner();
                                }
                                GUILayout.EndHorizontal();
                            }
                        }
                    }
                    if (addedAny == 0)
                    {
                        GUILayout.Label("<color=#AAAAAA><i>No tienes más ítems transferibles.</i></color>");
                    }
                    GUILayout.EndScrollView();
                }
            }

            GUILayout.Space(6);
            string myLockStr = localTradeLocked 
                ? "<color=#88FF88><b>[x] OFERTA BLOQUEADA</b></color>" 
                : "<color=#FFDD44><b>[ ] MODIFICANDO OFERTA...</b></color>";
            GUILayout.Label(myLockStr);
            if (localTradeAccepted)
            {
                GUILayout.Label("<color=#44FF44><b>[v] HAS ACEPTADO EL INTERCAMBIO</b></color>");
            }
            GUILayout.EndVertical();

            GUILayout.Space(10);

            // ==========================================
            // RIGHT COLUMN: OFERTA DEL COMPAÑERO (345px)
            // ==========================================
            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(345));
            GUILayout.Label($"OFERTA DE {activeTradePartnerName.ToUpper()}", DarkFantasyPixelArtTheme.SectionBannerStyle);

            // Remote gold
            GUILayout.Label($"Oro a recibir: <color=#FFD700>{remoteTradeGold} gp</color>");
            GUILayout.Space(26);

            float totalRemoteWeight = 0f;
            foreach (var itm in remoteTradeItems) if (itm != null) totalRemoteWeight += itm.weight;
            GUILayout.Label($"<b>Ítems Ofertados:</b> {remoteTradeItems.Count} ({totalRemoteWeight:F1} kg)");

            remoteOfferScrollPos = GUILayout.BeginScrollView(remoteOfferScrollPos, GUILayout.Height(130));
            if (remoteTradeItems.Count == 0)
            {
                GUILayout.Label("<color=#888888><i>El compañero no ha ofrecido ítems</i></color>");
            }
            else
            {
                foreach (var itm in remoteTradeItems)
                {
                    if (itm == null) continue;
                    string itmTitle = itm.stackCount > 1 ? $"{itm.name} x{itm.stackCount}" : itm.name;
                    GUILayout.Label($"• {itmTitle} ({itm.weight:F1}kg)");
                }
            }
            GUILayout.EndScrollView();

            GUILayout.FlexibleSpace();

            GUILayout.Space(6);
            string theirLockStr = remoteTradeLocked 
                ? "<color=#88FF88><b>[x] OFERTA BLOQUEADA</b></color>" 
                : "<color=#FF8888><b>[ ] MODIFICANDO OFERTA...</b></color>";
            GUILayout.Label(theirLockStr);
            if (remoteTradeAccepted)
            {
                GUILayout.Label("<color=#44FF44><b>[v] COMPAÑERO LISTO PARA INTERCAMBIAR</b></color>");
            }
            else
            {
                GUILayout.Label("<color=#AAAAAA><i>Esperando confirmación...</i></color>");
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            GUILayout.FlexibleSpace();
            DarkFantasyPixelArtTheme.DrawImGuiDivider();

            // ==========================================
            // BOTTOM ACTION BAR
            // ==========================================
            GUILayout.BeginHorizontal();

            if (!localTradeLocked)
            {
                if (GUILayout.Button("Bloquear Oferta", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(32)))
                {
                    localTradeLocked = true;
                    localTradeAccepted = false;
                    SyncLocalTradeStateToPartner();
                }
            }
            else if (!localTradeAccepted)
            {
                if (GUILayout.Button("Desbloquear Oferta", GUILayout.Height(32)))
                {
                    localTradeLocked = false;
                    localTradeAccepted = false;
                    SyncLocalTradeStateToPartner();
                }
            }

            GUI.enabled = (localTradeLocked && remoteTradeLocked && !localTradeAccepted);
            string acceptBtnText = localTradeAccepted ? "Esperando al Compañero..." : "Aceptar Intercambio";
            if (GUILayout.Button(acceptBtnText, DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(32)))
            {
                AcceptLocalTrade();
            }
            GUI.enabled = true;

            if (GUILayout.Button("Cancelar Comercio", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(32), GUILayout.Width(140)))
            {
                CancelTrade("Comercio cancelado por el jugador.");
            }

            GUILayout.EndHorizontal();

            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        private void AddLocalTradeGold(int amount, int maxGold)
        {
            localTradeGold = Mathf.Clamp(localTradeGold + amount, 0, maxGold);
            localTradeLocked = false;
            localTradeAccepted = false;
            SyncLocalTradeStateToPartner();
        }

        private void SetLocalTradeGold(int amount, int maxGold)
        {
            localTradeGold = Mathf.Clamp(amount, 0, maxGold);
            localTradeLocked = false;
            localTradeAccepted = false;
            SyncLocalTradeStateToPartner();
        }

        private void ResetTradeOfferState()
        {
            localTradeGold = 0;
            localTradeItems.Clear();
            localTradeLocked = false;
            localTradeAccepted = false;
            showInventoryPicker = false;

            remoteTradeGold = 0;
            remoteTradeItems.Clear();
            remoteTradeLocked = false;
            remoteTradeAccepted = false;

            activeTradePartnerConnId = -1;
            activeTradePartnerName = "";
            activeTradePartnerPuppet = null;
        }

        public void InitiateTradeInvite(NativePlayerPuppet targetPuppet)
        {
            if (targetPuppet == null)
                return;

            showPlayerInteractionWindow = false;

            activeTradePartnerConnId = targetPuppet.connectionId;
            activeTradePartnerName = targetPuppet.playerName;
            activeTradePartnerPuppet = targetPuppet;

            string myName = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Name : "Jugador";

            MsgTradeInvite msg = new MsgTradeInvite
            {
                senderConnectionId = localConnectionId,
                senderName = myName,
                targetConnectionId = targetPuppet.connectionId
            };

            if (NetworkSession.IsHost)
            {
                if (connectedClients != null)
                {
                    foreach (NetworkConnectionToClient conn in connectedClients)
                    {
                        if (conn != null && conn.connectionId == targetPuppet.connectionId)
                        {
                            conn.Send(msg);
                            break;
                        }
                    }
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }

            DaggerfallUI.AddHUDText($"[Comercio] Solicitud enviada a {targetPuppet.playerName}. Esperando respuesta...");
        }

        public void RespondToTradeInvite(int senderConnId, bool accepted)
        {
            string myName = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Name : "Jugador";

            MsgTradeInviteResponse resp = new MsgTradeInviteResponse
            {
                senderConnectionId = localConnectionId,
                senderName = myName,
                targetConnectionId = senderConnId,
                accepted = accepted
            };

            if (NetworkSession.IsHost)
            {
                if (connectedClients != null)
                {
                    foreach (NetworkConnectionToClient conn in connectedClients)
                    {
                        if (conn != null && conn.connectionId == senderConnId)
                        {
                            conn.Send(resp);
                            break;
                        }
                    }
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(resp);
            }

            if (accepted)
            {
                ResetTradeOfferState();
                activeTradePartnerConnId = senderConnId;
                activeTradePartnerName = pendingTradeInviteSenderName;
                remotePlayerPuppets.TryGetValue(senderConnId, out activeTradePartnerPuppet);

                showTradeWindow = true;
                tradeWindowRect.width = 720;
                tradeWindowRect.height = 560;
                tradeWindowRect.x = (Screen.width - tradeWindowRect.width) * 0.5f;
                tradeWindowRect.y = (Screen.height - tradeWindowRect.height) * 0.5f;

                DaggerfallUI.AddHUDText($"[Comercio] Iniciando comercio con {activeTradePartnerName}.");
            }
            else
            {
                DaggerfallUI.AddHUDText("[Comercio] Solicitud rechazada.");
            }
        }

        public void SyncLocalTradeStateToPartner()
        {
            TradeOfferBundle bundle = new TradeOfferBundle();
            foreach (var itm in localTradeItems)
            {
                if (itm != null)
                {
                    bundle.items.Add(new TradeItemDTO
                    {
                        uid = itm.UID,
                        name = GetSafeItemName(itm),
                        weight = itm.weightInKg,
                        stackCount = itm.stackCount,
                        value = itm.value
                    });
                }
            }

            string json = JsonUtility.ToJson(bundle);

            MsgTradeStateSync msg = new MsgTradeStateSync
            {
                senderConnectionId = localConnectionId,
                targetConnectionId = activeTradePartnerConnId,
                gold = localTradeGold,
                offerItemsJson = json,
                isLocked = localTradeLocked,
                isAccepted = localTradeAccepted
            };

            if (NetworkSession.IsHost)
            {
                if (activeTradePartnerConnId != 0 && connectedClients != null)
                {
                    foreach (NetworkConnectionToClient conn in connectedClients)
                    {
                        if (conn != null && conn.connectionId == activeTradePartnerConnId)
                        {
                            conn.Send(msg);
                            break;
                        }
                    }
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        public void AcceptLocalTrade()
        {
            localTradeAccepted = true;
            SyncLocalTradeStateToPartner();

            ItemData_v1[] itemArray = new ItemData_v1[localTradeItems.Count];
            for (int i = 0; i < localTradeItems.Count; i++)
            {
                itemArray[i] = localTradeItems[i].GetSaveData();
            }
            string itemsJson = SaveLoadManager.Serialize(typeof(ItemData_v1[]), itemArray, false);

            MsgTradeCommit commit = new MsgTradeCommit
            {
                senderConnectionId = localConnectionId,
                targetConnectionId = activeTradePartnerConnId,
                offeredGold = localTradeGold,
                offeredItemsJson = itemsJson
            };

            if (NetworkSession.IsHost)
            {
                OnServerReceiveTradeCommit(null, commit);
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(commit);
            }

            DaggerfallUI.AddHUDText("[Comercio] Has aceptado el intercambio. Esperando confirmación del servidor...");
        }

        public void CancelTrade(string reason)
        {
            MsgTradeCancel msg = new MsgTradeCancel
            {
                senderConnectionId = localConnectionId,
                targetConnectionId = activeTradePartnerConnId,
                reason = reason
            };

            if (NetworkSession.IsHost)
            {
                OnServerReceiveTradeCancel(null, msg);
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }

            showTradeWindow = false;
            showTradeInvitePrompt = false;
            ResetTradeOfferState();
            DaggerfallUI.AddHUDText($"[Comercio] {reason}");
        }

        private void OnServerReceiveTradeInvite(NetworkConnection conn, MsgTradeInvite msg)
        {
            if (!NetworkSession.IsHost) return;

            int senderId = (conn != null) ? conn.connectionId : msg.senderConnectionId;
            msg.senderConnectionId = senderId;

            if (msg.targetConnectionId == 0)
            {
                OnClientReceiveTradeInvite(msg);
            }
            else
            {
                SendToConnection(msg.targetConnectionId, msg);
            }
        }

        private void OnServerReceiveTradeInviteResponse(NetworkConnection conn, MsgTradeInviteResponse msg)
        {
            if (!NetworkSession.IsHost) return;

            int senderId = (conn != null) ? conn.connectionId : msg.senderConnectionId;
            msg.senderConnectionId = senderId;

            if (msg.targetConnectionId == 0)
            {
                OnClientReceiveTradeInviteResponse(msg);
            }
            else
            {
                SendToConnection(msg.targetConnectionId, msg);
            }
        }

        private void OnServerReceiveTradeStateSync(NetworkConnection conn, MsgTradeStateSync msg)
        {
            if (!NetworkSession.IsHost) return;

            int senderId = (conn != null) ? conn.connectionId : msg.senderConnectionId;
            msg.senderConnectionId = senderId;

            if (msg.targetConnectionId == 0)
            {
                OnClientReceiveTradeStateSync(msg);
            }
            else
            {
                SendToConnection(msg.targetConnectionId, msg);
            }
        }

        private void OnServerReceiveTradeCancel(NetworkConnection conn, MsgTradeCancel msg)
        {
            if (!NetworkSession.IsHost) return;

            int senderId = (conn != null) ? conn.connectionId : msg.senderConnectionId;
            msg.senderConnectionId = senderId;

            serverPendingTradeCommits.Remove(senderId);
            serverPendingTradeCommits.Remove(msg.targetConnectionId);

            if (msg.targetConnectionId == 0)
            {
                OnClientReceiveTradeCancel(msg);
            }
            else
            {
                SendToConnection(msg.targetConnectionId, msg);
            }
        }

        private void OnServerReceiveTradeCommit(NetworkConnection conn, MsgTradeCommit msg)
        {
            if (!NetworkSession.IsHost)
                return;

            int senderId = (conn != null) ? conn.connectionId : msg.senderConnectionId;
            msg.senderConnectionId = senderId;
            serverPendingTradeCommits[senderId] = msg;

            LogNetwork($"[DFU Trade] Server received trade commit from conn {senderId} (target conn {msg.targetConnectionId}, gold {msg.offeredGold}).");

            if (serverPendingTradeCommits.TryGetValue(msg.targetConnectionId, out MsgTradeCommit partnerCommit))
            {
                if (partnerCommit.targetConnectionId == senderId)
                {
                    ServerExecuteTrade(msg, partnerCommit);
                    serverPendingTradeCommits.Remove(senderId);
                    serverPendingTradeCommits.Remove(msg.targetConnectionId);
                }
            }
        }

        private void ServerExecuteTrade(MsgTradeCommit commitA, MsgTradeCommit commitB)
        {
            LogNetwork($"[DFU Trade] Executing authoritative trade between conn {commitA.senderConnectionId} and conn {commitB.senderConnectionId}.");

            if (commitA.senderConnectionId == 0)
            {
                ApplyTradeToLocalPlayer(commitA.offeredGold, commitA.offeredItemsJson, commitB.offeredGold, commitB.offeredItemsJson);
            }
            else
            {
                MsgTradeCompleted compA = new MsgTradeCompleted
                {
                    success = true,
                    message = "¡Intercambio completado con éxito!",
                    receivedGold = commitB.offeredGold,
                    receivedItemsJson = commitB.offeredItemsJson
                };
                SendToConnection(commitA.senderConnectionId, compA);
            }

            if (commitB.senderConnectionId == 0)
            {
                ApplyTradeToLocalPlayer(commitB.offeredGold, commitB.offeredItemsJson, commitA.offeredGold, commitA.offeredItemsJson);
            }
            else
            {
                MsgTradeCompleted compB = new MsgTradeCompleted
                {
                    success = true,
                    message = "¡Intercambio completado con éxito!",
                    receivedGold = commitA.offeredGold,
                    receivedItemsJson = commitA.offeredItemsJson
                };
                SendToConnection(commitB.senderConnectionId, compB);
            }
        }

        private void ApplyTradeToLocalPlayer(int goldGiven, string itemsGivenJson, int goldReceived, string itemsReceivedJson)
        {
            var playerEntity = GameManager.Instance.PlayerEntity;
            if (playerEntity == null)
                return;

            playerEntity.GoldPieces = Mathf.Max(0, playerEntity.GoldPieces - goldGiven);

            if (!string.IsNullOrEmpty(itemsGivenJson))
            {
                ItemData_v1[] givenArray = (ItemData_v1[])SaveLoadManager.Deserialize(typeof(ItemData_v1[]), itemsGivenJson);
                if (givenArray != null)
                {
                    foreach (var itmData in givenArray)
                    {
                        var itm = playerEntity.Items.GetItem(itmData.uid);
                        if (itm != null)
                        {
                            playerEntity.Items.RemoveItem(itm);
                        }
                    }
                }
            }

            playerEntity.GoldPieces += goldReceived;

            if (!string.IsNullOrEmpty(itemsReceivedJson))
            {
                ItemData_v1[] receivedArray = (ItemData_v1[])SaveLoadManager.Deserialize(typeof(ItemData_v1[]), itemsReceivedJson);
                if (receivedArray != null)
                {
                    foreach (var itmData in receivedArray)
                    {
                        DaggerfallUnityItem newItem = new DaggerfallUnityItem(itmData);
                        if (playerEntity.Items.Contains(newItem.UID))
                        {
                            newItem = newItem.Clone();
                        }
                        playerEntity.Items.AddItem(newItem);
                    }
                }
            }

            DaggerfallUI.AddHUDText("[Comercio] ¡Intercambio completado con éxito!");
            showTradeWindow = false;
            ResetTradeOfferState();
        }

        private void SendToConnection<T>(int connectionId, T msg) where T : struct, NetworkMessage
        {
            if (connectedClients != null)
            {
                foreach (NetworkConnectionToClient conn in connectedClients)
                {
                    if (conn != null && conn.connectionId == connectionId)
                    {
                        conn.Send(msg);
                        break;
                    }
                }
            }
        }

        private void OnClientReceiveTradeInvite(MsgTradeInvite msg)
        {
            pendingTradeInviteSenderConnId = msg.senderConnectionId;
            pendingTradeInviteSenderName = msg.senderName;
            tradeInviteTimeout = 25f;
            showTradeInvitePrompt = true;
            tradeInviteRect.width = 420;
            tradeInviteRect.height = 185;
            tradeInviteRect.x = (Screen.width - tradeInviteRect.width) * 0.5f;
            tradeInviteRect.y = 120;
            DaggerfallUI.AddHUDText($"[Comercio] Solicitud de intercambio recibida de {msg.senderName}.");
        }

        private void OnClientReceiveTradeInviteResponse(MsgTradeInviteResponse msg)
        {
            if (msg.accepted)
            {
                ResetTradeOfferState();
                activeTradePartnerConnId = msg.senderConnectionId;
                activeTradePartnerName = msg.senderName;
                remotePlayerPuppets.TryGetValue(msg.senderConnectionId, out activeTradePartnerPuppet);

                showTradeWindow = true;
                tradeWindowRect.width = 720;
                tradeWindowRect.height = 560;
                tradeWindowRect.x = (Screen.width - tradeWindowRect.width) * 0.5f;
                tradeWindowRect.y = (Screen.height - tradeWindowRect.height) * 0.5f;

                DaggerfallUI.AddHUDText($"[Comercio] ¡{msg.senderName} aceptó la solicitud de comercio!");
            }
            else
            {
                showTradeWindow = false;
                ResetTradeOfferState();
                DaggerfallUI.AddHUDText($"[Comercio] {msg.senderName} rechazó la solicitud de intercambio.");
            }
        }

        private void OnClientReceiveTradeStateSync(MsgTradeStateSync msg)
        {
            if (!showTradeWindow || msg.senderConnectionId != activeTradePartnerConnId)
                return;

            remoteTradeGold = msg.gold;
            remoteTradeLocked = msg.isLocked;
            remoteTradeAccepted = msg.isAccepted;

            remoteTradeItems.Clear();
            if (!string.IsNullOrEmpty(msg.offerItemsJson))
            {
                try
                {
                    TradeOfferBundle bundle = JsonUtility.FromJson<TradeOfferBundle>(msg.offerItemsJson);
                    if (bundle != null && bundle.items != null)
                    {
                        remoteTradeItems.AddRange(bundle.items);
                    }
                }
                catch (Exception ex)
                {
                    LogNetwork($"[DFU Trade] Error parsing remote trade items: {ex.Message}");
                }
            }

            if (!remoteTradeLocked)
            {
                localTradeAccepted = false;
            }
        }

        private void OnClientReceiveTradeCancel(MsgTradeCancel msg)
        {
            showTradeWindow = false;
            showTradeInvitePrompt = false;
            ResetTradeOfferState();
            DaggerfallUI.AddHUDText($"[Comercio] El compañero canceló el intercambio: {msg.reason}");
        }

        private void OnClientReceiveTradeCompleted(MsgTradeCompleted msg)
        {
            if (NetworkSession.IsHost && localConnectionId == 0)
                return;

            if (msg.success)
            {
                var playerEntity = GameManager.Instance.PlayerEntity;
                if (playerEntity != null)
                {
                    playerEntity.GoldPieces = Mathf.Max(0, playerEntity.GoldPieces - localTradeGold);

                    foreach (var itm in localTradeItems)
                    {
                        if (itm != null)
                            playerEntity.Items.RemoveItem(itm);
                    }

                    playerEntity.GoldPieces += msg.receivedGold;

                    if (!string.IsNullOrEmpty(msg.receivedItemsJson))
                    {
                        ItemData_v1[] receivedArray = (ItemData_v1[])SaveLoadManager.Deserialize(typeof(ItemData_v1[]), msg.receivedItemsJson);
                        if (receivedArray != null)
                        {
                            foreach (var itmData in receivedArray)
                            {
                                DaggerfallUnityItem newItem = new DaggerfallUnityItem(itmData);
                                if (playerEntity.Items.Contains(newItem.UID))
                                {
                                    newItem = newItem.Clone();
                                }
                                playerEntity.Items.AddItem(newItem);
                            }
                        }
                    }
                }

                DaggerfallUI.AddHUDText("[Comercio] ¡Intercambio completado con éxito!");
            }
            else
            {
                DaggerfallUI.AddHUDText($"[Comercio] Falló el intercambio: {msg.message}");
            }

            showTradeWindow = false;
            ResetTradeOfferState();
        }

        #endregion

        private void OnClientReceivePartyRestVoteUpdate(MsgPartyRestVoteUpdate msg)
        {
            if (NetworkSession.IsHost)
                return;

            OpenOrUpdatePartyVoteWindow(msg);
        }

        private void OnClientReceivePartyRestVotePrompt(MsgPartyRestVotePrompt msg)
        {
            // Backward compatibility
        }

        private void OnClientReceivePartyRestVoteResult(MsgPartyRestVoteResult msg)
        {
            if (NetworkSession.IsHost)
                return;

            ClosePartyVoteWindow();
            DaggerfallUI.AddHUDText($"[Party] {msg.message}");
        }

        private void StartHostAuthoritativeRest(int hours, bool isLoiter)
        {
            BroadcastPartyRest(true, hours, false, isLoiter: isLoiter);
            // Execute the rest by opening RestWindow and automatically executing the hours, or running rest progression
            IUserInterfaceManager uiMgr = DaggerfallUI.Instance.UserInterfaceManager;
            DaggerfallRestWindow restWin = new DaggerfallRestWindow(uiMgr);
            uiMgr.PushWindow(restWin);
            if (isLoiter)
                restWin.StartAuthoritativeLoiter(hours);
            else
                restWin.StartAuthoritativeRest(hours);
        }

        public void BroadcastPartyRest(bool isResting, int hours, bool wasInterrupted = false, bool isLoiter = false)
        {
            if (!NetworkServer.active)
                return;
            if (!isResting && !isPartyResting)
                return;
            isPartyResting = isResting;
            NetworkServer.SendToAll(new MsgPartyRestNotification {
                isResting = isResting,
                hours = hours,
                wasInterrupted = wasInterrupted,
                isLoiter = isLoiter
            });
        }

        private void OnClientReceivePartyRestNotification(MsgPartyRestNotification msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (msg.isResting)
            {
                isPartyResting = true;
                isPartyRestingBlackout = false;
                partyRestHours = msg.hours;
                partyRestIsLoiter = msg.isLoiter;
                string action = msg.isLoiter ? "Loitering" : "Resting";
                DaggerfallUI.AddHUDText($"[Party] {action} with party ({msg.hours} hours)...");

                IUserInterfaceManager uiMgr = DaggerfallUI.Instance.UserInterfaceManager;
                if (!(uiMgr.TopWindow is DaggerfallRestWindow))
                {
                    DaggerfallRestWindow clientRestWin = new DaggerfallRestWindow(uiMgr);
                    uiMgr.PushWindow(clientRestWin);
                    if (msg.isLoiter)
                        clientRestWin.StartAuthoritativeLoiter(msg.hours);
                    else
                        clientRestWin.StartAuthoritativeRest(msg.hours);
                }
            }
            else
            {
                isPartyResting = false;
                isPartyRestingBlackout = false;
                if (!partyRestIsLoiter && !msg.isLoiter)
                    RecoverClientVitals(partyRestHours);

                IUserInterfaceManager uiMgr = DaggerfallUI.Instance.UserInterfaceManager;
                if (uiMgr.TopWindow is DaggerfallRestWindow restWin)
                {
                    restWin.CloseWindow();
                }

                // Show identical Daggerfall parchment message box to client
                if (msg.wasInterrupted)
                {
                    const int enemiesNearby = 354;
                    DaggerfallMessageBox mb = DaggerfallUI.MessageBox(enemiesNearby);
                    mb.OnClose += () =>
                    {
                        DaggerfallUI.Instance.PopToHUD();
                        GameManager.Instance.PlayerEntity?.RaiseSkills();
                    };
                }
                else if (partyRestIsLoiter || msg.isLoiter)
                {
                    const int finishedLoiteringTextId = 349;
                    DaggerfallMessageBox mb = DaggerfallUI.MessageBox(finishedLoiteringTextId);
                    mb.OnClose += () =>
                    {
                        DaggerfallUI.Instance.PopToHUD();
                        GameManager.Instance.PlayerEntity?.RaiseSkills();
                    };
                }
                else
                {
                    const int youWakeUpTextId = 353;
                    DaggerfallMessageBox mb = DaggerfallUI.MessageBox(youWakeUpTextId);
                    mb.OnClose += () =>
                    {
                        DaggerfallUI.Instance.PopToHUD();
                        GameManager.Instance.PlayerEntity?.RaiseSkills();
                    };
                }
                partyRestHours = 0;
                partyRestIsLoiter = false;
            }
        }

        private void RecoverClientVitals(int hours)
        {
            if (hours <= 0 || GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return;

            PlayerEntity player = GameManager.Instance.PlayerEntity;
            for (int i = 0; i < hours; i++)
            {
                int healthRate = FormulaHelper.CalculateHealthRecoveryRate(player);
                int fatigueRate = FormulaHelper.CalculateFatigueRecoveryRate(player.MaxFatigue);
                int magickaRate = FormulaHelper.CalculateSpellPointRecoveryRate(player);
                player.CurrentHealth += healthRate;
                player.CurrentFatigue += fatigueRate;
                player.CurrentMagicka += magickaRate;
                player.TallySkill((short)DFCareer.Skills.Medical, 1);
            }
            if (player.CurrentHealth > player.MaxHealth) player.CurrentHealth = player.MaxHealth;
            if (player.CurrentFatigue > player.MaxFatigue) player.CurrentFatigue = player.MaxFatigue;
            if (player.CurrentMagicka > player.MaxMagicka) player.CurrentMagicka = player.MaxMagicka;
        }

        #endregion

        #region Overhead Dialogue Speech Bubble System

        public class DialogueBubble
        {
            public string key;                   // Unique key e.g. "Player_{connId}" or "NPC_{npcName}"
            public int speakerType;              // 0 = Player, 1 = NPC
            public int playerConnectionId;
            public string speakerName;
            public Vector3 worldPosition;
            public string text;
            public float activeTimer;
            public bool isEnding;
            public float lingerRemaining;
            public float fadeRemaining;

            public const float DefaultLinger = 3.5f;
            public const float FadeDuration = 1.5f;
            public const float MaxActiveWithoutInput = 14.0f;
        }

        private List<DialogueBubble> activeDialogueBubbles = new List<DialogueBubble>();
        private GUIStyle bubbleHeaderStyle;
        private GUIStyle bubbleTextStyle;
        private GUIStyle bubbleBoxStyle;

        /// <summary>
        /// Broadcasts an overhead dialogue speech bubble across the network.
        /// speakerType: 0 = Player, 1 = NPC
        /// </summary>
        public void BroadcastDialogueSpeech(int speakerType, string speakerName, Vector3 worldPosition, string text, float lingerSeconds = DialogueBubble.DefaultLinger)
        {
            if (string.IsNullOrEmpty(text))
                return;

            int localConnId = NetworkSession.IsHost ? 0 : localConnectionId;

            MsgDialogueSpeech msg = new MsgDialogueSpeech
            {
                speakerType = speakerType,
                playerConnectionId = localConnId,
                speakerName = speakerName,
                worldPosition = worldPosition,
                text = text,
                lingerSeconds = lingerSeconds
            };

            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(msg);
                RegisterOrUpdateDialogueBubble(msg);
            }
            else if (NetworkClient.active)
            {
                NetworkClient.Send(msg);
                RegisterOrUpdateDialogueBubble(msg);
            }
        }

        /// <summary>
        /// Broadcasts that a dialogue session ended, triggering linger and smooth fadeout.
        /// </summary>
        public void BroadcastDialogueEnded(string npcName)
        {
            int localConnId = NetworkSession.IsHost ? 0 : localConnectionId;

            MsgDialogueEnded msg = new MsgDialogueEnded
            {
                playerConnectionId = localConnId,
                npcName = npcName
            };

            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(msg);
                EndDialogueBubblesForPlayer(localConnId, npcName);
            }
            else if (NetworkClient.active)
            {
                NetworkClient.Send(msg);
                EndDialogueBubblesForPlayer(localConnId, npcName);
            }
        }

        private void OnServerReceiveDialogueSpeech(NetworkConnection conn, MsgDialogueSpeech msg)
        {
            msg.playerConnectionId = conn.connectionId;
            if (msg.speakerType == 0 && connectedPlayerProfiles.TryGetValue(conn.connectionId, out MsgPlayerProfile prof))
            {
                msg.speakerName = prof.playerName;
            }
            NetworkServer.SendToAll(msg);
            RegisterOrUpdateDialogueBubble(msg);
        }

        private void OnServerReceiveDialogueEnded(NetworkConnection conn, MsgDialogueEnded msg)
        {
            msg.playerConnectionId = conn.connectionId;
            NetworkServer.SendToAll(msg);
            EndDialogueBubblesForPlayer(conn.connectionId, msg.npcName);
        }

        private void OnClientReceiveDialogueSpeech(MsgDialogueSpeech msg)
        {
            if (!NetworkServer.active)
                RegisterOrUpdateDialogueBubble(msg);
        }

        private void OnClientReceiveDialogueEnded(MsgDialogueEnded msg)
        {
            if (!NetworkServer.active)
                EndDialogueBubblesForPlayer(msg.playerConnectionId, msg.npcName);
        }

        private void RegisterOrUpdateDialogueBubble(MsgDialogueSpeech msg)
        {
            if (string.IsNullOrEmpty(msg.text))
                return;

            string key = msg.speakerType == 0
                ? $"Player_{msg.playerConnectionId}"
                : $"NPC_{msg.speakerName}";

            DialogueBubble bubble = activeDialogueBubbles.Find(b => b.key == key);
            if (bubble == null)
            {
                bubble = new DialogueBubble
                {
                    key = key,
                    speakerType = msg.speakerType,
                    playerConnectionId = msg.playerConnectionId,
                    speakerName = msg.speakerName,
                    worldPosition = msg.worldPosition,
                    text = msg.text,
                    activeTimer = 0f,
                    isEnding = false,
                    lingerRemaining = msg.lingerSeconds > 0 ? msg.lingerSeconds : DialogueBubble.DefaultLinger,
                    fadeRemaining = DialogueBubble.FadeDuration
                };
                activeDialogueBubbles.Add(bubble);
            }
            else
            {
                // Sequential replacement: old phrase immediately replaced
                bubble.speakerName = msg.speakerName;
                bubble.worldPosition = msg.worldPosition;
                bubble.text = msg.text;
                bubble.activeTimer = 0f;
                bubble.isEnding = false;
                bubble.lingerRemaining = msg.lingerSeconds > 0 ? msg.lingerSeconds : DialogueBubble.DefaultLinger;
                bubble.fadeRemaining = DialogueBubble.FadeDuration;
            }
        }

        private void EndDialogueBubblesForPlayer(int connId, string npcName)
        {
            string playerKey = $"Player_{connId}";
            string npcKey = $"NPC_{npcName}";

            for (int i = 0; i < activeDialogueBubbles.Count; i++)
            {
                DialogueBubble b = activeDialogueBubbles[i];
                if (b.key == playerKey || (!string.IsNullOrEmpty(npcName) && b.key == npcKey))
                {
                    b.isEnding = true;
                    b.lingerRemaining = DialogueBubble.DefaultLinger;
                    b.fadeRemaining = DialogueBubble.FadeDuration;
                }
            }
        }

        private void UpdateDialogueBubbles(float deltaTime)
        {
            if (activeDialogueBubbles.Count == 0)
                return;

            for (int i = activeDialogueBubbles.Count - 1; i >= 0; i--)
            {
                DialogueBubble b = activeDialogueBubbles[i];
                b.activeTimer += deltaTime;

                if (!b.isEnding && b.activeTimer >= DialogueBubble.MaxActiveWithoutInput)
                {
                    b.isEnding = true;
                    b.lingerRemaining = DialogueBubble.DefaultLinger;
                    b.fadeRemaining = DialogueBubble.FadeDuration;
                }

                if (b.isEnding)
                {
                    if (b.lingerRemaining > 0f)
                    {
                        b.lingerRemaining -= deltaTime;
                    }
                    else
                    {
                        b.fadeRemaining -= deltaTime;
                        if (b.fadeRemaining <= 0f)
                        {
                            activeDialogueBubbles.RemoveAt(i);
                        }
                    }
                }
            }
        }

        private void DrawDialogueBubbles()
        {
            if (activeDialogueBubbles.Count == 0)
                return;

            Camera cam = GameManager.Instance != null ? GameManager.Instance.MainCamera : Camera.main;
            if (cam == null)
                return;

            if (bubbleHeaderStyle == null)
            {
                bubbleHeaderStyle = new GUIStyle(GUI.skin.label)
                {
                    fontStyle = FontStyle.Bold,
                    fontSize = 12,
                    alignment = TextAnchor.MiddleCenter
                };
            }

            if (bubbleTextStyle == null)
            {
                bubbleTextStyle = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = true,
                    fontSize = 12,
                    alignment = TextAnchor.UpperCenter
                };
            }

            if (bubbleBoxStyle == null)
            {
                bubbleBoxStyle = new GUIStyle(GUI.skin.box);
            }

            int localConnId = NetworkSession.IsHost ? 0 : localConnectionId;

            Color prevGuiColor = GUI.color;
            Color prevContentColor = GUI.contentColor;

            for (int i = 0; i < activeDialogueBubbles.Count; i++)
            {
                DialogueBubble b = activeDialogueBubbles[i];

                Vector3 headWorldPos = b.worldPosition + Vector3.up * 2.2f;

                // Dynamically track living puppet transform if available
                if (b.speakerType == 0)
                {
                    if (b.playerConnectionId == localConnId && GameManager.Instance.PlayerObject != null)
                    {
                        headWorldPos = GameManager.Instance.PlayerObject.transform.position + Vector3.up * 2.45f;
                    }
                    else if (remotePlayerPuppets.TryGetValue(b.playerConnectionId, out NativePlayerPuppet puppet) && puppet != null && puppet.gameObject != null)
                    {
                        headWorldPos = puppet.transform.position + Vector3.up * 2.45f;
                    }
                }
                else
                {
                    // For NPC: if TalkManager is currently referencing this NPC locally, track live transform
                    if (TalkManager.Instance != null && TalkManager.Instance.NameNPC == b.speakerName)
                    {
                        if (TalkManager.Instance.CurrentNPCType == TalkManager.NPCType.Mobile && TalkManager.Instance.MobileNPC != null)
                            headWorldPos = TalkManager.Instance.MobileNPC.transform.position + Vector3.up * 2.2f;
                        else if (TalkManager.Instance.CurrentNPCType == TalkManager.NPCType.Static && TalkManager.Instance.StaticNPC != null)
                            headWorldPos = TalkManager.Instance.StaticNPC.transform.position + Vector3.up * 2.2f;
                    }
                }

                // Distance calculation
                float distance = Vector3.Distance(cam.transform.position, headWorldPos);
                if (distance > 16.0f)
                    continue; // Inaudible / beyond hearing range

                Vector3 screenPos = cam.WorldToScreenPoint(headWorldPos);
                if (screenPos.z <= 0.1f)
                    continue; // Behind camera

                // If local player in first person, don't obstruct their own eyes
                if (b.speakerType == 0 && b.playerConnectionId == localConnId && distance < 1.0f)
                    continue;

                // Acoustic falloff: readability decays with distance
                // <= 3.5m: 1.0 (crisp, easy to read)
                // 3.5m - 8m: 1.0 -> 0.70
                // 8m - 14m: 0.70 -> 0.18 (faint whisper, hard to read)
                // 14m - 16m: 0.18 -> 0.04 (barely discernible)
                float distanceAlpha;
                if (distance <= 3.5f)
                    distanceAlpha = 1.0f;
                else if (distance <= 8.0f)
                    distanceAlpha = Mathf.Lerp(1.0f, 0.70f, (distance - 3.5f) / 4.5f);
                else if (distance <= 14.0f)
                    distanceAlpha = Mathf.Lerp(0.70f, 0.18f, (distance - 8.0f) / 6.0f);
                else
                    distanceAlpha = Mathf.Lerp(0.18f, 0.04f, (distance - 14.0f) / 2.0f);

                // Smooth fadeout when conversation ended
                float fadeAlpha = 1.0f;
                if (b.isEnding && b.lingerRemaining <= 0f)
                {
                    fadeAlpha = Mathf.Clamp01(b.fadeRemaining / DialogueBubble.FadeDuration);
                }

                float finalAlpha = distanceAlpha * fadeAlpha;
                if (finalAlpha <= 0.01f)
                    continue;

                // Dynamic speech bubble dimensions
                float bubbleWidth = Mathf.Clamp(280f, 200f, Screen.width * 0.45f);
                GUIContent content = new GUIContent(b.text);
                float textHeight = bubbleTextStyle.CalcHeight(content, bubbleWidth - 16f);
                float totalHeight = textHeight + 28f;

                float rx = screenPos.x - (bubbleWidth * 0.5f);
                float ry = Screen.height - screenPos.y - totalHeight - 10f;
                Rect bubbleRect = new Rect(rx, ry, bubbleWidth, totalHeight);

                // Bubble box styling
                GUI.color = new Color(1.0f, 1.0f, 1.0f, 0.94f * finalAlpha);
                GUI.Box(bubbleRect, GUIContent.none, DarkFantasyPixelArtTheme.SpeechBubbleBoxStyle);

                // Speaker Header styling
                if (b.speakerType == 0)
                    bubbleHeaderStyle.normal.textColor = new Color(1.0f, 0.85f, 0.42f, finalAlpha); // Gold for players
                else
                    bubbleHeaderStyle.normal.textColor = new Color(0.55f, 0.90f, 0.85f, finalAlpha); // Arcane teal for NPCs

                Rect headerRect = new Rect(bubbleRect.x + 8f, bubbleRect.y + 4f, bubbleWidth - 16f, 18f);
                GUI.color = Color.white;
                GUI.Label(headerRect, $"[{b.speakerName}]", bubbleHeaderStyle);

                // Spoken text styling
                bubbleTextStyle.normal.textColor = new Color(0.95f, 0.90f, 0.78f, finalAlpha);
                Rect textRect = new Rect(bubbleRect.x + 8f, bubbleRect.y + 22f, bubbleWidth - 16f, textHeight + 4f);
                GUI.Label(textRect, b.text, bubbleTextStyle);
            }

            GUI.color = prevGuiColor;
            GUI.contentColor = prevContentColor;
        }

        #endregion

        #region Town Population Synchronization

        /// <summary>
        /// Synchronizes wandering civilian town NPCs (PopulationManager) from Server to Clients.
        /// </summary>
        private void SyncTownPopulation(float dt)
        {
            populationSyncTimer += dt;
            if (populationSyncTimer < PopulationSyncInterval)
                return;

            populationSyncTimer = 0f;

            if (GameManager.Instance == null || GameManager.Instance.StreamingWorld == null)
                return;

            DaggerfallLocation dfLoc = GameManager.Instance.StreamingWorld.CurrentPlayerLocationObject;
            PopulationManager popMgr = dfLoc != null ? dfLoc.GetComponent<PopulationManager>() : null;
            if (popMgr == null)
            {
                popMgr = FindObjectOfType<PopulationManager>();
                if (popMgr != null)
                {
                    dfLoc = popMgr.GetComponent<DaggerfallLocation>();
                }
            }
            if (popMgr == null || popMgr.PopulationPool == null)
                return;

            int poolCount = popMgr.PopulationPool.Count;
            if (poolCount == 0)
                return;

            List<CivilianStateDTO> dtoList = new List<CivilianStateDTO>();
            for (int i = 0; i < poolCount; i++)
            {
                var item = popMgr.PopulationPool[i];
                if (item.npc == null)
                    continue;

                bool isActive = item.active && item.npc.gameObject.activeSelf;
                bool isIdle = item.npc.Motor != null && item.npc.Motor.MobileAsset != null && item.npc.Motor.MobileAsset.IsIdle;
                int moves = item.npc.Motor != null ? item.npc.Motor.MoveCount : 0;

                dtoList.Add(new CivilianStateDTO
                {
                    poolIndex = i,
                    active = isActive,
                    race = (byte)item.npc.Race,
                    gender = (byte)item.npc.Gender,
                    outfitVariant = (byte)item.npc.PersonOutfitVariant,
                    faceRecordId = item.npc.PersonFaceRecordId,
                    isGuard = item.npc.IsGuard,
                    nameNPC = item.npc.NameNPC ?? string.Empty,
                    position = ToWirePosition(item.npc.transform.position, false),
                    yaw = item.npc.transform.eulerAngles.y,
                    isIdle = isIdle,
                    moveCount = moves
                });
            }

            if (dtoList.Count > 0)
            {
                MsgPopulationSync msg = new MsgPopulationSync
                {
                    mapID = dfLoc.Summary.MapID,
                    civilians = dtoList.ToArray()
                };
                NetworkServer.SendToAll(msg);
            }
        }

        /// <summary>
        /// Authoritatively deactivates an NPC in the host's PopulationManager pool so it doesn't revive on clients.
        /// </summary>
        public void DeactivateAuthoritativeCivilian(int poolIndex, int mapID, Vector3 crimePos = default)
        {
            if (GameManager.Instance == null || GameManager.Instance.StreamingWorld == null)
                return;

            DaggerfallLocation dfLoc = GameManager.Instance.StreamingWorld.CurrentPlayerLocationObject;
            PopulationManager popMgr = null;
            if (dfLoc != null && (mapID == 0 || dfLoc.Summary.MapID == mapID))
            {
                popMgr = dfLoc.GetComponent<PopulationManager>();
            }

            if (popMgr == null)
            {
                PopulationManager[] managers = FindObjectsOfType<PopulationManager>();
                for (int i = 0; i < managers.Length; i++)
                {
                    DaggerfallLocation loc = managers[i].GetComponent<DaggerfallLocation>();
                    if (loc != null && (mapID == 0 || loc.Summary.MapID == mapID))
                    {
                        popMgr = managers[i];
                        break;
                    }
                }
                if (popMgr == null && managers.Length > 0)
                {
                    popMgr = managers[0];
                }
            }

            if (popMgr == null || popMgr.PopulationPool == null)
                return;

            // Proximity fallback if poolIndex was not resolved on client
            if (poolIndex < 0 && crimePos != default)
            {
                float bestDist = 12.0f;
                for (int i = 0; i < popMgr.PopulationPool.Count; i++)
                {
                    var item = popMgr.PopulationPool[i];
                    if (item.active && item.npc != null)
                    {
                        float d = Vector3.Distance(item.npc.transform.position, crimePos);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            poolIndex = i;
                        }
                    }
                }
            }

            if (poolIndex >= 0 && poolIndex < popMgr.PopulationPool.Count)
            {
                var poolItem = popMgr.PopulationPool[poolIndex];
                if (poolItem.npc != null)
                {
                    if (poolItem.npc.Motor != null)
                        poolItem.npc.Motor.gameObject.SetActive(false);
                    poolItem.npc.gameObject.SetActive(false);
                }
                poolItem.active = false;
                poolItem.scheduleEnable = false;
                poolItem.scheduleRecycle = false;
                poolItem.isDead = true;
                popMgr.PopulationPool[poolIndex] = poolItem;
                LogNetwork($"[DFU Population] Authoritatively deactivated civilian poolIndex={poolIndex} mapID={mapID}");

                // Force an immediate population sync broadcast so clients don't wait for timer
                populationSyncTimer = PopulationSyncInterval + 1f;
                SyncTownPopulation(0f);
            }
        }

        /// <summary>
        /// Client receives authoritative civilian state from Server and updates local PopulationManager pool.
        /// </summary>
        private void OnClientReceivePopulationSync(MsgPopulationSync msg)
        {
            if (NetworkSession.IsHost)
                return;

            if (GameManager.Instance == null || GameManager.Instance.StreamingWorld == null)
                return;

            DaggerfallLocation dfLoc = GameManager.Instance.StreamingWorld.CurrentPlayerLocationObject;
            PopulationManager popMgr = null;
            if (dfLoc != null && dfLoc.Summary.MapID == msg.mapID)
            {
                popMgr = dfLoc.GetComponent<PopulationManager>();
            }
            if (popMgr == null)
            {
                PopulationManager[] managers = FindObjectsOfType<PopulationManager>();
                for (int m = 0; m < managers.Length; m++)
                {
                    DaggerfallLocation loc = managers[m].GetComponent<DaggerfallLocation>();
                    if (loc != null && (msg.mapID == 0 || loc.Summary.MapID == msg.mapID))
                    {
                        popMgr = managers[m];
                        break;
                    }
                }
                if (popMgr == null && managers.Length > 0)
                {
                    popMgr = managers[0];
                }
            }
            if (popMgr == null || msg.civilians == null)
                return;

            for (int i = 0; i < msg.civilians.Length; i++)
            {
                CivilianStateDTO civ = msg.civilians[i];

                // Ensure population pool has enough items up to civ.poolIndex
                while (popMgr.PopulationPool.Count <= civ.poolIndex)
                {
                    int created = popMgr.CreateNewPoolItem();
                    if (created == -1)
                        break;
                }

                if (civ.poolIndex < 0 || civ.poolIndex >= popMgr.PopulationPool.Count)
                    continue;

                var poolItem = popMgr.PopulationPool[civ.poolIndex];
                if (poolItem.npc == null)
                    continue;

                poolItem.npc.PopulationPoolIndex = civ.poolIndex;

                // Client-side dead guard: if this civilian was killed locally, never revive it!
                if (clientLocallyKilledCivilians.Contains(civ.poolIndex))
                {
                    if (poolItem.npc.gameObject.activeSelf)
                    {
                        if (poolItem.npc.Motor != null)
                            poolItem.npc.Motor.gameObject.SetActive(false);
                        poolItem.npc.gameObject.SetActive(false);
                        poolItem.active = false;
                        popMgr.PopulationPool[civ.poolIndex] = poolItem;
                    }
                    continue;
                }

                if (civ.active)
                {
                    if (!poolItem.npc.gameObject.activeSelf)
                    {
                        poolItem.npc.gameObject.SetActive(true);
                        poolItem.active = true;
                        poolItem.scheduleEnable = false;
                        poolItem.scheduleRecycle = false;
                    }

                    if (poolItem.npc.Motor != null)
                    {
                        poolItem.npc.Motor.isClientProxy = true;
                        Vector3 localCivPos = FromWirePosition(civ.position, false);
                        poolItem.npc.Motor.SetNetworkTarget(localCivPos, civ.yaw, civ.isIdle, civ.moveCount);
                    }

                    // Synchronize identity and appearance whenever any attribute differs
                    if (poolItem.npc.NameNPC != civ.nameNPC ||
                        poolItem.npc.PersonFaceRecordId != civ.faceRecordId ||
                        poolItem.npc.Gender != (Genders)civ.gender ||
                        poolItem.npc.Race != (Races)civ.race ||
                        poolItem.npc.PersonOutfitVariant != civ.outfitVariant ||
                        poolItem.npc.IsGuard != civ.isGuard)
                    {
                        poolItem.npc.ApplyNetworkPerson((Races)civ.race, (Genders)civ.gender, civ.outfitVariant, civ.isGuard, civ.faceRecordId, civ.nameNPC);
                    }

                    if (poolItem.npc.Asset != null)
                    {
                        MeshRenderer mr = poolItem.npc.Asset.GetComponent<MeshRenderer>();
                        if (mr != null)
                        {
                            mr.enabled = (civ.moveCount > 0);
                        }
                    }

                    popMgr.PopulationPool[civ.poolIndex] = poolItem;
                }
                else
                {
                    if (poolItem.npc.gameObject.activeSelf)
                    {
                        poolItem.npc.gameObject.SetActive(false);
                        poolItem.active = false;
                        poolItem.scheduleEnable = false;
                        poolItem.scheduleRecycle = false;
                        popMgr.PopulationPool[civ.poolIndex] = poolItem;
                    }
                }
            }
        }

        #endregion

        #region Magic & PvP Synchronization

        /// <summary>
        /// Configures PvP Friendly Fire permission and broadcasts state to all peers.
        /// </summary>
        public void SetPvpAllowed(bool allowed)
        {
            isPvpAllowed = allowed;
            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(new MsgPvpStateSync { isPvpAllowed = allowed });
            }
            DaggerfallUI.AddHUDText($"[PvP] Friendly Fire is now {(allowed ? "ENABLED" : "DISABLED")}.");
        }

        /// <summary>
        /// Checks if a single effect key represents an offensive or harmful action.
        /// </summary>
        public static bool IsHarmfulEffect(string effectKey)
        {
            if (string.IsNullOrEmpty(effectKey))
                return false;

            if (effectKey.StartsWith("Damage") ||
                effectKey.StartsWith("Drain") ||
                effectKey.StartsWith("ContinuousDamage") ||
                effectKey.StartsWith("Transfer") ||
                effectKey.Equals("Paralyze", StringComparison.OrdinalIgnoreCase) ||
                effectKey.Equals("Silence", StringComparison.OrdinalIgnoreCase) ||
                effectKey.Equals("Disintegrate", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (GameManager.Instance != null && GameManager.Instance.EntityEffectBroker != null)
            {
                IEntityEffect template = GameManager.Instance.EntityEffectBroker.GetEffectTemplate(effectKey);
                if (template != null && template.Properties.MagicSkill == DFCareer.MagicSkills.Destruction)
                    return true;
            }

            return false;
        }

        /// <summary>
        /// Checks if any effect within the bundle is harmful.
        /// </summary>
        public static bool IsHarmfulBundle(EffectBundleSettings settings)
        {
            if (settings.Effects == null || settings.Effects.Length == 0)
                return false;

            for (int i = 0; i < settings.Effects.Length; i++)
            {
                if (IsHarmfulEffect(settings.Effects[i].Key))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Broadcasts local player's spellcast to peers for projectile, audio, and animation replication.
        /// </summary>
        public void BroadcastLocalSpellCast(EntityEffectBundle readySpell)
        {
            if (readySpell == null || !NetworkSession.IsActive)
                return;

            Vector3 origin = GameManager.Instance.MainCamera != null
                ? GameManager.Instance.MainCamera.transform.position
                : (GameManager.Instance.PlayerObject != null ? GameManager.Instance.PlayerObject.transform.position + Vector3.up * 1.5f : Vector3.zero);
            Vector3 dir = GameManager.Instance.MainCamera != null ? GameManager.Instance.MainCamera.transform.forward : Vector3.forward;

            bool isInside = GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside;
            MsgCastSpell msg = new MsgCastSpell
            {
                casterConnectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                casterName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player",
                spellName = readySpell.Settings.Name,
                elementType = readySpell.Settings.ElementType,
                targetType = readySpell.Settings.TargetType,
                origin = ToWirePosition(origin, isInside),
                direction = dir,
                movementSpeed = 0f
            };

            SendCastSpellMessage(msg);
        }

        /// <summary>
        /// Broadcasts a directly instantiated player DaggerfallMissile (such as Dragon Rider fireballs)
        /// so all remote peers see the projectile fly and explode in real time.
        /// </summary>
        public void BroadcastLocalSpellMissile(DaggerfallMissile missile, Vector3 origin, Vector3 direction)
        {
            if (missile == null || !NetworkSession.IsActive)
                return;

            bool isInside = GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside;
            string spellName = (missile.Payload != null && !string.IsNullOrEmpty(missile.Payload.Settings.Name))
                ? missile.Payload.Settings.Name
                : "Spell Missile";

            MsgCastSpell msg = new MsgCastSpell
            {
                casterConnectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                casterName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player",
                spellName = spellName,
                elementType = missile.ElementType != ElementTypes.None ? missile.ElementType : ElementTypes.Fire,
                targetType = missile.TargetType != TargetTypes.None ? missile.TargetType : TargetTypes.AreaAtRange,
                origin = ToWirePosition(origin, isInside),
                direction = direction != Vector3.zero ? direction.normalized : Vector3.forward,
                movementSpeed = missile.MovementSpeed
            };

            SendCastSpellMessage(msg);
        }

        private void SendCastSpellMessage(MsgCastSpell msg)
        {
            if (NetworkServer.active)
            {
                foreach (var kvp in NetworkServer.connections)
                {
                    if (kvp.Value != null && kvp.Value.isReady)
                    {
                        kvp.Value.Send(msg);
                    }
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        /// <summary>
        /// Forwards a Client's ranged spell or dragon breath hit on a Host-owned enemy to the Server.
        /// </summary>
        public void SendRangedSpellHitToServer(ulong targetEntityId, Vector3 hitPos, Vector3 hitDir, int damage)
        {
            if (!NetworkClient.isConnected || NetworkSession.IsHost || targetEntityId == 0 || damage <= 0)
                return;

            NetworkClient.Send(new MsgAttackEntity
            {
                entityId = targetEntityId,
                hitPosition = hitPos,
                hitDirection = hitDir,
                weaponType = -1, // Ranged elemental magic / dragon breath
                weaponMaterial = (int)WeaponMaterialTypes.Daedric,
                animTimeMs = 0,
                isEnemyFacingAway = false,
                damage = Mathf.Clamp(damage, 1, 150)
            });
        }

        private void OnServerReceiveCastSpell(NetworkConnection conn, MsgCastSpell msg)
        {
            try
            {
                msg.casterConnectionId = conn.connectionId;
                if (NetworkSession.IsHost)
                {
                    PlayRemoteSpellCastVisual(msg);
                }

                foreach (var kvp in NetworkServer.connections)
                {
                    if (kvp.Key != conn.connectionId && kvp.Value != null && kvp.Value.isReady)
                    {
                        kvp.Value.Send(msg);
                    }
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Magic] Error in OnServerReceiveCastSpell: {ex.Message}");
            }
        }

        private void OnClientReceiveCastSpell(MsgCastSpell msg)
        {
            try
            {
                if (NetworkSession.IsHost && msg.casterConnectionId == 0)
                    return;
                if (!NetworkSession.IsHost && msg.casterConnectionId == localConnectionId)
                    return;

                PlayRemoteSpellCastVisual(msg);
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Magic] Error in OnClientReceiveCastSpell: {ex.Message}");
            }
        }

        private void PlayRemoteSpellCastVisual(MsgCastSpell msg)
        {
            try
            {
                NativePlayerPuppet puppet = null;
                if (remotePlayerPuppets.TryGetValue(msg.casterConnectionId, out NativePlayerPuppet p))
                {
                    puppet = p;
                }

                if (puppet != null)
                {
                    puppet.TriggerCastAnimation();

                    try
                    {
                        if (GameManager.Instance.PlayerEffectManager != null && puppet.EntityBehaviour != null)
                        {
                            int soundId = GameManager.Instance.PlayerEffectManager.GetCastSoundID(msg.elementType);
                            GameManager.Instance.PlayerEffectManager.PlayCastSound(puppet.EntityBehaviour, soundId);
                        }
                    }
                    catch (Exception soundEx)
                    {
                        LogNetwork($"[DFU Magic] Non-fatal sound exception: {soundEx.Message}");
                    }
                }

                if (msg.targetType == TargetTypes.SingleTargetAtRange || msg.targetType == TargetTypes.AreaAtRange)
                {
                    if (GameManager.Instance.PlayerEffectManager != null)
                    {
                        ElementTypes elemType = msg.elementType != ElementTypes.None ? msg.elementType : ElementTypes.Magic;
                        DaggerfallMissile missile = GameManager.Instance.PlayerEffectManager.InstantiateSpellMissile(elemType);
                        if (missile != null)
                        {
                            missile.SuppressNetworkBroadcast = true;
                            missile.TargetType = msg.targetType;
                            missile.ElementType = elemType;
                            missile.Payload = null; // Visual only on remote peers
                            missile.Caster = puppet != null ? puppet.EntityBehaviour : null;
                            if (msg.movementSpeed > 0.1f)
                                missile.MovementSpeed = msg.movementSpeed;

                            bool localInside = GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside;
                            Vector3 spawnDir = msg.direction != Vector3.zero ? msg.direction.normalized : Vector3.forward;
                            Vector3 localOrigin = FromWirePosition(msg.origin, localInside);
                            Vector3 spawnPos = localOrigin + spawnDir * 1.2f;
                            missile.CustomAimPosition = spawnPos;
                            missile.CustomAimDirection = spawnDir;
                            missile.transform.position = spawnPos;

                            // Ensure billboard sprite animations are explicitly created immediately
                            missile.UseSpellBillboardAnims(0, false);

                            // Enlarge Dragon Rider breath fireballs & spawn lingering ground flames on impact
                            if (!string.IsNullOrEmpty(msg.spellName) && msg.spellName.StartsWith("Dragon ", StringComparison.OrdinalIgnoreCase))
                            {
                                missile.transform.localScale = Vector3.one * 2.2f;
                                DMModAbilitiesController.Instance?.TrackRemoteMissileForImpactFlames(missile.gameObject, elemType);
                            }

                            // Do NOT set isTrigger = true or isKinematic = true during flight! That stops the missile at frame 0.
                            // Ignore collisions with players/puppets so it flies cleanly without physical push
                            Collider col = missile.GetComponent<Collider>();
                            if (col != null)
                            {
                                col.isTrigger = false;
                                if (puppet != null)
                                {
                                    foreach (var c in puppet.GetComponentsInChildren<Collider>())
                                        if (c != null) Physics.IgnoreCollision(col, c, true);
                                }
                                if (GameManager.Instance.PlayerObject != null)
                                {
                                    foreach (var c in GameManager.Instance.PlayerObject.GetComponentsInChildren<Collider>())
                                        if (c != null) Physics.IgnoreCollision(col, c, true);
                                }
                                foreach (var puppetKvp in remotePlayerPuppets.Values)
                                {
                                    if (puppetKvp != null)
                                    {
                                        foreach (var c in puppetKvp.GetComponentsInChildren<Collider>())
                                            if (c != null) Physics.IgnoreCollision(col, c, true);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Magic] Error in PlayRemoteSpellCastVisual: {ex}");
            }
        }

        #region Arrow Projectile Synchronization

        public void BroadcastArrowShot(Vector3 origin, Vector3 direction, int arrowType)
        {
            if (!NetworkSession.IsActive)
                return;

            MsgArrowShot msg = new MsgArrowShot
            {
                shooterConnectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                origin = origin,
                direction = direction,
                arrowType = arrowType
            };

            if (NetworkServer.active)
            {
                foreach (var kvp in NetworkServer.connections)
                {
                    if (kvp.Value != null && kvp.Value.isReady)
                    {
                        kvp.Value.Send(msg);
                    }
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        public void BroadcastEnemyArrowShot(Vector3 origin, Vector3 direction)
        {
            if (!NetworkServer.active)
                return;

            MsgArrowShot msg = new MsgArrowShot
            {
                shooterConnectionId = -1,
                origin = origin,
                direction = direction,
                arrowType = 0
            };

            foreach (var kvp in NetworkServer.connections)
            {
                if (kvp.Value != null && kvp.Value.isReady)
                {
                    kvp.Value.Send(msg);
                }
            }
        }

        private void OnServerReceiveArrowShot(NetworkConnection conn, MsgArrowShot msg)
        {
            try
            {
                msg.shooterConnectionId = conn.connectionId;
                if (NetworkSession.IsHost)
                {
                    PlayRemoteArrowShotVisual(msg);
                }

                foreach (var kvp in NetworkServer.connections)
                {
                    if (kvp.Key != conn.connectionId && kvp.Value != null && kvp.Value.isReady)
                    {
                        kvp.Value.Send(msg);
                    }
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Arrow] Error in OnServerReceiveArrowShot: {ex.Message}");
            }
        }

        private void OnClientReceiveArrowShot(MsgArrowShot msg)
        {
            try
            {
                if (msg.shooterConnectionId == localConnectionId)
                    return;

                PlayRemoteArrowShotVisual(msg);
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Arrow] Error in OnClientReceiveArrowShot: {ex.Message}");
            }
        }

        private void PlayRemoteArrowShotVisual(MsgArrowShot msg)
        {
            try
            {
                NativePlayerPuppet puppet = null;
                if (msg.shooterConnectionId != -1 && remotePlayerPuppets.TryGetValue(msg.shooterConnectionId, out NativePlayerPuppet p))
                {
                    puppet = p;
                }

                if (puppet != null)
                {
                    puppet.TriggerAttackAnimation();
                }

                if (GameManager.Instance.WeaponManager != null && GameManager.Instance.WeaponManager.ArrowMissilePrefab != null)
                {
                    DaggerfallMissile arrow = Instantiate(GameManager.Instance.WeaponManager.ArrowMissilePrefab);
                    if (arrow != null)
                    {
                        Vector3 spawnDir = msg.direction != Vector3.zero ? msg.direction.normalized : Vector3.forward;
                        Vector3 spawnPos = msg.origin + spawnDir * 1.2f;
                        arrow.CustomAimPosition = spawnPos;
                        arrow.CustomAimDirection = spawnDir;
                        arrow.transform.position = spawnPos;
                        arrow.TargetType = TargetTypes.SingleTargetAtRange;
                        arrow.ElementType = ElementTypes.None;
                        arrow.IsArrow = true;
                        arrow.IsArrowSummoned = (msg.arrowType == 1);
                        arrow.Payload = null;
                        arrow.Caster = puppet != null ? puppet.EntityBehaviour : null;

                        Collider col = arrow.GetComponent<Collider>();
                        if (col != null)
                        {
                            col.isTrigger = false;
                            if (puppet != null)
                            {
                                foreach (var c in puppet.GetComponentsInChildren<Collider>())
                                    if (c != null) Physics.IgnoreCollision(col, c, true);
                            }
                            if (GameManager.Instance.PlayerObject != null)
                            {
                                foreach (var c in GameManager.Instance.PlayerObject.GetComponentsInChildren<Collider>())
                                    if (c != null) Physics.IgnoreCollision(col, c, true);
                            }
                            foreach (var puppetKvp in remotePlayerPuppets.Values)
                            {
                                if (puppetKvp != null)
                                {
                                    foreach (var c in puppetKvp.GetComponentsInChildren<Collider>())
                                        if (c != null) Physics.IgnoreCollision(col, c, true);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Arrow] Error in PlayRemoteArrowShotVisual: {ex.Message}");
            }
        }

        #endregion

        #region DM Spell Teaching System

        public void TeachDmSpellToTarget(int targetConnId, string spellName, int spellId = -1)
        {
            if (GameManager.Instance.EntityEffectBroker == null)
            {
                DaggerfallUI.AddHUDText("[DM Spell] EntityEffectBroker no disponible.");
                return;
            }

            SpellRecord.SpellRecordData spellData = new SpellRecord.SpellRecordData();
            bool found = false;

            if (spellId >= 0 && GameManager.Instance.EntityEffectBroker.GetClassicSpellRecord(spellId, out spellData))
            {
                found = true;
            }
            else
            {
                foreach (var s in GameManager.Instance.EntityEffectBroker.StandardSpells)
                {
                    if (string.Equals(s.spellName, spellName, StringComparison.OrdinalIgnoreCase) ||
                        s.spellName.IndexOf(spellName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        spellData = s;
                        found = true;
                        break;
                    }
                }
            }

            if (!found)
            {
                DaggerfallUI.AddHUDText($"[DM Spell] Hechizo '{spellName}' no encontrado.");
                return;
            }

            EffectBundleSettings bundle;
            if (!GameManager.Instance.EntityEffectBroker.ClassicSpellRecordDataToEffectBundleSettings(spellData, BundleTypes.Spell, out bundle))
            {
                DaggerfallUI.AddHUDText($"[DM Spell] Error al crear bundle para '{spellName}'.");
                return;
            }

            if (targetConnId == 0 || targetConnId == localConnectionId)
            {
                if (GameManager.Instance.PlayerEntity != null)
                {
                    GameManager.Instance.ItemHelper.AddSpellbookItem(GameManager.Instance.PlayerEntity);
                    GameManager.Instance.PlayerEntity.AddSpell(bundle);
                    DaggerfallUI.AddHUDText($"[DM Spell] Aprendiste '{bundle.Name}'. ¡Abre tu Spellbook (B)!");
                }
            }
            else
            {
                string json = SaveLoadManager.Serialize(typeof(EffectBundleSettings), bundle, false);
                MsgTeachSpell msg = new MsgTeachSpell
                {
                    targetConnectionId = targetConnId,
                    spellBundleJson = json
                };

                if (NetworkServer.active && NetworkServer.connections.TryGetValue(targetConnId, out NetworkConnectionToClient conn) && conn != null)
                {
                    conn.Send(msg);
                    string targetName = connectedPlayerProfiles.TryGetValue(targetConnId, out MsgPlayerProfile prof) ? prof.playerName : $"ID {targetConnId}";
                    DaggerfallUI.AddHUDText($"[DM Spell] Hechizo '{bundle.Name}' otorgado a {targetName}.");
                }
            }
        }

        private void OnClientReceiveTeachSpell(MsgTeachSpell msg)
        {
            try
            {
                if (GameManager.Instance.PlayerEntity == null)
                    return;

                EffectBundleSettings bundle = (EffectBundleSettings)SaveLoadManager.Deserialize(typeof(EffectBundleSettings), msg.spellBundleJson);
                if (bundle.Effects == null || bundle.Effects.Length == 0)
                    return;

                GameManager.Instance.ItemHelper.AddSpellbookItem(GameManager.Instance.PlayerEntity);
                GameManager.Instance.PlayerEntity.AddSpell(bundle);
                DaggerfallUI.AddHUDText($"[DM Magic] ¡El Dungeon Master te ha enseñado '{bundle.Name}'! (Pulsa 'B' para abrir tu Spellbook)");
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Magic] Error in OnClientReceiveTeachSpell: {ex.Message}");
            }
        }

        #endregion

        /// <summary>
        /// Sends a spell payload bundle to another player (beneficial or harmful if PvP enabled).
        /// </summary>
        public void SendSpellPayloadToPlayer(int targetConnId, EntityEffectBundle payload)
        {
            if (payload == null || payload.Settings.Effects == null || payload.Settings.Effects.Length == 0)
                return;

            bool isHarmful = IsHarmfulBundle(payload.Settings);
            if (isHarmful && !isPvpAllowed)
            {
                DaggerfallUI.AddHUDText("[PvP] Fuego amigo desactivado (net_pvp está en OFF).");
                return;
            }

            string json = SaveLoadManager.Serialize(typeof(EffectBundleSettings), payload.Settings, false);
            MsgApplySpellBundle msg = new MsgApplySpellBundle
            {
                targetConnectionId = targetConnId,
                casterConnectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                casterName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player",
                spellName = payload.Settings.Name,
                elementType = payload.Settings.ElementType,
                bundleSettingsJson = json,
                isHarmful = isHarmful
            };

            if (NetworkSession.IsHost)
            {
                if (targetConnId == 0)
                {
                    ApplyReceivedSpellBundle(msg);
                }
                else if (NetworkServer.connections.TryGetValue(targetConnId, out NetworkConnectionToClient conn) && conn != null && conn.isReady)
                {
                    conn.Send(msg);
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }
        }

        private void OnServerReceiveApplySpellBundle(NetworkConnection conn, MsgApplySpellBundle msg)
        {
            try
            {
                msg.casterConnectionId = conn.connectionId;
                if (msg.isHarmful && !isPvpAllowed)
                    return;

                if (msg.targetConnectionId == 0)
                {
                    ApplyReceivedSpellBundle(msg);
                }
                else if (NetworkServer.connections.TryGetValue(msg.targetConnectionId, out NetworkConnectionToClient targetConn) && targetConn != null && targetConn.isReady)
                {
                    targetConn.Send(msg);
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Magic] Error in OnServerReceiveApplySpellBundle: {ex.Message}");
            }
        }

        private void OnClientReceiveApplySpellBundle(MsgApplySpellBundle msg)
        {
            try
            {
                int myId = NetworkSession.IsHost ? 0 : localConnectionId;
                if (msg.targetConnectionId != myId)
                    return;

                ApplyReceivedSpellBundle(msg);
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Magic] Error in OnClientReceiveApplySpellBundle: {ex.Message}");
            }
        }

        private void ApplyReceivedSpellBundle(MsgApplySpellBundle msg)
        {
            if (string.IsNullOrEmpty(msg.bundleSettingsJson))
                return;

            if (msg.isHarmful && !isPvpAllowed)
                return;

            try
            {
                EffectBundleSettings settings = (EffectBundleSettings)SaveLoadManager.Deserialize(typeof(EffectBundleSettings), msg.bundleSettingsJson);
                if (settings.Effects == null || settings.Effects.Length == 0)
                    return;

                DaggerfallEntityBehaviour casterBehaviour = null;
                if (remotePlayerPuppets.TryGetValue(msg.casterConnectionId, out NativePlayerPuppet puppet) && puppet != null)
                {
                    casterBehaviour = puppet.EntityBehaviour;
                }

                EntityEffectBundle bundle = new EntityEffectBundle(settings, casterBehaviour);
                if (GameManager.Instance.PlayerEffectManager != null)
                {
                    GameManager.Instance.PlayerEffectManager.AssignBundle(bundle, AssignBundleFlags.ShowNonPlayerFailures);

                    if (msg.isHarmful)
                    {
                        DaggerfallUI.AddHUDText($"[PvP] Recibiste impacto mágico de {msg.casterName}: {msg.spellName}");
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText($"[Magia] {msg.casterName} aplicó sobre vos: {msg.spellName}");
                    }
                }
            }
            catch (Exception ex)
            {
                DaggerfallUnity.LogMessage($"[DFU Magic] Failed to apply received spell bundle: {ex.Message}", true);
            }
        }

        private void OnClientReceivePvpStateSync(MsgPvpStateSync msg)
        {
            isPvpAllowed = msg.isPvpAllowed;
            DaggerfallUI.AddHUDText($"[PvP] Friendly Fire is now {(isPvpAllowed ? "ENABLED" : "DISABLED")}.");
        }

        #endregion

        #region Phase 20: Cooperative Party Restoration, Shared Buffs & Non-Magical First Aid

        private float lastMedicalFirstAidTime = -60f;

        /// <summary>
        /// Finds an allied party puppet under the player's crosshair within maxDistance and minDot alignment.
        /// </summary>
        public NativePlayerPuppet GetPartyPuppetInCrosshair(float maxDistance = 2.0f, float minDot = 0.40f)
        {
            if (GameManager.Instance == null || GameManager.Instance.MainCamera == null)
                return null;

            Vector3 camPos = GameManager.Instance.MainCamera.transform.position;
            Vector3 camForward = GameManager.Instance.MainCamera.transform.forward;
            Vector3 playerPos = GameManager.Instance.PlayerObject != null ? GameManager.Instance.PlayerObject.transform.position : camPos;

            NativePlayerPuppet bestPuppet = null;
            float bestScore = float.MinValue;

            foreach (var kvp in remotePlayerPuppets)
            {
                NativePlayerPuppet puppet = kvp.Value;
                if (puppet == null || puppet.gameObject == null || !puppet.gameObject.activeInHierarchy)
                    continue;

                // Enforce strict proximity check (e.g. max 2 meters)
                float dist = Vector3.Distance(playerPos, puppet.transform.position);
                if (dist > maxDistance)
                    continue;

                Vector3 puppetTarget = puppet.transform.position + (puppet.IsDowned ? Vector3.up * 0.25f : Vector3.up * 0.9f);

                Vector3 toPuppet = (puppetTarget - camPos).normalized;
                float dot = Vector3.Dot(camForward, toPuppet);
                if (dot < minDot)
                    continue;

                float score = (maxDistance - dist) + (dot * 5.0f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPuppet = puppet;
                }
            }

            return bestPuppet;
        }

        /// <summary>
        /// Smart-Support Spell Adapter: Re-routes CasterOnly and AoE beneficial spells to allied party members.
        /// Returns true if the spell was authoritatively intercepted and handled, suppressing default self-only execution.
        /// </summary>
        public bool TryHandlePartySupportSpell(EntityEffectBundle spell)
        {
            if (spell == null || !NetworkSession.IsActive)
                return false;

            bool isHarmful = IsHarmfulBundle(spell.Settings);

            // 1. AoE Spells: AreaAroundCaster
            if (spell.Settings.TargetType == TargetTypes.AreaAroundCaster)
            {
                if (!isHarmful)
                {
                    ApplyAoESupportToParty(spell, 15f);
                    return false; // Return false so caster also executes AssignBundle(spell) locally!
                }
                else if (isHarmful && isPvpAllowed)
                {
                    ApplyAoEHarmfulToParty(spell, 15f);
                    return false;
                }
            }

            // 2. Targeted Support / Beneficial Spells (CasterOnly, ByTouch, or SingleTargetAtRange)
            if (!isHarmful || isPvpAllowed)
            {
                NativePlayerPuppet targetPuppet = GetPartyPuppetInCrosshair(2.0f, 0.40f);
                if (targetPuppet != null)
                {
                    SendSpellPayloadToPlayer(targetPuppet.connectionId, spell);
                    string myName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player";
                    DaggerfallUI.AddHUDText($"[Soporte] ¡Has lanzado '{spell.Settings.Name}' sobre {targetPuppet.playerName}!");
                    if (DMChatController.Instance != null)
                    {
                        DMChatController.Instance.AddLocalSystemMessage($"[Party] {myName} lanzó '{spell.Settings.Name}' sobre {targetPuppet.playerName}.");
                    }
                    return true; // Intercepted and routed!
                }
            }

            return false;
        }

        public void ApplyAoESupportToParty(EntityEffectBundle spell, float radius)
        {
            if (spell == null || GameManager.Instance.PlayerObject == null)
                return;

            Vector3 casterPos = GameManager.Instance.PlayerObject.transform.position;
            int buffedCount = 0;

            foreach (var kvp in remotePlayerPuppets)
            {
                NativePlayerPuppet puppet = kvp.Value;
                if (puppet == null || puppet.gameObject == null || !puppet.gameObject.activeInHierarchy)
                    continue;

                float dist = Vector3.Distance(casterPos, puppet.transform.position);
                if (dist <= radius)
                {
                    SendSpellPayloadToPlayer(puppet.connectionId, spell);
                    buffedCount++;
                }
            }

            if (buffedCount > 0)
            {
                DaggerfallUI.AddHUDText($"[Aura de Grupo] ¡Imbuiste a {buffedCount} aliados con {spell.Settings.Name}!");
                if (DMChatController.Instance != null)
                {
                    string myName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player";
                    DMChatController.Instance.AddLocalSystemMessage($"[Party] {myName} activó un aura de grupo: '{spell.Settings.Name}' ({buffedCount} aliados afectados).");
                }
            }
        }

        public void ApplyAoEHarmfulToParty(EntityEffectBundle spell, float radius)
        {
            if (spell == null || GameManager.Instance.PlayerObject == null || !isPvpAllowed)
                return;

            Vector3 casterPos = GameManager.Instance.PlayerObject.transform.position;
            foreach (var kvp in remotePlayerPuppets)
            {
                NativePlayerPuppet puppet = kvp.Value;
                if (puppet == null || puppet.gameObject == null || !puppet.gameObject.activeInHierarchy)
                    continue;

                float dist = Vector3.Distance(casterPos, puppet.transform.position);
                if (dist <= radius)
                {
                    SendSpellPayloadToPlayer(puppet.connectionId, spell);
                }
            }
        }

        public DaggerfallUnityItem FindStaminaPotionInInventory()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return null;

            var items = GameManager.Instance.PlayerEntity.Items;
            for (int i = 0; i < items.Count; i++)
            {
                DaggerfallUnityItem item = items.GetItem(i);
                if (item != null && (item.IsPotion || (!string.IsNullOrEmpty(item.shortName) && (item.shortName.IndexOf("stamina", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("fatigue", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("vigor", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("resistencia", StringComparison.OrdinalIgnoreCase) >= 0))))
                {
                    return item;
                }
            }
            return null;
        }

        public DaggerfallUnityItem FindCurePotionInInventory()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return null;

            var items = GameManager.Instance.PlayerEntity.Items;
            for (int i = 0; i < items.Count; i++)
            {
                DaggerfallUnityItem item = items.GetItem(i);
                if (item != null && (item.IsPotion || (!string.IsNullOrEmpty(item.shortName) && (item.shortName.IndexOf("cure", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("antidote", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("purif", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("veneno", StringComparison.OrdinalIgnoreCase) >= 0))))
                {
                    return item;
                }
            }
            return null;
        }

        public void SendPartySupportAction(int targetConnId, PartySupportActionType actionType, int amount, string desc)
        {
            string myName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Aliado";
            string targetName = "Aliado";
            if (remotePlayerPuppets.TryGetValue(targetConnId, out NativePlayerPuppet p) && p != null)
                targetName = p.playerName;

            MsgPartySupportAction msg = new MsgPartySupportAction
            {
                senderConnectionId = NetworkSession.IsHost ? 0 : localConnectionId,
                targetConnectionId = targetConnId,
                senderName = myName,
                targetName = targetName,
                actionType = actionType,
                amount = amount,
                actionDescription = desc
            };

            if (NetworkServer.active)
            {
                if (targetConnId == 0)
                {
                    ApplyReceivedPartySupportAction(msg);
                }
                else if (NetworkServer.connections.TryGetValue(targetConnId, out NetworkConnectionToClient conn) && conn != null && conn.isReady)
                {
                    conn.Send(msg);
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }

            DaggerfallUI.AddHUDText($"[Soporte] Aplicaste {desc} a {targetName}.");
            if (DMChatController.Instance != null)
            {
                DMChatController.Instance.AddLocalSystemMessage($"[Party] {myName} aplicó {desc} a {targetName}.");
            }
        }

        private void OnServerReceivePartySupportAction(NetworkConnection conn, MsgPartySupportAction msg)
        {
            try
            {
                msg.senderConnectionId = conn.connectionId;
                if (msg.targetConnectionId == 0)
                {
                    ApplyReceivedPartySupportAction(msg);
                }
                else if (NetworkServer.connections.TryGetValue(msg.targetConnectionId, out NetworkConnectionToClient targetConn) && targetConn != null && targetConn.isReady)
                {
                    targetConn.Send(msg);
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Support] Error in OnServerReceivePartySupportAction: {ex.Message}");
            }
        }

        private void OnClientReceivePartySupportAction(MsgPartySupportAction msg)
        {
            try
            {
                int myId = NetworkSession.IsHost ? 0 : localConnectionId;
                if (msg.targetConnectionId != myId)
                    return;

                ApplyReceivedPartySupportAction(msg);
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Support] Error in OnClientReceivePartySupportAction: {ex.Message}");
            }
        }

        private void ApplyReceivedPartySupportAction(MsgPartySupportAction msg)
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return;

            PlayerEntity player = GameManager.Instance.PlayerEntity;
            switch (msg.actionType)
            {
                case PartySupportActionType.HealingPotion:
                    player.IncreaseHealth(msg.amount > 0 ? msg.amount : 40);
                    DaggerfallUI.AddHUDText($"[Soporte] ¡{msg.senderName} te administró una poción de curación! (+{msg.amount} HP)");
                    break;
                case PartySupportActionType.StaminaPotion:
                    player.IncreaseFatigue(msg.amount > 0 ? msg.amount : 50, true);
                    DaggerfallUI.AddHUDText($"[Soporte] ¡{msg.senderName} te administró una poción de vigor! (+{msg.amount} Fatiga)");
                    break;
                case PartySupportActionType.CurePoisonPotion:
                    if (GameManager.Instance.PlayerEffectManager != null)
                    {
                        GameManager.Instance.PlayerEffectManager.CureAllPoisons();
                    }
                    DaggerfallUI.AddHUDText($"[Soporte] ¡{msg.senderName} te administró un antídoto contra el veneno!");
                    break;
                case PartySupportActionType.MedicalFirstAid:
                    player.IncreaseHealth(msg.amount > 0 ? msg.amount : 15);
                    player.IncreaseFatigue(35, true);
                    DaggerfallUI.AddHUDText($"[Médico] ¡{msg.senderName} te aplicó primeros auxilios! (+{msg.amount} HP, +35 Fatiga)");
                    break;
            }

            DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakePotion);
        }

        #endregion

        #region Pre-Game Multiplayer Lobby & Mod Compatibility Verification

        public readonly Dictionary<int, LobbyPlayerDTO> serverLobbyPlayers = new Dictionary<int, LobbyPlayerDTO>();
        public LobbyRosterBundle currentLobbyRoster = new LobbyRosterBundle();
        public event Action OnLobbyRosterUpdatedEvent;
        private float lobbyHeartbeatTimer = 0f;

        // Local player's selected character & lobby state
        public bool localLobbyIsDm = false;
        public int localLobbySelectionMode = 0; // 0 = None, 1 = New Character, 2 = Saved Character
        public int localLobbySaveKey = -1;
        public string localLobbyCharacterName = "";
        public string localLobbyPlayerName
        {
            get => PlayerPrefs.GetString("DFU_LastPlayerName", "");
            set => PlayerPrefs.SetString("DFU_LastPlayerName", value ?? "");
        }
        public string localLobbyRaceName = "";
        public string localLobbyClassName = "";
        public int localLobbyLevel = 1;
        public bool localLobbyIsReady = false;
        public bool isCreatingCharacterForLobby = false;
        public Player.CharacterDocument pendingLobbyCharacterDocument = null;

        // Host/DM Campaign mode & exterior starting locations for New Campaigns
        public CampaignStartConfigDTO lobbyCampaignConfig = new CampaignStartConfigDTO();
        internal CampaignSpawnAssignmentDTO pendingNewCampaignSpawnAfterLoad = null;

        /// <summary>
        /// Collects all currently enabled .dfmod filenames on this machine.
        /// </summary>
        public string[] GetLocalActiveModList()
        {
            List<string> modList = new List<string>();
            if (DaggerfallWorkshop.Game.Utility.ModSupport.ModManager.Instance != null &&
                DaggerfallWorkshop.Game.Utility.ModSupport.ModManager.Instance.Mods != null)
            {
                foreach (var mod in DaggerfallWorkshop.Game.Utility.ModSupport.ModManager.Instance.Mods)
                {
                    if (mod != null && mod.Enabled && !string.IsNullOrEmpty(mod.FileName))
                    {
                        modList.Add($"{mod.FileName} ({mod.ModInfo?.ModVersion ?? "1.0"})");
                    }
                }
            }
            return modList.ToArray();
        }

        public void InitializeServerLobbyHost()
        {
            serverLobbyPlayers.Clear();
            pendingArrestPrompts.Clear();
            string[] hostMods = GetLocalActiveModList();

            string pName = PlayerPrefs.GetString("DFU_LastPlayerName", "Host / DM");
            if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null && !string.IsNullOrEmpty(GameManager.Instance.PlayerEntity.Name))
                pName = GameManager.Instance.PlayerEntity.Name;

            LobbyPlayerDTO hostDto = new LobbyPlayerDTO
            {
                connectionId = 0,
                playerName = pName,
                isHost = true,
                isDm = localLobbyIsDm,
                selectionMode = localLobbySelectionMode,
                saveKey = localLobbySaveKey,
                characterName = localLobbyCharacterName,
                raceName = localLobbyRaceName,
                className = localLobbyClassName,
                level = localLobbyLevel,
                isReady = localLobbyIsReady,
                modsCompatible = true,
                modMismatchSummary = "Anfitrión (Base de referencia)",
                activeMods = hostMods
            };

            serverLobbyPlayers[0] = hostDto;
            BroadcastLobbyState();
        }

        public void SendLocalLobbyUpdate()
        {
            SendLocalLobbyUpdate(includeManifestReport: true);
        }

        public void SendLocalLobbyUpdate(bool includeManifestReport)
        {
            string pName = PlayerPrefs.GetString("DFU_LastPlayerName", "Adventurer");
            if (!string.IsNullOrEmpty(localLobbyCharacterName))
                pName = localLobbyCharacterName;
            else if (GameManager.Instance != null && GameManager.Instance.PlayerEntity != null && !string.IsNullOrEmpty(GameManager.Instance.PlayerEntity.Name))
                pName = GameManager.Instance.PlayerEntity.Name;

            string[] localMods = GetLocalActiveModList();

            if (NetworkServer.active)
            {
                // Update Host entry directly
                if (!serverLobbyPlayers.TryGetValue(0, out LobbyPlayerDTO hostDto))
                {
                    hostDto = new LobbyPlayerDTO { connectionId = 0, isHost = true };
                    serverLobbyPlayers[0] = hostDto;
                }
                hostDto.playerName = pName;
                hostDto.isDm = localLobbyIsDm;
                hostDto.selectionMode = localLobbySelectionMode;
                hostDto.saveKey = localLobbySaveKey;
                hostDto.characterName = localLobbyCharacterName;
                hostDto.raceName = localLobbyRaceName;
                hostDto.className = localLobbyClassName;
                hostDto.level = localLobbyLevel;
                hostDto.isReady = localLobbyIsReady;
                hostDto.modsCompatible = true;
                hostDto.modMismatchSummary = "Anfitrión (Base de referencia)";
                hostDto.activeMods = localMods;

                BroadcastLobbyState();
            }
            else if (NetworkClient.isConnected)
            {
                MsgLobbyClientUpdate updateMsg = new MsgLobbyClientUpdate
                {
                    playerName = pName,
                    isDm = localLobbyIsDm,
                    selectionMode = localLobbySelectionMode,
                    saveKey = localLobbySaveKey,
                    characterName = localLobbyCharacterName,
                    raceName = localLobbyRaceName,
                    className = localLobbyClassName,
                    level = localLobbyLevel,
                    isReady = localLobbyIsReady,
                    activeModsJson = string.Join("|", localMods)
                };
                NetworkClient.Send(updateMsg);
                if (includeManifestReport)
                {
                    LogNetwork($"[DFU Lobby] Client sent lobby update: Name='{pName}', Mode={localLobbySelectionMode}, Ready={localLobbyIsReady}, Mods={localMods.Length}");
                    DFUModSyncController.Instance?.SendClientManifestReport();
                }
            }
        }

        private void OnServerReceiveLobbyClientUpdate(NetworkConnection conn, MsgLobbyClientUpdate msg)
        {
            if (conn == null) return;

            string[] clientMods = string.IsNullOrEmpty(msg.activeModsJson)
                ? new string[0]
                : msg.activeModsJson.Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);

            bool isCompat;
            string summary;
            if (DFUModSyncController.Instance != null &&
                DFUModSyncController.Instance.TryGetVerifiedClientParity(conn.connectionId, out bool shaMatch, out string shaSummary))
            {
                isCompat = shaMatch;
                summary = shaSummary;
            }
            else
            {
                string[] hostMods = GetLocalActiveModList();
                EvaluateModCompatibility(hostMods, clientMods, out isCompat, out summary);
            }

            LogNetwork($"[DFU Lobby] Server received client update from conn {conn.connectionId}: Name='{msg.playerName}', Mode={msg.selectionMode}, Ready={msg.isReady}, ModsCount={clientMods.Length}");

            LobbyPlayerDTO dto = new LobbyPlayerDTO
            {
                connectionId = conn.connectionId,
                playerName = string.IsNullOrEmpty(msg.playerName) ? $"Jugador #{conn.connectionId}" : msg.playerName,
                isHost = false,
                isDm = msg.isDm,
                selectionMode = msg.selectionMode,
                saveKey = msg.saveKey,
                characterName = msg.characterName,
                raceName = msg.raceName,
                className = msg.className,
                level = msg.level,
                isReady = msg.isReady,
                modsCompatible = isCompat,
                modMismatchSummary = summary,
                activeMods = clientMods
            };

            serverLobbyPlayers[conn.connectionId] = dto;

            // Also keep connectedPlayerProfiles updated with chosen character details
            if (connectedPlayerProfiles.TryGetValue(conn.connectionId, out MsgPlayerProfile prof))
            {
                if (!string.IsNullOrEmpty(msg.characterName))
                    prof.playerName = msg.characterName;
                if (!string.IsNullOrEmpty(msg.raceName))
                    prof.raceName = msg.raceName;
                if (!string.IsNullOrEmpty(msg.className))
                    prof.careerName = msg.className;
                connectedPlayerProfiles[conn.connectionId] = prof;
            }

            BroadcastLobbyState();
        }

        private void EvaluateModCompatibility(string[] hostMods, string[] clientMods, out bool compatible, out string summary)
        {
            HashSet<string> hostSet = new HashSet<string>(hostMods ?? new string[0], StringComparer.OrdinalIgnoreCase);
            HashSet<string> clientSet = new HashSet<string>(clientMods ?? new string[0], StringComparer.OrdinalIgnoreCase);

            List<string> missing = new List<string>();
            List<string> extra = new List<string>();

            foreach (string hm in hostSet)
            {
                if (!clientSet.Contains(hm))
                    missing.Add(hm);
            }
            foreach (string cm in clientSet)
            {
                if (!hostSet.Contains(cm))
                    extra.Add(cm);
            }

            if (missing.Count == 0 && extra.Count == 0)
            {
                compatible = true;
                summary = $"OK ({hostSet.Count} mods sincronizados)";
            }
            else
            {
                compatible = false;
                List<string> parts = new List<string>();
                if (missing.Count > 0)
                    parts.Add($"Faltan {missing.Count}: {string.Join(", ", missing.ToArray())}");
                if (extra.Count > 0)
                    parts.Add($"Extra {extra.Count}: {string.Join(", ", extra.ToArray())}");
                summary = string.Join(" | ", parts.ToArray());
            }
        }

        public void BroadcastLobbyState()
        {
            if (!NetworkServer.active)
                return;

            if (lobbyCampaignConfig == null)
                lobbyCampaignConfig = new CampaignStartConfigDTO();

            LobbyRosterBundle bundle = new LobbyRosterBundle
            {
                sessionMode = localLobbySelectionMode,
                hostRequiredMods = GetLocalActiveModList(),
                players = new List<LobbyPlayerDTO>(serverLobbyPlayers.Values),
                campaignConfig = lobbyCampaignConfig
            };

            currentLobbyRoster = bundle;
            string json = SaveLoadManager.Serialize(typeof(LobbyRosterBundle), bundle, false);
            NetworkServer.SendToAll(new MsgLobbyStateSync { rosterBundleJson = json });
            LogNetwork($"[DFU Lobby] Broadcasted lobby state to {serverLobbyPlayers.Count} player(s). Active clients: {connectedClients.Count}");
            OnLobbyRosterUpdatedEvent?.Invoke();
        }

        private void OnClientReceiveLobbyStateSync(MsgLobbyStateSync msg)
        {
            if (string.IsNullOrEmpty(msg.rosterBundleJson))
                return;

            try
            {
                LobbyRosterBundle bundle = SaveLoadManager.Deserialize(typeof(LobbyRosterBundle), msg.rosterBundleJson) as LobbyRosterBundle;
                if (bundle != null)
                {
                    currentLobbyRoster = bundle;
                    if (!NetworkServer.active && bundle.campaignConfig != null)
                        lobbyCampaignConfig = bundle.campaignConfig;
                    LogNetwork($"[DFU Lobby] Client received LobbyRosterBundle with {bundle.players.Count} player(s).");
                    OnLobbyRosterUpdatedEvent?.Invoke();
                }
            }
            catch (Exception ex)
            {
                LogNetwork($"[DFU Lobby] Error deserializing LobbyRosterBundle: {ex.Message}");
            }
        }

        public bool AreAllLobbyPlayersReady(out int dominantMode)
        {
            dominantMode = localLobbySelectionMode;
            if (currentLobbyRoster == null || currentLobbyRoster.players == null || currentLobbyRoster.players.Count == 0)
                return false;

            foreach (var p in currentLobbyRoster.players)
            {
                if (!p.isReady || p.selectionMode == 0 || !p.modsCompatible)
                    return false;
            }
            return true;
        }

        public void SetHostCampaignConfig(CampaignStartConfigDTO config)
        {
            if (config == null)
                return;
            lobbyCampaignConfig = config;
            if (NetworkServer.active)
                BroadcastLobbyState();
        }

        private bool IsLobbyPlayerNewCharacter(int connId)
        {
            if (currentLobbyRoster != null && currentLobbyRoster.players != null)
            {
                for (int i = 0; i < currentLobbyRoster.players.Count; i++)
                {
                    LobbyPlayerDTO p = currentLobbyRoster.players[i];
                    if (p != null && p.connectionId == connId)
                        return p.selectionMode == 1;
                }
            }

            int myConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (connId == myConnId)
                return localLobbySelectionMode == 1;

            return false;
        }

        public CampaignSpawnAssignmentDTO ResolveSpawnAssignmentForConnection(CampaignStartConfigDTO cfg, int connId)
        {
            if (cfg == null)
                return null;

            bool isNewChar = IsLobbyPlayerNewCharacter(connId);

            // Per-character mode: allow mixing Map Town and Savegame location per player
            if (!cfg.sameLocationForAll && cfg.perPlayerSpawns != null)
            {
                foreach (var sp in cfg.perPlayerSpawns)
                {
                    if (sp != null && sp.connectionId == connId)
                    {
                        if (sp.useSaveLocation && !isNewChar)
                            return null;
                        if (sp.mapPixelX != 0 || sp.mapPixelY != 0)
                            return sp;
                    }
                }
            }

            // Shared mode (or fallback for players not yet listed in perPlayerSpawns)
            if (cfg.sameLocationForAll)
            {
                if (cfg.sharedSpawn != null && cfg.sharedSpawn.useSaveLocation && !isNewChar)
                    return null;
                if (cfg.campaignMode == 2 && (cfg.sharedSpawn == null || cfg.sharedSpawn.useSaveLocation) && !isNewChar)
                    return null;
                if (cfg.sharedSpawn != null && (cfg.sharedSpawn.mapPixelX != 0 || cfg.sharedSpawn.mapPixelY != 0))
                    return cfg.sharedSpawn;
                return null;
            }

            if (cfg.campaignMode == 2 && !isNewChar)
                return null;

            if (cfg.sharedSpawn != null && (!cfg.sharedSpawn.useSaveLocation || isNewChar) && (cfg.sharedSpawn.mapPixelX != 0 || cfg.sharedSpawn.mapPixelY != 0))
                return cfg.sharedSpawn;

            return null;
        }

        public void HostLaunchLobbySession()
        {
            if (!NetworkServer.active)
                return;

            try
            {
                DFUModSyncController.Instance?.BroadcastHostModSettings(onlyUnsynced: true);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[DFU Lobby] BroadcastHostModSettings failed during launch (continuing launch): {ex}");
            }

            if (lobbyCampaignConfig == null)
                lobbyCampaignConfig = new CampaignStartConfigDTO();

            int launchMode = localLobbySelectionMode != 0 ? localLobbySelectionMode : 2;
            string cfgJson = SaveLoadManager.Serialize(typeof(CampaignStartConfigDTO), lobbyCampaignConfig, false);

            NetworkServer.SendToAll(new MsgLobbyLaunchSession
            {
                sessionMode = launchMode,
                hostSaveKey = localLobbySaveKey,
                campaignMode = lobbyCampaignConfig.campaignMode,
                campaignConfigJson = cfgJson
            });
        }

        private void OnClientReceiveLobbyLaunchSession(MsgLobbyLaunchSession msg)
        {
            CampaignStartConfigDTO cfg = lobbyCampaignConfig;
            if (!string.IsNullOrEmpty(msg.campaignConfigJson))
            {
                try
                {
                    CampaignStartConfigDTO parsed = SaveLoadManager.Deserialize(typeof(CampaignStartConfigDTO), msg.campaignConfigJson) as CampaignStartConfigDTO;
                    if (parsed != null)
                        cfg = parsed;
                }
                catch (Exception ex)
                {
                    LogNetwork($"[DFU Lobby] Failed parsing CampaignStartConfigDTO: {ex.Message}");
                }
            }

            int myConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            CampaignSpawnAssignmentDTO mySpawn = ResolveSpawnAssignmentForConnection(cfg, myConnId);
            bool applyMapSpawn = mySpawn != null
                && (!mySpawn.useSaveLocation || localLobbySelectionMode == 1)
                && (mySpawn.mapPixelX != 0 || mySpawn.mapPixelY != 0);
            int effectiveSpawnMode = applyMapSpawn ? 1 : 2;

            LogNetwork($"[DFU Lobby] Launching multiplayer session into 3D world (Mode={msg.sessionMode}, EffectiveSpawnMode={effectiveSpawnMode}, Spawn={(applyMapSpawn ? mySpawn.locationName : "Savegame/Default")})...");
            ExecuteLocalLobbyLaunch(effectiveSpawnMode, applyMapSpawn ? mySpawn : null);
        }

        public void ExecuteLocalLobbyLaunch()
        {
            ExecuteLocalLobbyLaunch(2, null);
        }

        public void ExecuteLocalLobbyLaunch(int campaignMode, CampaignSpawnAssignmentDTO assignedExteriorSpawn)
        {
            isCreatingCharacterForLobby = false;
            pendingNewCampaignSpawnAfterLoad = null;

            if (InputManager.Instance != null)
            {
                InputManager.Instance.ClearAllActions();
                InputManager.Instance.ToggleAutorun = false;
            }
            if (GameManager.Instance != null && GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.CancelMovement = true;
            }

            // Update local profile name before entering world
            if (!string.IsNullOrEmpty(localLobbyCharacterName) && GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.Name = localLobbyCharacterName;
            }

            if (DaggerfallUI.Instance != null && DaggerfallUI.UIManager != null)
            {
                DaggerfallUI.Instance.PopToHUD();
            }

            StartGameBehaviour startGameBehaviour = FindObjectOfType<StartGameBehaviour>();
            if (startGameBehaviour != null && pendingLobbyCharacterDocument != null && localLobbySelectionMode == 1)
            {
                startGameBehaviour.CharacterDocument = pendingLobbyCharacterDocument;
            }

            if (localLobbySelectionMode == 1 && startGameBehaviour != null && startGameBehaviour.CharacterDocument != null)
            {
                // Apply DM New Campaign exterior starting location if assigned
                if (campaignMode == 1 && assignedExteriorSpawn != null && (assignedExteriorSpawn.mapPixelX != 0 || assignedExteriorSpawn.mapPixelY != 0))
                {
                    startGameBehaviour.useCustomStartLocation = true;
                    startGameBehaviour.customStartMapPixelX = assignedExteriorSpawn.mapPixelX;
                    startGameBehaviour.customStartMapPixelY = assignedExteriorSpawn.mapPixelY;
                    startGameBehaviour.customStartForceExterior = true;
                    startGameBehaviour.customStartLocationName = assignedExteriorSpawn.locationName;
                    startGameBehaviour.customStartRegionName = assignedExteriorSpawn.regionName;
                }
                else
                {
                    startGameBehaviour.useCustomStartLocation = false;
                }

                // Launch newly created character from creator
                startGameBehaviour.StartMethod = StartGameBehaviour.StartMethods.NewCharacter;
            }
            else if (localLobbySelectionMode == 2 && localLobbySaveKey >= 0 && GameManager.Instance.SaveLoadManager != null)
            {
                // In a New Campaign, warp the loaded character to the DM's assigned exterior town right after load.
                // In an Existing Campaign (campaignMode == 2), keep their exact last saved position.
                if (campaignMode == 1 && assignedExteriorSpawn != null && (assignedExteriorSpawn.mapPixelX != 0 || assignedExteriorSpawn.mapPixelY != 0))
                {
                    pendingNewCampaignSpawnAfterLoad = assignedExteriorSpawn;
                }

                GameManager.Instance.SaveLoadManager.EnumerateSaves();
                GameManager.Instance.SaveLoadManager.Load(localLobbySaveKey);
            }
            else if (GameManager.Instance.SaveLoadManager != null)
            {
                // Fallback: load most recent save or start new character
                GameManager.Instance.SaveLoadManager.EnumerateSaves();
                int recentKey = GameManager.Instance.SaveLoadManager.FindMostRecentSave();
                if (recentKey >= 0)
                {
                    if (campaignMode == 1 && assignedExteriorSpawn != null && (assignedExteriorSpawn.mapPixelX != 0 || assignedExteriorSpawn.mapPixelY != 0))
                        pendingNewCampaignSpawnAfterLoad = assignedExteriorSpawn;
                    GameManager.Instance.SaveLoadManager.Load(recentKey);
                }
                else if (startGameBehaviour != null)
                {
                    if (campaignMode == 1 && assignedExteriorSpawn != null && (assignedExteriorSpawn.mapPixelX != 0 || assignedExteriorSpawn.mapPixelY != 0))
                    {
                        startGameBehaviour.useCustomStartLocation = true;
                        startGameBehaviour.customStartMapPixelX = assignedExteriorSpawn.mapPixelX;
                        startGameBehaviour.customStartMapPixelY = assignedExteriorSpawn.mapPixelY;
                        startGameBehaviour.customStartForceExterior = true;
                        startGameBehaviour.customStartLocationName = assignedExteriorSpawn.locationName;
                        startGameBehaviour.customStartRegionName = assignedExteriorSpawn.regionName;
                    }
                    startGameBehaviour.StartMethod = StartGameBehaviour.StartMethods.NewCharacter;
                }
            }
        }

        #region Phase 19: Downed State & Cooperative Revive Handlers

        private void OnServerReceivePlayerDowned(NetworkConnection conn, MsgPlayerDowned msg)
        {
            LogNetwork($"[DFU Lifecycle] Server received MsgPlayerDowned from '{msg.playerName}' (conn {msg.connectionId})");
            NetworkServer.SendToAll(msg);

            // Server drops active enemy aggro against the downed player immediately
            if (remotePlayerPuppets.TryGetValue(msg.connectionId, out NativePlayerPuppet puppet) && puppet != null)
            {
                puppet.SetDowned(true);
                ClearEnemyTargetsFor(puppet.GetComponent<DaggerfallEntityBehaviour>());
            }
            else if (msg.connectionId == 0 && GameManager.Instance != null)
            {
                ClearEnemyTargetsFor(GameManager.Instance.PlayerEntityBehaviour);
            }
        }

        private void OnClientReceivePlayerDowned(MsgPlayerDowned msg)
        {
            int myConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.connectionId == myConnId)
                return;

            if (remotePlayerPuppets.TryGetValue(msg.connectionId, out NativePlayerPuppet puppet) && puppet != null)
            {
                puppet.SetDowned(true);
                ClearEnemyTargetsFor(puppet.GetComponent<DaggerfallEntityBehaviour>());
            }

            if (DMChatController.Instance != null)
            {
                DMChatController.Instance.AddLocalSystemMessage($"[Party] ¡{msg.playerName} ha caído inconsciente y necesita reanimación!");
            }
            DaggerfallUI.AddHUDText($"[Party] ¡{msg.playerName} está inconsciente!");
        }

        private void OnServerReceivePlayerRevive(NetworkConnection conn, MsgPlayerRevive msg)
        {
            LogNetwork($"[DFU Lifecycle] Server received MsgPlayerRevive: {msg.revivedPlayerName} revived by {msg.healerPlayerName} (+{msg.restoredHealth} HP)");
            NetworkServer.SendToAll(msg);
        }

        private void OnClientReceivePlayerRevive(MsgPlayerRevive msg)
        {
            int myConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.targetConnectionId == myConnId)
            {
                if (DFUPlayerLifecycleController.Instance != null)
                {
                    DFUPlayerLifecycleController.Instance.ReviveLocalPlayer(msg.healerPlayerName, msg.restoredHealth);
                }
            }
            else
            {
                if (remotePlayerPuppets.TryGetValue(msg.targetConnectionId, out NativePlayerPuppet puppet) && puppet != null)
                {
                    puppet.SetDowned(false);
                }
            }

            if (DMChatController.Instance != null)
            {
                DMChatController.Instance.AddLocalSystemMessage($"[Party] ¡{msg.revivedPlayerName} ha sido reanimado por {msg.healerPlayerName}! (+{msg.restoredHealth} HP)");
            }
        }

        private void OnServerReceivePlayerPermaDeath(NetworkConnection conn, MsgPlayerPermaDeath msg)
        {
            LogNetwork($"[DFU Lifecycle] Server received MsgPlayerPermaDeath for '{msg.playerName}' (conn {msg.connectionId})");
            NetworkServer.SendToAll(msg);

            if (DFUPlayerLifecycleController.Instance != null)
            {
                DFUPlayerLifecycleController.Instance.SpawnPermanentCorpseMarker(msg.position, msg.yaw, msg.corpseTexture);
            }
        }

        private void OnClientReceivePlayerPermaDeath(MsgPlayerPermaDeath msg)
        {
            int myConnId = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.connectionId != myConnId)
            {
                if (DFUPlayerLifecycleController.Instance != null)
                {
                    DFUPlayerLifecycleController.Instance.SpawnPermanentCorpseMarker(msg.position, msg.yaw, msg.corpseTexture);
                }

                DespawnRemotePlayerPuppet(msg.connectionId);

                if (DMChatController.Instance != null)
                {
                    DMChatController.Instance.AddLocalSystemMessage($"[Party] ¡{msg.playerName} ha muerto desangrado y ahora es un espectador!");
                }
            }
        }

        public void ReviveTargetPuppet(NativePlayerPuppet target, bool usePotion)
        {
            if (target == null)
                return;

            int restoredHp = 20;
            string healerName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Aliado";

            if (usePotion)
            {
                DaggerfallUnityItem potion = FindHealingPotionInInventory();
                if (potion != null)
                {
                    if (GameManager.Instance.PlayerEntity != null && GameManager.Instance.PlayerEntity.Items != null)
                    {
                        GameManager.Instance.PlayerEntity.Items.RemoveOne(potion);
                    }
                    restoredHp = 40;
                }
            }

            MsgPlayerRevive msg = new MsgPlayerRevive
            {
                targetConnectionId = target.connectionId,
                revivedPlayerName = target.playerName,
                healerPlayerName = healerName,
                restoredHealth = restoredHp
            };

            if (NetworkServer.active)
                NetworkServer.SendToAll(msg);
            else if (NetworkClient.active)
                NetworkClient.Send(msg);

            showPlayerInteractionWindow = false;
            DaggerfallUI.AddHUDText($"Has reanimado a {target.playerName} (+{restoredHp} HP)");
        }

        public DaggerfallUnityItem FindHealingPotionInInventory()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return null;

            var items = GameManager.Instance.PlayerEntity.Items;
            for (int i = 0; i < items.Count; i++)
            {
                DaggerfallUnityItem item = items.GetItem(i);
                if (item != null && (item.IsPotion || (!string.IsNullOrEmpty(item.shortName) && (item.shortName.IndexOf("heal", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("salud", StringComparison.OrdinalIgnoreCase) >= 0 || item.shortName.IndexOf("cura", StringComparison.OrdinalIgnoreCase) >= 0))))
                {
                    return item;
                }
            }
            return null;
        }

        public void DmDivineResurrectPlayer(int targetConnId)
        {
            string pName = "Player";
            if (targetConnId == 0)
            {
                pName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Host";
            }
            else if (connectedPlayerProfiles.TryGetValue(targetConnId, out MsgPlayerProfile profile))
            {
                pName = profile.playerName;
            }

            MsgPlayerRevive msg = new MsgPlayerRevive
            {
                targetConnectionId = targetConnId,
                revivedPlayerName = pName,
                healerPlayerName = "Dungeon Master",
                restoredHealth = 9999
            };

            if (NetworkServer.active)
                NetworkServer.SendToAll(msg);
            else if (NetworkClient.active)
                NetworkClient.Send(msg);

            DaggerfallUI.AddHUDText($"[DM] ¡{pName} ha sido resucitado divinamente!");
        }

        #endregion

        #endregion

        #region Phase 21: Party Justice, World Stasis & Narrative Prison Escapes

        public int selectedJusticePlayerConnId = 0;
        private readonly HashSet<int> playersInJusticeStasis = new HashSet<int>();

        public bool IsPlayerInJusticeStasis(int connId)
        {
            return playersInJusticeStasis.Contains(connId);
        }

        public void SetPlayerJusticeStasis(int connId, bool active, string reason = "")
        {
            if (active)
            {
                playersInJusticeStasis.Add(connId);
                if (reason == "Prisión")
                {
                    SetPuppetPrisonVisibility(connId, false);
                }
            }
            else
            {
                playersInJusticeStasis.Remove(connId);
                SetPuppetPrisonVisibility(connId, true);
            }

            if (NetworkServer.active)
            {
                NetworkServer.SendToAll(new MsgJusticeStasisSync
                {
                    targetConnectionId = connId,
                    isStasisActive = active,
                    reason = reason
                });
            }
        }

        public void SetPuppetPrisonVisibility(int connId, bool visible)
        {
            if (remotePlayerPuppets.TryGetValue(connId, out NativePlayerPuppet puppet) && puppet != null)
            {
                puppet.gameObject.SetActive(visible);
            }
        }

        public void HaltAndStandDownGuards(int targetConnId)
        {
            Vector3 targetPos = Vector3.zero;
            Transform targetTransform = null;

            if (targetConnId == 0)
            {
                if (GameManager.Instance.PlayerObject != null)
                {
                    targetTransform = GameManager.Instance.PlayerObject.transform;
                    targetPos = targetTransform.position;
                }
            }
            else if (remotePlayerPuppets.TryGetValue(targetConnId, out NativePlayerPuppet puppet) && puppet != null)
            {
                targetTransform = puppet.transform;
                targetPos = targetTransform.position;
            }

            DaggerfallEntityBehaviour[] behaviours = FindObjectsOfType<DaggerfallEntityBehaviour>();
            int haltedCount = 0;
            foreach (var b in behaviours)
            {
                if (b != null && b.Entity is EnemyEntity enemy && enemy.MobileEnemy.ID == (int)MobileTypes.Knight_CityWatch)
                {
                    EnemyMotor motor = b.GetComponent<EnemyMotor>();
                    EnemySenses senses = b.GetComponent<EnemySenses>();

                    float dist = targetPos != Vector3.zero ? Vector3.Distance(b.transform.position, targetPos) : 0f;
                    if (dist < 90f || (senses != null && senses.Target != null && targetTransform != null && senses.Target.transform == targetTransform))
                    {
                        if (motor != null)
                        {
                            motor.IsHostile = false;
                            motor.GiveUpTimer = 999;
                        }
                        if (senses != null)
                        {
                            senses.Target = null;
                        }
                        haltedCount++;
                    }
                }
            }

            LogNetwork($"[DFU Justice] HaltAndStandDownGuards pacified {haltedCount} city watch guards near conn {targetConnId}.");
        }

        public void SendTriggerJusticeEvent(int targetConnId, JusticeEventType eventType, int extraInt = 0, string extraString = "")
        {
            int myConn = NetworkSession.IsHost ? 0 : localConnectionId;
            if (targetConnId == myConn)
            {
                ExecuteJusticeEventLocally(eventType, extraInt, extraString);
                return;
            }

            MsgTriggerJusticeEvent msg = new MsgTriggerJusticeEvent
            {
                targetConnectionId = targetConnId,
                eventType = eventType,
                extraIntParam = extraInt,
                extraStringParam = extraString
            };

            if (NetworkServer.active)
            {
                foreach (var client in connectedClients)
                {
                    if (client.connectionId == targetConnId)
                    {
                        client.Send(msg);
                        break;
                    }
                }
            }
            else if (NetworkClient.active)
            {
                NetworkClient.Send(msg);
            }
        }

        public void ExecuteJusticeEventLocally(JusticeEventType eventType, int extraInt, string extraString)
        {
            LogNetwork($"[DFU Justice] Executing justice event {eventType} locally (param: {extraInt}, '{extraString}')");
            int myConn = NetworkSession.IsHost ? 0 : localConnectionId;

            switch (eventType)
            {
                case JusticeEventType.ArrestAndTrial:
                    isLocalPlayerInPrison = false;
                    showPrisonDilemmaWindow = false;
                    var prisonStateReset = GetWindowState("PrisonDilemma", "🗝", "Calabozo", prisonDilemmaRect);
                    prisonStateReset.isMinimized = false;
                    if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.FadeBehaviour != null)
                    {
                        DaggerfallUI.Instance.FadeBehaviour.ClearFade();
                    }

                    if (GameManager.Instance.PlayerEntity != null)
                    {
                        if (GameManager.Instance.PlayerEntity.CurrentHealth <= 0)
                        {
                            GameManager.Instance.PlayerEntity.SetHealth(1, restoreMode: true);
                        }
                        if (GameManager.Instance.PlayerEntity.CrimeCommitted == PlayerEntity.Crimes.None)
                        {
                            GameManager.Instance.PlayerEntity.CrimeCommitted = PlayerEntity.Crimes.Assault;
                        }
                        EnemyAttack.IsSurrenderDialogueActive = true;
                        HaltAndStandDownGuards(myConn);
                        SetPlayerJusticeStasis(myConn, true, "Arresto y Juicio");
                        GameManager.Instance.PlayerEntity.SurrenderToCityGuards(true);
                    }
                    if (DMChatController.Instance != null)
                    {
                        string pName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Jugador";
                        DMChatController.Instance.AddLocalSystemMessage($"[Justicia] ¡{pName} ha sido arrestado y está compareciendo ante el tribunal!");
                    }
                    break;

                case JusticeEventType.PrisonDilemma:
                    OpenPrisonDilemmaWindow(extraInt > 0 ? extraInt : 10);
                    break;

                case JusticeEventType.InfectionProgress:
                    showInfectionWindow = true;
                    if (DMChatController.Instance != null)
                    {
                        DMChatController.Instance.AddLocalSystemMessage("[Maldición] Sientes una transmutación oscura en tu sangre... (Ver ventana de transmutación)");
                    }
                    break;

                case JusticeEventType.DaedricSummonCutscene:
                    SetPlayerJusticeStasis(myConn, true, "Cinemática Daédrica");
                    DaggerfallUI.AddHUDText("[Daedra] ¡Una entidad suprema se manifiesta! Stasis de combate activado.");
                    StartCoroutine(EndDaedricStasisAfterDelay(15f, myConn));
                    break;

                case JusticeEventType.DungeonTeleportTrap:
                    if (GameManager.Instance.PlayerObject != null)
                    {
                        CharacterController cc = GameManager.Instance.PlayerObject.GetComponent<CharacterController>();
                        Vector3 offset = GameManager.Instance.PlayerObject.transform.forward * 20f + Vector3.up * 0.5f;
                        if (cc != null)
                            cc.Move(offset);
                        else
                            GameManager.Instance.PlayerObject.transform.position += offset;
                        DaggerfallUI.AddHUDText("Un mecanismo arcano se ha activado bajo tus pies...");
                    }
                    break;

                case JusticeEventType.CommunalRestVote:
                    InitiatePartyVote(PartyVoteType.Rest, VoteConsensusPolicy.Unanimous, "Descanso Colectivo", "La party vota para descansar y recuperar vitalidad.", 8, 0, false, false, "");
                    break;

                case JusticeEventType.GuardStandDown:
                    HaltAndStandDownGuards(myConn);
                    DaggerfallUI.AddHUDText("[Guardia] ¡Los guardias municipales envainan sus armas!");
                    break;
            }
        }

        private System.Collections.IEnumerator EndDaedricStasisAfterDelay(float delay, int connId)
        {
            yield return new WaitForSeconds(delay);
            SetPlayerJusticeStasis(connId, false);
            DaggerfallUI.AddHUDText("[Daedra] La presencia se desvanece. Se reanuda el flujo normal del mundo.");
        }

        private void OnServerReceiveTriggerJusticeEvent(NetworkConnection conn, MsgTriggerJusticeEvent msg)
        {
            LogNetwork($"[DFU Justice] Server received MsgTriggerJusticeEvent {msg.eventType} for target {msg.targetConnectionId}");
            if (msg.targetConnectionId == 0)
            {
                ExecuteJusticeEventLocally(msg.eventType, msg.extraIntParam, msg.extraStringParam);
            }
            else
            {
                foreach (var client in connectedClients)
                {
                    if (client.connectionId == msg.targetConnectionId)
                    {
                        client.Send(msg);
                        break;
                    }
                }
            }
        }

        private void OnClientReceiveTriggerJusticeEvent(MsgTriggerJusticeEvent msg)
        {
            int myConn = NetworkSession.IsHost ? 0 : localConnectionId;
            if (msg.targetConnectionId == myConn || msg.targetConnectionId == -1)
            {
                ExecuteJusticeEventLocally(msg.eventType, msg.extraIntParam, msg.extraStringParam);
            }
        }

        private void OnClientReceiveJusticeStasisSync(MsgJusticeStasisSync msg)
        {
            if (msg.isStasisActive)
            {
                playersInJusticeStasis.Add(msg.targetConnectionId);
                if (msg.reason == "Prisión")
                {
                    SetPuppetPrisonVisibility(msg.targetConnectionId, false);
                }
            }
            else
            {
                playersInJusticeStasis.Remove(msg.targetConnectionId);
                SetPuppetPrisonVisibility(msg.targetConnectionId, true);
            }
        }

        // Prison Dilemma State
        public bool showPrisonDilemmaWindow = false;
        public bool isLocalPlayerInPrison = false;
        public Texture2D prisonCellTexture = null;
        private Rect prisonDilemmaRect = new Rect((Screen.width - 660) * 0.5f, 150f, 660, 520);
        private Vector2 prisonDilemmaScroll = Vector2.zero;
        public int prisonSentenceDays = 10;
        public int prisonSelectedDilemmaOption = 0; // 0: Communal Wait, 1: Solo CYOA Inmate, 2: 3-step Party Jailbreak
        public int prisonSoloEscapeStep = 0; // 0: Salir de la Celda, 1: Guardia del Calabozo, 2: Fuga de la Fortaleza
        public int prisonJailbreakStep = 0;  // 0: Infiltración, 1: Extracción, 2: Fuga Coordinada
        public int prisonDmDc = 13;
        public string prisonRollFeedback = "";

        // Interactive DM Challenge Prompt State
        public bool dmPendingEscapePrompt = false;
        private Rect dmPendingEscapeRect = new Rect((Screen.width - 500) * 0.5f, (Screen.height - 300) * 0.5f, 500, 300);
        public int dmPendingEscapeRollerConnId = 0;
        public string dmPendingEscapeRollerName = "";
        public int dmPendingEscapeMode = 0; // 0: Solo, 1: Grupal
        public int dmPendingEscapeStep = 0;
        public string dmPendingEscapeTactic = "";
        public int dmPendingEscapeDC = 13;

        // Active Escape Tracking for Dice Roll Evaluation
        public int activeEscapeChallengeId = 0;
        public int activeEscapeTargetConnId = 0;
        public int activeEscapeMode = 0;
        public int activeEscapeStep = 0;
        public int activeEscapeDC = 13;

        public Vector3 prisonSavedPosition = Vector3.zero;

        private static readonly string[] SoloStepTitles = new string[]
        {
            "Paso 1: Salir de la Celda (Infiltración Inicial)",
            "Paso 2: La Guardia del Calabozo (Evasión y Sigilo)",
            "Paso 3: La Fuga de la Fortaleza (Escape Definitivo)"
        };

        private static readonly string[][] SoloStepTactics = new string[][]
        {
            new string[]
            {
                "Forzar los barrotes con una ganzúa improvisada de hueso o alambre.",
                "Robarle las llaves del cinto al carcelero mientras dormita tras la ronda.",
                "Desencajar la losa floja bajo la paja del camastro para reptar al subsuelo."
            },
            new string[]
            {
                "Moverse pegado a las sombras esquivando las antorchas de la patrulla.",
                "Lanzar un plato de peltre al final del pasillo para desviar a los guardias.",
                "Noquear al centinela solitario por la espalda antes de que dé la alarma."
            },
            new string[]
            {
                "Descolgarse con sábanas atadas desde las almenas de la muralla hacia el foso.",
                "Arrastrarse por el conducto de desagüe hacia las aguas negras exteriores.",
                "Disfrazarse con la capa de un guardia y salir con aplomo por el portón de servicio."
            }
        };

        private static readonly string[] GroupStepTitles = new string[]
        {
            "Paso 1: Infiltración y Vigilancia Exterior",
            "Paso 2: Asalto y Extracción en las Celdas",
            "Paso 3: Huida Coordinada y Despiste"
        };

        private static readonly string[][] GroupStepTactics = new string[][]
        {
            new string[]
            {
                "Sobornar al guardia de guardia o falsificar una orden de traslado de reos.",
                "Crear un alboroto o fuego fingido en la plaza exterior para dispersar centinelas.",
                "Descender sigilosamente por el lucernario del tejado mediante cuerdas y garfios."
            },
            new string[]
            {
                "Forzar la cerradura maestra del calabozo y liberar los grilletes del prisionero.",
                "Neutralizar a los carceleros con veneno somnífero o magia de parálisis.",
                "Romper los goznes de la verja con una palanca y entregarle armas al preso."
            },
            new string[]
            {
                "Huida a caballo a galope tendido por la puerta norte antes de cerrar el rastrillo.",
                "Descenso y fuga por el laberinto de cloacas guiados por marcas del gremio.",
                "Camuflar al prisionero dentro de un carro de barriles mercante y salir sin sospechas."
            }
        };

        public void OpenPrisonDilemmaWindow(int days)
        {
            prisonSentenceDays = Mathf.Max(1, days);
            showPrisonDilemmaWindow = true;
            isLocalPlayerInPrison = true;
            var pState = GetWindowState("PrisonDilemma", "🗝", "Calabozo", prisonDilemmaRect);
            pState.isMinimized = false;
            prisonSelectedDilemmaOption = 0;
            prisonSoloEscapeStep = 0;
            prisonJailbreakStep = 0;
            prisonRollFeedback = "";

            float w = Mathf.Min(660f, Screen.width - 40f);
            float h = Mathf.Min(520f, Screen.height - 60f);
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height >= 768f) ? Mathf.Clamp((Screen.height - h) * 0.5f, 40f, Screen.height - h) : Mathf.Max(20f, (Screen.height - h) * 0.5f);
            prisonDilemmaRect = new Rect(x, y, w, h);
            int myConn = NetworkSession.IsHost ? 0 : localConnectionId;

            if (GameManager.Instance.PlayerObject != null)
            {
                prisonSavedPosition = GameManager.Instance.PlayerObject.transform.position;
            }
            if (GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.FreezeMotor = 9999f;
            }

            SetPlayerJusticeStasis(myConn, true, "Prisión");
            DaggerfallUI.AddHUDText($"[Calabozo] Has sido recluido por una condena de {prisonSentenceDays} días.");
        }

        public void ClosePrisonDilemma(bool escapeSuccess, string feedback = "")
        {
            isLocalPlayerInPrison = false;
            showPrisonDilemmaWindow = false;
            int myConn = NetworkSession.IsHost ? 0 : localConnectionId;

            if (GameManager.Instance.PlayerMotor != null)
            {
                GameManager.Instance.PlayerMotor.FreezeMotor = 0f;
                GameManager.Instance.PlayerMotor.CancelMovement = true;
            }

            if (prisonSavedPosition != Vector3.zero && GameManager.Instance.PlayerObject != null)
            {
                CharacterController cc = GameManager.Instance.PlayerObject.GetComponent<CharacterController>();
                if (cc != null)
                {
                    cc.enabled = false;
                    GameManager.Instance.PlayerObject.transform.position = prisonSavedPosition;
                    cc.enabled = true;
                }
                else
                {
                    GameManager.Instance.PlayerObject.transform.position = prisonSavedPosition;
                }
            }

            SetPlayerJusticeStasis(myConn, false);
            showPrisonDilemmaWindow = false;

            if (GameManager.Instance.PlayerEntity != null)
            {
                GameManager.Instance.PlayerEntity.InPrison = false;
                GameManager.Instance.PlayerEntity.CrimeCommitted = PlayerEntity.Crimes.None;
                GameManager.Instance.PlayerEntity.FillVitalSigns();
            }

            if (!string.IsNullOrEmpty(feedback))
            {
                DaggerfallUI.AddHUDText(feedback);
            }
        }

        // Transmutation / Infection Placeholder State
        public bool showInfectionWindow = false;
        private Rect infectionWindowRect = new Rect((Screen.width - 500) * 0.5f, (Screen.height - 320) * 0.5f, 500, 320);

        private void DrawJusticeTabContent()
        {
            GUILayout.Space(4);
            GUILayout.Label("⚖ EVENTOS, JUSTICIA & STASIS DEL MUNDO (FASE 21) ⚖", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            GUILayout.Label("<color=#A09080>Prueba y asigna escenarios narrativos, stasis y dilemas a cualquier miembro de la party.</color>");
            GUILayout.Space(6);

            // Party Target Selector
            GUILayout.Label("✦ <b>Seleccionar Miembro de la Party Objetivo:</b>");
            GUILayout.BeginHorizontal();

            // Host
            string hostName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Host";
            bool isHostSelected = (selectedJusticePlayerConnId == 0);
            if (GUILayout.Button(isHostSelected ? $"[X] Host ({hostName})" : $"[ ] Host ({hostName})", isHostSelected ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                selectedJusticePlayerConnId = 0;
            }

            // Remote clients
            foreach (var kvp in remotePlayerPuppets)
            {
                int cId = kvp.Key;
                NativePlayerPuppet puppet = kvp.Value;
                if (puppet != null)
                {
                    bool isSelected = (selectedJusticePlayerConnId == cId);
                    if (GUILayout.Button(isSelected ? $"[X] {puppet.playerName} (ID {cId})" : $"[ ] {puppet.playerName} (ID {cId})", isSelected ? DarkFantasyPixelArtTheme.EmeraldButtonStyle : DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
                    {
                        selectedJusticePlayerConnId = cId;
                    }
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            // Target Player Status Card
            GUILayout.BeginVertical(GUI.skin.box);
            string targetDisplayName = (selectedJusticePlayerConnId == 0) ? hostName : (remotePlayerPuppets.TryGetValue(selectedJusticePlayerConnId, out NativePlayerPuppet p) && p != null ? p.playerName : $"Cliente {selectedJusticePlayerConnId}");
            bool isInStasis = IsPlayerInJusticeStasis(selectedJusticePlayerConnId);
            string stasisBadge = isInStasis ? "<color=#FF4444>[EN STASIS / INVULNERABLE]</color>" : "<color=#44FF44>[ACTIVO / NORMAL]</color>";

            GUILayout.Label($"<b>Objetivo:</b> <color=#F0D890>{targetDisplayName}</color> (ConnId: {selectedJusticePlayerConnId}) — <b>Estado:</b> {stasisBadge}");
            if (selectedJusticePlayerConnId == 0 && GameManager.Instance.PlayerEntity != null)
            {
                GUILayout.Label($"<b>HP:</b> {GameManager.Instance.PlayerEntity.CurrentHealth}/{GameManager.Instance.PlayerEntity.MaxHealth} | <b>Crimen Actual:</b> {GameManager.Instance.PlayerEntity.CrimeCommitted}");
            }
            GUILayout.EndVertical();
            GUILayout.Space(8);

            // Case Buttons
            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Space(4);

            // Caso 1
            GUILayout.Label("✦ <b>Caso 1: Arresto, Stand-Down & Juicio Municipal</b>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("⚖ Disparar Arresto & Juicio", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SendTriggerJusticeEvent(selectedJusticePlayerConnId, JusticeEventType.ArrestAndTrial);
            }
            if (GUILayout.Button("🛡 Stand-Down Guardias (Zona)", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(200), GUILayout.Height(28)))
            {
                HaltAndStandDownGuards(selectedJusticePlayerConnId);
                DaggerfallUI.AddHUDText("[Guardia] Stand-Down forzado en la zona.");
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("<color=#706050>Congela el ataque de guardias, otorga inmunidad por stasis y abre el juicio para el acusado.</color>");
            GUILayout.Space(6);

            // Caso 2
            GUILayout.Label("✦ <b>Caso 2: Encarcelamiento & Dilema de Fuga (3 Opciones)</b>");
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Dificultad DM (DC): {prisonDmDc}", GUILayout.Width(130));
            prisonDmDc = (int)GUILayout.HorizontalSlider(prisonDmDc, 8, 20, GUILayout.Width(140));
            if (GUILayout.Button("🗝 Disparar Menú de Prisión", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SendTriggerJusticeEvent(selectedJusticePlayerConnId, JusticeEventType.PrisonDilemma, 10);
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("<color=#706050>Abre el dilema interactivo: 1) Espera colectiva con voto, 2) Fuga solitaria D20, 3) Fuga grupal en 3 fases.</color>");
            GUILayout.Space(6);

            // Caso 3
            GUILayout.Label("✦ <b>Caso 3: Transformación Licántropo / Vampiro (Sin Time Skip)</b>");
            if (GUILayout.Button("🐺 Disparar Transformación (Loop Video Placeholder)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SendTriggerJusticeEvent(selectedJusticePlayerConnId, JusticeEventType.InfectionProgress);
            }
            GUILayout.Label("<color=#706050>Suprime los 14 días automáticos y activa la pantalla de transmutación sin desincronizar el reloj del mundo.</color>");
            GUILayout.Space(6);

            // Caso 4
            GUILayout.Label("✦ <b>Caso 4: Invocación Daédrica Compartida (Stasis de Daño)</b>");
            if (GUILayout.Button("👁 Disparar Invocación Daédrica Compartida", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SendTriggerJusticeEvent(selectedJusticePlayerConnId, JusticeEventType.DaedricSummonCutscene);
            }
            GUILayout.Label("<color=#706050>Sincroniza la cinemática daédrica en toda la party e impone stasis total de daño.</color>");
            GUILayout.Space(6);

            // Caso 5
            GUILayout.Label("✦ <b>Caso 5: Trampa de Mazmorra (Teletransporte Silencioso)</b>");
            if (GUILayout.Button("🌀 Disparar Teletransporte Silencioso", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SendTriggerJusticeEvent(selectedJusticePlayerConnId, JusticeEventType.DungeonTeleportTrap);
            }
            GUILayout.Label("<color=#706050>Mueve al jugador sin alertas de chat ni spoilers (aislamiento narrativo).</color>");
            GUILayout.Space(6);

            // Caso 6
            GUILayout.Label("✦ <b>Caso 6: Avance Temporal / Descanso por Gremio</b>");
            if (GUILayout.Button("⏳ Iniciar Votación de Descanso Colectivo", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                SendTriggerJusticeEvent(selectedJusticePlayerConnId, JusticeEventType.CommunalRestVote);
            }
            GUILayout.Label("<color=#706050>Modal de votación sincronizado para pasar el tiempo todos juntos sin desincronización.</color>");
            GUILayout.Space(4);
        }

        public void InitiateEscapeCheck(int escapeMode, int step, string tactic)
        {
            showPrisonDilemmaWindow = true;
            if (prisonDilemmaRect.y < 20f || prisonDilemmaRect.height < 500f)
            {
                float w = Mathf.Min(660f, Screen.width - 40f);
                float h = Mathf.Min(520f, Screen.height - 60f);
                prisonDilemmaRect = new Rect((Screen.width - w) * 0.5f, Mathf.Clamp((Screen.height - h) * 0.5f, 30f, Screen.height - h), w, h);
            }
            string stepTitle = (escapeMode == 0) ? SoloStepTitles[step] : GroupStepTitles[step];

            if (NetworkSession.IsHost || NetworkSession.IsSinglePlayer)
            {
                dmPendingEscapePrompt = true;
                dmPendingEscapeRollerConnId = 0;
                dmPendingEscapeRollerName = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Name : "Host";
                dmPendingEscapeMode = escapeMode;
                dmPendingEscapeStep = step;
                dmPendingEscapeTactic = tactic;
                dmPendingEscapeDC = 13;
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.ParchmentScratching);
            }
            else
            {
                NetworkClient.Send(new MsgRequestEscapeChallenge
                {
                    rollerConnectionId = localConnectionId,
                    rollerName = (GameManager.Instance.PlayerEntity != null) ? GameManager.Instance.PlayerEntity.Name : $"Cliente {localConnectionId}",
                    escapeMode = escapeMode,
                    stepIndex = step,
                    stepTitle = stepTitle,
                    tacticDescription = tactic
                });
                DaggerfallUI.AddHUDText("[Fuga] Petición enviada al Dungeon Master para fijar la dificultad (DC)...");
            }
        }

        private void OnServerReceiveRequestEscapeChallenge(NetworkConnection conn, MsgRequestEscapeChallenge msg)
        {
            dmPendingEscapePrompt = true;
            dmPendingEscapeRollerConnId = msg.rollerConnectionId;
            dmPendingEscapeRollerName = msg.rollerName;
            dmPendingEscapeMode = msg.escapeMode;
            dmPendingEscapeStep = msg.stepIndex;
            dmPendingEscapeTactic = msg.tacticDescription;
            dmPendingEscapeDC = 13;
            DaggerfallUI.Instance?.PlayOneShot(SoundClips.ParchmentScratching);
            DaggerfallUI.AddHUDText($"[DM] ¡{msg.rollerName} solicita intento de fuga! Define la Dificultad (DC).");
        }

        public void ConfirmAndSendEscapeChallenge(int rollerConnId, int escapeMode, int step, string tactic, int dc)
        {
            activeEscapeChallengeId = UnityEngine.Random.Range(200000, 999999);
            activeEscapeTargetConnId = rollerConnId;
            activeEscapeMode = escapeMode;
            activeEscapeStep = step;
            activeEscapeDC = dc;

            string title = $"{(escapeMode == 0 ? "Fuga Solitaria" : "Fuga Grupal")} (Paso {step + 1}): {tactic}";
            DMDiceTrayController.Instance?.IssueDMChallenge(title, dc, true, activeEscapeChallengeId);

            if (rollerConnId == 0)
            {
                showPrisonDilemmaWindow = true;
                if (prisonDilemmaRect.y < 265f)
                    prisonDilemmaRect.y = Mathf.Clamp(Screen.height - 470f, 265f, Screen.height - 100f);
                DMDiceTrayController.Instance?.SetActiveChallengeDirect(activeEscapeChallengeId, title, dc, true);
                DMDiceTrayController.Instance?.OpenTray();
            }
            else
            {
                NetworkConnection targetConn = null;
                if (NetworkServer.connections != null && NetworkServer.connections.TryGetValue(rollerConnId, out var conn))
                    targetConn = conn;
                if (targetConn != null)
                {
                    targetConn.Send(new MsgStartEscapeRollChallenge
                    {
                        challengeId = activeEscapeChallengeId,
                        rollerConnectionId = rollerConnId,
                        escapeMode = escapeMode,
                        stepIndex = step,
                        title = title,
                        targetDC = dc
                    });
                }
            }
        }

        private void OnClientReceiveStartEscapeRollChallenge(MsgStartEscapeRollChallenge msg)
        {
            showPrisonDilemmaWindow = true;
            activeEscapeChallengeId = msg.challengeId;
            activeEscapeTargetConnId = localConnectionId;
            activeEscapeMode = msg.escapeMode;
            activeEscapeStep = msg.stepIndex;
            activeEscapeDC = msg.targetDC;

            if (prisonDilemmaRect.y < 265f)
                prisonDilemmaRect.y = Mathf.Clamp(Screen.height - 470f, 265f, Screen.height - 100f);

            DMDiceTrayController.Instance?.SetActiveChallengeDirect(msg.challengeId, msg.title, msg.targetDC, true);
            DMDiceTrayController.Instance?.OpenTray();
            DaggerfallUI.AddHUDText($"[Desafío DM] ¡El Dungeon Master ha fijado una DC {msg.targetDC}! ¡Lanza el D20!");
        }

        private void HandleDiceRollCompleted(MsgDiceResultBroadcast msg)
        {
            // Only the authoritative host or singleplayer instance processes state progression
            bool isAuthoritative = NetworkServer.active || NetworkSession.IsSinglePlayer;
            if (!isAuthoritative)
            {
                // Pure client: clear active challenge indicator locally when roll broadcast arrives
                if (activeEscapeChallengeId != 0 && (msg.challengeId == activeEscapeChallengeId || msg.rollerConnectionId == localConnectionId))
                {
                    activeEscapeChallengeId = 0;
                }
                return;
            }

            if (activeEscapeChallengeId == 0)
                return;

            // Match if challenge ID matches, or if roller matches the target prisoner
            bool matchesChallenge = (msg.challengeId != 0 && msg.challengeId == activeEscapeChallengeId) ||
                                    (msg.rollerConnectionId == activeEscapeTargetConnId) ||
                                    (activeEscapeTargetConnId == 0 && msg.rollerConnectionId == 0);

            if (!matchesChallenge)
                return;

            int challengeId = activeEscapeChallengeId;
            int targetConn = activeEscapeTargetConnId;
            int mode = activeEscapeMode;
            int step = activeEscapeStep;
            int dc = (activeEscapeDC > 0) ? activeEscapeDC : msg.targetDC;
            int roll = msg.rollResult;
            bool passed = (roll == 20) || (roll != 1 && roll >= dc);

            // Reset active escape challenge on server so subsequent rolls aren't duplicate triggers
            activeEscapeChallengeId = 0;

            if (passed)
            {
                if (step < 2)
                {
                    int nextStep = step + 1;
                    string feedback = $"<color=#44FF44>¡Éxito! Sacaste {roll} (DC {dc}). ¡Superaste el Paso {step + 1}! Avanzan al Paso {nextStep + 1}.</color>";
                    
                    if (mode == 0) prisonSoloEscapeStep = nextStep;
                    else prisonJailbreakStep = nextStep;
                    prisonRollFeedback = feedback;
                    showPrisonDilemmaWindow = true;

                    if (NetworkServer.active)
                    {
                        NetworkServer.SendToAll(new MsgEscapeRollResolution
                        {
                            challengeId = challengeId,
                            targetConnectionId = targetConn,
                            escapeMode = mode,
                            rollResult = roll,
                            targetDC = dc,
                            passed = true,
                            newSentenceDays = prisonSentenceDays,
                            newStepIndex = nextStep,
                            feedback = feedback
                        });
                    }
                }
                else
                {
                    string victoryMsg = $"<color=#44FF44>¡Victoria Total! Sacaste {roll} (DC {dc}). ¡Fuga completada con éxito! Libres del calabozo.</color>";
                    
                    if (targetConn == 0 || mode == 1)
                    {
                        ClosePrisonDilemma(true, victoryMsg);
                    }

                    if (NetworkServer.active)
                    {
                        NetworkServer.SendToAll(new MsgEscapeRollResolution
                        {
                            challengeId = challengeId,
                            targetConnectionId = targetConn,
                            escapeMode = mode,
                            rollResult = roll,
                            targetDC = dc,
                            passed = true,
                            newSentenceDays = prisonSentenceDays,
                            newStepIndex = 3,
                            feedback = victoryMsg
                        });
                    }
                }
            }
            else
            {
                prisonSentenceDays *= 2;
                string failMsg = $"<color=#FF4444>¡Fallo! Sacaste {roll} (DC {dc}). ¡Los guardias dieron la alarma! Vuelves al Paso 1 y la condena se duplica a {prisonSentenceDays} días.</color>";

                if (mode == 0) prisonSoloEscapeStep = 0;
                else prisonJailbreakStep = 0;
                prisonRollFeedback = failMsg;
                showPrisonDilemmaWindow = true;

                if (mode == 1)
                {
                    DaggerfallUI.AddHUDText($"[Alarma] ¡Intento de fuga de party frustrado! Condena duplicada a {prisonSentenceDays} días.");
                }

                if (NetworkServer.active)
                {
                    NetworkServer.SendToAll(new MsgEscapeRollResolution
                    {
                        challengeId = challengeId,
                        targetConnectionId = targetConn,
                        escapeMode = mode,
                        rollResult = roll,
                        targetDC = dc,
                        passed = false,
                        newSentenceDays = prisonSentenceDays,
                        newStepIndex = 0,
                        feedback = failMsg
                    });
                }
            }
        }

        private void OnClientReceiveEscapeRollResolution(MsgEscapeRollResolution msg)
        {
            if (msg.targetConnectionId == localConnectionId || msg.escapeMode == 1)
            {
                prisonSentenceDays = msg.newSentenceDays;
                if (msg.escapeMode == 0) prisonSoloEscapeStep = msg.newStepIndex;
                else prisonJailbreakStep = msg.newStepIndex;
                prisonRollFeedback = msg.feedback;
                activeEscapeChallengeId = 0;

                if (msg.newStepIndex >= 3)
                {
                    ClosePrisonDilemma(true, msg.feedback);
                }
                else
                {
                    showPrisonDilemmaWindow = true;
                }
            }
        }

        private void DrawDmEscapePromptWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("DmEscapePrompt", "⚖", "Tirada DM", ref dmPendingEscapePrompt, ref dmPendingEscapeRect, new Rect((Screen.width - 500) * 0.5f, 60f, 500, 290)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Space(4);
            GUILayout.Label($"<b>Jugador Solicitante:</b> <color=#F0D890>{dmPendingEscapeRollerName}</color> (ID {dmPendingEscapeRollerConnId})");
            GUILayout.Label($"<b>Modalidad:</b> {(dmPendingEscapeMode == 0 ? "Fuga Solitaria" : "Fuga Grupal")} — <b>Paso {dmPendingEscapeStep + 1} de 3</b>");
            GUILayout.Space(4);
            GUILayout.Label($"<b>Táctica Elegida:</b>\n<color=#E0D0C0><i>\"{dmPendingEscapeTactic}\"</i></color>");
            GUILayout.Space(8);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>Dificultad (DC): <color=#55FF55>{dmPendingEscapeDC}</color></b>", GUILayout.Width(170));
            dmPendingEscapeDC = (int)GUILayout.HorizontalSlider(dmPendingEscapeDC, 8, 25);
            GUILayout.EndHorizontal();
            GUILayout.Label("<color=#706050>8-10 Fácil | 12-14 Media | 16-18 Difícil | 20+ Extrema</color>");
            GUILayout.Space(10);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button($"🎲 Exigir Tirada al Jugador (DC {dmPendingEscapeDC})", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(32)))
            {
                ConfirmAndSendEscapeChallenge(dmPendingEscapeRollerConnId, dmPendingEscapeMode, dmPendingEscapeStep, dmPendingEscapeTactic, dmPendingEscapeDC);
                dmPendingEscapePrompt = false;
            }
            if (GUILayout.Button("Cancelar", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(90), GUILayout.Height(32)))
            {
                dmPendingEscapePrompt = false;
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawCyoaEscapeSteps(int mode, int currentStep, string[] stepTitles, string[][] stepTactics)
        {
            GUILayout.Label($"<b>Progreso General:</b> <color=#F0D890>Paso {currentStep + 1} de 3</color>");
            GUILayout.Space(4);

            for (int s = 0; s < 3; s++)
            {
                if (s < currentStep)
                {
                    // Completed step
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label($"<color=#55FF55><b>[✓ SUPERADO]</b></color> <color=#A0D0A0>{stepTitles[s]}</color>");
                    GUILayout.EndVertical();
                    GUILayout.Space(3);
                }
                else if (s == currentStep)
                {
                    // Active step
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label($"<color=#FFDF78><b>[► EN CURSO]</b></color> <b>{stepTitles[s]}</b>");
                    GUILayout.Space(4);

                    if (activeEscapeChallengeId != 0 && activeEscapeStep == s && activeEscapeMode == mode)
                    {
                        GUILayout.Label($"<color=#55FF55><b>🎲 ¡Desafío Activo del DM (DC {activeEscapeDC})!</b></color>\n<size=11>Despliega y lanza el D20 en la bandeja superior.</size>");
                        GUILayout.Space(4);
                        if (GUILayout.Button("🎲 Desplegar / Enfocar Bandeja de Dados D20", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(30)))
                        {
                            DMDiceTrayController.Instance?.OpenTray();
                        }
                    }
                    else
                    {
                        GUILayout.Label("<color=#A09080><size=11>Elige una táctica para afrontar este paso (el DM fijará la dificultad):</size></color>");
                        GUILayout.Space(2);
                        string[] tactics = stepTactics[s];
                        for (int t = 0; t < tactics.Length; t++)
                        {
                            string tactic = tactics[t];
                            if (GUILayout.Button($"🎲 Táctica {t + 1}: {tactic}", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(30)))
                            {
                                InitiateEscapeCheck(mode, s, tactic);
                            }
                            GUILayout.Space(2);
                        }
                    }
                    GUILayout.EndVertical();
                    GUILayout.Space(3);
                }
                else
                {
                    // Locked step (subsequent steps disabled until current is passed)
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUI.enabled = false;
                    GUILayout.Label($"<color=#606060><b>[🔒 BLOQUEADO]</b> {stepTitles[s]}</color>");
                    GUILayout.Button($"🔒 Paso {s + 1} Bloqueado (Supera el Paso {s})", DarkFantasyPixelArtTheme.TabInactiveStyle, GUILayout.Height(26));
                    GUI.enabled = true;
                    GUILayout.EndVertical();
                    GUILayout.Space(3);
                }
            }

            if (!string.IsNullOrEmpty(prisonRollFeedback))
            {
                GUILayout.Space(4);
                GUILayout.Label(prisonRollFeedback);
            }
        }

        private void DrawPrisonDilemmaWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("PrisonDilemma", "🗝", "Calabozo", ref showPrisonDilemmaWindow, ref prisonDilemmaRect, new Rect((Screen.width - 660) * 0.5f, 150f, 660, 520), () => ClosePrisonDilemma(false)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Space(4);
            GUILayout.Label($"<b>Condena Impuesta:</b> <color=#F0D890>{prisonSentenceDays} Días de Prisión</color>");
            GUILayout.Space(4);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(prisonSelectedDilemmaOption == 0 ? "✦ 1. Espera Colectiva" : "1. Espera Colectiva", prisonSelectedDilemmaOption == 0 ? DarkFantasyPixelArtTheme.TabActiveStyle : DarkFantasyPixelArtTheme.TabInactiveStyle, GUILayout.Height(26)))
                prisonSelectedDilemmaOption = 0;
            if (GUILayout.Button(prisonSelectedDilemmaOption == 1 ? "✦ 2. Fuga Solitaria (3 Pasos)" : "2. Fuga Solitaria (3 Pasos)", prisonSelectedDilemmaOption == 1 ? DarkFantasyPixelArtTheme.TabActiveStyle : DarkFantasyPixelArtTheme.TabInactiveStyle, GUILayout.Height(26)))
                prisonSelectedDilemmaOption = 1;
            if (GUILayout.Button(prisonSelectedDilemmaOption == 2 ? "✦ 3. Fuga Grupal (3 Pasos)" : "3. Fuga Grupal (3 Pasos)", prisonSelectedDilemmaOption == 2 ? DarkFantasyPixelArtTheme.TabActiveStyle : DarkFantasyPixelArtTheme.TabInactiveStyle, GUILayout.Height(26)))
                prisonSelectedDilemmaOption = 2;
            GUILayout.EndHorizontal();

            GUILayout.Space(6);
            prisonDilemmaScroll = GUILayout.BeginScrollView(prisonDilemmaScroll, GUILayout.Height(280));

            if (prisonSelectedDilemmaOption == 0)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("<b>Opción 1: Cumplir la Condena en Conjunto</b>");
                GUILayout.Label("<color=#A09080>Toda la party acuerda esperar el tiempo sugerido por el tribunal mediante el sistema de votación colectiva.</color>");
                GUILayout.Space(8);
                if (GUILayout.Button("Iniciar Votación de Espera de Party", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(30)))
                {
                    InitiatePartyVote(PartyVoteType.Rest, VoteConsensusPolicy.Unanimous, $"Cumplir Condena ({prisonSentenceDays} días)", $"La party vota para cumplir la condena de {prisonSentenceDays} días juntos.", prisonSentenceDays * 24, 0, false, false, "");
                    ClosePrisonDilemma(true, $"[Condena] Votación iniciada para cumplir los {prisonSentenceDays} días.");
                }
                GUILayout.EndVertical();
            }
            else if (prisonSelectedDilemmaOption == 1)
            {
                DrawCyoaEscapeSteps(0, prisonSoloEscapeStep, SoloStepTitles, SoloStepTactics);
            }
            else if (prisonSelectedDilemmaOption == 2)
            {
                DrawCyoaEscapeSteps(1, prisonJailbreakStep, GroupStepTitles, GroupStepTactics);
            }

            GUILayout.EndScrollView();
            GUILayout.Space(6);

            GUILayout.BeginHorizontal();
            if (activeEscapeChallengeId != 0)
            {
                if (GUILayout.Button("🎲 Abrir Bandeja de Dados D20", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
                {
                    DMDiceTrayController.Instance?.OpenTray();
                }
            }
            if (GUILayout.Button("Minimizar Ventana", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(26)))
            {
                showPrisonDilemmaWindow = false;
            }
            GUILayout.EndHorizontal();

            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        private void DrawInfectionWindow(int windowId)
        {
            if (!DrawWindowHeaderControls("Infection", "🐺", "Transmutación", ref showInfectionWindow, ref infectionWindowRect, new Rect((Screen.width - 500) * 0.5f, (Screen.height - 320) * 0.5f, 500, 320)))
                return;

            DarkFantasyPixelArtTheme.DrawImGuiDivider();
            GUILayout.Space(8);

            GUILayout.BeginVertical(GUI.skin.box);
            GUILayout.Label("<size=16><b>[ ACÁ VA VIDEO EN LOOP ]</b></size>", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.Height(60));
            GUILayout.Space(6);
            GUILayout.Label("<color=#A09080>Tu sangre y mente están mutando bajo el influjo de la maldición nocturna. Los días transcurren en tiempo real al ritmo del mundo y de tus compañeros, sin saltos temporales destructivos.</color>");
            GUILayout.Space(6);
            GUILayout.Label("<color=#F0D890>✦ Puedes participar en las votaciones colectivas de descanso para que la party duerma en conjunto y avance los días necesarios.</color>");
            GUILayout.EndVertical();

            GUILayout.Space(8);
            if (GUILayout.Button("Aceptar / Minimizar Pantalla", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                showInfectionWindow = false;
            }

            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        #endregion

    }
}
