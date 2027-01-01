using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using DaggerfallConnect.Utility;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using DaggerfallWorkshop.Utility;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Tag attached to locally-tracked or network-replicated Tier 3 world props
    /// (Piece of Chalk marks, Decorator furniture) to prevent re-broadcast loops.
    /// </summary>
    public class DFUReplicatedPropMarker : MonoBehaviour
    {
        public Guid propGuid;
        public bool isRemoteReplica;
    }

    /// <summary>
    /// Tier 3 Wave 3C multiplayer synchronizer for runtime player-placed world props
    /// (Piece of Chalk dungeon marks & Decorator home/ship furniture).
    /// Sleeps with zero overhead when neither mod is active in ModManager.
    /// </summary>
    public class DFUWorldPropSyncController : MonoBehaviour
    {
        public static DFUWorldPropSyncController Instance { get; private set; }

        private const float ScanIntervalSeconds = 0.85f;
        private float scanTimer = 0f;
        private bool? cachedAnyPropModEnabled;

        // Server authoritative registry of all placed props in the session
        private readonly Dictionary<Guid, MsgWorldPropSync> serverPropRegistry = new Dictionary<Guid, MsgWorldPropSync>();

        // Local owned props detected on this machine (Guid -> GameObject)
        private readonly Dictionary<Guid, GameObject> localOwnedProps = new Dictionary<Guid, GameObject>();

        // Remote replicas currently instantiated in this client's scene (Guid -> GameObject)
        private readonly Dictionary<Guid, GameObject> remoteReplicas = new Dictionary<Guid, GameObject>();

        // Known remote prop records (kept across cell transitions so entering a dungeon/home spawns them)
        private readonly Dictionary<Guid, MsgWorldPropSync> knownRemoteProps = new Dictionary<Guid, MsgWorldPropSync>();

        private bool lastInside;
        private bool lastInsideDungeon;
        private int lastBuildingKey;
        private int lastMapPixelX;
        private int lastMapPixelY;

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

        public void RegisterNetworkHandlers()
        {
            if (NetworkServer.active)
            {
                NetworkServer.ReplaceHandler<MsgWorldPropSync>(OnServerReceivePropSync);
                NetworkServer.ReplaceHandler<MsgWorldPropRemove>(OnServerReceivePropRemove);
            }
            if (NetworkClient.active)
            {
                NetworkClient.ReplaceHandler<MsgWorldPropSync>(OnClientReceivePropSync);
                NetworkClient.ReplaceHandler<MsgWorldPropRemove>(OnClientReceivePropRemove);
            }
        }

        public void UnregisterNetworkHandlers()
        {
            if (NetworkServer.active)
            {
                NetworkServer.UnregisterHandler<MsgWorldPropSync>();
                NetworkServer.UnregisterHandler<MsgWorldPropRemove>();
            }
            if (NetworkClient.active)
            {
                NetworkClient.UnregisterHandler<MsgWorldPropSync>();
                NetworkClient.UnregisterHandler<MsgWorldPropRemove>();
            }
            ClearAllSessionProps();
        }

        public void ClearAllSessionProps()
        {
            foreach (var kv in remoteReplicas)
            {
                if (kv.Value != null)
                    Destroy(kv.Value);
            }
            remoteReplicas.Clear();
            knownRemoteProps.Clear();
            localOwnedProps.Clear();
            serverPropRegistry.Clear();
            cachedAnyPropModEnabled = null;
        }

        /// <summary>
        /// Sends all existing server-tracked chalk marks and decorator props to a newly connected client.
        /// </summary>
        public void SendAllPropsToClient(NetworkConnection conn)
        {
            if (!NetworkServer.active || conn == null || serverPropRegistry.Count == 0)
                return;

            foreach (var kv in serverPropRegistry)
            {
                conn.Send(kv.Value);
            }
        }

        private bool IsAnyPropModEnabled()
        {
            if (cachedAnyPropModEnabled.HasValue)
                return cachedAnyPropModEnabled.Value;

            if (ModManager.Instance == null || ModManager.Instance.Mods == null)
                return false;

            foreach (var mod in ModManager.Instance.Mods)
            {
                if (mod == null || !mod.Enabled || string.IsNullOrEmpty(mod.FileName))
                    continue;
                string fn = mod.FileName.ToLowerInvariant();
                if (fn.Contains("chalk") || fn.Contains("decorator"))
                {
                    cachedAnyPropModEnabled = true;
                    return true;
                }
            }

            cachedAnyPropModEnabled = false;
            return false;
        }

        private void Update()
        {
            if (!NetworkSession.IsActive || DFUNetworkManager.Instance == null)
                return;

            if (!DFUNetworkManager.Instance.IsInActive3DWorld() || DFUNetworkManager.Instance.isCreatingCharacterForLobby)
                return;

            if (!IsAnyPropModEnabled())
                return;

            // Detect cell/dungeon/building transition to materialize/hide remote props for the new cell
            CaptureCurrentCellContext(out bool isInside, out bool isDungeon, out int bKey, out int mapX, out int mapY);
            if (isInside != lastInside || isDungeon != lastInsideDungeon || bKey != lastBuildingKey || mapX != lastMapPixelX || mapY != lastMapPixelY)
            {
                lastInside = isInside;
                lastInsideDungeon = isDungeon;
                lastBuildingKey = bKey;
                lastMapPixelX = mapX;
                lastMapPixelY = mapY;
                RefreshRemoteReplicasForCurrentCell();
            }

            scanTimer += Time.deltaTime;
            if (scanTimer < ScanIntervalSeconds)
                return;
            scanTimer = 0f;

            PruneDestroyedLocalProps();
            ScanForNewlyPlacedModProps(isInside, isDungeon, bKey, mapX, mapY);
        }

        #region Local Detection & Broadcast

        private void PruneDestroyedLocalProps()
        {
            if (localOwnedProps.Count == 0)
                return;

            List<Guid> removed = null;
            foreach (var kv in localOwnedProps)
            {
                if (kv.Value == null)
                {
                    if (removed == null) removed = new List<Guid>();
                    removed.Add(kv.Key);
                }
            }

            if (removed == null)
                return;

            int myConnId = NetworkSession.LocalConnectionId;
            foreach (Guid id in removed)
            {
                localOwnedProps.Remove(id);
                MsgWorldPropRemove rm = new MsgWorldPropRemove { propGuid = id, senderConnId = myConnId };
                if (NetworkServer.active)
                {
                    serverPropRegistry.Remove(id);
                    NetworkServer.SendToAll(rm);
                }
                else if (NetworkClient.isConnected)
                {
                    NetworkClient.Send(rm);
                }
            }
        }

        private void ScanForNewlyPlacedModProps(bool isInside, bool isDungeon, int buildingKey, int mapX, int mapY)
        {
            Transform activeRoot = GetActiveWorldParent(isInside, isDungeon);
            if (activeRoot == null)
                return;

            // Inspect direct/nested renderers in the active interior/dungeon parent for Piece of Chalk / Decorator objects
            Transform[] children = activeRoot.GetComponentsInChildren<Transform>(false);
            int myConnId = NetworkSession.LocalConnectionId;

            for (int i = 0; i < children.Length; i++)
            {
                GameObject go = children[i].gameObject;
                if (go == null || go.GetComponent<DFUReplicatedPropMarker>() != null)
                    continue;

                if (!TryClassifyModPlacedProp(go, out byte propKind, out uint modelId, out int archive, out int record))
                    continue;

                Guid guid = Guid.NewGuid();
                DFUReplicatedPropMarker marker = go.AddComponent<DFUReplicatedPropMarker>();
                marker.propGuid = guid;
                marker.isRemoteReplica = false;
                localOwnedProps[guid] = go;

                Light light = go.GetComponentInChildren<Light>();
                Vector3 wirePos = DFUNetworkManager.ToWirePosition(go.transform.position, isInside || isDungeon);

                MsgWorldPropSync msg = new MsgWorldPropSync
                {
                    propGuid = guid,
                    senderConnId = myConnId,
                    propKind = propKind,
                    modelId = modelId,
                    archive = archive,
                    record = record,
                    propLabel = go.name,
                    position = wirePos,
                    rotation = go.transform.rotation,
                    scale = go.transform.localScale,
                    isInside = isInside,
                    isInsideDungeon = isDungeon,
                    buildingKey = buildingKey,
                    mapPixelX = mapX,
                    mapPixelY = mapY,
                    hasLight = light != null,
                    lightColor = light != null ? light.color : Color.white,
                    lightRange = light != null ? light.range : 0f,
                    lightIntensity = light != null ? light.intensity : 0f
                };

                if (NetworkServer.active)
                {
                    serverPropRegistry[guid] = msg;
                    NetworkServer.SendToAll(msg);
                }
                else if (NetworkClient.isConnected)
                {
                    NetworkClient.Send(msg);
                }
            }
        }

        private bool TryClassifyModPlacedProp(GameObject go, out byte propKind, out uint modelId, out int archive, out int record)
        {
            propKind = 0;
            modelId = 0;
            archive = 0;
            record = 0;

            string n = go.name;
            if (string.IsNullOrEmpty(n))
                return false;

            string lower = n.ToLowerInvariant();

            // Piece of Chalk marks (billboards/quads named with "chalk" or "chalkmark")
            if (lower.Contains("chalk"))
            {
                DaggerfallBillboard bb = go.GetComponent<DaggerfallBillboard>();
                if (bb != null)
                {
                    archive = bb.Summary.Archive;
                    record = bb.Summary.Record;
                }
                propKind = 1;
                return true;
            }

            // Decorator placed furniture/props (objects under a Decorator parent or named with "Decorator")
            bool isDecoratorObj = lower.Contains("decorator") ||
                (go.transform.parent != null && go.transform.parent.name.ToLowerInvariant().Contains("decorator"));

            if (isDecoratorObj)
            {
                DaggerfallBillboard bb = go.GetComponent<DaggerfallBillboard>();
                if (bb != null)
                {
                    archive = bb.Summary.Archive;
                    record = bb.Summary.Record;
                    propKind = 3;
                    return true;
                }

                // Extract DFU model ID if named "DaggerfallMesh [ID=12345]" or "Model [12345]"
                if (TryExtractModelIdFromName(n, out modelId))
                {
                    propKind = 2;
                    return true;
                }
            }

            return false;
        }

        private static bool TryExtractModelIdFromName(string name, out uint modelId)
        {
            modelId = 0;
            if (string.IsNullOrEmpty(name))
                return false;

            // Look for any 3-5 digit model ID inside brackets or after "ID="
            int start = -1;
            for (int i = 0; i < name.Length; i++)
            {
                if (char.IsDigit(name[i]))
                {
                    if (start < 0) start = i;
                }
                else if (start >= 0)
                {
                    int len = i - start;
                    if (len >= 3 && len <= 6 && uint.TryParse(name.Substring(start, len), out modelId) && modelId > 0)
                        return true;
                    start = -1;
                }
            }
            if (start >= 0)
            {
                int len = name.Length - start;
                if (len >= 3 && len <= 6 && uint.TryParse(name.Substring(start, len), out modelId) && modelId > 0)
                    return true;
            }
            return false;
        }

        #endregion

        #region Network Handlers & Remote Instantiation

        private void OnServerReceivePropSync(NetworkConnection conn, MsgWorldPropSync msg)
        {
            if (conn != null)
                msg.senderConnId = conn.connectionId;

            serverPropRegistry[msg.propGuid] = msg;
            NetworkServer.SendToAll(msg);

            // Also materialize on Host if sent by a remote Client
            if (msg.senderConnId != 0)
                OnClientReceivePropSync(msg);
        }

        private void OnServerReceivePropRemove(NetworkConnection conn, MsgWorldPropRemove msg)
        {
            serverPropRegistry.Remove(msg.propGuid);
            NetworkServer.SendToAll(msg);
            RemoveRemoteReplica(msg.propGuid);
        }

        private void OnClientReceivePropSync(MsgWorldPropSync msg)
        {
            int myConnId = NetworkSession.LocalConnectionId;
            if (msg.senderConnId == myConnId || localOwnedProps.ContainsKey(msg.propGuid))
                return;

            knownRemoteProps[msg.propGuid] = msg;

            if (MatchesCurrentCell(msg))
                SpawnOrUpdateRemoteReplica(msg);
        }

        private void OnClientReceivePropRemove(MsgWorldPropRemove msg)
        {
            knownRemoteProps.Remove(msg.propGuid);
            RemoveRemoteReplica(msg.propGuid);
        }

        private void RefreshRemoteReplicasForCurrentCell()
        {
            // Clean up replicas that don't belong to the newly entered cell
            List<Guid> toDestroy = new List<Guid>();
            foreach (var kv in remoteReplicas)
            {
                if (!knownRemoteProps.TryGetValue(kv.Key, out MsgWorldPropSync data) || !MatchesCurrentCell(data))
                    toDestroy.Add(kv.Key);
            }
            foreach (Guid g in toDestroy)
                RemoveRemoteReplica(g);

            // Materialize replicas belonging to the current cell
            foreach (var kv in knownRemoteProps)
            {
                if (!remoteReplicas.ContainsKey(kv.Key) && MatchesCurrentCell(kv.Value))
                    SpawnOrUpdateRemoteReplica(kv.Value);
            }
        }

        private void SpawnOrUpdateRemoteReplica(MsgWorldPropSync msg)
        {
            RemoveRemoteReplica(msg.propGuid);

            Transform parent = GetActiveWorldParent(msg.isInside, msg.isInsideDungeon);
            GameObject replica = null;

            try
            {
                if (msg.propKind == 2 && msg.modelId > 0)
                {
                    replica = GameObjectHelper.CreateDaggerfallMeshGameObject(msg.modelId, parent);
                }
                else if ((msg.propKind == 1 || msg.propKind == 3) && msg.archive > 0)
                {
                    replica = GameObjectHelper.CreateDaggerfallBillboardGameObject(msg.archive, msg.record, parent);
                }
            }
            catch (Exception ex)
            {
                DaggerfallUnity.LogMessage($"[DFU PropSync] Fallback visual for prop '{msg.propLabel}': {ex.Message}");
            }

            if (replica == null)
            {
                // Clean lightweight chalk-mark fallback quad when a custom mod texture isn't a classic DFU archive
                replica = GameObject.CreatePrimitive(PrimitiveType.Quad);
                if (parent != null) replica.transform.SetParent(parent, true);
                Collider col = replica.GetComponent<Collider>();
                if (col != null) Destroy(col);
                Renderer rend = replica.GetComponent<Renderer>();
                if (rend != null)
                {
                    Shader sh = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                    Material mat = new Material(sh);
                    mat.color = msg.propKind == 1 ? new Color(0.92f, 0.90f, 0.82f, 0.95f) : new Color(0.75f, 0.62f, 0.42f, 1f);
                    rend.material = mat;
                }
            }

            replica.name = $"[NetProp] {msg.propLabel}";
            Vector3 worldPos = DFUNetworkManager.FromWirePosition(msg.position, msg.isInside || msg.isInsideDungeon);
            replica.transform.position = worldPos;
            replica.transform.rotation = msg.rotation;
            replica.transform.localScale = msg.scale == Vector3.zero ? Vector3.one : msg.scale;

            if (msg.hasLight)
            {
                Light l = replica.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = msg.lightColor;
                l.range = Mathf.Clamp(msg.lightRange, 1f, 25f);
                l.intensity = Mathf.Clamp(msg.lightIntensity, 0.1f, 4f);
            }

            DFUReplicatedPropMarker marker = replica.AddComponent<DFUReplicatedPropMarker>();
            marker.propGuid = msg.propGuid;
            marker.isRemoteReplica = true;

            remoteReplicas[msg.propGuid] = replica;
        }

        private void RemoveRemoteReplica(Guid guid)
        {
            if (remoteReplicas.TryGetValue(guid, out GameObject go))
            {
                if (go != null)
                    Destroy(go);
                remoteReplicas.Remove(guid);
            }
        }

        #endregion

        #region Context Helpers

        private void CaptureCurrentCellContext(out bool isInside, out bool isDungeon, out int buildingKey, out int mapX, out int mapY)
        {
            PlayerEnterExit pee = GameManager.Instance != null ? GameManager.Instance.PlayerEnterExit : null;
            PlayerGPS gps = GameManager.Instance != null ? GameManager.Instance.PlayerGPS : null;

            isInside = pee != null && pee.IsPlayerInside;
            isDungeon = pee != null && pee.IsPlayerInsideDungeon;
            buildingKey = (pee != null && pee.BuildingDiscoveryData.buildingKey != 0) ? pee.BuildingDiscoveryData.buildingKey : 0;
            DFPosition mp = gps != null ? gps.CurrentMapPixel : new DFPosition();
            mapX = mp.X;
            mapY = mp.Y;
        }

        private bool MatchesCurrentCell(MsgWorldPropSync msg)
        {
            CaptureCurrentCellContext(out bool isInside, out bool isDungeon, out int bKey, out int mapX, out int mapY);
            if (msg.isInside != isInside || msg.isInsideDungeon != isDungeon)
                return false;
            if (isInside && !isDungeon && msg.buildingKey != bKey)
                return false;
            if (msg.mapPixelX != mapX || msg.mapPixelY != mapY)
                return false;
            return true;
        }

        private Transform GetActiveWorldParent(bool isInside, bool isDungeon)
        {
            PlayerEnterExit pee = GameManager.Instance != null ? GameManager.Instance.PlayerEnterExit : null;
            if (pee == null)
                return null;
            if (isDungeon && pee.DungeonParent != null)
                return pee.DungeonParent.transform;
            if (isInside && pee.InteriorParent != null)
                return pee.InteriorParent.transform;
            if (pee.ExteriorParent != null)
                return pee.ExteriorParent.transform;
            return null;
        }

        #endregion
    }
}
