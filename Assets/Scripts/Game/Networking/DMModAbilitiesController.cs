// Project:         Daggerfall Unity
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Web Site:        http://www.dfworkshop.net
// Description:     DM Mod Abilities (Mounts, Airships, Boats, Necromancy, Weathermancer, Druid, Vampirism)
//                  and dedicated Climates & Calories DM Control Tab with multiplayer synchronization.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Mirror;
using Wenzil.Console;
using DaggerfallConnect;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Banking;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.MagicAndEffects;
using DaggerfallWorkshop.Game.MagicAndEffects.MagicEffects;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using DaggerfallWorkshop.Game.Weather;
using DaggerfallWorkshop.Utility;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Coordinates DM-authorized Tier 3 mod abilities (mounts, vehicles, class powers, transformations)
    /// and authoritative Climates &amp; Calories survival/climate controls across Host and connected Clients.
    /// Uses cached runtime reflection so the engine builds cleanly with zero compile-time .dfmod dependencies.
    /// </summary>
    public class DMModAbilitiesController : MonoBehaviour
    {
        public static DMModAbilitiesController Instance { get; private set; }

        // Target selection state for Spawns/Mounts panel, Archetypes/Levels, and Climates & Calories tab
        private int mountsTargetConnId = 0;       // 0 = Self (Host/DM), >0 = Client connId, -1 = All Party
        private int archetypeTargetConnId = 0;    // Dedicated selector for Classes, Levels & Transformations
        private int survivalTargetConnId = -1;    // -1 = All Party by default
        private int selectedAirshipSize = 1;      // 1 = Small, 2 = Medium, 3 = Large
        private int selectedBoatVariant = 0;      // 0..6 for Come Sail Away

        // Authoritative Climates & Calories DM override state (replicated to clients)
        private bool dmFreezeConsumption = false;
        private bool dmTempOffsetActive = false;
        private int dmTempOffsetValue = 0;
        private bool dmClothDamageEnabled = true;

        // Local client/host runtime enforcement state
        private bool localFreezeConsumption = false;
        private bool localTempOffsetActive = false;
        private int localTempOffsetValue = 0;

        // Telemetry state (Server tracks all peers including local Host connId=0)
        private readonly Dictionary<int, MsgSurvivalTelemetry> partyTelemetry = new Dictionary<int, MsgSurvivalTelemetry>();
        private float nextTelemetryTime = 0f;
        private float nextEnforcementTime = 0f;

        // --- Giant Dragon Enhancement & Mounted Fireball Reliability ---
        private const float GiantDragonWorldScale = 6.5f;
        private const float GiantDragonAltWorldScale = 3.0f;
        private const float GiantDragonHudMultiplier = 2.15f;
        private const float NativeScreenHeight = 200f;
        private float localDragonFireballCooldown = 0f;

        // --- World Deployed Dragon Multiplayer Sync ---
        private float nextDragonSyncTime = 0f;
        private bool lastLocalDragonDeployed = false;
        private Vector3 lastLocalDragonPos = Vector3.zero;
        private float lastLocalDragonYaw = 0f;
        private readonly Dictionary<int, MsgWorldDragonSync> serverDeployedDragons = new Dictionary<int, MsgWorldDragonSync>();
        private readonly Dictionary<int, RemoteDragonReplica> remoteDeployedDragons = new Dictionary<int, RemoteDragonReplica>();

        private sealed class RemoteDragonReplica
        {
            public GameObject root;
            public Vector3 targetPos;
            public Quaternion targetRot;
            public float scale;
            public int mapPixelX;
            public int mapPixelY;
            public bool isInside;
            public TextMesh nameTag;
        }

        // --- World Come Sail Away Boat Multiplayer Sync ---
        private float nextBoatSyncTime = 0f;
        private readonly HashSet<ulong> localTrackedBoatUids = new HashSet<ulong>();
        private readonly Dictionary<ulong, Vector3> lastSentBoatPos = new Dictionary<ulong, Vector3>();
        private readonly Dictionary<ulong, Vector3> lastSentBoatDir = new Dictionary<ulong, Vector3>();
        private readonly Dictionary<ulong, MsgWorldBoatSync> serverBoatRegistry = new Dictionary<ulong, MsgWorldBoatSync>();
        private readonly Dictionary<ulong, RemoteBoatReplica> remoteBoatReplicas = new Dictionary<ulong, RemoteBoatReplica>();
        private readonly HashSet<ulong> remoteOwnedLocalBoatUids = new HashSet<ulong>();

        private sealed class RemoteBoatReplica
        {
            public ulong remoteUid;
            public ulong localBoatUid;
            public object boatObj;
            public GameObject boatGo;
            public Vector3 targetPos;
            public Vector3 targetDir;
            public int mapPixelX;
            public int mapPixelY;
            public bool isInside;
        }

        // --- World Airships Multiplayer Sync (Walkable & Boardable) ---
        private float nextAirshipSyncTime = 0f;
        private bool lastLocalAirshipActive = false;
        private bool lastLocalAirshipRopesDeployed = false;
        private Vector3 lastLocalAirshipPos = Vector3.zero;
        private Quaternion lastLocalAirshipRot = Quaternion.identity;
        private readonly Dictionary<int, MsgWorldAirshipSync> serverAirshipRegistry = new Dictionary<int, MsgWorldAirshipSync>();
        private readonly Dictionary<int, RemoteAirshipReplica> remoteAirshipReplicas = new Dictionary<int, RemoteAirshipReplica>();

        private sealed class RemoteAirshipReplica
        {
            public int ownerConnectionId;
            public int shipType;
            public bool ropesDeployed;
            public GameObject root;
            public Vector3 targetPos;
            public Quaternion targetRot;
            public Vector3 lastFramePos;
            public bool isInside;
            public readonly List<GameObject> spawnedRopeSegments = new List<GameObject>();
        }

        /// <summary>
        /// Attached to rope anchors on remote replicated Airships so other players (Clients or Host)
        /// can click a deployed rope to climb up onto the airship deck or descend back to the ground.
        /// </summary>
        public sealed class RemoteAirshipRopeInteractable : MonoBehaviour
        {
            public Transform shipRoot;
            public Transform ropeAnchor;
            public Transform bottomSegment;

            public void ActivateRope(RaycastHit hit)
            {
                if (shipRoot == null || ropeAnchor == null || GameManager.Instance == null || GameManager.Instance.PlayerObject == null)
                    return;

                GameObject playerObj = GameManager.Instance.PlayerObject;
                CharacterController cc = GameManager.Instance.PlayerController;
                float halfHeight = cc != null ? cc.height * 0.5f : 0.9f;

                // Determine if the local player is currently on or near the airship deck
                bool playerOnShipDeck = false;
                if (Physics.Raycast(playerObj.transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit downHit, 4.0f))
                {
                    if (downHit.transform != null && downHit.transform.IsChildOf(shipRoot))
                        playerOnShipDeck = true;
                }
                if (!playerOnShipDeck)
                {
                    Vector3 localPlayer = shipRoot.InverseTransformPoint(playerObj.transform.position);
                    Vector3 localAnchor = shipRoot.InverseTransformPoint(ropeAnchor.position);
                    if (Mathf.Abs(localPlayer.y - localAnchor.y) < 3.5f && Vector3.Distance(playerObj.transform.position, ropeAnchor.position) < 12f)
                        playerOnShipDeck = true;
                }

                Vector3 targetWorldPos;
                if (playerOnShipDeck)
                {
                    // Descend down the rope to the ground
                    Vector3 bottomPos = bottomSegment != null ? bottomSegment.position : ropeAnchor.position;
                    if (Physics.Raycast(bottomPos + Vector3.up * 2.0f, Vector3.down, out RaycastHit groundHit, 120f))
                    {
                        if (groundHit.transform == null || !groundHit.transform.IsChildOf(shipRoot))
                            bottomPos = groundHit.point;
                    }
                    Vector3 outward = (ropeAnchor.position - shipRoot.position);
                    outward.y = 0f;
                    if (outward.sqrMagnitude > 0.01f)
                        outward = outward.normalized * 1.25f;
                    targetWorldPos = bottomPos + outward + Vector3.up * (halfHeight + 0.35f);
                    DaggerfallUI.AddHUDText("Descendiendo por la cuerda de la aeronave...");
                }
                else
                {
                    // Climb up onto the airship deck next to the rope anchor
                    Vector3 localAnchor = shipRoot.InverseTransformPoint(ropeAnchor.position);
                    float xSign = Mathf.Abs(localAnchor.x) > 0.05f ? Mathf.Sign(localAnchor.x) : 1f;
                    Vector3 deckLocal = new Vector3(localAnchor.x - 2.0f * xSign, localAnchor.y + 1.2f, localAnchor.z);
                    Vector3 deckProbe = shipRoot.TransformPoint(deckLocal);

                    targetWorldPos = shipRoot.TransformPoint(new Vector3(localAnchor.x - 2.0f * xSign, localAnchor.y + 0.35f, localAnchor.z));
                    RaycastHit[] hits = Physics.RaycastAll(deckProbe + Vector3.up * 2.5f, Vector3.down, 8.0f);
                    float bestY = float.MinValue;
                    bool foundDeck = false;
                    for (int i = 0; i < hits.Length; i++)
                    {
                        if (hits[i].transform != null && hits[i].transform.IsChildOf(shipRoot) && !hits[i].collider.isTrigger)
                        {
                            if (hits[i].point.y > bestY)
                            {
                                bestY = hits[i].point.y;
                                foundDeck = true;
                            }
                        }
                    }
                    if (foundDeck)
                        targetWorldPos = new Vector3(deckProbe.x, bestY + halfHeight + 0.25f, deckProbe.z);

                    DaggerfallUI.AddHUDText("Subiendo a bordo de la aeronave...");
                }

                if (cc != null) cc.enabled = false;
                playerObj.transform.position = targetWorldPos;
                if (cc != null) cc.enabled = true;

                if (GameManager.Instance.PlayerMotor != null)
                    GameManager.Instance.PlayerMotor.CancelMovement = true;
            }
        }

        // Reflection cache (populated lazily on first lookup)
        private readonly Dictionary<string, Type> typeCache = new Dictionary<string, Type>(StringComparer.Ordinal);
        private const BindingFlags AnyStatic = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        // Per-frame cached Bear Wildshape state for FPSWeapon / WeaponManager claw rendering
        private static int cachedBearCheckFrame = -1;
        private static bool cachedIsBearForm = false;
        private static bool cachedIsBearFirstPerson = false;
        private static FieldInfo cachedWildshapeIsThirdPersonField = null;
        private static bool wildshapeThirdPersonFieldSearched = false;

        /// <summary>
        /// Returns true if the local player is currently shifted into Druid Bear form (Borrowed Skins).
        /// Cached once per Unity frame for zero-overhead calls from WeaponManager / FPSWeapon.
        /// </summary>
        public static bool IsLocalPlayerInBearForm()
        {
            RefreshBearFormCacheIfNeeded();
            return cachedIsBearForm;
        }

        /// <summary>
        /// Returns true if the local player is in Druid Bear form AND viewing in first person
        /// (Eye of the Beholder 3rd person inactive), so first-person bear claws should be drawn.
        /// </summary>
        public static bool IsLocalPlayerInBearFirstPerson()
        {
            RefreshBearFormCacheIfNeeded();
            return cachedIsBearFirstPerson;
        }

        private static void RefreshBearFormCacheIfNeeded()
        {
            int frame = Time.frameCount;
            if (cachedBearCheckFrame == frame)
                return;

            cachedBearCheckFrame = frame;
            cachedIsBearForm = false;
            cachedIsBearFirstPerson = false;

            if (Instance == null)
                return;

            byte form = Instance.DetectLocalWildshapeForm();
            if (form != 1)
                return;

            cachedIsBearForm = true;
            bool inThirdPerson = false;
            try
            {
                Type ctrlType = Instance.FindModType("DruidWildshape.WildshapeController");
                if (ctrlType != null)
                {
                    object inst = ctrlType.GetProperty("Instance", AnyStatic)?.GetValue(null, null);
                    if (inst != null)
                    {
                        if (!wildshapeThirdPersonFieldSearched)
                        {
                            cachedWildshapeIsThirdPersonField = ctrlType.GetField("isThirdPerson", AnyInstance);
                            wildshapeThirdPersonFieldSearched = true;
                        }
                        if (cachedWildshapeIsThirdPersonField != null)
                            inThirdPerson = Convert.ToBoolean(cachedWildshapeIsThirdPersonField.GetValue(inst));
                    }
                }
            }
            catch { }

            cachedIsBearFirstPerson = !inThirdPerson;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return;

            float now = Time.unscaledTime;

            if (localDragonFireballCooldown > 0f)
                localDragonFireballCooldown -= Time.deltaTime;

            // Enforce giant scale on locally deployed Dragon Rider dragon & suppress tiny HUD sprite while mounted
            UpdateLocalDragonScaleAndHudHook();

            // Smoothly interpolate remote deployed dragons and remote sailing boats
            UpdateRemoteWorldReplicas();

            // Enforce active Climates & Calories overrides (temperature offset & freeze needs)
            if ((localFreezeConsumption || localTempOffsetActive) && now >= nextEnforcementTime)
            {
                nextEnforcementTime = now + 0.5f;
                EnforceLocalSurvivalOverrides();
            }

            // Periodically sample & report Climates & Calories telemetry
            if (now >= nextTelemetryTime)
            {
                nextTelemetryTime = now + 2.0f;
                UpdateAndSendTelemetry();
            }

            // Bidirectional world sync for deployed dragons, Come Sail Away boats, and Airships
            if (NetworkSession.IsActive && DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.IsInActive3DWorld())
            {
                if (now >= nextDragonSyncTime)
                {
                    nextDragonSyncTime = now + 0.20f;
                    SyncLocalDeployedDragonToNetwork();
                }

                byte curMount = DetectTier3ModMountState();
                bool isSailing = curMount == 3;
                if (now >= nextBoatSyncTime)
                {
                    nextBoatSyncTime = now + (isSailing ? 0.12f : 0.65f);
                    SyncLocalBoatsToNetwork(isSailing);
                }

                bool isPilotingAirship = curMount == 5;
                if (now >= nextAirshipSyncTime)
                {
                    nextAirshipSyncTime = now + (isPilotingAirship ? 0.10f : (lastLocalAirshipActive ? 0.18f : 0.65f));
                    SyncLocalAirshipToNetwork();
                }
            }
        }

        private void LateUpdate()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return;

            // Guarantee mounted dragon fireball works on both Host and Clients (Mouse0 or Mouse1, even in Talk mode)
            // while NEVER firing when any DM menu or overlay is open
            TryFallbackMountedDragonFireball();

            // Fix Weathermancer Fog rendering with Dynamic Skies (prevents solid pitch-black sky at night/dusk)
            ApplyAtmosphericFogOverride();
        }

        private void OnGUI()
        {
            DrawGiantMountedDragonHudOverlay();
        }

        #region Network Registration

        public void RegisterNetworkHandlers()
        {
            partyTelemetry.Clear();
            ClearAllRemoteWorldReplicas();

            if (NetworkClient.active)
            {
                NetworkClient.ReplaceHandler<MsgDmModAction>(OnClientReceiveDmModAction);
                NetworkClient.ReplaceHandler<MsgDmSurvivalControl>(OnClientReceiveSurvivalControl);
                NetworkClient.ReplaceHandler<MsgWorldDragonSync>(OnClientReceiveWorldDragonSync);
                NetworkClient.ReplaceHandler<MsgWorldBoatSync>(OnClientReceiveWorldBoatSync);
                NetworkClient.ReplaceHandler<MsgWorldBoatRemove>(OnClientReceiveWorldBoatRemove);
                NetworkClient.ReplaceHandler<MsgWorldAirshipSync>(OnClientReceiveWorldAirshipSync);
                NetworkClient.ReplaceHandler<MsgWorldAirshipRemove>(OnClientReceiveWorldAirshipRemove);
            }

            if (NetworkServer.active)
            {
                NetworkServer.ReplaceHandler<MsgSurvivalTelemetry>(OnServerReceiveSurvivalTelemetry);
                NetworkServer.ReplaceHandler<MsgWorldDragonSync>(OnServerReceiveWorldDragonSync);
                NetworkServer.ReplaceHandler<MsgWorldBoatSync>(OnServerReceiveWorldBoatSync);
                NetworkServer.ReplaceHandler<MsgWorldBoatRemove>(OnServerReceiveWorldBoatRemove);
                NetworkServer.ReplaceHandler<MsgWorldAirshipSync>(OnServerReceiveWorldAirshipSync);
                NetworkServer.ReplaceHandler<MsgWorldAirshipRemove>(OnServerReceiveWorldAirshipRemove);
            }
        }

        public void UnregisterNetworkHandlers()
        {
            partyTelemetry.Clear();
            ClearAllRemoteWorldReplicas();
            serverDeployedDragons.Clear();
            serverBoatRegistry.Clear();
            serverAirshipRegistry.Clear();
            localTrackedBoatUids.Clear();
            lastSentBoatPos.Clear();
            lastSentBoatDir.Clear();
            lastLocalDragonDeployed = false;
            lastLocalAirshipActive = false;
            lastLocalAirshipRopesDeployed = false;
            localFreezeConsumption = false;
            localTempOffsetActive = false;
            localTempOffsetValue = 0;

            if (NetworkClient.active)
            {
                NetworkClient.UnregisterHandler<MsgDmModAction>();
                NetworkClient.UnregisterHandler<MsgDmSurvivalControl>();
                NetworkClient.UnregisterHandler<MsgWorldDragonSync>();
                NetworkClient.UnregisterHandler<MsgWorldBoatSync>();
                NetworkClient.UnregisterHandler<MsgWorldBoatRemove>();
                NetworkClient.UnregisterHandler<MsgWorldAirshipSync>();
                NetworkClient.UnregisterHandler<MsgWorldAirshipRemove>();
            }

            if (NetworkServer.active)
            {
                NetworkServer.UnregisterHandler<MsgSurvivalTelemetry>();
                NetworkServer.UnregisterHandler<MsgWorldDragonSync>();
                NetworkServer.UnregisterHandler<MsgWorldBoatSync>();
                NetworkServer.UnregisterHandler<MsgWorldBoatRemove>();
                NetworkServer.UnregisterHandler<MsgWorldAirshipSync>();
                NetworkServer.UnregisterHandler<MsgWorldAirshipRemove>();
            }
        }

        public void OnClientConnectedToServer(NetworkConnection conn)
        {
            if (!NetworkServer.active || conn == null || conn.connectionId == 0)
                return;

            // Push current global Climates & Calories DM overrides to newly joined client
            if (dmFreezeConsumption || dmTempOffsetActive)
            {
                conn.Send(new MsgDmSurvivalControl
                {
                    actionType = (byte)DmSurvivalActionType.SyncGlobalOverrides,
                    freezeConsumption = dmFreezeConsumption,
                    hasTemperatureOffset = dmTempOffsetActive,
                    temperatureOffset = dmTempOffsetValue,
                    applyClothDamageFlag = false
                });
            }

            // Send existing deployed dragons, placed boats, and airships to newly joined client
            foreach (var kv in serverDeployedDragons)
            {
                if (kv.Value.isActive)
                    conn.Send(kv.Value);
            }

            foreach (var kv in serverBoatRegistry)
            {
                conn.Send(kv.Value);
            }

            foreach (var kv in serverAirshipRegistry)
            {
                if (kv.Value.isActive)
                    conn.Send(kv.Value);
            }
        }

        public void OnClientDisconnectedFromServer(int connectionId)
        {
            partyTelemetry.Remove(connectionId);

            if (serverDeployedDragons.Remove(connectionId))
            {
                MsgWorldDragonSync despawn = new MsgWorldDragonSync { ownerConnectionId = connectionId, isActive = false };
                RemoveRemoteDragonReplica(connectionId);
                if (NetworkServer.active)
                    NetworkServer.SendToAll(despawn);
            }

            if (serverAirshipRegistry.Remove(connectionId))
            {
                RemoveRemoteAirshipReplica(connectionId);
                if (NetworkServer.active)
                    NetworkServer.SendToAll(new MsgWorldAirshipRemove { ownerConnectionId = connectionId });
            }
        }

        #endregion

        #region Reflection Helpers & Mount State Detection

        private Type FindModType(string fullTypeName)
        {
            if (typeCache.TryGetValue(fullTypeName, out Type cached))
                return cached;

            // Search loaded assemblies (includes compiled .dfmod assemblies)
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length; i++)
            {
                try
                {
                    Type t = assemblies[i].GetType(fullTypeName, false);
                    if (t != null)
                    {
                        typeCache[fullTypeName] = t;
                        return t;
                    }
                }
                catch { }
            }

            return null;
        }

        private static bool GetStaticBool(Type t, string fieldOrProp, bool fallback = false)
        {
            if (t == null) return fallback;
            try
            {
                FieldInfo f = t.GetField(fieldOrProp, AnyStatic);
                if (f != null) return Convert.ToBoolean(f.GetValue(null));
                PropertyInfo p = t.GetProperty(fieldOrProp, AnyStatic);
                if (p != null) return Convert.ToBoolean(p.GetValue(null, null));
            }
            catch { }
            return fallback;
        }

        private static int GetStaticInt(Type t, string fieldOrProp, int fallback = 0)
        {
            if (t == null) return fallback;
            try
            {
                FieldInfo f = t.GetField(fieldOrProp, AnyStatic);
                if (f != null) return Convert.ToInt32(f.GetValue(null));
                PropertyInfo p = t.GetProperty(fieldOrProp, AnyStatic);
                if (p != null) return Convert.ToInt32(p.GetValue(null, null));
            }
            catch { }
            return fallback;
        }

        private static uint GetStaticUInt(Type t, string fieldOrProp, uint fallback = 0)
        {
            if (t == null) return fallback;
            try
            {
                FieldInfo f = t.GetField(fieldOrProp, AnyStatic);
                if (f != null) return Convert.ToUInt32(f.GetValue(null));
                PropertyInfo p = t.GetProperty(fieldOrProp, AnyStatic);
                if (p != null) return Convert.ToUInt32(p.GetValue(null, null));
            }
            catch { }
            return fallback;
        }

        private static void SetStaticValue(Type t, string fieldName, object value)
        {
            if (t == null) return;
            try
            {
                FieldInfo f = t.GetField(fieldName, AnyStatic);
                if (f != null)
                {
                    f.SetValue(null, Convert.ChangeType(value, f.FieldType));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DM Mods] Failed setting {t.Name}.{fieldName}: {ex.Message}");
            }
        }

        /// <summary>
        /// Used by DFUNetworkManager.DetectLocalMountState() for accurate Tier 3 vehicle/mount replication.
        /// Returns: 0=None, 3=ComeSailAway boat, 4=DragonRider mounted, 5=Airships piloting.
        /// </summary>
        public byte DetectTier3ModMountState()
        {
            // 1. Dragon Rider
            Type drType = FindModType("DragonRider.DragonRider");
            if (drType != null && GetStaticBool(drType, "IsDragonMounted", false))
                return 4;

            // 2. Airships
            Type airMgrType = FindModType("Airships.AirshipsModManager");
            if (airMgrType != null)
            {
                try
                {
                    object airMgr = airMgrType.GetProperty("Instance", AnyStatic)?.GetValue(null, null)
                                    ?? airMgrType.GetField("Instance", AnyStatic)?.GetValue(null);
                    if (airMgr != null)
                    {
                        object psc = airMgrType.GetProperty("PlayerShipControl", AnyInstance)?.GetValue(airMgr, null)
                                     ?? airMgrType.GetField("playerShipControl", AnyInstance)?.GetValue(airMgr);
                        if (psc != null)
                        {
                            PropertyInfo ctrlProp = psc.GetType().GetProperty("AirshipControl", AnyInstance);
                            FieldInfo trigField = psc.GetType().GetField("PlayerTrigger", AnyInstance);
                            PropertyInfo trigProp = psc.GetType().GetProperty("PlayerTrigger", AnyInstance);
                            bool onAirship = (ctrlProp != null && Convert.ToBoolean(ctrlProp.GetValue(psc, null)))
                                             || (trigProp != null && Convert.ToBoolean(trigProp.GetValue(psc, null)))
                                             || (trigField != null && Convert.ToBoolean(trigField.GetValue(psc)));
                            if (onAirship)
                                return 5;
                        }
                    }
                }
                catch { }
            }

            // 3. Come Sail Away
            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaType != null)
            {
                try
                {
                    object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
                    if (csa != null)
                    {
                        PropertyInfo sailingProp = csaType.GetProperty("IsSailing", AnyInstance);
                        if (sailingProp != null && Convert.ToBoolean(sailingProp.GetValue(csa, null)))
                            return 3;
                    }
                }
                catch { }
            }

            return 0;
        }

        private static uint GetCurrentClassicMinutes()
        {
            if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null)
                return DaggerfallUnity.Instance.WorldTime.DaggerfallDateTime.ToClassicDaggerfallTime();
            return 0;
        }

        #endregion

        #region Dispatch (Host -> Self / Client / Party)

        public void DispatchModAction(int targetConnId, DmModActionType action, int intParam1 = 0, int intParam2 = 0, string stringParam = "")
        {
            MsgDmModAction msg = new MsgDmModAction
            {
                actionType = (byte)action,
                intParam1 = intParam1,
                intParam2 = intParam2,
                stringParam = stringParam ?? string.Empty
            };

            if (targetConnId == -1)
            {
                // Execute locally on Host and send to all connected clients
                ExecuteLocalModAction(msg);
                if (NetworkServer.active)
                {
                    foreach (var kvp in NetworkServer.connections)
                    {
                        if (kvp.Value != null && kvp.Value.connectionId != 0)
                            kvp.Value.Send(msg);
                    }
                }
                return;
            }

            int localId = DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0;
            if (targetConnId == 0 || targetConnId == localId || !NetworkServer.active)
            {
                ExecuteLocalModAction(msg);
            }
            else if (NetworkServer.connections.TryGetValue(targetConnId, out NetworkConnectionToClient conn) && conn != null)
            {
                conn.Send(msg);
                string targetName = GetPlayerDisplayName(targetConnId);
                DaggerfallUI.AddHUDText($"[DM] Acción '{action}' enviada a {targetName}.");
            }
            else
            {
                DaggerfallUI.AddHUDText($"[DM] Jugador ID {targetConnId} no encontrado.");
            }
        }

        private void OnClientReceiveDmModAction(MsgDmModAction msg)
        {
            ExecuteLocalModAction(msg);
        }

        public void DispatchSurvivalControl(int targetConnId, MsgDmSurvivalControl msg)
        {
            if (targetConnId == -1)
            {
                ExecuteLocalSurvivalControl(msg);
                if (NetworkServer.active)
                {
                    foreach (var kvp in NetworkServer.connections)
                    {
                        if (kvp.Value != null && kvp.Value.connectionId != 0)
                            kvp.Value.Send(msg);
                    }
                }
                return;
            }

            int localId = DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0;
            if (targetConnId == 0 || targetConnId == localId || !NetworkServer.active)
            {
                ExecuteLocalSurvivalControl(msg);
            }
            else if (NetworkServer.connections.TryGetValue(targetConnId, out NetworkConnectionToClient conn) && conn != null)
            {
                conn.Send(msg);
                string targetName = GetPlayerDisplayName(targetConnId);
                DaggerfallUI.AddHUDText($"[DM Supervivencia] Ajuste enviado a {targetName}.");
            }
        }

        private void OnClientReceiveSurvivalControl(MsgDmSurvivalControl msg)
        {
            ExecuteLocalSurvivalControl(msg);
        }

        private string GetPlayerDisplayName(int connId)
        {
            if (connId == -1) return "Toda la Party";
            if (connId == 0) return "DM / Host";
            if (DFUNetworkManager.Instance != null &&
                DFUNetworkManager.Instance.connectedPlayerProfiles.TryGetValue(connId, out MsgPlayerProfile prof))
            {
                return $"{prof.playerName} (ID {connId})";
            }
            return $"Jugador ID {connId}";
        }

        #endregion

        #region Local Execution — Mounts, Vehicles & Mod Powers

        private void ExecuteLocalModAction(MsgDmModAction msg)
        {
            try
            {
                switch ((DmModActionType)msg.actionType)
                {
                    case DmModActionType.GrantAndMountHorse:
                        ExecuteHorseOrCart(msg.intParam1 == 1);
                        break;
                    case DmModActionType.SpawnDragon:
                        ExecuteDragonAction(msg.intParam1);
                        break;
                    case DmModActionType.LearnNecromancyAll:
                        ExecuteNecromancyAction(msg.intParam1);
                        break;
                    case DmModActionType.LearnWeathermancerAll:
                        ExecuteWeathermancerLearnAll();
                        break;
                    case DmModActionType.GrantDruidKit:
                        ExecuteGrantDruidKit();
                        break;
                    case DmModActionType.DruidWildshape:
                        ExecuteDruidWildshape(msg.intParam1);
                        break;
                    case DmModActionType.VampirismAction:
                        ExecuteVampirismAction(msg.intParam1);
                        break;
                    case DmModActionType.SpawnAirship:
                        ExecuteAirshipAction(msg.intParam1, msg.intParam2);
                        break;
                    case DmModActionType.SpawnWaterBoat:
                        ExecuteWaterBoatAction(msg.intParam1, msg.intParam2);
                        break;
                    case DmModActionType.AdjustCharacterLevel:
                        ExecuteAdjustCharacterLevel(msg.intParam1, msg.intParam2);
                        break;
                    case DmModActionType.DespawnAirship:
                        ExecuteDespawnAirship();
                        break;
                    case DmModActionType.DespawnBoats:
                        ExecuteDespawnBoats();
                        break;
                    case DmModActionType.LearnArcaneMageKit:
                        ExecuteLearnArcaneMageKit();
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DM Mods] Error executing {(DmModActionType)msg.actionType}: {ex}");
                DaggerfallUI.AddHUDText($"[DM] Error ejecutando acción: {ex.Message}");
            }
        }

        private void EnsureSpellbook(PlayerEntity player)
        {
            if (player != null && GameManager.Instance.ItemHelper != null)
            {
                GameManager.Instance.ItemHelper.AddSpellbookItem(player);
            }
        }

        private bool TryRunConsoleCommand(string cmdName, out string output, params string[] args)
        {
            output = string.Empty;
            if (!ConsoleCommandsDatabase.HasCommand(cmdName))
                return false;

            output = ConsoleCommandsDatabase.ExecuteCommand(cmdName, args);
            return true;
        }

        // --- 1. HORSE / CART (Vanilla + Free Rein) ---
        private void ExecuteHorseOrCart(bool isCart)
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            int templateIdx = isCart ? (int)Transportation.Small_cart : (int)Transportation.Horse;
            if (!player.Items.Contains(ItemGroups.Transportation, templateIdx))
            {
                DaggerfallUnityItem item = ItemBuilder.CreateItem(ItemGroups.Transportation, templateIdx);
                player.Items.AddItem(item);
            }

            if (isCart && !player.Items.Contains(ItemGroups.Transportation, (int)Transportation.Horse))
            {
                DaggerfallUnityItem horseItem = ItemBuilder.CreateItem(ItemGroups.Transportation, (int)Transportation.Horse);
                player.Items.AddItem(horseItem);
            }

            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                DaggerfallUI.AddHUDText(isCart
                    ? "[DM Montura] Carreta añadida al inventario (sal al exterior para montar)."
                    : "[DM Montura] Caballo añadido al inventario (sal al exterior para montar).");
                return;
            }

            TransportManager tm = GameManager.Instance.TransportManager;
            if (tm != null)
            {
                tm.TransportMode = isCart ? TransportModes.Cart : TransportModes.Horse;
            }

            DaggerfallUI.AddHUDText(isCart
                ? "[DM Montura] Carreta lista y montada."
                : "[DM Montura] Caballo listo y montado.");
        }

        // --- 2. DRAGON RIDER ---
        private void ExecuteDragonAction(int mode)
        {
            Type drType = FindModType("DragonRider.DragonRider");
            if (drType == null)
            {
                DaggerfallUI.AddHUDText("[DM Dragón] El mod 'Dragon Rider' no está activo.");
                return;
            }

            if (mode == 2) // Despawn
            {
                if (TryRunConsoleCommand("dragon_despawn", out string res))
                    DaggerfallUI.AddHUDText($"[DM Dragón] {res}");
                return;
            }

            if (mode == 3) // Give Egg + Gems
            {
                TryRunConsoleCommand("dragon_giveegg", out _);
                TryRunConsoleCommand("dragon_gems", out _);
                DaggerfallUI.AddHUDText("[DM Dragón] Huevo de Dragón y gemas elementales añadidos al inventario.");
                return;
            }

            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                DaggerfallUI.AddHUDText("[DM Dragón] Debes estar en exteriores para invocar un dragón.");
                return;
            }

            // Bypass egg hatch gate so DM/player can mount immediately
            SetStaticValue(drType, "dragonHatched", true);

            bool alreadyMounted = GetStaticBool(drType, "dragonMounted", false);
            if (!alreadyMounted)
            {
                if (GetStaticBool(drType, "dragonDeployed", false))
                {
                    drType.GetMethod("DestroyDragonBillboard", AnyStatic)?.Invoke(null, null);
                }

                MethodInfo placeMethod = drType.GetMethod("PlaceDragonBillboard", AnyStatic);
                if (placeMethod != null)
                {
                    placeMethod.Invoke(null, new object[] { false });
                }
                else
                {
                    TryRunConsoleCommand("dragon_spawn", out _);
                }
            }

            if (mode == 1) // Deploy & Mount immediately
            {
                if (!GetStaticBool(drType, "dragonMounted", false))
                {
                    drType.GetMethod("MountDragon", AnyStatic)?.Invoke(null, null);
                }
                DaggerfallUI.AddHUDText("[DM Dragón] Dragón invocado y montado. ¡Listo para volar!");
            }
            else
            {
                DaggerfallUI.AddHUDText("[DM Dragón] Dragón invocado detrás de ti, listo para montar.");
            }
        }

        // --- 3. ASTRID'S GUIDE TO NECROMANCY ---
        private void ExecuteNecromancyAction(int mode)
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            if (mode == 1) // Book
            {
                if (TryRunConsoleCommand("astrid_book", out string bookRes))
                    DaggerfallUI.AddHUDText($"[DM Nigromancia] {bookRes}");
                else
                    DaggerfallUI.AddHUDText("[DM Nigromancia] El mod 'Astrid's Guide to Necromancy' no está activo.");
                return;
            }

            if (mode == 2) // Test corpse (authoritative & multiplayer-synced Knight corpse for Astrid's Guide to Necromancy)
            {
                if (DFUNetworkManager.Instance != null && NetworkSession.ShouldHandleSpawns)
                {
                    DaggerfallLoot corpse = DFUNetworkManager.Instance.SpawnCorpseInFrontOfPlayer(MobileTypes.Knight);
                    if (corpse != null)
                    {
                        DaggerfallUI.AddHUDText("[DM Nigromancia] Cadáver humano invocado y sincronizado para reanimación.");
                        return;
                    }
                }
                if (TryRunConsoleCommand("test_corpse", out string corpseRes))
                    DaggerfallUI.AddHUDText($"[DM Nigromancia] {corpseRes}");
                else
                    DaggerfallUI.AddHUDText("[DM Nigromancia] Solo el Host puede invocar cadáveres sincronizados.");
                return;
            }

            // Learn all necromancy spells
            EnsureSpellbook(player);
            if (TryRunConsoleCommand("embrace_darkness", out string res))
            {
                TryRunConsoleCommand("astrid_book", out _);
                DaggerfallUI.AddHUDText($"[DM Nigromancia] {res}");
                return;
            }

            Type necroType = FindModType("VoxsNecromancyMod.VoxsNecromancy");
            if (necroType != null)
            {
                MethodInfo grant = necroType.GetMethod("GrantAllSpells", AnyStatic);
                if (grant != null)
                {
                    grant.Invoke(null, new object[] { player });
                    DaggerfallUI.AddHUDText("[DM Nigromancia] Todos los trucos de nigromante añadidos al grimorio.");
                    return;
                }
            }

            DaggerfallUI.AddHUDText("[DM Nigromancia] El mod 'Astrid's Guide to Necromancy' no está activo.");
        }

        private void SpawnNecromancyTestCorpseForTarget(int targetConnId)
        {
            DFUNetworkManager netMgr = DFUNetworkManager.Instance;
            if (netMgr == null || !NetworkSession.ShouldHandleSpawns)
            {
                DaggerfallUI.AddHUDText("[DM Nigromancia] Solo el Host/DM puede invocar cadáveres.");
                return;
            }

            int spawned = 0;
            if (targetConnId == -1)
            {
                if (netMgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Knight) != null)
                    spawned++;

                foreach (var kv in netMgr.remotePlayerPuppets)
                {
                    if (kv.Value != null)
                    {
                        Vector3 pos = kv.Value.transform.position + kv.Value.transform.forward * 2.0f;
                        if (netMgr.SpawnCorpseAtPosition(MobileTypes.Knight, pos) != null)
                            spawned++;
                    }
                }
            }
            else if (targetConnId == 0)
            {
                if (netMgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Knight) != null)
                    spawned++;
            }
            else if (netMgr.remotePlayerPuppets.TryGetValue(targetConnId, out NativePlayerPuppet puppet) && puppet != null)
            {
                Vector3 pos = puppet.transform.position + puppet.transform.forward * 2.0f;
                if (netMgr.SpawnCorpseAtPosition(MobileTypes.Knight, pos) != null)
                    spawned++;
            }
            else
            {
                // Fallback: spawn in front of DM if puppet isn't in scene
                if (netMgr.SpawnCorpseInFrontOfPlayer(MobileTypes.Knight) != null)
                    spawned++;
            }

            if (spawned > 0)
                DaggerfallUI.AddHUDText($"[DM Nigromancia] {spawned} cadáver(es) humano(s) invocado(s) y sincronizado(s).");
            else
                DaggerfallUI.AddHUDText("[DM Nigromancia] No se pudo invocar el cadáver.");
        }

        // --- 4. WEATHERMANCER ---
        private void ExecuteWeathermancerLearnAll()
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            EnsureSpellbook(player);
            bool gaveBase = TryRunConsoleCommand("weather_givespells", out _);
            bool gaveTornado = TryRunConsoleCommand("weather_tornado", out _);

            if (gaveBase || gaveTornado)
            {
                DaggerfallUI.AddHUDText("[DM Clima] Aprendidos los 6 hechizos de Weathermancer (incluido Tornado).");
            }
            else
            {
                DaggerfallUI.AddHUDText("[DM Clima] El mod 'Weathermancer' no está activo.");
            }
        }

        // --- 5. BORROWED SKINS (DRUID) ---
        private void ExecuteGrantDruidKit()
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            Type tomeType = FindModType("DruidWildshape.DruidTome");
            if (tomeType == null)
            {
                DaggerfallUI.AddHUDText("[DM Druida] El mod 'BorrowedSkins' no está activo.");
                return;
            }

            EnsureSpellbook(player);

            MethodInfo grantSpells = tomeType.GetMethod("GrantSpells", AnyStatic);
            grantSpells?.Invoke(null, null);

            MethodInfo createBook = tomeType.GetMethod("CreateBookItem", AnyStatic);
            if (createBook != null)
            {
                DaggerfallUnityItem book = createBook.Invoke(null, null) as DaggerfallUnityItem;
                if (book != null)
                    player.Items.AddItem(book);
            }

            DaggerfallUI.AddHUDText("[DM Druida] Convertido en Druida: 7 hechizos de metamorfosis y tomo añadidos.");
        }

        private void ExecuteDruidWildshape(int formIndex)
        {
            Type controllerType = FindModType("DruidWildshape.WildshapeController");
            Type spellEffectType = FindModType("DruidWildshape.WildshapeSpellEffect");
            if (controllerType == null)
            {
                DaggerfallUI.AddHUDText("[DM Druida] El mod 'BorrowedSkins' no está activo.");
                return;
            }

            EntityEffectManager efm = GameManager.Instance.PlayerEffectManager;
            object controller = controllerType.GetProperty("Instance", AnyStatic)?.GetValue(null, null);

            if (formIndex <= 0) // Revert to human
            {
                spellEffectType?.GetMethod("CancelAllShapes", AnyStatic)?.Invoke(null, new object[] { efm });
                controllerType.GetMethod("EndShape", AnyInstance)?.Invoke(controller, null);
                DaggerfallUI.AddHUDText("[DM Druida] Forma humana restaurada.");
                return;
            }

            string effectKey;
            string formLabel;
            switch (formIndex)
            {
                case 1: effectKey = "Wildshape-Bear"; formLabel = "Oso"; break;
                case 2: effectKey = "Wildshape-Spider"; formLabel = "Araña"; break;
                case 3: effectKey = "Wildshape-Rat"; formLabel = "Rata"; break;
                case 4: effectKey = "Wildshape-Bat"; formLabel = "Murciélago"; break;
                case 5: effectKey = "Wildshape-Slaughterfish"; formLabel = "Pez Carnicero"; break;
                default: return;
            }

            // Assign real Wildshape spell effect so duration, stats, and revert key (F) work natively
            if (efm != null && GameManager.Instance.EntityEffectBroker != null &&
                GameManager.Instance.EntityEffectBroker.GetEffectTemplate(effectKey) != null)
            {
                EffectSettings settings = BaseEntityEffect.DefaultEffectSettings();
                settings.DurationBase = 60;
                settings.DurationPlus = 10;
                settings.DurationPerLevel = 1;

                EffectBundleSettings bundleSettings = new EffectBundleSettings
                {
                    Version = EntityEffectBroker.CurrentSpellVersion,
                    BundleType = BundleTypes.Spell,
                    TargetType = TargetTypes.CasterOnly,
                    ElementType = ElementTypes.Magic,
                    Name = $"Wildshape ({formLabel})",
                    Effects = new EffectEntry[] { new EffectEntry(effectKey, settings) }
                };

                EntityEffectBundle bundle = new EntityEffectBundle(bundleSettings, GameManager.Instance.PlayerEntityBehaviour);
                efm.AssignBundle(bundle, AssignBundleFlags.BypassSavingThrows);
                DaggerfallUI.AddHUDText($"[DM Druida] Transformado en {formLabel} (pulsa tecla de revertir para volver).");
                return;
            }

            // Fallback direct BeginShape if effect template not found
            if (controller != null)
            {
                Type formEnumType = FindModType("DruidWildshape.WildshapeForm");
                MethodInfo beginShape = controllerType.GetMethod("BeginShape", AnyInstance);
                if (formEnumType != null && beginShape != null)
                {
                    object enumVal = Enum.ToObject(formEnumType, formIndex);
                    beginShape.Invoke(controller, new object[] { enumVal });
                    DaggerfallUI.AddHUDText($"[DM Druida] Transformado en {formLabel}.");
                }
            }
        }

        // --- 6. VAMPIRISM (Vanilla + Astrid's Guide to Vampirism) ---
        private void ExecuteVampirismAction(int mode)
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            EntityEffectManager efm = GameManager.Instance.PlayerEffectManager;
            if (player == null || efm == null) return;

            Type astridVampType = FindModType("VoxsVampirismMod.VoxsVampirism");

            switch (mode)
            {
                case 0: // Turn into Vampire (multiplayer-safe, no destructive 2-week time-skip or cemetery TP)
                    if (!efm.HasVampirism())
                    {
                        EnsureSpellbook(player);
                        EntityEffectBundle vampBundle = efm.CreateVampirismCurse();
                        efm.AssignBundle(vampBundle, AssignBundleFlags.BypassSavingThrows);
                        player.AssignPlayerVampireSpells(VampireClans.Lyrezi);
                    }

                    if (astridVampType != null)
                    {
                        EnsureSpellbook(player);
                        astridVampType.GetMethod("GrantVampireBook", AnyStatic)?.Invoke(null, new object[] { player });
                        astridVampType.GetMethod("GrantSpellsFromBook", AnyStatic)?.Invoke(null, new object[] { player });
                    }

                    DaggerfallUI.AddHUDText("[DM Vampiro] ¡Transformación vampírica completada!");
                    break;

                case 1: // Cure Vampirism
                    if (efm.HasVampirism())
                    {
                        VampirismEffect vampEff = efm.GetRacialOverrideEffect() as VampirismEffect;
                        if (vampEff != null)
                        {
                            vampEff.CureVampirism();
                            DaggerfallUI.AddHUDText("[DM Vampiro] Maldición vampírica curada.");
                        }
                        else if (TryRunConsoleCommand("vamp_cureme", out string cureRes))
                        {
                            DaggerfallUI.AddHUDText($"[DM Vampiro] {cureRes}");
                        }
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText("[DM Vampiro] El personaje no es vampiro.");
                    }
                    break;

                case 2: // Reopen Vampire Clan Ceremony (Astrid's Guide to Vampirism)
                    if (!efm.HasVampirism())
                    {
                        DaggerfallUI.AddHUDText("[DM Vampiro] Primero convierte al personaje en vampiro.");
                        return;
                    }
                    if (TryRunConsoleCommand("choose_vamp_clan", out string clanRes))
                    {
                        DaggerfallUI.AddHUDText($"[DM Vampiro] {clanRes}");
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText("[DM Vampiro] Selector de clan requiere 'Astrid's Guide to Vampirism'.");
                    }
                    break;

                case 3: // Sate Blood & Humanity
                    if (efm.HasVampirism())
                    {
                        TryRunConsoleCommand("setblood", out _, "10");
                        TryRunConsoleCommand("sethumanity", out _, "10");
                        TryRunConsoleCommand("vamp_feedme", out _);
                        DaggerfallUI.AddHUDText("[DM Vampiro] Sangre y Humanidad restauradas al máximo.");
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText("[DM Vampiro] El personaje no es vampiro.");
                    }
                    break;

                case 4: // Give Astrid Vampire Book & Spells
                    EnsureSpellbook(player);
                    if (astridVampType != null)
                    {
                        astridVampType.GetMethod("GrantVampireBook", AnyStatic)?.Invoke(null, new object[] { player });
                        astridVampType.GetMethod("GrantSpellsFromBook", AnyStatic)?.Invoke(null, new object[] { player });
                        DaggerfallUI.AddHUDText("[DM Vampiro] Grimorio y poderes de Astrid's Guide to Vampirism otorgados.");
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText("[DM Vampiro] El mod 'Astrid's Guide to Vampirism' no está activo.");
                    }
                    break;
            }
        }

        // --- 7. AIRSHIPS (Floating Ship) ---
        private void ExecuteAirshipAction(int shipSize, int instantBoard)
        {
            Type airMgrType = FindModType("Airships.AirshipsModManager");
            Type airHelperType = FindModType("Airships.AirshipsHelper");
            if (airMgrType == null || airHelperType == null)
            {
                DaggerfallUI.AddHUDText("[DM Aeronave] El mod 'Airships' no está activo.");
                return;
            }

            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                DaggerfallUI.AddHUDText("[DM Aeronave] Debes estar en exteriores para invocar un barco flotante.");
                return;
            }

            object airMgr = airMgrType.GetProperty("Instance", AnyStatic)?.GetValue(null, null)
                            ?? airMgrType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (airMgr == null)
            {
                DaggerfallUI.AddHUDText("[DM Aeronave] AirshipsModManager no inicializado todavía.");
                return;
            }

            Transform playerShips = airMgrType.GetProperty("PlayerShips", AnyInstance)?.GetValue(airMgr, null) as Transform;
            FieldInfo ownsShipField = airMgrType.GetField("playerOwnsShip", AnyInstance);

            if (shipSize >= 1 && shipSize <= 3)
            {
                // Replace any existing player ship cleanly before creating the requested size
                if (playerShips != null && playerShips.childCount > 0)
                {
                    for (int i = playerShips.childCount - 1; i >= 0; i--)
                    {
                        Transform child = playerShips.GetChild(i);
                        child.gameObject.SetActive(false);
                        DestroyImmediate(child.gameObject);
                    }
                }

                MethodInfo createShip = airHelperType.GetMethod("CreateShip", AnyStatic, null,
                    new Type[] { typeof(int), typeof(int), typeof(bool) }, null);
                if (createShip != null)
                {
                    createShip.Invoke(null, new object[] { shipSize, 0 /* ShipAI.Player */, false });
                    ownsShipField?.SetValue(airMgr, true);
                }
            }

            bool ownsNow = ownsShipField != null && Convert.ToBoolean(ownsShipField.GetValue(airMgr));
            if (!ownsNow || playerShips == null || playerShips.childCount == 0)
            {
                DaggerfallUI.AddHUDText("[DM Aeronave] No se pudo crear la aeronave.");
                return;
            }

            if (instantBoard == 1)
            {
                GameObject playerShipGo = airMgrType.GetProperty("PlayerShip", AnyInstance)?.GetValue(airMgr, null) as GameObject;
                if (playerShipGo != null && playerShipGo.activeSelf)
                    playerShipGo.SetActive(false); // Ensure InstantShipSummon spawns & boards instead of hiding

                airHelperType.GetMethod("InstantShipSummon", AnyStatic)?.Invoke(null, null);
                string sizeLabel = shipSize == 1 ? "Pequeña" : (shipSize == 2 ? "Mediana" : "Grande");
                DaggerfallUI.AddHUDText($"[DM Aeronave] Barco flotante ({sizeLabel}) invocado y listo para pilotar.");
            }
            else
            {
                airHelperType.GetMethod("SummonPlayerShip", AnyStatic)?.Invoke(null, new object[] { false });
                DaggerfallUI.AddHUDText("[DM Aeronave] Aeronave invocada hacia tu posición.");
            }
        }

        // --- 8. COME SAIL AWAY & VANILLA SHIPS (Water Boats) ---
        private void ExecuteWaterBoatAction(int mode, int variant)
        {
            if (mode == 2) // Vanilla Small Ship
            {
                DaggerfallBankManager.AssignShipToPlayer(ShipType.Small);
                DaggerfallUI.AddHUDText("[DM Barco] Barco pequeño (vanilla) asignado al jugador.");
                return;
            }

            if (mode == 3) // Vanilla Large Ship
            {
                DaggerfallBankManager.AssignShipToPlayer(ShipType.Large);
                DaggerfallUI.AddHUDText("[DM Barco] Barco grande (vanilla) asignado al jugador.");
                return;
            }

            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaType == null)
            {
                DaggerfallUI.AddHUDText("[DM Barco] El mod 'Come Sail Away' no está activo.");
                return;
            }

            int clampedVariant = Mathf.Clamp(variant, 0, 6);

            if (mode == 1) // Give Boat Deed
            {
                if (TryRunConsoleCommand("giveboat", out string deedRes, "0", clampedVariant.ToString()))
                    DaggerfallUI.AddHUDText($"[DM Barco] Escritura de bote añadida al inventario (Variante {clampedVariant}). {deedRes}");
                else
                    DaggerfallUI.AddHUDText("[DM Barco] Comando 'giveboat' no disponible.");
                return;
            }

            // Mode 0: Place boat in water / where looking
            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                DaggerfallUI.AddHUDText("[DM Barco] Debes estar en exteriores cerca del agua para spawnear un bote.");
                return;
            }

            object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (csa != null)
            {
                try
                {
                    Camera cam = GameManager.Instance.MainCamera;
                    Transform playerTf = GameManager.Instance.PlayerObject.transform;
                    Vector3 origin = cam != null ? cam.transform.position : playerTf.position + Vector3.up * 1.5f;
                    Vector3 forward = cam != null ? cam.transform.forward : playerTf.forward;
                    Vector3 flatForward = new Vector3(forward.x, 0f, forward.z).normalized;
                    if (flatForward.sqrMagnitude < 0.01f) flatForward = Vector3.forward;

                    float waterLevel = 0f;
                    PropertyInfo waterProp = csaType.GetProperty("WaterLevel", AnyInstance);
                    if (waterProp != null)
                        waterLevel = Convert.ToSingle(waterProp.GetValue(csa, null));

                    Terrain targetTerrain = null;
                    Vector3 spawnPos = playerTf.position + flatForward * 6f;
                    spawnPos.y = waterLevel;

                    if (Physics.Raycast(origin, forward, out RaycastHit hit, 80f))
                    {
                        targetTerrain = hit.collider.GetComponent<Terrain>() ?? hit.collider.GetComponentInParent<Terrain>();
                        spawnPos = new Vector3(hit.point.x, waterLevel, hit.point.z);
                    }

                    if (targetTerrain == null)
                    {
                        // Probe straight down around spawnPos to grab active Terrain
                        if (Physics.Raycast(spawnPos + Vector3.up * 200f, Vector3.down, out RaycastHit downHit, 400f))
                            targetTerrain = downHit.collider.GetComponent<Terrain>() ?? downHit.collider.GetComponentInParent<Terrain>();
                    }

                    if (targetTerrain == null)
                        targetTerrain = Terrain.activeTerrain;

                    MethodInfo placeBoat = csaType.GetMethod("PlaceBoat", AnyInstance, null,
                        new Type[] { typeof(Vector3), typeof(Vector3), typeof(int), typeof(int), typeof(Terrain) }, null);

                    if (placeBoat != null && targetTerrain != null)
                    {
                        placeBoat.Invoke(csa, new object[] { spawnPos, flatForward, 0, clampedVariant, targetTerrain });
                        DaggerfallUI.AddHUDText($"[DM Barco] Bote spawneado en el agua (Variante {clampedVariant}).");
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DM Barco] Direct PlaceBoat failed, falling back to console command: {ex.Message}");
                }
            }

            if (TryRunConsoleCommand("placeboat", out string placeRes, "0", clampedVariant.ToString()))
            {
                DaggerfallUI.AddHUDText($"[DM Barco] {placeRes}");
            }
            else
            {
                DaggerfallUI.AddHUDText("[DM Barco] No se pudo colocar el bote. Apunta al agua o usa 'Dar Escritura de Bote'.");
            }
        }

        #endregion

        #region Climates & Calories — Runtime Control & Telemetry

        private bool IsClimatesCaloriesLoaded()
        {
            return FindModType("ClimatesCalories.ClimateCalories") != null;
        }

        private void EnforceLocalSurvivalOverrides()
        {
            Type ccType = FindModType("ClimatesCalories.ClimateCalories");
            if (ccType == null)
                return;

            Type climatesType = FindModType("ClimatesCalories.Climates");
            if (localTempOffsetActive && climatesType != null)
            {
                SetStaticValue(climatesType, "offSet", localTempOffsetValue);
            }

            if (localFreezeConsumption)
            {
                uint nowMins = GetCurrentClassicMinutes();
                Type hungerType = FindModType("ClimatesCalories.Hunger");
                if (hungerType != null)
                {
                    if (nowMins > 0) SetStaticValue(hungerType, "ateTime", nowMins);
                    SetStaticValue(hungerType, "hunger", (uint)0);
                    SetStaticValue(hungerType, "hungry", false);
                    SetStaticValue(hungerType, "starving", false);
                    SetStaticValue(hungerType, "starvDays", (uint)0);
                    SetStaticValue(hungerType, "starvCounter", 0);
                }

                SetStaticValue(ccType, "thirst", 0);
                SetStaticValue(ccType, "wetCount", 0);
                SetStaticValue(ccType, "attCount", 0);
                SetStaticValue(ccType, "isExhausted", false);

                Type sleepType = FindModType("ClimatesCalories.Sleep");
                if (sleepType != null)
                {
                    if (nowMins > 0) SetStaticValue(sleepType, "wakeOrSleepTime", nowMins);
                    SetStaticValue(sleepType, "awakeOrAsleepHours", (uint)0);
                    SetStaticValue(sleepType, "sleepyCounter", 0);
                    SetStaticValue(sleepType, "sleepy", false);
                    SetStaticValue(sleepType, "exhausted", false);
                }
            }
        }

        private void ExecuteLocalSurvivalControl(MsgDmSurvivalControl msg)
        {
            Type ccType = FindModType("ClimatesCalories.ClimateCalories");
            if (ccType == null)
            {
                DaggerfallUI.AddHUDText("[DM Clima & Calorías] El mod 'Climates & Calories' no está activo.");
                return;
            }

            Type climatesType = FindModType("ClimatesCalories.Climates");
            Type hungerType = FindModType("ClimatesCalories.Hunger");
            Type sleepType = FindModType("ClimatesCalories.Sleep");
            Type tavernType = FindModType("ClimatesCalories.TavernWindow");
            uint nowMins = GetCurrentClassicMinutes();

            switch ((DmSurvivalActionType)msg.actionType)
            {
                case DmSurvivalActionType.SyncGlobalOverrides:
                    localFreezeConsumption = msg.freezeConsumption;
                    localTempOffsetActive = msg.hasTemperatureOffset;
                    localTempOffsetValue = msg.temperatureOffset;

                    if (climatesType != null)
                    {
                        SetStaticValue(climatesType, "offSet", localTempOffsetActive ? localTempOffsetValue : 0);
                        climatesType.GetMethod("TemperatureCalculator", AnyStatic)?.Invoke(null, null);
                    }

                    if (msg.applyClothDamageFlag)
                    {
                        SetStaticValue(ccType, "clothDmg", msg.clothDamageEnabled);
                    }

                    if (localFreezeConsumption)
                        EnforceLocalSurvivalOverrides();

                    DaggerfallUI.AddHUDText($"[DM Clima & Calorías] Reglas actualizadas (Temp Offset: {(localTempOffsetActive ? localTempOffsetValue.ToString("+0;-0;0") : "Natural")}, Congelar Consumos: {(localFreezeConsumption ? "ON" : "OFF")}).");
                    break;

                case DmSurvivalActionType.RestoreAllNeeds:
                    if (hungerType != null)
                    {
                        if (nowMins > 0) SetStaticValue(hungerType, "ateTime", nowMins);
                        SetStaticValue(hungerType, "hunger", (uint)0);
                        SetStaticValue(hungerType, "hungry", false);
                        SetStaticValue(hungerType, "starving", false);
                        SetStaticValue(hungerType, "starvDays", (uint)0);
                        SetStaticValue(hungerType, "starvCounter", 0);
                    }
                    SetStaticValue(ccType, "thirst", 0);
                    SetStaticValue(ccType, "wetCount", 0);
                    SetStaticValue(ccType, "attCount", 0);
                    SetStaticValue(ccType, "isExhausted", false);
                    ccType.GetMethod("RefillWater", AnyStatic)?.Invoke(null, new object[] { 100f, true });
                    if (sleepType != null)
                    {
                        if (nowMins > 0) SetStaticValue(sleepType, "wakeOrSleepTime", nowMins);
                        SetStaticValue(sleepType, "awakeOrAsleepHours", (uint)0);
                        SetStaticValue(sleepType, "sleepyCounter", 0);
                        SetStaticValue(sleepType, "sleepy", false);
                        SetStaticValue(sleepType, "exhausted", false);
                    }
                    if (tavernType != null)
                        SetStaticValue(tavernType, "drunk", 0);
                    DaggerfallUI.AddHUDText("[DM Clima & Calorías] Todas las necesidades restauradas (saciado, hidratado, descansado, seco).");
                    break;

                case DmSurvivalActionType.SetHunger:
                    if (hungerType != null)
                    {
                        if (msg.intParam1 == 0) // Full
                        {
                            if (nowMins > 0) SetStaticValue(hungerType, "ateTime", nowMins);
                            SetStaticValue(hungerType, "hunger", (uint)0);
                            SetStaticValue(hungerType, "hungry", false);
                            SetStaticValue(hungerType, "starving", false);
                            SetStaticValue(hungerType, "starvDays", (uint)0);
                            SetStaticValue(hungerType, "starvCounter", 0);
                            DaggerfallUI.AddHUDText("[DM Calorías] Personaje completamente alimentado.");
                        }
                        else if (msg.intParam1 == 1) // Hungry
                        {
                            uint minsAgo = 960; // 16 hours
                            if (nowMins > minsAgo) SetStaticValue(hungerType, "ateTime", nowMins - minsAgo);
                            SetStaticValue(hungerType, "hunger", minsAgo);
                            SetStaticValue(hungerType, "hungry", true);
                            SetStaticValue(hungerType, "starving", false);
                            DaggerfallUI.AddHUDText("[DM Calorías] Estado cambiado a Hambriento.");
                        }
                        else // Starving
                        {
                            uint minsAgo = 2880; // 48 hours
                            if (nowMins > minsAgo) SetStaticValue(hungerType, "ateTime", nowMins - minsAgo);
                            SetStaticValue(hungerType, "hunger", minsAgo);
                            SetStaticValue(hungerType, "hungry", true);
                            SetStaticValue(hungerType, "starving", true);
                            SetStaticValue(hungerType, "starvDays", (uint)2);
                            DaggerfallUI.AddHUDText("[DM Calorías] Estado cambiado a Inanición.");
                        }
                    }
                    break;

                case DmSurvivalActionType.SetThirst:
                    SetStaticValue(ccType, "thirst", Mathf.Max(0, msg.intParam1));
                    if (msg.intParam1 <= 0)
                    {
                        ccType.GetMethod("RefillWater", AnyStatic)?.Invoke(null, new object[] { 100f, true });
                        DaggerfallUI.AddHUDText("[DM Calorías] Sed saciada y cantimplora recargada.");
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText($"[DM Calorías] Nivel de sed ajustado a {msg.intParam1}.");
                    }
                    break;

                case DmSurvivalActionType.SetSleep:
                    if (sleepType != null)
                    {
                        if (msg.intParam1 == 0) // Rested
                        {
                            if (nowMins > 0) SetStaticValue(sleepType, "wakeOrSleepTime", nowMins);
                            SetStaticValue(sleepType, "awakeOrAsleepHours", (uint)0);
                            SetStaticValue(sleepType, "sleepyCounter", 0);
                            SetStaticValue(sleepType, "sleepy", false);
                            SetStaticValue(sleepType, "exhausted", false);
                            SetStaticValue(ccType, "isExhausted", false);
                            DaggerfallUI.AddHUDText("[DM Calorías] Sueño y fatiga restaurados.");
                        }
                        else if (msg.intParam1 == 1) // Sleepy
                        {
                            SetStaticValue(sleepType, "sleepyCounter", 60);
                            SetStaticValue(sleepType, "sleepy", true);
                            SetStaticValue(sleepType, "exhausted", false);
                            DaggerfallUI.AddHUDText("[DM Calorías] Estado cambiado a Somnoliento.");
                        }
                        else // Exhausted
                        {
                            SetStaticValue(sleepType, "sleepyCounter", 180);
                            SetStaticValue(sleepType, "sleepy", true);
                            SetStaticValue(sleepType, "exhausted", true);
                            DaggerfallUI.AddHUDText("[DM Calorías] Estado cambiado a Agotado.");
                        }
                    }
                    break;

                case DmSurvivalActionType.SetWetness:
                    SetStaticValue(ccType, "wetCount", Mathf.Max(0, msg.intParam1));
                    DaggerfallUI.AddHUDText(msg.intParam1 <= 0
                        ? "[DM Clima] Personaje secado por completo."
                        : $"[DM Clima] Humedad del personaje fijada en {msg.intParam1}.");
                    break;

                case DmSurvivalActionType.SetDrunk:
                    if (tavernType != null)
                    {
                        SetStaticValue(tavernType, "drunk", Mathf.Max(0, msg.intParam1));
                        DaggerfallUI.AddHUDText(msg.intParam1 <= 0
                            ? "[DM Calorías] Ebriedad eliminada (sobrio)."
                            : $"[DM Calorías] Nivel de ebriedad fijado en {msg.intParam1}.");
                    }
                    break;

                case DmSurvivalActionType.GrantSurvivalSupply:
                    GrantSurvivalSupplyLocally(msg.intParam1, ccType);
                    break;
            }

            // Refresh telemetry immediately after any adjustment
            UpdateAndSendTelemetry();
        }

        private void GrantSurvivalSupplyLocally(int supplyType, Type ccType)
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            switch (supplyType)
            {
                case 0: // Full Survival Kit
                    GiveCustomItem(player, 531, 5); // Rations x5
                    GiveCustomItem(player, 539, 1); // Waterskin
                    GiveCustomItem(player, 530, 1); // Camping Equipment
                    GiveCustomItem(player, 540, 1); // Skillet
                    GiveCustomItem(player, 537, 2); // Cooked Meat x2
                    ccType?.GetMethod("RefillWater", AnyStatic)?.Invoke(null, new object[] { 100f, true });
                    DaggerfallUI.AddHUDText("[DM Suministros] Kit completo de supervivencia entregado (Raciones, Cantimplora, Campamento, Sartén, Carne).");
                    break;

                case 1: // Rations x5
                    GiveCustomItem(player, 531, 5);
                    DaggerfallUI.AddHUDText("[DM Suministros] 5x Raciones añadidas al inventario.");
                    break;

                case 2: // Waterskin + Refill
                    GiveCustomItem(player, 539, 1);
                    ccType?.GetMethod("RefillWater", AnyStatic)?.Invoke(null, new object[] { 100f, true });
                    DaggerfallUI.AddHUDText("[DM Suministros] Cantimplora llena entregada.");
                    break;

                case 3: // Camping Equipment
                    if (!TryRunConsoleCommand("add_campequip", out _))
                        GiveCustomItem(player, 530, 1);
                    DaggerfallUI.AddHUDText("[DM Suministros] Equipo de campamento añadido.");
                    break;

                case 4: // Skillet
                    if (!TryRunConsoleCommand("add_skillet", out _))
                        GiveCustomItem(player, 540, 1);
                    DaggerfallUI.AddHUDText("[DM Suministros] Sartén de cocina añadida.");
                    break;

                case 5: // Deploy Tent Here
                    if (TryRunConsoleCommand("tent_rescue", out string tentRes))
                        DaggerfallUI.AddHUDText($"[DM Campamento] {tentRes}");
                    else
                        DaggerfallUI.AddHUDText("[DM Campamento] Comando 'tent_rescue' no disponible.");
                    break;
            }
        }

        private static void GiveCustomItem(PlayerEntity player, int templateIndex, int count)
        {
            for (int i = 0; i < count; i++)
            {
                try
                {
                    DaggerfallUnityItem item = ItemBuilder.CreateItem(ItemGroups.UselessItems2, templateIndex);
                    if (item != null)
                        player.Items.AddItem(item);
                }
                catch { }
            }
        }

        private MsgSurvivalTelemetry SampleLocalTelemetry()
        {
            int myConnId = DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0;
            string myName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player";

            Type ccType = FindModType("ClimatesCalories.ClimateCalories");
            if (ccType == null)
            {
                return new MsgSurvivalTelemetry
                {
                    connectionId = myConnId,
                    playerName = myName,
                    modLoaded = false
                };
            }

            Type climatesType = FindModType("ClimatesCalories.Climates");
            Type hungerType = FindModType("ClimatesCalories.Hunger");
            Type sleepType = FindModType("ClimatesCalories.Sleep");
            Type tavernType = FindModType("ClimatesCalories.TavernWindow");

            return new MsgSurvivalTelemetry
            {
                connectionId = myConnId,
                playerName = myName,
                modLoaded = true,
                natTemp = GetStaticInt(climatesType, "natTemp", 0),
                totalTemp = GetStaticInt(climatesType, "totalTemp", 0),
                tempOffset = GetStaticInt(climatesType, "offSet", 0),
                hungerMinutes = (int)GetStaticUInt(hungerType, "hunger", 0),
                isHungry = GetStaticBool(hungerType, "hungry", false),
                isStarving = GetStaticBool(hungerType, "starving", false),
                thirst = GetStaticInt(ccType, "thirst", 0),
                sleepyCounter = GetStaticInt(sleepType, "sleepyCounter", 0),
                isExhausted = GetStaticBool(sleepType, "exhausted", false) || GetStaticBool(ccType, "isExhausted", false),
                wetCount = GetStaticInt(ccType, "wetCount", 0),
                drunk = GetStaticInt(tavernType, "drunk", 0)
            };
        }

        private void UpdateAndSendTelemetry()
        {
            MsgSurvivalTelemetry snap = SampleLocalTelemetry();
            if (NetworkServer.active || !NetworkClient.isConnected)
            {
                snap.connectionId = 0;
                partyTelemetry[0] = snap;
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(snap);
            }
        }

        private void OnServerReceiveSurvivalTelemetry(NetworkConnection conn, MsgSurvivalTelemetry msg)
        {
            if (conn == null) return;
            msg.connectionId = conn.connectionId;
            partyTelemetry[conn.connectionId] = msg;
        }

        #endregion

        #region IMGUI — Mounts & Vehicles Section (Spawns Tab)

        public void DrawMountsAndVehiclesSection()
        {
            GUILayout.Space(8);
            GUILayout.Label("✦ MONTURAS, DRAGONES & NAVES (DM) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            DrawTargetSelector("Destinatario:", ref mountsTargetConnId, allowAllParty: true);
            GUILayout.Space(4);

            // --- Horse & Dragon ---
            GUILayout.Label("<color=#FFDF78><b>Monturas Listas para Montar:</b></color>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("🐎 Caballo (Montar Ya)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.GrantAndMountHorse, 0);
            }
            if (GUILayout.Button("🛒 Carreta (Montar)", GUI.skin.button, GUILayout.Height(26)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.GrantAndMountHorse, 1);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(3);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("🐉 Dragón (Spawnear y Montar)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnDragon, 1);
            }
            if (GUILayout.Button("🐉 Spawnear Cerca", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnDragon, 0);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dar Huevo + Gemas", GUI.skin.button, GUILayout.Height(22)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnDragon, 3);
            }
            if (GUILayout.Button("Despawn Dragón", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(22)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnDragon, 2);
            }
            GUILayout.EndHorizontal();

            // --- Floating Airships ---
            GUILayout.Space(6);
            GUILayout.Label("<color=#FFDF78><b>Barco Flotante / Aeronave (Airships):</b></color>");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Tamaño:", GUILayout.Width(55));
            string[] sizeLabels = new string[] { "Pequeña", "Mediana", "Grande" };
            int sizeIdx = Mathf.Clamp(selectedAirshipSize - 1, 0, 2);
            sizeIdx = GUILayout.Toolbar(sizeIdx, sizeLabels, GUILayout.Height(22));
            selectedAirshipSize = sizeIdx + 1;
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("⛵ Colocar Aeronave (Modo RTS Ghost)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                if (DFUNetworkManager.Instance != null)
                    DFUNetworkManager.Instance.showTtrpgSuite = false;
                DMRtsPlacementController.Instance?.StartAirshipPlacement(selectedAirshipSize);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Spawnear y Abordar", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(24)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnAirship, selectedAirshipSize, 1);
            }
            if (GUILayout.Button("Llamar", GUI.skin.button, GUILayout.Width(75), GUILayout.Height(24)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnAirship, 0, 0);
            }
            if (GUILayout.Button("Despawn Aeronave", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(135), GUILayout.Height(24)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.DespawnAirship, 0, 0);
            }
            GUILayout.EndHorizontal();

            // --- Water Boats & Ships ---
            GUILayout.Space(6);
            GUILayout.Label("<color=#FFDF78><b>Botes y Barcos en el Agua (Come Sail Away / Vanilla):</b></color>");
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Variante Bote: {selectedBoatVariant}", GUILayout.Width(105));
            selectedBoatVariant = Mathf.RoundToInt(GUILayout.HorizontalSlider(selectedBoatVariant, 0f, 6f));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("🚣 Colocar Bote (Modo RTS Ghost)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(28)))
            {
                if (DFUNetworkManager.Instance != null)
                    DFUNetworkManager.Instance.showTtrpgSuite = false;
                DMRtsPlacementController.Instance?.StartBoatPlacement(selectedBoatVariant, mountsTargetConnId);
            }
            if (GUILayout.Button("Despawn Botes", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Width(115), GUILayout.Height(28)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.DespawnBoats, 0, 0);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Spawnear Bote en Mira", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(24)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnWaterBoat, 0, selectedBoatVariant);
            }
            if (GUILayout.Button("📜 Dar Escritura Bote", GUI.skin.button, GUILayout.Height(24)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnWaterBoat, 1, selectedBoatVariant);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Dar Barco Vanilla (Pequeño)", GUI.skin.button, GUILayout.Height(22)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnWaterBoat, 2, 0);
            }
            if (GUILayout.Button("Dar Barco Vanilla (Grande)", GUI.skin.button, GUILayout.Height(22)))
            {
                DispatchModAction(mountsTargetConnId, DmModActionType.SpawnWaterBoat, 3, 0);
            }
            GUILayout.EndHorizontal();
        }

        #endregion

        #region IMGUI — Mod Archetypes & Powers Section (Party & DM Tab)

        public void DrawModArchetypesSection(int _ignoredLegacyTargetConnId)
        {
            GUILayout.Space(8);
            GUILayout.Label("✦ NIVEL, CLASES & TRANSFORMACIONES (MODS DM) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            // Dedicated prominent target selector (Self / any connected Client / All Party)
            DrawTargetSelector("Destinatario:", ref archetypeTargetConnId, allowAllParty: true);
            int targetConnId = archetypeTargetConnId;

            // 0. Level & Skills Control
            GUILayout.Space(6);
            GUILayout.Label("<color=#FFDF78><b>⬆ Subir Nivel y Habilidades:</b></color>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1 Nivel", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 1, 0);
            if (GUILayout.Button("+5 Niveles", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 5, 0);
            if (GUILayout.Button("Nivel 10", GUI.skin.button, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 10, 1);
            if (GUILayout.Button("Nivel 20", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 20, 1);
            if (GUILayout.Button("Nivel 30", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 30, 1);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+25 Skills Mágicas y Maná", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 25, 2);
            if (GUILayout.Button("+25 Todas las Skills", GUI.skin.button, GUILayout.Height(24)))
                DispatchModAction(targetConnId, DmModActionType.AdjustCharacterLevel, 25, 3);
            GUILayout.EndHorizontal();

            // 0.5 Arcane Mage Kit
            GUILayout.Space(4);
            GUILayout.Label("<color=#70B8FF><b>✨ Mago Arcano (Grimorio Base):</b></color>");
            if (GUILayout.Button("Convertir en Mago Arcano (Hechizos Esenciales + Skills Mágicas)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(24)))
            {
                DispatchModAction(targetConnId, DmModActionType.LearnArcaneMageKit, 0);
            }

            // 1. Necromancer
            GUILayout.Space(4);
            GUILayout.Label("<color=#D0A0FF><b>💀 Nigromante (Astrid's Guide to Necromancy):</b></color>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Aprender Todos los Trucos", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.LearnNecromancyAll, 0);
            }
            if (GUILayout.Button("Dar Grimorio", GUI.skin.button, GUILayout.Width(105), GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.LearnNecromancyAll, 1);
            }
            if (GUILayout.Button("Cadáver Prueba", GUI.skin.button, GUILayout.Width(115), GUILayout.Height(26)))
            {
                SpawnNecromancyTestCorpseForTarget(targetConnId);
            }
            GUILayout.EndHorizontal();

            // 2. Weathermancer
            GUILayout.Space(4);
            GUILayout.Label("<color=#88D8FF><b>⛈ Mago del Clima (Weathermancer):</b></color>");
            if (GUILayout.Button("Aprender Todos los Hechizos Climáticos (Tormenta, Ventisca, Niebla, Rayo, Tornado)", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.LearnWeathermancerAll, 0);
            }

            // 3. Druid (Borrowed Skins)
            GUILayout.Space(4);
            GUILayout.Label("<color=#78E08F><b>🐻 Druida (Borrowed Skins):</b></color>");
            if (GUILayout.Button("Convertirse en Druida (Aprender las 7 Formas + Tomo)", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.GrantDruidKit, 0);
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Oso")) DispatchModAction(targetConnId, DmModActionType.DruidWildshape, 1);
            if (GUILayout.Button("Araña")) DispatchModAction(targetConnId, DmModActionType.DruidWildshape, 2);
            if (GUILayout.Button("Rata")) DispatchModAction(targetConnId, DmModActionType.DruidWildshape, 3);
            if (GUILayout.Button("Murciélago")) DispatchModAction(targetConnId, DmModActionType.DruidWildshape, 4);
            if (GUILayout.Button("Pez")) DispatchModAction(targetConnId, DmModActionType.DruidWildshape, 5);
            if (GUILayout.Button("Humano", DarkFantasyPixelArtTheme.CrimsonButtonStyle)) DispatchModAction(targetConnId, DmModActionType.DruidWildshape, 0);
            GUILayout.EndHorizontal();

            // 4. Vampire (Self or Other)
            GUILayout.Space(4);
            GUILayout.Label("<color=#FF7777><b>🩸 Vampiro (Astrid's Guide to Vampirism / Vanilla):</b></color>");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Convertir en Vampiro", DarkFantasyPixelArtTheme.CrimsonButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.VampirismAction, 0);
            }
            if (GUILayout.Button("Elegir Clan", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.VampirismAction, 2);
            }
            if (GUILayout.Button("Curar Vampirismo", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(26)))
            {
                DispatchModAction(targetConnId, DmModActionType.VampirismAction, 1);
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Saciar Sangre y Humanidad (10/10)", GUI.skin.button, GUILayout.Height(22)))
            {
                DispatchModAction(targetConnId, DmModActionType.VampirismAction, 3);
            }
            if (GUILayout.Button("Dar Grimorio y Poderes Vampíricos", GUI.skin.button, GUILayout.Height(22)))
            {
                DispatchModAction(targetConnId, DmModActionType.VampirismAction, 4);
            }
            GUILayout.EndHorizontal();
        }

        #endregion

        #region IMGUI — Dedicated Climates & Calories DM Tab

        public void DrawClimatesCaloriesTabContent()
        {
            GUILayout.Space(4);
            if (!NetworkSession.ShouldHandleSpawns)
            {
                GUILayout.Label("El control de Clima y Calorías solo está disponible para el Host/DM.", GUI.skin.box);
                return;
            }

            if (!IsClimatesCaloriesLoaded())
            {
                GUILayout.Label("<color=#FF8866><b>El mod 'Climates & Calories' no está cargado o habilitado en esta sesión.</b></color>", GUI.skin.box);
                return;
            }

            // --- SECTION 1: LIVE PARTY TELEMETRY ---
            GUILayout.Label("✦ MONITOR DE SUPERVIVENCIA DE LA PARTY (CLIMATES & CALORIES) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            if (!partyTelemetry.ContainsKey(0))
                partyTelemetry[0] = SampleLocalTelemetry();

            GUILayout.BeginVertical(GUI.skin.box);
            foreach (var kvp in partyTelemetry)
            {
                MsgSurvivalTelemetry t = kvp.Value;
                string roleTag = kvp.Key == 0 ? "[DM]" : $"[ID {kvp.Key}]";
                if (!t.modLoaded)
                {
                    GUILayout.Label($"{roleTag} <b>{t.playerName}</b>: <color=#888888>Mod inactivo</color>");
                    continue;
                }

                string tempColor = t.totalTemp <= -15 ? "#66CCFF" : (t.totalTemp >= 15 ? "#FF8844" : "#90EE90");
                string hungerText = t.isStarving ? "<color=#FF4444>Inanición</color>"
                    : (t.isHungry ? "<color=#FFCC44>Hambriento</color>" : "<color=#88EE88>Saciado</color>");
                string sleepText = t.isExhausted ? "<color=#FF4444>Agotado</color>"
                    : (t.sleepyCounter > 30 ? "<color=#FFCC44>Cansado</color>" : "<color=#88EE88>Descansado</color>");

                GUILayout.Label(
                    $"<b>{roleTag} {t.playerName}</b> | Temp: <color={tempColor}><b>{t.totalTemp:+0;-0;0}</b></color> (Amb {t.natTemp:+0;-0;0}, Off {t.tempOffset:+0;-0;0}) | " +
                    $"Hambre: {hungerText} ({t.hungerMinutes / 60}h) | Sed: <b>{t.thirst}</b> | Sueño: {sleepText} | Mojado: <b>{t.wetCount}</b> | Ebrio: <b>{t.drunk}</b>");
            }
            GUILayout.EndVertical();

            // --- SECTION 2: TARGET SELECTOR ---
            GUILayout.Space(6);
            DrawTargetSelector("Aplicar controles a:", ref survivalTargetConnId, allowAllParty: true);

            // --- SECTION 3: GLOBAL TEMPERATURE & CONSUMPTION RULES ---
            GUILayout.Space(8);
            GUILayout.Label("✦ CONTROL CLIMÁTICO Y REGLAS DE PARTIDA ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            bool newFreeze = GUILayout.Toggle(dmFreezeConsumption, " Pausar / Congelar Consumos (Hambre, Sed, Sueño y Humedad en 0 para escenas de rol)");
            if (newFreeze != dmFreezeConsumption)
            {
                dmFreezeConsumption = newFreeze;
                PushGlobalSurvivalOverrides(applyClothFlag: false);
            }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            bool newTempActive = GUILayout.Toggle(dmTempOffsetActive, " Forzar Modificador Térmico:", GUILayout.Width(205));
            GUILayout.Label($"<color=#FFDF78><b>{dmTempOffsetValue:+0;-0;0}</b></color>", GUILayout.Width(40));
            int newTempVal = Mathf.RoundToInt(GUILayout.HorizontalSlider(dmTempOffsetValue, -40f, 40f));
            GUILayout.EndHorizontal();

            if (newTempActive != dmTempOffsetActive || newTempVal != dmTempOffsetValue)
            {
                dmTempOffsetActive = newTempActive;
                dmTempOffsetValue = newTempVal;
                if (dmTempOffsetActive)
                    PushGlobalSurvivalOverrides(applyClothFlag: false);
                else if (!newTempActive)
                    PushGlobalSurvivalOverrides(applyClothFlag: false);
            }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Natural (Off)")) { dmTempOffsetActive = false; dmTempOffsetValue = 0; PushGlobalSurvivalOverrides(false); }
            if (GUILayout.Button("Helada (-30)")) { dmTempOffsetActive = true; dmTempOffsetValue = -30; PushGlobalSurvivalOverrides(false); }
            if (GUILayout.Button("Frío (-15)")) { dmTempOffsetActive = true; dmTempOffsetValue = -15; PushGlobalSurvivalOverrides(false); }
            if (GUILayout.Button("Calor (+15)")) { dmTempOffsetActive = true; dmTempOffsetValue = 15; PushGlobalSurvivalOverrides(false); }
            if (GUILayout.Button("Desierto (+30)")) { dmTempOffsetActive = true; dmTempOffsetValue = 30; PushGlobalSurvivalOverrides(false); }
            GUILayout.EndHorizontal();

            // Quick Weather Sync (pairs directly with Climates & Calories temperature model)
            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Clima Mundial:", GUILayout.Width(95));
            if (GUILayout.Button("Soleado")) DFUNetworkManager.Instance?.SetWorldWeather(WeatherType.Sunny);
            if (GUILayout.Button("Nublado")) DFUNetworkManager.Instance?.SetWorldWeather(WeatherType.Overcast);
            if (GUILayout.Button("Lluvia")) DFUNetworkManager.Instance?.SetWorldWeather(WeatherType.Rain);
            if (GUILayout.Button("Tormenta")) DFUNetworkManager.Instance?.SetWorldWeather(WeatherType.Thunder);
            if (GUILayout.Button("Nieve")) DFUNetworkManager.Instance?.SetWorldWeather(WeatherType.Snow);
            GUILayout.EndHorizontal();

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            bool newClothDmg = GUILayout.Toggle(dmClothDamageEnabled, " Desgaste de Ropa por Clima (ClothDmg)");
            if (newClothDmg != dmClothDamageEnabled)
            {
                dmClothDamageEnabled = newClothDmg;
                PushGlobalSurvivalOverrides(applyClothFlag: true);
            }
            if (GUILayout.Button("Sincronizar modsettings.json a Party", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Width(235), GUILayout.Height(24)))
            {
                DFUModSyncController.Instance?.BroadcastHostModSettings();
                DaggerfallUI.AddHUDText("[DM Clima & Calorías] Configuración de mods re-sincronizada con la party.");
            }
            GUILayout.EndHorizontal();

            // --- SECTION 4: CALORIES, HYDRATION, SLEEP & WETNESS ---
            GUILayout.Space(8);
            GUILayout.Label("✦ CONTROL DE CALORÍAS, HIDRATACIÓN Y DESCANSO ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            if (GUILayout.Button("✦ Restaurar Todas las Necesidades (Comida, Agua, Sueño, Seco, Sobrio) ✦", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(28)))
            {
                DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.RestoreAllNeeds });
            }

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Hambre:", GUILayout.Width(70));
            if (GUILayout.Button("Saciado")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetHunger, intParam1 = 0 });
            if (GUILayout.Button("Hambriento")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetHunger, intParam1 = 1 });
            if (GUILayout.Button("Inanición", DarkFantasyPixelArtTheme.CrimsonButtonStyle)) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetHunger, intParam1 = 2 });
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Sed:", GUILayout.Width(70));
            if (GUILayout.Button("Hidratado (0)")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetThirst, intParam1 = 0 });
            if (GUILayout.Button("Sediento (120)")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetThirst, intParam1 = 120 });
            if (GUILayout.Button("Deshidratado (250)", DarkFantasyPixelArtTheme.CrimsonButtonStyle)) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetThirst, intParam1 = 250 });
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Sueño:", GUILayout.Width(70));
            if (GUILayout.Button("Descansado")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetSleep, intParam1 = 0 });
            if (GUILayout.Button("Somnoliento")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetSleep, intParam1 = 1 });
            if (GUILayout.Button("Agotado", DarkFantasyPixelArtTheme.CrimsonButtonStyle)) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetSleep, intParam1 = 2 });
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Estado:", GUILayout.Width(70));
            if (GUILayout.Button("Secar (0)")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetWetness, intParam1 = 0 });
            if (GUILayout.Button("Empapar (100)")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetWetness, intParam1 = 100 });
            if (GUILayout.Button("Sobrio (0)")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetDrunk, intParam1 = 0 });
            if (GUILayout.Button("Ebrio (80)")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.SetDrunk, intParam1 = 80 });
            GUILayout.EndHorizontal();

            // --- SECTION 5: SURVIVAL SUPPLIES & CAMPING ---
            GUILayout.Space(8);
            GUILayout.Label("✦ SUMINISTROS Y CAMPAMENTO (DM) ✦", DarkFantasyPixelArtTheme.SectionBannerStyle, GUILayout.ExpandWidth(true));
            GUILayout.Space(4);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("🎒 Kit Completo Supervivencia", DarkFantasyPixelArtTheme.GoldButtonStyle, GUILayout.Height(26)))
            {
                DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.GrantSurvivalSupply, intParam1 = 0 });
            }
            if (GUILayout.Button("⛺ Desplegar Tienda Aquí", DarkFantasyPixelArtTheme.EmeraldButtonStyle, GUILayout.Height(26)))
            {
                DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.GrantSurvivalSupply, intParam1 = 5 });
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+5 Raciones")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.GrantSurvivalSupply, intParam1 = 1 });
            if (GUILayout.Button("+Cantimplora Llena")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.GrantSurvivalSupply, intParam1 = 2 });
            if (GUILayout.Button("+Campamento")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.GrantSurvivalSupply, intParam1 = 3 });
            if (GUILayout.Button("+Sartén")) DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl { actionType = (byte)DmSurvivalActionType.GrantSurvivalSupply, intParam1 = 4 });
            GUILayout.EndHorizontal();
        }

        private void PushGlobalSurvivalOverrides(bool applyClothFlag)
        {
            DispatchSurvivalControl(survivalTargetConnId, new MsgDmSurvivalControl
            {
                actionType = (byte)DmSurvivalActionType.SyncGlobalOverrides,
                freezeConsumption = dmFreezeConsumption,
                hasTemperatureOffset = dmTempOffsetActive,
                temperatureOffset = dmTempOffsetValue,
                applyClothDamageFlag = applyClothFlag,
                clothDamageEnabled = dmClothDamageEnabled
            });
        }

        private void DrawTargetSelector(string label, ref int selectedConnId, bool allowAllParty)
        {
            List<int> options = new List<int>();
            List<string> labels = new List<string>();

            if (allowAllParty)
            {
                options.Add(-1);
                labels.Add("Toda la Party");
            }

            options.Add(0);
            labels.Add("Self (DM / Host)");

            if (DFUNetworkManager.Instance != null)
            {
                HashSet<int> addedIds = new HashSet<int> { -1, 0 };
                foreach (var kvp in DFUNetworkManager.Instance.connectedPlayerProfiles)
                {
                    if (kvp.Key != 0 && addedIds.Add(kvp.Key))
                    {
                        options.Add(kvp.Key);
                        labels.Add($"{kvp.Value.playerName} (ID {kvp.Key})");
                    }
                }
                if (NetworkServer.active)
                {
                    foreach (var connKvp in NetworkServer.connections)
                    {
                        int cid = connKvp.Key;
                        if (cid != 0 && connKvp.Value != null && addedIds.Add(cid))
                        {
                            options.Add(cid);
                            labels.Add($"Jugador Conectado (ID {cid})");
                        }
                    }
                }
            }

            int idx = options.IndexOf(selectedConnId);
            if (idx < 0) idx = 0;

            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(120));
            if (GUILayout.Button("<", GUILayout.Width(26)) && idx > 0)
                idx--;
            GUILayout.Label($"<color=#FFDF78><b>{labels[idx]}</b></color>", GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", GUILayout.Width(26)) && idx < options.Count - 1)
                idx++;
            GUILayout.EndHorizontal();

            selectedConnId = options[idx];
        }

        #endregion

        #region Giant Dragon Scale, Mounted HUD & Reliable Fireball Trigger

        private bool IsAnyDmOverlayOpen()
        {
            if (Cursor.lockState != CursorLockMode.Locked)
                return true;
            if (DFUNetworkManager.Instance != null &&
                (DFUNetworkManager.Instance.showTtrpgSuite ||
                 DFUNetworkManager.Instance.showDmGui ||
                 DFUNetworkManager.Instance.showLootGui ||
                 DFUNetworkManager.Instance.showQuestGui ||
                 DFUNetworkManager.Instance.showDebugGui))
                return true;
            if (DMChatController.Instance != null && DMChatController.Instance.IsChatOpen)
                return true;
            if (DMDiceTrayController.Instance != null && DMDiceTrayController.Instance.IsTrayOpen)
                return true;
            if (DMRtsPlacementController.Instance != null && DMRtsPlacementController.Instance.IsPlacing)
                return true;
            return false;
        }

        public byte DetectLocalWildshapeForm()
        {
            Type ctrlType = FindModType("DruidWildshape.WildshapeController");
            if (ctrlType == null)
                return 0;

            try
            {
                object inst = ctrlType.GetProperty("Instance", AnyStatic)?.GetValue(null, null);
                if (inst == null)
                    return 0;

                object formVal = ctrlType.GetProperty("CurrentForm", AnyInstance)?.GetValue(inst, null);
                if (formVal != null)
                    return (byte)Convert.ToInt32(formVal);
            }
            catch { }

            return 0;
        }

        private void UpdateLocalDragonScaleAndHudHook()
        {
            Type drType = FindModType("DragonRider.DragonRider");
            if (drType == null)
                return;

            bool isMounted = GetStaticBool(drType, "dragonMounted", false);
            if (isMounted)
            {
                // Suppress DragonRider's small default OnGUI sprite so we draw the full-width giant riding dragon cleanly
                SetStaticValue(drType, "drawDragonSprite", false);

                // Block DragonRider's own UpdateMountedFireball() whenever any DM overlay/menu/cursor is open
                if (IsAnyDmOverlayOpen())
                {
                    object drInst = drType.GetField("instance", AnyStatic)?.GetValue(null);
                    FieldInfo timerField = drType.GetField("mountedFireballTimer", AnyInstance);
                    if (drInst != null && timerField != null)
                        timerField.SetValue(drInst, 0.25f);
                }
            }

            // Scale deployed world dragon to a truly gigantic dragon
            GameObject dragonObj = drType.GetField("dragonObject", AnyStatic)?.GetValue(null) as GameObject;
            if (dragonObj != null && dragonObj.activeInHierarchy)
            {
                bool altSkin = GetStaticBool(drType, "settingAlternateSkin", false);
                float targetScale = altSkin ? GiantDragonAltWorldScale : GiantDragonWorldScale;
                if (Mathf.Abs(dragonObj.transform.localScale.x - targetScale) > 0.1f)
                {
                    Vector3 prevScale = dragonObj.transform.localScale;
                    dragonObj.transform.localScale = new Vector3(targetScale, targetScale, targetScale);
                    if (prevScale.y > 0.01f && prevScale.y < targetScale)
                    {
                        float lift = (targetScale - prevScale.y) * 0.35f;
                        dragonObj.transform.position += Vector3.up * lift;
                    }
                }
            }
        }

        private void DrawGiantMountedDragonHudOverlay()
        {
            if (Event.current == null || !Event.current.type.Equals(EventType.Repaint))
                return;
            if (GameManager.IsGamePaused || DaggerfallUI.UIManager == null || DaggerfallUI.UIManager.WindowCount > 0)
                return;

            Type drType = FindModType("DragonRider.DragonRider");
            if (drType == null || !GetStaticBool(drType, "dragonMounted", false))
                return;

            Texture2D tex = drType.GetField("dragonRidingTexture", AnyStatic)?.GetValue(null) as Texture2D;
            if (tex == null)
                return;

            Color tint = Color.white;
            object drInst = drType.GetField("instance", AnyStatic)?.GetValue(null);
            if (drInst != null)
            {
                FieldInfo tintField = drType.GetField("dragonSpriteTint", AnyInstance);
                if (tintField != null)
                    tint = (Color)tintField.GetValue(drInst);
            }

            Rect screenRect = DaggerfallUI.Instance != null && DaggerfallUI.Instance.CustomScreenRect != null
                ? DaggerfallUI.Instance.CustomScreenRect.Value
                : new Rect(0, 0, Screen.width, Screen.height);

            float hudOffset = 0f;
            if (DaggerfallUI.Instance != null &&
                DaggerfallUI.Instance.DaggerfallHUD != null &&
                DaggerfallUnity.Settings.LargeHUD &&
                DaggerfallUnity.Settings.LargeHUDOffsetHorse)
            {
                hudOffset = (int)DaggerfallUI.Instance.DaggerfallHUD.LargeHUD.ScreenHeight;
            }

            // Span 100% of screen width edge-to-edge so wingtips never show floating cropped borders mid-screen
            float aspect = tex.width > 0 && tex.height > 0 ? (float)tex.height / tex.width : 0.4f;
            float texW = screenRect.width * 1.02f;
            float texH = Mathf.Min(texW * aspect, screenRect.height * 0.54f);
            float texX = screenRect.x + (screenRect.width * 0.5f) - (texW * 0.5f);
            float texY = screenRect.y + screenRect.height - texH - hudOffset;

            GUI.depth = 2;
            DaggerfallUI.DrawTexture(new Rect(texX, texY, texW, texH), tex, ScaleMode.StretchToFill, true, tint);
        }

        private void TryFallbackMountedDragonFireball()
        {
            if (GameManager.IsGamePaused || DaggerfallUI.UIManager == null || DaggerfallUI.UIManager.WindowCount > 0)
                return;
            if (IsAnyDmOverlayOpen())
                return;

            // Accept BOTH Left Click (Mouse0) and Right Click (Mouse1 / Tome of Battle Attack)
            bool firePressed = Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
            if (!firePressed || localDragonFireballCooldown > 0f)
                return;

            Type drType = FindModType("DragonRider.DragonRider");
            if (drType == null || !GetStaticBool(drType, "dragonMounted", false))
                return;

            object drInst = drType.GetField("instance", AnyStatic)?.GetValue(null);
            FieldInfo timerField = drType.GetField("mountedFireballTimer", AnyInstance);
            if (drInst != null && timerField != null)
            {
                float modTimer = Convert.ToSingle(timerField.GetValue(drInst));
                // If DragonRider.UpdateMountedFireball() ALREADY fired this frame, modTimer was just set to 1.0f
                if (modTimer > 0.05f)
                    return;
            }

            EntityEffectManager playerEFM = GameManager.Instance.PlayerEffectManager;
            if (playerEFM == null)
                return;

            ElementTypes elem = ElementTypes.Fire;
            FieldInfo elemField = drType.GetField("dragonElement", AnyStatic);
            if (elemField != null)
            {
                object rawElem = elemField.GetValue(null);
                if (rawElem is ElementTypes et && et != ElementTypes.None)
                    elem = et;
            }

            EntityEffectBundle breathBundle = null;
            if (drInst != null)
            {
                MethodInfo createBundle = drType.GetMethod("CreateDragonBreathBundle", AnyInstance);
                if (createBundle != null)
                    breathBundle = createBundle.Invoke(drInst, null) as EntityEffectBundle;
            }

            if (breathBundle == null)
            {
                EffectSettings effSettings = BaseEntityEffect.DefaultEffectSettings();
                effSettings.MagnitudeBaseMin = 20;
                effSettings.MagnitudeBaseMax = 35;
                effSettings.MagnitudePerLevel = 1;
                effSettings.DurationBase = 1;
                effSettings.DurationPerLevel = 1;

                EffectBundleSettings bundleSettings = new EffectBundleSettings
                {
                    Version = EntityEffectBroker.CurrentSpellVersion,
                    BundleType = BundleTypes.Spell,
                    TargetType = TargetTypes.AreaAtRange,
                    ElementType = elem,
                    Name = "Dragon Fire",
                    Effects = new EffectEntry[] { new EffectEntry(DamageHealth.EffectKey, effSettings) }
                };
                breathBundle = new EntityEffectBundle(bundleSettings, GameManager.Instance.PlayerEntityBehaviour);
            }

            DaggerfallMissile missile = playerEFM.InstantiateSpellMissile(elem);
            if (missile == null)
                return;

            missile.Payload = breathBundle;
            missile.transform.localScale = Vector3.one * 2.2f;

            // Inherit forward flight velocity in flight sim mode so the dragon doesn't outfly its fireball
            Camera mainCam = GameManager.Instance.MainCamera;
            if (GetStaticBool(drType, "flightSimMode", false) && drInst != null && mainCam != null)
            {
                FieldInfo velField = drType.GetField("flightVelocity", AnyInstance);
                if (velField != null)
                {
                    Vector3 fVel = (Vector3)velField.GetValue(drInst);
                    float aligned = Vector3.Dot(fVel, mainCam.transform.forward);
                    if (aligned > 0f)
                        missile.MovementSpeed += aligned;
                    velField.SetValue(drInst, fVel + (-mainCam.transform.forward * 10f));
                }
            }

            // Play dragon vocalization
            DaggerfallAudioSource dfAudio = GameManager.Instance.PlayerObject != null
                ? GameManager.Instance.PlayerObject.GetComponent<DaggerfallAudioSource>()
                : null;
            MethodInfo soundMethod = drType.GetMethod("PlayRandomDragonAttackSound", AnyStatic);
            if (soundMethod != null && dfAudio != null)
                soundMethod.Invoke(null, new object[] { dfAudio });
            else if (dfAudio != null)
                dfAudio.PlayOneShot(SoundClips.EnemyFaeryDragonAttack, 0, 1f);

            // Sync cooldown with DragonRider so double-shots cannot happen
            if (drInst != null && timerField != null)
                timerField.SetValue(drInst, 1.0f);
            localDragonFireballCooldown = 1.0f;
        }

        #endregion

        #region Bidirectional Deployed Dragon World Sync

        private void SyncLocalDeployedDragonToNetwork()
        {
            Type drType = FindModType("DragonRider.DragonRider");
            if (drType == null)
                return;

            bool isDeployed = GetStaticBool(drType, "dragonDeployed", false) && !GetStaticBool(drType, "dragonMounted", false);
            GameObject dragonObj = drType.GetField("dragonObject", AnyStatic)?.GetValue(null) as GameObject;
            bool activeNow = isDeployed && dragonObj != null && dragonObj.activeInHierarchy;

            if (!activeNow && !lastLocalDragonDeployed)
                return;

            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0);
            string myName = GameManager.Instance.PlayerEntity != null ? GameManager.Instance.PlayerEntity.Name : "Player";
            DFPosition px = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentMapPixel : new DFPosition(0, 0);
            bool inside = GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside;

            if (!activeNow)
            {
                lastLocalDragonDeployed = false;
                MsgWorldDragonSync despawnMsg = new MsgWorldDragonSync
                {
                    ownerConnectionId = myId,
                    ownerName = myName,
                    isActive = false
                };
                SendWorldDragonSync(despawnMsg);
                return;
            }

            Vector3 pos = dragonObj.transform.position;
            float yaw = dragonObj.transform.eulerAngles.y;
            bool moved = !lastLocalDragonDeployed || Vector3.Distance(pos, lastLocalDragonPos) > 0.25f || Mathf.Abs(Mathf.DeltaAngle(yaw, lastLocalDragonYaw)) > 4f;
            if (!moved)
                return;

            lastLocalDragonDeployed = true;
            lastLocalDragonPos = pos;
            lastLocalDragonYaw = yaw;

            MsgWorldDragonSync msg = new MsgWorldDragonSync
            {
                ownerConnectionId = myId,
                ownerName = myName,
                isActive = true,
                position = DFUNetworkManager.ToWirePosition(pos, inside),
                yaw = yaw,
                scale = GiantDragonWorldScale,
                isFollowing = GetStaticBool(drType, "dragonFollowing", false),
                mapPixelX = px.X,
                mapPixelY = px.Y,
                isInside = inside
            };

            SendWorldDragonSync(msg);
        }

        private void SendWorldDragonSync(MsgWorldDragonSync msg)
        {
            if (NetworkServer.active)
            {
                if (msg.isActive)
                    serverDeployedDragons[msg.ownerConnectionId] = msg;
                else
                    serverDeployedDragons.Remove(msg.ownerConnectionId);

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

        private void OnServerReceiveWorldDragonSync(NetworkConnection conn, MsgWorldDragonSync msg)
        {
            if (conn == null) return;
            msg.ownerConnectionId = conn.connectionId;

            if (msg.isActive)
                serverDeployedDragons[conn.connectionId] = msg;
            else
                serverDeployedDragons.Remove(conn.connectionId);

            // Apply visually on Host
            ApplyRemoteDragonSync(msg);

            // Forward to all other clients
            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveWorldDragonSync(MsgWorldDragonSync msg)
        {
            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : -1);
            if (msg.ownerConnectionId == myId)
                return;

            ApplyRemoteDragonSync(msg);
        }

        private void ApplyRemoteDragonSync(MsgWorldDragonSync msg)
        {
            if (!msg.isActive)
            {
                RemoveRemoteDragonReplica(msg.ownerConnectionId);
                return;
            }

            Vector3 localPos = DFUNetworkManager.FromWirePosition(msg.position, msg.isInside);

            if (!remoteDeployedDragons.TryGetValue(msg.ownerConnectionId, out RemoteDragonReplica replica) || replica == null || replica.root == null)
            {
                GameObject go = CreateVisualOnlyGiantDragon($"RemoteDragon_{msg.ownerConnectionId}", msg.ownerName, msg.scale > 1f ? msg.scale : GiantDragonWorldScale, out TextMesh tag);
                if (go == null)
                    return;

                go.transform.position = localPos;
                go.transform.rotation = Quaternion.Euler(0f, msg.yaw, 0f);

                replica = new RemoteDragonReplica
                {
                    root = go,
                    targetPos = localPos,
                    targetRot = Quaternion.Euler(0f, msg.yaw, 0f),
                    scale = msg.scale > 1f ? msg.scale : GiantDragonWorldScale,
                    mapPixelX = msg.mapPixelX,
                    mapPixelY = msg.mapPixelY,
                    isInside = msg.isInside,
                    nameTag = tag
                };
                remoteDeployedDragons[msg.ownerConnectionId] = replica;
            }
            else
            {
                replica.targetPos = localPos;
                replica.targetRot = Quaternion.Euler(0f, msg.yaw, 0f);
                replica.mapPixelX = msg.mapPixelX;
                replica.mapPixelY = msg.mapPixelY;
                replica.isInside = msg.isInside;
                if (Vector3.Distance(replica.root.transform.position, localPos) > 12f)
                    replica.root.transform.position = localPos;
            }
        }

        private void RemoveRemoteDragonReplica(int ownerConnId)
        {
            if (remoteDeployedDragons.TryGetValue(ownerConnId, out RemoteDragonReplica rep))
            {
                if (rep != null && rep.root != null)
                    Destroy(rep.root);
                remoteDeployedDragons.Remove(ownerConnId);
            }
        }

        private GameObject CreateVisualOnlyGiantDragon(string objName, string ownerName, float scale, out TextMesh nameTagMesh)
        {
            nameTagMesh = null;
            if (DaggerfallUnity.Instance == null || DaggerfallUnity.Instance.Option_EnemyPrefab == null)
                return null;

            GameObject go = GameObjectHelper.InstantiatePrefab(
                DaggerfallUnity.Instance.Option_EnemyPrefab.gameObject,
                objName,
                null,
                Vector3.zero);
            if (go == null)
                return null;

            SetupDemoEnemy setup = go.GetComponent<SetupDemoEnemy>();
            if (setup != null)
                setup.ApplyEnemySettings(MobileTypes.Dragonling, MobileReactions.Passive, MobileGender.Unspecified, alliedToPlayer: true);

            // Destroy enemy simulation components in dependency-safe order
            if (setup != null) Destroy(setup);
            EnemyAttack ea = go.GetComponent<EnemyAttack>(); if (ea != null) Destroy(ea);
            EnemySenses es = go.GetComponent<EnemySenses>(); if (es != null) Destroy(es);
            EnemySounds snd = go.GetComponent<EnemySounds>(); if (snd != null) Destroy(snd);
            EnemyBlood bld = go.GetComponent<EnemyBlood>(); if (bld != null) Destroy(bld);
            EnemyDeath dth = go.GetComponent<EnemyDeath>(); if (dth != null) Destroy(dth);
            EnemyMotor em = go.GetComponent<EnemyMotor>(); if (em != null) Destroy(em);
            DaggerfallEntityBehaviour deb = go.GetComponent<DaggerfallEntityBehaviour>(); if (deb != null) Destroy(deb);
            CharacterController cc = go.GetComponent<CharacterController>(); if (cc != null) Destroy(cc);
            foreach (Collider col in go.GetComponentsInChildren<Collider>(true))
                if (col != null) Destroy(col);
            Rigidbody rb = go.GetComponent<Rigidbody>(); if (rb != null) Destroy(rb);

            go.transform.localScale = Vector3.one * scale;

            GameObject tagObj = new GameObject("DragonNameTag");
            tagObj.transform.SetParent(go.transform, false);
            tagObj.transform.localPosition = new Vector3(0f, 1.35f, 0f);
            tagObj.transform.localScale = Vector3.one / Mathf.Max(1f, scale);
            nameTagMesh = tagObj.AddComponent<TextMesh>();
            nameTagMesh.text = $"[DRAGÓN DE {ownerName}]";
            nameTagMesh.alignment = TextAlignment.Center;
            nameTagMesh.anchor = TextAnchor.MiddleCenter;
            nameTagMesh.characterSize = 0.14f;
            nameTagMesh.fontSize = 24;
            nameTagMesh.color = new Color(1f, 0.72f, 0.25f, 1f);

            return go;
        }

        #endregion

        #region RTS Boat Placement & Bidirectional Boat World Sync

        public float GetComeSailAwayWaterLevel()
        {
            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaType == null)
                return 0f;

            try
            {
                object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
                if (csa != null)
                {
                    PropertyInfo prop = csaType.GetProperty("WaterLevel", AnyInstance);
                    if (prop != null)
                        return Convert.ToSingle(prop.GetValue(csa, null));
                }
            }
            catch { }

            return 0f;
        }

        /// <summary>
        /// Places a Come Sail Away boat at an exact world position and direction (from RTS Ghost Placement)
        /// and immediately broadcasts it so Host and all Clients see the boat.
        /// </summary>
        public void SpawnAndSyncBoatAtWorldPosition(Vector3 worldPos, Vector3 forwardDir, int variant)
        {
            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaType == null)
            {
                DaggerfallUI.AddHUDText("[RTS Barco] El mod 'Come Sail Away' no está activo.");
                return;
            }

            object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (csa == null)
            {
                DaggerfallUI.AddHUDText("[RTS Barco] ComeSailAway no inicializado.");
                return;
            }

            int clampedVariant = Mathf.Clamp(variant, 0, 6);
            Vector3 flatDir = new Vector3(forwardDir.x, 0f, forwardDir.z);
            if (flatDir.sqrMagnitude < 0.001f) flatDir = Vector3.forward;
            flatDir.Normalize();

            Terrain terrain = FindTerrainAtPosition(worldPos);
            if (terrain == null)
            {
                DaggerfallUI.AddHUDText("[RTS Barco] No se encontró terreno activo en esa ubicación.");
                return;
            }

            MethodInfo placeBoat = csaType.GetMethod("PlaceBoat", AnyInstance, null,
                new Type[] { typeof(Vector3), typeof(Vector3), typeof(int), typeof(int), typeof(Terrain) }, null);
            if (placeBoat == null)
            {
                DaggerfallUI.AddHUDText("[RTS Barco] Método PlaceBoat no encontrado.");
                return;
            }

            object boatObj = placeBoat.Invoke(csa, new object[] { worldPos, flatDir, 0, clampedVariant, terrain });
            if (boatObj != null)
            {
                DaggerfallUI.AddHUDText($"[RTS Barco] Bote colocado en el agua (Variante {clampedVariant}) y sincronizado.");
                // Force immediate boat scan & broadcast
                SyncLocalBoatsToNetwork(false);
            }
        }

        private static Terrain FindTerrainAtPosition(Vector3 worldPos)
        {
            if (Physics.Raycast(worldPos + Vector3.up * 250f, Vector3.down, out RaycastHit downHit, 600f))
            {
                Terrain t = downHit.collider.GetComponent<Terrain>() ?? downHit.collider.GetComponentInParent<Terrain>();
                if (t != null) return t;
            }

            Terrain[] allTerrains = Terrain.activeTerrains;
            if (allTerrains != null && allTerrains.Length > 0)
            {
                Terrain best = allTerrains[0];
                float bestDist = float.MaxValue;
                for (int i = 0; i < allTerrains.Length; i++)
                {
                    if (allTerrains[i] == null) continue;
                    Vector3 center = allTerrains[i].transform.position + allTerrains[i].terrainData.size * 0.5f;
                    float d = (new Vector2(center.x - worldPos.x, center.z - worldPos.z)).sqrMagnitude;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = allTerrains[i];
                    }
                }
                return best;
            }

            return Terrain.activeTerrain;
        }

        private void SyncLocalBoatsToNetwork(bool isSailing)
        {
            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaType == null)
                return;

            object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (csa == null)
                return;

            IList allBoats = csaType.GetField("AllBoats", AnyInstance)?.GetValue(csa) as IList;
            if (allBoats == null)
                return;

            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0);
            DFPosition myPx = GameManager.Instance.PlayerGPS != null ? GameManager.Instance.PlayerGPS.CurrentMapPixel : new DFPosition(0, 0);
            HashSet<ulong> seenOwnedNow = new HashSet<ulong>();

            for (int i = 0; i < allBoats.Count; i++)
            {
                object boat = allBoats[i];
                if (boat == null) continue;

                Type bt = boat.GetType();
                FieldInfo uidField = bt.GetField("uid", AnyInstance);
                ulong uid = Convert.ToUInt64(uidField?.GetValue(boat) ?? 0UL);
                if (uid == 0)
                {
                    uid = DaggerfallUnity.NextUID;
                    uidField?.SetValue(boat, uid);
                }
                if (remoteOwnedLocalBoatUids.Contains(uid))
                    continue;

                seenOwnedNow.Add(uid);
                localTrackedBoatUids.Add(uid);

                GameObject bGo = bt.GetField("GameObject", AnyInstance)?.GetValue(boat) as GameObject;
                Vector3 pos = bGo != null ? bGo.transform.position : (Vector3)(bt.GetField("Position", AnyInstance)?.GetValue(boat) ?? Vector3.zero);
                Vector3 dir = bGo != null ? bGo.transform.forward : (Vector3)(bt.GetField("Direction", AnyInstance)?.GetValue(boat) ?? Vector3.forward);
                int hull = Convert.ToInt32(bt.GetField("hull", AnyInstance)?.GetValue(boat) ?? 0);
                int variant = Convert.ToInt32(bt.GetField("variant", AnyInstance)?.GetValue(boat) ?? 0);
                bool inside = Convert.ToBoolean(bt.GetField("inside", AnyInstance)?.GetValue(boat) ?? false);

                bool changed = !lastSentBoatPos.TryGetValue(uid, out Vector3 prevPos)
                               || Vector3.Distance(pos, prevPos) > 0.20f
                               || !lastSentBoatDir.TryGetValue(uid, out Vector3 prevDir)
                               || Vector3.Angle(dir, prevDir) > 2.5f;

                if (!changed)
                    continue;

                lastSentBoatPos[uid] = pos;
                lastSentBoatDir[uid] = dir;

                MsgWorldBoatSync syncMsg = new MsgWorldBoatSync
                {
                    boatUid = uid,
                    ownerConnectionId = myId,
                    hull = hull,
                    variant = variant,
                    position = DFUNetworkManager.ToWirePosition(pos, inside),
                    direction = dir,
                    mapPixelX = myPx.X,
                    mapPixelY = myPx.Y,
                    isInside = inside,
                    isSailing = isSailing
                };

                SendWorldBoatSync(syncMsg);
            }

            // Detect packed or destroyed locally-owned boats
            List<ulong> removedUids = null;
            foreach (ulong oldUid in localTrackedBoatUids)
            {
                if (!seenOwnedNow.Contains(oldUid))
                {
                    if (removedUids == null) removedUids = new List<ulong>();
                    removedUids.Add(oldUid);
                }
            }

            if (removedUids != null)
            {
                for (int i = 0; i < removedUids.Count; i++)
                {
                    ulong rem = removedUids[i];
                    localTrackedBoatUids.Remove(rem);
                    lastSentBoatPos.Remove(rem);
                    lastSentBoatDir.Remove(rem);
                    SendWorldBoatRemove(new MsgWorldBoatRemove { boatUid = rem, ownerConnectionId = myId });
                }
            }
        }

        private void SendWorldBoatSync(MsgWorldBoatSync msg)
        {
            if (NetworkServer.active)
            {
                serverBoatRegistry[msg.boatUid] = msg;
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

        private void SendWorldBoatRemove(MsgWorldBoatRemove msg)
        {
            if (NetworkServer.active)
            {
                serverBoatRegistry.Remove(msg.boatUid);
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

        private void OnServerReceiveWorldBoatSync(NetworkConnection conn, MsgWorldBoatSync msg)
        {
            if (conn == null) return;
            msg.ownerConnectionId = conn.connectionId;
            serverBoatRegistry[msg.boatUid] = msg;

            // Materialize/update on Host
            ApplyRemoteBoatSync(msg);

            // Forward to all other clients
            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveWorldBoatSync(MsgWorldBoatSync msg)
        {
            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : -1);
            if (msg.ownerConnectionId == myId)
                return;

            ApplyRemoteBoatSync(msg);
        }

        private void OnServerReceiveWorldBoatRemove(NetworkConnection conn, MsgWorldBoatRemove msg)
        {
            if (conn == null) return;
            serverBoatRegistry.Remove(msg.boatUid);
            ApplyRemoteBoatRemove(msg.boatUid);

            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveWorldBoatRemove(MsgWorldBoatRemove msg)
        {
            ApplyRemoteBoatRemove(msg.boatUid);
        }

        private void ApplyRemoteBoatSync(MsgWorldBoatSync msg)
        {
            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaType == null) return;
            object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (csa == null) return;

            Vector3 localPos = DFUNetworkManager.FromWirePosition(msg.position, msg.isInside);

            if (!remoteBoatReplicas.TryGetValue(msg.boatUid, out RemoteBoatReplica rep) || rep == null || rep.boatGo == null)
            {
                Terrain terrain = FindTerrainAtPosition(localPos);
                if (terrain == null) return;

                MethodInfo placeBoat = csaType.GetMethod("PlaceBoat", AnyInstance, null,
                    new Type[] { typeof(Vector3), typeof(Vector3), typeof(int), typeof(int), typeof(Terrain) }, null);
                if (placeBoat == null) return;

                Vector3 dir = msg.direction.sqrMagnitude > 0.001f ? msg.direction.normalized : Vector3.forward;
                object boatObj = placeBoat.Invoke(csa, new object[] { localPos, dir, msg.hull, msg.variant, terrain });
                if (boatObj == null) return;

                Type bt = boatObj.GetType();
                FieldInfo uidField = bt.GetField("uid", AnyInstance);
                ulong localUid = Convert.ToUInt64(uidField?.GetValue(boatObj) ?? 0UL);
                if (localUid == 0)
                {
                    localUid = DaggerfallUnity.NextUID;
                    uidField?.SetValue(boatObj, localUid);
                }
                GameObject bGo = bt.GetField("GameObject", AnyInstance)?.GetValue(boatObj) as GameObject;
                remoteOwnedLocalBoatUids.Add(localUid);

                rep = new RemoteBoatReplica
                {
                    remoteUid = msg.boatUid,
                    localBoatUid = localUid,
                    boatObj = boatObj,
                    boatGo = bGo,
                    targetPos = localPos,
                    targetDir = dir,
                    mapPixelX = msg.mapPixelX,
                    mapPixelY = msg.mapPixelY,
                    isInside = msg.isInside
                };
                remoteBoatReplicas[msg.boatUid] = rep;
            }
            else
            {
                rep.targetPos = localPos;
                rep.targetDir = msg.direction.sqrMagnitude > 0.001f ? msg.direction.normalized : Vector3.forward;
                rep.mapPixelX = msg.mapPixelX;
                rep.mapPixelY = msg.mapPixelY;
                rep.isInside = msg.isInside;
                if (Vector3.Distance(rep.boatGo.transform.position, localPos) > 18f)
                {
                    rep.boatGo.transform.position = localPos;
                    rep.boatGo.transform.rotation = Quaternion.LookRotation(rep.targetDir, Vector3.up);
                }
            }
        }

        private void ApplyRemoteBoatRemove(ulong remoteUid)
        {
            if (!remoteBoatReplicas.TryGetValue(remoteUid, out RemoteBoatReplica rep))
                return;

            remoteBoatReplicas.Remove(remoteUid);
            if (rep == null) return;

            if (rep.localBoatUid != 0)
                remoteOwnedLocalBoatUids.Remove(rep.localBoatUid);

            try
            {
                Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
                object csa = csaType?.GetField("Instance", AnyStatic)?.GetValue(null);
                IList allBoats = csaType?.GetField("AllBoats", AnyInstance)?.GetValue(csa) as IList;
                if (allBoats != null && rep.boatObj != null)
                    allBoats.Remove(rep.boatObj);
            }
            catch { }

            if (rep.boatGo != null)
                Destroy(rep.boatGo);
        }

        private void UpdateRemoteWorldReplicas()
        {
            Camera mainCam = GameManager.Instance != null ? GameManager.Instance.MainCamera : null;
            bool localInside = GameManager.Instance != null && GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside;

            // Smoothly update deployed dragon replicas
            foreach (var kv in remoteDeployedDragons)
            {
                RemoteDragonReplica rep = kv.Value;
                if (rep == null || rep.root == null) continue;

                bool visible = (rep.isInside == localInside);
                if (rep.root.activeSelf != visible)
                    rep.root.SetActive(visible);

                if (visible)
                {
                    rep.root.transform.position = Vector3.Lerp(rep.root.transform.position, rep.targetPos, Time.deltaTime * 8f);
                    rep.root.transform.rotation = Quaternion.Slerp(rep.root.transform.rotation, rep.targetRot, Time.deltaTime * 8f);
                    if (rep.nameTag != null && mainCam != null)
                        rep.nameTag.transform.rotation = mainCam.transform.rotation;
                }
            }

            // Smoothly update remote Come Sail Away boats (skip overriding transform if local player is actively steering it)
            object localCurrentBoat = null;
            Type csaTypeCheck = FindModType("ComeSailAwayMod.ComeSailAway");
            if (csaTypeCheck != null)
            {
                object csaInst = csaTypeCheck.GetField("Instance", AnyStatic)?.GetValue(null);
                if (csaInst != null)
                    localCurrentBoat = csaTypeCheck.GetField("CurrentBoat", AnyInstance)?.GetValue(csaInst);
            }

            foreach (var kv in remoteBoatReplicas)
            {
                RemoteBoatReplica rep = kv.Value;
                if (rep == null || rep.boatGo == null) continue;

                bool visible = (rep.isInside == localInside);
                if (rep.boatGo.activeSelf != visible)
                    rep.boatGo.SetActive(visible);

                if (visible && !ReferenceEquals(localCurrentBoat, rep.boatObj))
                {
                    rep.boatGo.transform.position = Vector3.Lerp(rep.boatGo.transform.position, rep.targetPos, Time.deltaTime * 10f);
                    Quaternion targetRot = Quaternion.LookRotation(rep.targetDir, Vector3.up);
                    rep.boatGo.transform.rotation = Quaternion.Slerp(rep.boatGo.transform.rotation, targetRot, Time.deltaTime * 10f);
                }
            }

            // Smoothly update remote Airships & carry local player smoothly if standing aboard the deck!
            GameObject localPlayer = GameManager.Instance != null ? GameManager.Instance.PlayerObject : null;
            CharacterController localCC = GameManager.Instance != null ? GameManager.Instance.PlayerController : null;

            foreach (var kv in remoteAirshipReplicas)
            {
                RemoteAirshipReplica rep = kv.Value;
                if (rep == null || rep.root == null) continue;

                bool visible = (rep.isInside == localInside);
                if (rep.root.activeSelf != visible)
                    rep.root.SetActive(visible);

                if (visible)
                {
                    Vector3 prevPos = rep.root.transform.position;
                    Vector3 nextPos = Vector3.Lerp(prevPos, rep.targetPos, Time.deltaTime * 10f);
                    Vector3 delta = nextPos - prevPos;
                    rep.root.transform.position = nextPos;
                    rep.root.transform.rotation = Quaternion.Slerp(rep.root.transform.rotation, rep.targetRot, Time.deltaTime * 10f);

                    // Carry local player smoothly when standing/walking on a moving remote Airship deck
                    if (localPlayer != null && localCC != null && delta.sqrMagnitude > 0.000001f)
                    {
                        if (Physics.Raycast(localPlayer.transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit deckHit, 2.5f))
                        {
                            if (deckHit.transform != null && deckHit.transform.IsChildOf(rep.root.transform))
                            {
                                localCC.Move(delta);
                            }
                        }
                    }
                    rep.lastFramePos = nextPos;
                }
            }
        }

        private void ClearAllRemoteWorldReplicas()
        {
            foreach (var kv in remoteDeployedDragons)
            {
                if (kv.Value != null && kv.Value.root != null)
                    Destroy(kv.Value.root);
            }
            remoteDeployedDragons.Clear();

            List<ulong> boatKeys = new List<ulong>(remoteBoatReplicas.Keys);
            for (int i = 0; i < boatKeys.Count; i++)
                ApplyRemoteBoatRemove(boatKeys[i]);
            remoteBoatReplicas.Clear();
            remoteOwnedLocalBoatUids.Clear();

            foreach (var kv in remoteAirshipReplicas)
            {
                if (kv.Value != null && kv.Value.root != null)
                    Destroy(kv.Value.root);
            }
            remoteAirshipReplicas.Clear();
        }

        #endregion

        #region Remote Dragon Impact Flames, Fog Visual Fix, Level/Mage Controls & Airship Sync

        /// <summary>
        /// Tracks a visual-only remote dragon fireball so Clients/Host also see lingering ground flames & light on impact.
        /// </summary>
        public void TrackRemoteMissileForImpactFlames(GameObject missileObj, ElementTypes element)
        {
            if (missileObj != null)
                StartCoroutine(TrackRemoteMissileForImpactFlamesCoroutine(missileObj, element));
        }

        private IEnumerator TrackRemoteMissileForImpactFlamesCoroutine(GameObject missileObj, ElementTypes element)
        {
            Vector3 lastPos = missileObj.transform.position;
            while (missileObj != null)
            {
                lastPos = missileObj.transform.position;
                yield return null;
            }

            if (GameManager.IsGamePaused)
                yield break;

            int archive;
            Color lightCol;
            float duration;
            switch (element)
            {
                case ElementTypes.Cold: archive = 376; lightCol = new Color(0.4f, 0.7f, 1f); duration = 3.5f; break;
                case ElementTypes.Poison: archive = 377; lightCol = new Color(0.3f, 0.9f, 0.2f); duration = 3.5f; break;
                case ElementTypes.Shock: archive = 378; lightCol = new Color(0.6f, 0.7f, 1f); duration = 1.75f; break;
                default: archive = 375; lightCol = new Color(1f, 0.6f, 0.15f); duration = 3.5f; break;
            }

            float groundY = lastPos.y;
            if (Physics.Raycast(lastPos + Vector3.up * 2f, Vector3.down, out RaycastHit groundHit, 25f))
                groundY = groundHit.point.y + 0.2f;

            for (int i = 0; i < 3; i++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * 2.0f;
                GameObject flame = GameObjectHelper.CreateDaggerfallBillboardGameObject(archive, 0, null);
                if (flame != null)
                {
                    flame.transform.position = new Vector3(lastPos.x + offset.x, groundY, lastPos.z + offset.y);
                    flame.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.75f, 1.15f);
                    Destroy(flame, duration);
                }
            }

            GameObject lightObj = new GameObject("RemoteDragonImpactLight");
            lightObj.transform.position = new Vector3(lastPos.x, groundY + 0.5f, lastPos.z);
            Light l = lightObj.AddComponent<Light>();
            l.color = lightCol;
            l.range = 8f;
            l.intensity = 1.8f;
            l.type = LightType.Point;
            Destroy(lightObj, duration);
        }

        /// <summary>
        /// Fixes Weathermancer / DFU Fog rendering when Dynamic Skies forces FogNightColor=#000000,
        /// replacing the solid black void with moody silvery-blue atmospheric mist.
        /// </summary>
        private void ApplyAtmosphericFogOverride()
        {
            if (GameManager.Instance == null || GameManager.Instance.WeatherManager == null)
                return;
            if (GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
                return;

            if (GameManager.Instance.WeatherManager.CurrentWeather != WeatherType.Fog)
                return;

            float hour = DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.WorldTime != null
                ? DaggerfallUnity.Instance.WorldTime.Now.Hour + (DaggerfallUnity.Instance.WorldTime.Now.Minute / 60f)
                : 12f;

            // Smooth day/night brightness curve (0 at night, 1 at full day)
            float dayFactor = 0f;
            if (hour >= 6f && hour <= 18f)
                dayFactor = Mathf.Sin(((hour - 6f) / 12f) * Mathf.PI);

            Color nightMist = new Color(0.18f, 0.22f, 0.28f, 1f);
            Color dayMist = new Color(0.72f, 0.76f, 0.80f, 1f);
            Color mistColor = Color.Lerp(nightMist, dayMist, dayFactor);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.020f;
            RenderSettings.fogColor = mistColor;

            Camera mainCam = GameManager.Instance.MainCamera;
            if (mainCam != null)
            {
                mainCam.backgroundColor = mistColor;
            }
        }

        private void ExecuteAdjustCharacterLevel(int amountOrLevel, int mode)
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            if (mode == 0 || mode == 1) // 0=Add Levels, 1=Set Exact Level
            {
                int oldLevel = player.Level;
                int newLevel = mode == 0 ? Mathf.Clamp(oldLevel + amountOrLevel, 1, 50) : Mathf.Clamp(amountOrLevel, 1, 50);
                int delta = newLevel - oldLevel;
                player.Level = newLevel;

                if (delta > 0)
                {
                    int hpGain = delta * Mathf.Max(6, player.Career.HitPointsPerLevel);
                    player.MaxHealth += hpGain;
                    player.CurrentHealth = player.MaxHealth;

                    // Gently scale primary stats so spellcasting & combat keep pace with the new level
                    player.Stats.SetPermanentStatValue(DFCareer.Stats.Intelligence, Mathf.Min(100, player.Stats.GetPermanentStatValue(DFCareer.Stats.Intelligence) + delta * 2));
                    player.Stats.SetPermanentStatValue(DFCareer.Stats.Willpower, Mathf.Min(100, player.Stats.GetPermanentStatValue(DFCareer.Stats.Willpower) + delta * 2));
                    player.CurrentMagicka = player.MaxMagicka;
                    player.CurrentFatigue = player.MaxFatigue;
                }

                DaggerfallUI.AddHUDText($"[DM Nivel] Nivel de personaje ajustado a {player.Level} (HP: {player.MaxHealth}, Magicka: {player.MaxMagicka}).");
                return;
            }

            if (mode == 2) // Boost Magic Skills + Intelligence
            {
                DFCareer.Skills[] magicSkills = new DFCareer.Skills[]
                {
                    DFCareer.Skills.Destruction,
                    DFCareer.Skills.Restoration,
                    DFCareer.Skills.Alteration,
                    DFCareer.Skills.Illusion,
                    DFCareer.Skills.Mysticism,
                    DFCareer.Skills.Thaumaturgy
                };

                for (int i = 0; i < magicSkills.Length; i++)
                {
                    short cur = player.Skills.GetPermanentSkillValue(magicSkills[i]);
                    player.Skills.SetPermanentSkillValue(magicSkills[i], (short)Mathf.Min(100, cur + amountOrLevel));
                }

                player.Stats.SetPermanentStatValue(DFCareer.Stats.Intelligence, Mathf.Min(100, player.Stats.GetPermanentStatValue(DFCareer.Stats.Intelligence) + 15));
                player.CurrentMagicka = player.MaxMagicka;
                DaggerfallUI.AddHUDText($"[DM Skills] +{amountOrLevel} a todas las escuelas mágicas y Maná restaurado ({player.MaxMagicka}).");
                return;
            }

            if (mode == 3) // Boost ALL Skills
            {
                foreach (DFCareer.Skills sk in Enum.GetValues(typeof(DFCareer.Skills)))
                {
                    if (sk == DFCareer.Skills.None || sk == DFCareer.Skills.Count) continue;
                    short cur = player.Skills.GetPermanentSkillValue(sk);
                    player.Skills.SetPermanentSkillValue(sk, (short)Mathf.Min(100, cur + amountOrLevel));
                }
                player.CurrentHealth = player.MaxHealth;
                player.CurrentMagicka = player.MaxMagicka;
                player.CurrentFatigue = player.MaxFatigue;
                DaggerfallUI.AddHUDText($"[DM Skills] +{amountOrLevel} aplicado a todas las habilidades del personaje.");
            }
        }

        private void ExecuteLearnArcaneMageKit()
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            EnsureSpellbook(player);
            ExecuteAdjustCharacterLevel(20, 2);

            string[] mageSpells = new string[]
            {
                "Fireball", "Ice Storm", "Shock", "Levitate", "Heal", "Light", "Open", "Invisibility (Normal)", "Teleport", "Water Breathing"
            };

            int added = 0;
            if (GameManager.Instance.EntityEffectBroker != null)
            {
                for (int i = 0; i < mageSpells.Length; i++)
                {
                    foreach (var s in GameManager.Instance.EntityEffectBroker.StandardSpells)
                    {
                        if (!string.IsNullOrEmpty(s.spellName) && string.Equals(s.spellName, mageSpells[i], StringComparison.OrdinalIgnoreCase))
                        {
                            if (GameManager.Instance.EntityEffectBroker.ClassicSpellRecordDataToEffectBundleSettings(s, BundleTypes.Spell, out EffectBundleSettings bundle))
                            {
                                player.AddSpell(bundle);
                                added++;
                            }
                            break;
                        }
                    }
                }
            }

            DaggerfallUI.AddHUDText($"[DM Mago Arcano] Kit de Mago otorgado ({added} hechizos + bonus mágico).");
        }

        public void SpawnAndSyncAirshipAtWorldPosition(Vector3 worldPos, Quaternion rot, int shipSize)
        {
            Type airMgrType = FindModType("Airships.AirshipsModManager");
            Type airHelperType = FindModType("Airships.AirshipsHelper");
            if (airMgrType == null || airHelperType == null)
            {
                DaggerfallUI.AddHUDText("[RTS Aeronave] El mod 'Airships' no está activo.");
                return;
            }

            object airMgr = airMgrType.GetProperty("Instance", AnyStatic)?.GetValue(null, null)
                            ?? airMgrType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (airMgr == null) return;

            Transform playerShips = airMgrType.GetProperty("PlayerShips", AnyInstance)?.GetValue(airMgr, null) as Transform;
            FieldInfo ownsShipField = airMgrType.GetField("playerOwnsShip", AnyInstance);

            if (playerShips != null && playerShips.childCount > 0)
            {
                for (int i = playerShips.childCount - 1; i >= 0; i--)
                {
                    Transform child = playerShips.GetChild(i);
                    child.gameObject.SetActive(false);
                    DestroyImmediate(child.gameObject);
                }
            }

            MethodInfo createShip = airHelperType.GetMethod("CreateShip", AnyStatic, null,
                new Type[] { typeof(int), typeof(int), typeof(bool) }, null);
            if (createShip == null) return;

            GameObject go = createShip.Invoke(null, new object[] { Mathf.Clamp(shipSize, 1, 3), 0, true }) as GameObject;
            ownsShipField?.SetValue(airMgr, true);

            if (go != null)
            {
                go.SetActive(true);
                go.transform.position = worldPos;
                go.transform.rotation = rot;
                DaggerfallUI.AddHUDText("[RTS Aeronave] Barco flotante colocado y sincronizado para todos.");
                SyncLocalAirshipToNetwork(forceSend: true);
            }
        }

        private void ExecuteDespawnAirship()
        {
            Type airMgrType = FindModType("Airships.AirshipsModManager");
            if (airMgrType != null)
            {
                object airMgr = airMgrType.GetProperty("Instance", AnyStatic)?.GetValue(null, null)
                                ?? airMgrType.GetField("Instance", AnyStatic)?.GetValue(null);
                if (airMgr != null)
                {
                    // Release player control if currently piloting
                    object psc = airMgrType.GetProperty("PlayerShipControl", AnyInstance)?.GetValue(airMgr, null);
                    if (psc != null)
                    {
                        psc.GetType().GetProperty("AirshipControl", AnyInstance)?.SetValue(psc, false, null);
                        psc.GetType().GetProperty("PlayerTrigger", AnyInstance)?.SetValue(psc, false, null);
                    }

                    Transform playerShips = airMgrType.GetProperty("PlayerShips", AnyInstance)?.GetValue(airMgr, null) as Transform;
                    if (playerShips != null)
                    {
                        for (int i = playerShips.childCount - 1; i >= 0; i--)
                            Destroy(playerShips.GetChild(i).gameObject);
                    }
                    airMgrType.GetField("playerOwnsShip", AnyInstance)?.SetValue(airMgr, false);
                }
            }

            lastLocalAirshipActive = false;
            lastLocalAirshipRopesDeployed = false;
            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0);
            MsgWorldAirshipRemove rm = new MsgWorldAirshipRemove { ownerConnectionId = myId };
            if (NetworkServer.active)
            {
                serverAirshipRegistry.Remove(myId);
                NetworkServer.SendToAll(rm);
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(rm);
            }

            DaggerfallUI.AddHUDText("[DM Aeronave] Barco flotante despawneado.");
        }

        private void ExecuteDespawnBoats()
        {
            Type csaType = FindModType("ComeSailAwayMod.ComeSailAway");
            int removedCount = 0;
            if (csaType != null)
            {
                object csa = csaType.GetField("Instance", AnyStatic)?.GetValue(null);
                IList allBoats = csaType.GetField("AllBoats", AnyInstance)?.GetValue(csa) as IList;
                if (allBoats != null)
                {
                    for (int i = allBoats.Count - 1; i >= 0; i--)
                    {
                        object boat = allBoats[i];
                        if (boat == null) continue;
                        Type bt = boat.GetType();
                        ulong uid = Convert.ToUInt64(bt.GetField("uid", AnyInstance)?.GetValue(boat) ?? 0UL);
                        if (remoteOwnedLocalBoatUids.Contains(uid))
                            continue;

                        GameObject bGo = bt.GetField("GameObject", AnyInstance)?.GetValue(boat) as GameObject;
                        allBoats.RemoveAt(i);
                        if (bGo != null) Destroy(bGo);
                        removedCount++;
                    }
                }
            }

            SyncLocalBoatsToNetwork(false);
            DaggerfallUI.AddHUDText($"[DM Barcos] {removedCount} bote(s) propios despawneados.");
        }

        private void SyncLocalAirshipToNetwork(bool forceSend = false)
        {
            Type airMgrType = FindModType("Airships.AirshipsModManager");
            if (airMgrType == null) return;

            object airMgr = airMgrType.GetProperty("Instance", AnyStatic)?.GetValue(null, null)
                            ?? airMgrType.GetField("Instance", AnyStatic)?.GetValue(null);
            if (airMgr == null) return;

            Transform playerShips = airMgrType.GetProperty("PlayerShips", AnyInstance)?.GetValue(airMgr, null) as Transform;
            GameObject shipGo = (playerShips != null && playerShips.childCount > 0) ? playerShips.GetChild(0).gameObject : null;
            bool activeNow = shipGo != null && shipGo.activeInHierarchy;

            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : 0);
            bool inside = GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside;

            if (!activeNow)
            {
                if (lastLocalAirshipActive)
                {
                    lastLocalAirshipActive = false;
                    lastLocalAirshipRopesDeployed = false;
                    MsgWorldAirshipRemove rm = new MsgWorldAirshipRemove { ownerConnectionId = myId };
                    if (NetworkServer.active)
                    {
                        serverAirshipRegistry.Remove(myId);
                        NetworkServer.SendToAll(rm);
                    }
                    else if (NetworkClient.isConnected)
                    {
                        NetworkClient.Send(rm);
                    }
                }
                return;
            }

            int shipType = selectedAirshipSize;
            bool ropesDeployed = false;
            try
            {
                Component sm = shipGo.GetComponent("ShipManager");
                if (sm != null)
                {
                    PropertyInfo stProp = sm.GetType().GetProperty("ShipType", AnyInstance);
                    if (stProp != null)
                        shipType = Convert.ToInt32(stProp.GetValue(sm, null));

                    PropertyInfo ropesProp = sm.GetType().GetProperty("RopesDeployed", AnyInstance);
                    if (ropesProp != null)
                        ropesDeployed = Convert.ToBoolean(ropesProp.GetValue(sm, null));
                }
            }
            catch { }

            Vector3 pos = shipGo.transform.position;
            Quaternion rot = shipGo.transform.rotation;
            bool ropesChanged = (ropesDeployed != lastLocalAirshipRopesDeployed);
            if (!forceSend && lastLocalAirshipActive && !ropesChanged && Vector3.Distance(pos, lastLocalAirshipPos) < 0.2f && Quaternion.Angle(rot, lastLocalAirshipRot) < 2f)
                return;

            lastLocalAirshipActive = true;
            lastLocalAirshipRopesDeployed = ropesDeployed;
            lastLocalAirshipPos = pos;
            lastLocalAirshipRot = rot;

            MsgWorldAirshipSync msg = new MsgWorldAirshipSync
            {
                ownerConnectionId = myId,
                shipType = Mathf.Clamp(shipType, 1, 3),
                isActive = true,
                ropesDeployed = ropesDeployed,
                position = DFUNetworkManager.ToWirePosition(pos, inside),
                rotation = rot,
                isInside = inside
            };

            if (NetworkServer.active)
            {
                serverAirshipRegistry[myId] = msg;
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

        private void OnServerReceiveWorldAirshipSync(NetworkConnection conn, MsgWorldAirshipSync msg)
        {
            if (conn == null) return;
            msg.ownerConnectionId = conn.connectionId;
            serverAirshipRegistry[conn.connectionId] = msg;
            ApplyRemoteAirshipSync(msg);

            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveWorldAirshipSync(MsgWorldAirshipSync msg)
        {
            int myId = NetworkSession.IsHost ? 0 : (DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : -1);
            if (msg.ownerConnectionId == myId) return;
            ApplyRemoteAirshipSync(msg);
        }

        private void OnServerReceiveWorldAirshipRemove(NetworkConnection conn, MsgWorldAirshipRemove msg)
        {
            if (conn == null) return;
            serverAirshipRegistry.Remove(conn.connectionId);
            RemoveRemoteAirshipReplica(conn.connectionId);

            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(new MsgWorldAirshipRemove { ownerConnectionId = conn.connectionId });
            }
        }

        private void OnClientReceiveWorldAirshipRemove(MsgWorldAirshipRemove msg)
        {
            RemoveRemoteAirshipReplica(msg.ownerConnectionId);
        }

        private void ApplyRemoteAirshipSync(MsgWorldAirshipSync msg)
        {
            if (!msg.isActive)
            {
                RemoveRemoteAirshipReplica(msg.ownerConnectionId);
                return;
            }

            Vector3 localPos = DFUNetworkManager.FromWirePosition(msg.position, msg.isInside);

            if (!remoteAirshipReplicas.TryGetValue(msg.ownerConnectionId, out RemoteAirshipReplica rep) || rep == null || rep.root == null || rep.shipType != msg.shipType)
            {
                RemoveRemoteAirshipReplica(msg.ownerConnectionId);

                GameObject prefab = LoadAirshipPrefab(msg.shipType);
                if (prefab == null) return;

                GameObject go = Instantiate(prefab, localPos, msg.rotation);
                go.name = $"RemoteAirship_{msg.ownerConnectionId}_Size{msg.shipType}";
                go.SetActive(true);

                // Ensure deck/hull colliders are active & non-trigger so remote players can board and walk on the deck!
                foreach (MeshCollider mc in go.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (mc != null)
                        mc.enabled = true;
                }

                rep = new RemoteAirshipReplica
                {
                    ownerConnectionId = msg.ownerConnectionId,
                    shipType = msg.shipType,
                    ropesDeployed = false,
                    root = go,
                    targetPos = localPos,
                    targetRot = msg.rotation,
                    lastFramePos = localPos,
                    isInside = msg.isInside
                };
                remoteAirshipReplicas[msg.ownerConnectionId] = rep;
                SetRemoteAirshipRopes(rep, msg.ropesDeployed);
            }
            else
            {
                rep.targetPos = localPos;
                rep.targetRot = msg.rotation;
                rep.isInside = msg.isInside;
                if (Vector3.Distance(rep.root.transform.position, localPos) > 35f)
                {
                    rep.root.transform.position = localPos;
                    rep.root.transform.rotation = msg.rotation;
                    rep.lastFramePos = localPos;
                }

                if (rep.ropesDeployed != msg.ropesDeployed)
                {
                    // Snap to exact parked transform before raycasting rope ground length
                    if (msg.ropesDeployed)
                    {
                        rep.root.transform.position = localPos;
                        rep.root.transform.rotation = msg.rotation;
                        rep.lastFramePos = localPos;
                    }
                    SetRemoteAirshipRopes(rep, msg.ropesDeployed);
                }
            }
        }

        private void SetRemoteAirshipRopes(RemoteAirshipReplica rep, bool deploy)
        {
            if (rep == null || rep.root == null) return;
            rep.ropesDeployed = deploy;

            for (int i = 0; i < rep.spawnedRopeSegments.Count; i++)
            {
                if (rep.spawnedRopeSegments[i] != null)
                    Destroy(rep.spawnedRopeSegments[i]);
            }
            rep.spawnedRopeSegments.Clear();

            Transform ropesRoot = rep.root.transform.childCount > 5 ? rep.root.transform.GetChild(5) : null;
            if (ropesRoot == null) return;

            if (!deploy)
            {
                for (int i = 0; i < ropesRoot.childCount; i++)
                {
                    Transform anchor = ropesRoot.GetChild(i);
                    if (anchor == null) continue;
                    for (int c = anchor.childCount - 1; c >= 0; c--)
                        Destroy(anchor.GetChild(c).gameObject);
                    anchor.gameObject.SetActive(false);
                }
                return;
            }

            GameObject ropePrefab = LoadAirshipRopePrefab();
            int yOffset = 4;
            int xOffset = rep.shipType == 3 ? 4 : 3;
            int inflectionSibling = rep.shipType == 3 ? 7 : 5;

            for (int i = 0; i < ropesRoot.childCount; i++)
            {
                Transform anchor = ropesRoot.GetChild(i);
                if (anchor == null) continue;

                for (int c = anchor.childCount - 1; c >= 0; c--)
                    Destroy(anchor.GetChild(c).gameObject);

                anchor.gameObject.SetActive(true);

                Vector3 raycastLocal = rep.root.transform.InverseTransformPoint(anchor.position);
                raycastLocal.x += xOffset * Mathf.Sign(Mathf.Abs(raycastLocal.x) > 0.01f ? raycastLocal.x : 1f);
                raycastLocal.y -= yOffset;
                Vector3 rayOrigin = rep.root.transform.TransformPoint(raycastLocal);

                float groundDist = 18f;
                RaycastHit[] downHits = Physics.RaycastAll(rayOrigin, Vector3.down, 150f);
                float closest = float.MaxValue;
                for (int h = 0; h < downHits.Length; h++)
                {
                    if (downHits[h].transform == null || downHits[h].transform.IsChildOf(rep.root.transform))
                        continue;
                    if (downHits[h].distance < closest)
                        closest = downHits[h].distance;
                }
                if (closest < float.MaxValue)
                    groundDist = closest;

                int segmentCount = Mathf.Clamp(Mathf.RoundToInt(groundDist) + yOffset, 4, 100);
                Transform parentRope = anchor;
                Transform lastSegment = anchor;

                for (int seg = 0; seg < segmentCount; seg++)
                {
                    GameObject segGo;
                    if (ropePrefab != null)
                    {
                        segGo = Instantiate(ropePrefab, parentRope);
                    }
                    else
                    {
                        segGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        segGo.transform.SetParent(parentRope, false);
                        segGo.transform.localScale = new Vector3(0.14f, 0.55f, 0.14f);
                        Renderer r = segGo.GetComponent<Renderer>();
                        if (r != null) r.material.color = new Color(0.55f, 0.42f, 0.25f, 1f);
                    }

                    segGo.name = anchor.name;
                    segGo.transform.localPosition = new Vector3(0f, parentRope.childCount * -1f, 0f);

                    ConfigurableJoint cj = segGo.GetComponent<ConfigurableJoint>();
                    if (cj != null) Destroy(cj);
                    Rigidbody rb = segGo.GetComponent<Rigidbody>();
                    if (rb != null)
                    {
                        rb.isKinematic = true;
                        rb.useGravity = false;
                    }
                    foreach (Collider col in segGo.GetComponentsInChildren<Collider>(true))
                    {
                        if (col != null)
                        {
                            col.enabled = true;
                            col.isTrigger = false;
                        }
                    }

                    if (segGo.transform.GetSiblingIndex() == inflectionSibling && parentRope.parent == ropesRoot)
                    {
                        Vector3 localEuler = segGo.transform.localEulerAngles;
                        localEuler.z -= parentRope.localEulerAngles.z;
                        segGo.transform.localEulerAngles = localEuler;

                        Vector3 localPosSeg = segGo.transform.localPosition;
                        localPosSeg.x -= 0.2f * Mathf.Sign(Mathf.Abs(parentRope.localPosition.x) > 0.01f ? parentRope.localPosition.x : 1f);
                        segGo.transform.localPosition = localPosSeg;

                        parentRope = segGo.transform;
                    }

                    rep.spawnedRopeSegments.Add(segGo);
                    lastSegment = segGo.transform;
                }

                RemoteAirshipRopeInteractable interactable = anchor.GetComponent<RemoteAirshipRopeInteractable>();
                if (interactable == null)
                    interactable = anchor.gameObject.AddComponent<RemoteAirshipRopeInteractable>();
                interactable.shipRoot = rep.root.transform;
                interactable.ropeAnchor = anchor;
                interactable.bottomSegment = lastSegment;
            }
        }

        private GameObject LoadAirshipRopePrefab()
        {
            if (ModManager.Instance != null)
            {
                Mod airshipsMod = ModManager.Instance.GetMod("Airships");
                if (airshipsMod != null)
                {
                    GameObject go = airshipsMod.GetAsset<GameObject>("ShipRope.prefab");
                    if (go != null) return go;
                }
            }
            return null;
        }

        private GameObject LoadAirshipPrefab(int shipType)
        {
            string assetName = shipType == 1 ? "SmallShip.prefab" : (shipType == 2 ? "MediumShip.prefab" : "LargeShip.prefab");
            if (ModManager.Instance != null)
            {
                Mod airshipsMod = ModManager.Instance.GetMod("Airships");
                if (airshipsMod != null)
                {
                    GameObject go = airshipsMod.GetAsset<GameObject>(assetName);
                    if (go != null) return go;
                }
            }
            return null;
        }

        private void RemoveRemoteAirshipReplica(int ownerConnId)
        {
            if (remoteAirshipReplicas.TryGetValue(ownerConnId, out RemoteAirshipReplica rep))
            {
                if (rep != null && rep.root != null)
                    Destroy(rep.root);
                remoteAirshipReplicas.Remove(ownerConnId);
            }
        }

        #endregion
    }
}
