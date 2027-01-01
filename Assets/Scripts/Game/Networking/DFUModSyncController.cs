// Project:         Daggerfall Unity
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Web Site:        http://www.dfworkshop.net
// Author:          Antigravity / DFU-Multiplayer Team
// Description:     Phase 18: Mods Catcher, SHA-256 Parity Validator & Authoritative modsettings.json Replication.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;
using Mirror;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Serialization;
using DaggerfallWorkshop.Game.Utility.ModSupport;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Phase 18 Mod Parity Catcher & Configuration Sync Controller.
    /// Performs 1:1 mod manifest handshakes with SHA-256 checksums, diagnoses conflicts
    /// (missing/extra/mismatched mods), and authoritatively replicates host mod settings (e.g. Climates & Calories)
    /// with seamless non-destructive backup and rollback upon session disconnection.
    /// </summary>
    public class DFUModSyncController : MonoBehaviour
    {
        public static DFUModSyncController Instance { get; private set; }

        private const string BackupExtension = ".mp_backup.json";
        private const string SettingsFileName = "modsettings.json";
        private const int ChunkSizeBytes = 12288; // 12 KB per KCP reliable packet, safely below Mirror's limits

        private sealed class PendingChunkTransfer
        {
            public int transferId;
            public int totalChunks;
            public int receivedCount;
            public byte[][] chunks;
        }

        private int nextTransferId = 1;
        private readonly Dictionary<int, PendingChunkTransfer> serverPendingManifestTransfers = new Dictionary<int, PendingChunkTransfer>();
        private PendingChunkTransfer clientPendingSettingsTransfer;

        // Thread-safe cached SHA-256 hashes: filePath -> (lastModifiedUtc, computedHash)
        private static readonly ConcurrentDictionary<string, (DateTime lastWrite, string hash)> hashCache =
            new ConcurrentDictionary<string, (DateTime, string)>(StringComparer.OrdinalIgnoreCase);

        // Main-thread dispatch queue for async SHA-256 manifest completions
        private readonly ConcurrentQueue<Action> mainThreadQueue = new ConcurrentQueue<Action>();
        private readonly HashSet<int> syncedSettingsConnections = new HashSet<int>();
        private readonly Dictionary<int, (bool isMatch, string summary)> verifiedClientParity = new Dictionary<int, (bool, string)>();
        private bool hasSentManifestForSession = false;
        private bool isComputingClientManifest = false;
        private bool isPrewarmingHashes = false;

        // Client-Side Parity State
        public bool IsManifestVerified { get; private set; } = true;
        public bool HasModConflicts { get; private set; } = false;
        public List<string> MissingMods { get; } = new List<string>();
        public List<string> ExtraMods { get; } = new List<string>();
        public List<string> VersionMismatches { get; } = new List<string>();
        public string DiagnosticSummary { get; private set; } = "OK";

        public event Action OnModCompatibilityEvaluated;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            PrewarmModHashesAsync();
        }

        private void Update()
        {
            while (mainThreadQueue.TryDequeue(out Action action))
            {
                try
                {
                    action?.Invoke();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DFU ModSync] Main-thread dispatch error: {ex.Message}");
                }
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void OnClientDisconnectedFromServer(int connectionId)
        {
            syncedSettingsConnections.Remove(connectionId);
            verifiedClientParity.Remove(connectionId);
            serverPendingManifestTransfers.Remove(connectionId);
        }

        public void RecordVerifiedClientParity(int connectionId, bool isMatch, string summary)
        {
            verifiedClientParity[connectionId] = (isMatch, summary ?? string.Empty);
        }

        public bool TryGetVerifiedClientParity(int connectionId, out bool isMatch, out string summary)
        {
            if (verifiedClientParity.TryGetValue(connectionId, out var entry))
            {
                isMatch = entry.isMatch;
                summary = entry.summary;
                return true;
            }
            isMatch = true;
            summary = string.Empty;
            return false;
        }

        #region Network Handlers Registration

        public void RegisterNetworkHandlers()
        {
            hasSentManifestForSession = false;
            isComputingClientManifest = false;
            syncedSettingsConnections.Clear();
            verifiedClientParity.Clear();
            serverPendingManifestTransfers.Clear();
            clientPendingSettingsTransfer = null;
            PrewarmModHashesAsync();

            if (NetworkClient.active)
            {
                NetworkClient.ReplaceHandler<MsgModCompatibilityResponse>(OnClientReceiveModCompatibilityResponse);
                NetworkClient.ReplaceHandler<MsgModSettingsSync>(OnClientReceiveModSettingsSync);
            }
            if (NetworkServer.active)
            {
                NetworkServer.ReplaceHandler<MsgModManifestReport>(OnServerReceiveModManifestReport);
            }
        }

        public void UnregisterNetworkHandlers()
        {
            hasSentManifestForSession = false;
            isComputingClientManifest = false;
            syncedSettingsConnections.Clear();
            verifiedClientParity.Clear();
            serverPendingManifestTransfers.Clear();
            clientPendingSettingsTransfer = null;

            if (NetworkClient.active)
            {
                NetworkClient.UnregisterHandler<MsgModCompatibilityResponse>();
                NetworkClient.UnregisterHandler<MsgModSettingsSync>();
            }
            if (NetworkServer.active)
            {
                NetworkServer.UnregisterHandler<MsgModManifestReport>();
            }
        }

        #endregion

        #region Manifest Generation & SHA-256 Checksums

        private struct ModSnapshot
        {
            public string fileName;
            public string title;
            public string version;
            public string guid;
            public string bundlePath;
            public bool hasSettings;
            public bool isEnabled;
        }

        private List<ModSnapshot> CaptureEnabledModSnapshots()
        {
            List<ModSnapshot> snapshots = new List<ModSnapshot>();
            if (ModManager.Instance == null || ModManager.Instance.Mods == null)
                return snapshots;

            foreach (var mod in ModManager.Instance.Mods)
            {
                if (mod == null || !mod.Enabled)
                    continue;

                string bundlePath = Path.Combine(mod.DirPath ?? "", (mod.FileName ?? "") + ModManager.MODEXTENSION);
                snapshots.Add(new ModSnapshot
                {
                    fileName = mod.FileName,
                    title = mod.Title,
                    version = mod.ModInfo?.ModVersion ?? "1.0",
                    guid = mod.GUID,
                    bundlePath = bundlePath,
                    hasSettings = mod.HasSettings,
                    isEnabled = mod.Enabled
                });
            }
            return snapshots;
        }

        private static string ComputeSha256ForSnapshot(ModSnapshot snap)
        {
            try
            {
                if (!string.IsNullOrEmpty(snap.bundlePath) && File.Exists(snap.bundlePath))
                {
                    DateTime lastWrite = File.GetLastWriteTimeUtc(snap.bundlePath);
                    if (hashCache.TryGetValue(snap.bundlePath, out var cached) && cached.lastWrite == lastWrite)
                    {
                        return cached.hash;
                    }

                    using (var sha = SHA256.Create())
                    using (var stream = new FileStream(snap.bundlePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] hashBytes = sha.ComputeHash(stream);
                        string hashStr = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                        hashCache[snap.bundlePath] = (lastWrite, hashStr);
                        return hashStr;
                    }
                }
                else
                {
                    string meta = $"{snap.title}|{snap.version}|{snap.guid}";
                    using (var sha = SHA256.Create())
                    {
                        byte[] hashBytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(meta));
                        return BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DFU ModSync] Could not compute hash for '{snap.title}': {ex.Message}");
                return "ERROR";
            }
        }

        private static List<ModManifestEntry> BuildManifestFromSnapshots(List<ModSnapshot> snapshots)
        {
            List<ModManifestEntry> entries = new List<ModManifestEntry>(snapshots.Count);
            for (int i = 0; i < snapshots.Count; i++)
            {
                ModSnapshot snap = snapshots[i];
                long fileSize = (!string.IsNullOrEmpty(snap.bundlePath) && File.Exists(snap.bundlePath))
                    ? new FileInfo(snap.bundlePath).Length
                    : 0;
                string hash = ComputeSha256ForSnapshot(snap);

                entries.Add(new ModManifestEntry
                {
                    fileName = snap.fileName,
                    title = snap.title,
                    version = snap.version,
                    guid = snap.guid,
                    sha256Hash = hash,
                    fileSizeBytes = fileSize,
                    hasSettings = snap.hasSettings,
                    isEnabled = snap.isEnabled
                });
            }
            return entries;
        }

        /// <summary>
        /// Pre-computes SHA-256 hashes of all enabled .dfmod bundles off the Unity main thread
        /// so lobby handshakes never stall KCP heartbeats.
        /// </summary>
        public void PrewarmModHashesAsync()
        {
            if (isPrewarmingHashes)
                return;

            List<ModSnapshot> snapshots = CaptureEnabledModSnapshots();
            if (snapshots.Count == 0)
                return;

            isPrewarmingHashes = true;
            Task.Run(() =>
            {
                try
                {
                    for (int i = 0; i < snapshots.Count; i++)
                    {
                        ComputeSha256ForSnapshot(snapshots[i]);
                    }
                }
                finally
                {
                    isPrewarmingHashes = false;
                }
            });
        }

        /// <summary>
        /// Computes or retrieves cached SHA-256 checksum for a loaded .dfmod bundle.
        /// </summary>
        public static string ComputeModSha256(Mod mod)
        {
            if (mod == null) return "NULL";

            string bundlePath = Path.Combine(mod.DirPath ?? "", (mod.FileName ?? "") + ModManager.MODEXTENSION);
            return ComputeSha256ForSnapshot(new ModSnapshot
            {
                fileName = mod.FileName,
                title = mod.Title,
                version = mod.ModInfo?.ModVersion ?? "1.0",
                guid = mod.GUID,
                bundlePath = bundlePath,
                hasSettings = mod.HasSettings,
                isEnabled = mod.Enabled
            });
        }

        /// <summary>
        /// Compiles a full manifest of all currently enabled mods on this machine.
        /// </summary>
        public List<ModManifestEntry> BuildLocalModManifest()
        {
            return BuildManifestFromSnapshots(CaptureEnabledModSnapshots());
        }

        #endregion

        #region Client Manifest Dispatch & Verification

        /// <summary>
        /// Transmits this client's full mod manifest to the server for 1:1 parity handshake.
        /// Computes missing SHA-256 checksums on a background thread and sends once per session unless forced.
        /// </summary>
        public void SendClientManifestReport(bool force = false)
        {
            if (!NetworkClient.isConnected)
                return;

            if (!force && (hasSentManifestForSession || isComputingClientManifest))
                return;

            isComputingClientManifest = true;
            List<ModSnapshot> snapshots = CaptureEnabledModSnapshots();
            int connId = DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : -1;

            Task.Run(() =>
            {
                List<ModManifestEntry> localManifest = BuildManifestFromSnapshots(snapshots);
                mainThreadQueue.Enqueue(() =>
                {
                    isComputingClientManifest = false;
                    if (!NetworkClient.isConnected)
                        return;

                    ModManifestBundle bundle = new ModManifestBundle
                    {
                        connectionId = DFUNetworkManager.Instance != null ? DFUNetworkManager.Instance.localConnectionId : connId,
                        entries = localManifest
                    };

                    string json = SaveLoadManager.Serialize(typeof(ModManifestBundle), bundle, false);
                    SendChunkedManifestReport(json);
                    hasSentManifestForSession = true;
                });
            });
        }

        private static byte[] CompressUtf8(string text)
        {
            byte[] raw = Encoding.UTF8.GetBytes(text ?? string.Empty);
            using (var ms = new MemoryStream())
            {
                using (var gzip = new GZipStream(ms, CompressionMode.Compress, true))
                {
                    gzip.Write(raw, 0, raw.Length);
                }
                return ms.ToArray();
            }
        }

        private static string DecompressUtf8(byte[] compressed)
        {
            if (compressed == null || compressed.Length == 0)
                return string.Empty;

            using (var input = new MemoryStream(compressed))
            using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            using (var output = new MemoryStream())
            {
                gzip.CopyTo(output);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        private static List<byte[]> SplitIntoChunks(byte[] data)
        {
            List<byte[]> parts = new List<byte[]>();
            if (data == null || data.Length == 0)
            {
                parts.Add(new byte[0]);
                return parts;
            }

            for (int offset = 0; offset < data.Length; offset += ChunkSizeBytes)
            {
                int len = Math.Min(ChunkSizeBytes, data.Length - offset);
                byte[] chunk = new byte[len];
                Buffer.BlockCopy(data, offset, chunk, 0, len);
                parts.Add(chunk);
            }
            return parts;
        }

        private static bool TryReassembleChunk(ref PendingChunkTransfer transfer, int transferId, int chunkIndex, int totalChunks, byte[] chunkData, out string reassembledJson)
        {
            reassembledJson = null;
            if (totalChunks <= 0 || chunkIndex < 0 || chunkIndex >= totalChunks || chunkData == null)
                return false;

            if (transfer == null || transfer.transferId != transferId || transfer.totalChunks != totalChunks)
            {
                transfer = new PendingChunkTransfer
                {
                    transferId = transferId,
                    totalChunks = totalChunks,
                    receivedCount = 0,
                    chunks = new byte[totalChunks][]
                };
            }

            if (transfer.chunks[chunkIndex] == null)
            {
                transfer.chunks[chunkIndex] = chunkData;
                transfer.receivedCount++;
            }

            if (transfer.receivedCount < transfer.totalChunks)
                return false;

            int totalLength = 0;
            for (int i = 0; i < transfer.totalChunks; i++)
                totalLength += transfer.chunks[i].Length;

            byte[] combined = new byte[totalLength];
            int offset = 0;
            for (int i = 0; i < transfer.totalChunks; i++)
            {
                byte[] part = transfer.chunks[i];
                Buffer.BlockCopy(part, 0, combined, offset, part.Length);
                offset += part.Length;
            }

            transfer = null;
            reassembledJson = DecompressUtf8(combined);
            return true;
        }

        private void SendChunkedManifestReport(string json)
        {
            byte[] compressed = CompressUtf8(json);
            List<byte[]> chunks = SplitIntoChunks(compressed);
            int tid = nextTransferId++;
            for (int i = 0; i < chunks.Count; i++)
            {
                NetworkClient.Send(new MsgModManifestReport
                {
                    manifestBundleJson = string.Empty,
                    transferId = tid,
                    chunkIndex = i,
                    totalChunks = chunks.Count,
                    compressedChunk = chunks[i]
                });
            }
        }

        private void OnClientReceiveModCompatibilityResponse(MsgModCompatibilityResponse msg)
        {
            IsManifestVerified = true;
            HasModConflicts = !msg.is100PercentMatch;
            DiagnosticSummary = msg.diagnosticSummary;

            MissingMods.Clear();
            if (!string.IsNullOrEmpty(msg.missingModsJson))
            {
                try
                {
                    var mList = SaveLoadManager.Deserialize(typeof(List<string>), msg.missingModsJson) as List<string>;
                    if (mList != null) MissingMods.AddRange(mList);
                }
                catch { }
            }

            ExtraMods.Clear();
            if (!string.IsNullOrEmpty(msg.extraModsJson))
            {
                try
                {
                    var eList = SaveLoadManager.Deserialize(typeof(List<string>), msg.extraModsJson) as List<string>;
                    if (eList != null) ExtraMods.AddRange(eList);
                }
                catch { }
            }

            VersionMismatches.Clear();
            if (!string.IsNullOrEmpty(msg.versionMismatchesJson))
            {
                try
                {
                    var vList = SaveLoadManager.Deserialize(typeof(List<string>), msg.versionMismatchesJson) as List<string>;
                    if (vList != null) VersionMismatches.AddRange(vList);
                }
                catch { }
            }

            OnModCompatibilityEvaluated?.Invoke();

            if (HasModConflicts)
            {
                DaggerfallUI.AddHUDText($"[MOD CATCHER] Conflicto de Mods: el servidor requiere paridad 1:1 ({DiagnosticSummary}).");
            }
            else
            {
                DaggerfallUI.AddHUDText("[MOD CATCHER] Paridad 1:1 verificada con el Host. Listo para jugar.");
            }
        }

        #endregion

        #region Server-Side Manifest Evaluation

        private void OnServerReceiveModManifestReport(NetworkConnection conn, MsgModManifestReport msg)
        {
            if (conn == null)
                return;

            string manifestJson = msg.manifestBundleJson;
            if (msg.totalChunks > 0 && msg.compressedChunk != null)
            {
                serverPendingManifestTransfers.TryGetValue(conn.connectionId, out PendingChunkTransfer pending);
                try
                {
                    bool complete = TryReassembleChunk(ref pending, msg.transferId, msg.chunkIndex, msg.totalChunks, msg.compressedChunk, out string decoded);
                    if (pending != null)
                        serverPendingManifestTransfers[conn.connectionId] = pending;
                    else
                        serverPendingManifestTransfers.Remove(conn.connectionId);

                    if (!complete)
                        return;

                    manifestJson = decoded;
                }
                catch (Exception ex)
                {
                    serverPendingManifestTransfers.Remove(conn.connectionId);
                    Debug.LogWarning($"[DFU ModSync] Failed to decompress manifest from conn {conn.connectionId}: {ex.Message}");
                    return;
                }
            }

            if (string.IsNullOrEmpty(manifestJson))
                return;

            ModManifestBundle clientBundle = null;
            try
            {
                clientBundle = SaveLoadManager.Deserialize(typeof(ModManifestBundle), manifestJson) as ModManifestBundle;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DFU ModSync] Failed to deserialize manifest from conn {conn.connectionId}: {ex.Message}");
                return;
            }

            if (clientBundle == null)
                return;

            List<ModSnapshot> hostSnapshots = CaptureEnabledModSnapshots();
            int targetConnId = conn.connectionId;

            Task.Run(() =>
            {
                List<ModManifestEntry> hostManifest = BuildManifestFromSnapshots(hostSnapshots);
                EvaluateManifestParity(hostManifest, clientBundle.entries, out bool isMatch, out var missing, out var extra, out var mismatched, out string summary);

                mainThreadQueue.Enqueue(() =>
                {
                    if (!NetworkServer.active || conn == null)
                        return;

                    verifiedClientParity[targetConnId] = (isMatch, summary);

                    // Respond back to client
                    MsgModCompatibilityResponse resp = new MsgModCompatibilityResponse
                    {
                        is100PercentMatch = isMatch,
                        missingModsJson = SaveLoadManager.Serialize(typeof(List<string>), missing, false),
                        extraModsJson = SaveLoadManager.Serialize(typeof(List<string>), extra, false),
                        versionMismatchesJson = SaveLoadManager.Serialize(typeof(List<string>), mismatched, false),
                        diagnosticSummary = summary
                    };

                    conn.Send(resp);

                    // Update lobby state for this peer
                    if (DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.serverLobbyPlayers.TryGetValue(targetConnId, out var playerDto))
                    {
                        playerDto.modsCompatible = isMatch;
                        playerDto.modMismatchSummary = summary;
                        DFUNetworkManager.Instance.BroadcastLobbyState();
                    }

                    // Push host's authoritative mod settings once per connection after 1:1 parity is verified
                    if (isMatch && syncedSettingsConnections.Add(targetConnId))
                    {
                        BroadcastHostModSettings(conn);
                    }
                });
            });
        }

        public static void EvaluateManifestParity(
            List<ModManifestEntry> hostList,
            List<ModManifestEntry> clientList,
            out bool isMatch,
            out List<string> missing,
            out List<string> extra,
            out List<string> mismatched,
            out string summary)
        {
            missing = new List<string>();
            extra = new List<string>();
            mismatched = new List<string>();

            Dictionary<string, ModManifestEntry> hostMap = new Dictionary<string, ModManifestEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var h in hostList ?? new List<ModManifestEntry>())
            {
                string key = !string.IsNullOrEmpty(h.guid) ? h.guid : h.fileName;
                if (!hostMap.ContainsKey(key))
                    hostMap.Add(key, h);
            }

            Dictionary<string, ModManifestEntry> clientMap = new Dictionary<string, ModManifestEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in clientList ?? new List<ModManifestEntry>())
            {
                string key = !string.IsNullOrEmpty(c.guid) ? c.guid : c.fileName;
                if (!clientMap.ContainsKey(key))
                    clientMap.Add(key, c);
            }

            // 1. Check missing mods (on host, missing on client)
            foreach (var kvp in hostMap)
            {
                if (!clientMap.ContainsKey(kvp.Key))
                {
                    missing.Add($"{kvp.Value.title} (v{kvp.Value.version})");
                }
            }

            // 2. Check extra mods (on client, missing on host)
            foreach (var kvp in clientMap)
            {
                if (!hostMap.ContainsKey(kvp.Key))
                {
                    extra.Add($"{kvp.Value.title} (v{kvp.Value.version})");
                }
            }

            // 3. Check version & SHA-256 hash mismatches
            foreach (var kvp in hostMap)
            {
                if (clientMap.TryGetValue(kvp.Key, out var clientMod))
                {
                    bool versionDiff = !string.Equals(kvp.Value.version, clientMod.version, StringComparison.OrdinalIgnoreCase);
                    bool hashDiff = !string.IsNullOrEmpty(kvp.Value.sha256Hash) &&
                                    !string.IsNullOrEmpty(clientMod.sha256Hash) &&
                                    kvp.Value.sha256Hash != "ERROR" && clientMod.sha256Hash != "ERROR" &&
                                    !string.Equals(kvp.Value.sha256Hash, clientMod.sha256Hash, StringComparison.OrdinalIgnoreCase);

                    if (versionDiff || hashDiff)
                    {
                        string reason = versionDiff ? $"Versión: {clientMod.version} vs Servidor: {kvp.Value.version}" : "Checksum SHA-256 Diferente (Archivo modificado)";
                        mismatched.Add($"{kvp.Value.title} ({reason})");
                    }
                }
            }

            isMatch = (missing.Count == 0 && extra.Count == 0 && mismatched.Count == 0);

            if (isMatch)
            {
                summary = $"1:1 Paridad ({hostList.Count} mods sincronizados)";
            }
            else
            {
                List<string> parts = new List<string>();
                if (missing.Count > 0) parts.Add($"Faltan: {missing.Count}");
                if (extra.Count > 0) parts.Add($"Extra: {extra.Count}");
                if (mismatched.Count > 0) parts.Add($"Mismatches: {mismatched.Count}");
                summary = string.Join(", ", parts.ToArray());
            }
        }

        #endregion

        #region Authoritative modsettings.json Replication & Rollback

        /// <summary>
        /// Reads all local active modsettings.json on the Host and broadcasts them to clients.
        /// When onlyUnsynced is true, skips connections that already received the authoritative settings during Lobby parity.
        /// </summary>
        public void BroadcastHostModSettings(NetworkConnection targetConn = null, bool onlyUnsynced = false)
        {
            if (!NetworkServer.active || ModManager.Instance == null || ModManager.Instance.Mods == null)
                return;

            List<NetworkConnectionToClient> recipientConns = null;
            if (targetConn == null && onlyUnsynced)
            {
                recipientConns = new List<NetworkConnectionToClient>();
                foreach (var kvp in NetworkServer.connections)
                {
                    NetworkConnectionToClient conn = kvp.Value;
                    if (conn == null || conn.connectionId == 0)
                        continue;
                    if (!syncedSettingsConnections.Contains(conn.connectionId))
                        recipientConns.Add(conn);
                }
                if (recipientConns.Count == 0)
                    return;
            }

            List<ModConfigPayload> configs = new List<ModConfigPayload>();

            foreach (var mod in ModManager.Instance.Mods)
            {
                if (mod == null || !mod.Enabled || !mod.HasSettings)
                    continue;

                try
                {
                    string cfgDir = mod.ConfigurationDirectory;
                    if (string.IsNullOrEmpty(cfgDir))
                        continue;

                    string settingsPath = Path.Combine(cfgDir, SettingsFileName);
                    if (File.Exists(settingsPath))
                    {
                        string json = File.ReadAllText(settingsPath);
                        configs.Add(new ModConfigPayload
                        {
                            guid = mod.GUID,
                            fileName = mod.FileName,
                            title = mod.Title,
                            settingsJson = json
                        });
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DFU ModSync] Could not read settings for '{mod.Title}': {ex.Message}");
                }
            }

            if (configs.Count == 0)
                return;

            string payloadJson = SaveLoadManager.Serialize(typeof(List<ModConfigPayload>), configs, false);
            byte[] compressed = CompressUtf8(payloadJson);
            List<byte[]> chunks = SplitIntoChunks(compressed);
            int tid = nextTransferId++;

            for (int i = 0; i < chunks.Count; i++)
            {
                MsgModSettingsSync syncMsg = new MsgModSettingsSync
                {
                    configsJson = string.Empty,
                    transferId = tid,
                    chunkIndex = i,
                    totalChunks = chunks.Count,
                    compressedChunk = chunks[i]
                };

                if (targetConn != null)
                {
                    targetConn.Send(syncMsg);
                }
                else if (recipientConns != null)
                {
                    for (int r = 0; r < recipientConns.Count; r++)
                        recipientConns[r].Send(syncMsg);
                }
                else
                {
                    NetworkServer.SendToAll(syncMsg);
                }
            }

            if (targetConn != null)
            {
                syncedSettingsConnections.Add(targetConn.connectionId);
            }
            else if (recipientConns != null)
            {
                for (int r = 0; r < recipientConns.Count; r++)
                    syncedSettingsConnections.Add(recipientConns[r].connectionId);
            }
            else
            {
                foreach (var kvp in NetworkServer.connections)
                {
                    if (kvp.Value != null && kvp.Value.connectionId != 0)
                        syncedSettingsConnections.Add(kvp.Value.connectionId);
                }
            }

            Debug.Log($"[DFU ModSync] Broadcasted {configs.Count} authoritative mod configs ({payloadJson.Length} chars -> {compressed.Length} bytes gzip, {chunks.Count} chunk(s)) to client(s).");
        }

        private void OnClientReceiveModSettingsSync(MsgModSettingsSync msg)
        {
            if (NetworkServer.active)
                return;
            if (ModManager.Instance == null)
                return;

            string configsJson = msg.configsJson;
            if (msg.totalChunks > 0 && msg.compressedChunk != null)
            {
                try
                {
                    bool complete = TryReassembleChunk(ref clientPendingSettingsTransfer, msg.transferId, msg.chunkIndex, msg.totalChunks, msg.compressedChunk, out string decoded);
                    if (!complete)
                        return;
                    configsJson = decoded;
                }
                catch (Exception ex)
                {
                    clientPendingSettingsTransfer = null;
                    Debug.LogWarning($"[DFU ModSync] Failed to decompress mod configs: {ex.Message}");
                    return;
                }
            }

            if (string.IsNullOrEmpty(configsJson))
                return;

            List<ModConfigPayload> configs = null;
            try
            {
                configs = SaveLoadManager.Deserialize(typeof(List<ModConfigPayload>), configsJson) as List<ModConfigPayload>;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[DFU ModSync] Failed to deserialize mod configs: {ex.Message}");
                return;
            }

            if (configs == null || configs.Count == 0)
                return;

            int appliedCount = 0;
            foreach (var payload in configs)
            {
                Mod targetMod = null;
                if (!string.IsNullOrEmpty(payload.guid))
                    targetMod = ModManager.Instance.GetModFromGUID(payload.guid);
                if (targetMod == null && !string.IsNullOrEmpty(payload.fileName))
                    targetMod = ModManager.Instance.GetMod(payload.fileName);
                if (targetMod == null && !string.IsNullOrEmpty(payload.title))
                    targetMod = ModManager.Instance.GetMod(payload.title);

                if (targetMod == null || string.IsNullOrEmpty(targetMod.ConfigurationDirectory))
                    continue;

                try
                {
                    Directory.CreateDirectory(targetMod.ConfigurationDirectory);
                    string realSettingsPath = Path.Combine(targetMod.ConfigurationDirectory, SettingsFileName);
                    string backupSettingsPath = Path.Combine(targetMod.ConfigurationDirectory, SettingsFileName + BackupExtension);

                    // Create backup of local configuration if not already backed up
                    if (File.Exists(realSettingsPath) && !File.Exists(backupSettingsPath))
                    {
                        File.Copy(realSettingsPath, backupSettingsPath, true);
                    }

                    // Write Host's authoritative configuration
                    File.WriteAllText(realSettingsPath, payload.settingsJson);

                    // Trigger live reload inside mod
                    if (targetMod.LoadSettingsCallback != null)
                    {
                        targetMod.LoadSettings();
                    }

                    appliedCount++;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DFU ModSync] Failed to apply host config for '{payload.title}': {ex.Message}");
                }
            }

            Debug.Log($"[DFU ModSync] Applied {appliedCount} authoritative mod configs from Host.");
            DaggerfallUI.AddHUDText($"[MOD CATCHER] Sincronizadas {appliedCount} reglas de mods autoritativas del Host.");
        }

        /// <summary>
        /// Restores all original local mod configurations backed up during the multiplayer session.
        /// </summary>
        public void RestoreLocalModSettings()
        {
            if (ModManager.Instance == null || ModManager.Instance.Mods == null)
                return;

            int restoredCount = 0;
            foreach (var mod in ModManager.Instance.Mods)
            {
                if (mod == null || string.IsNullOrEmpty(mod.ConfigurationDirectory))
                    continue;

                try
                {
                    string realSettingsPath = Path.Combine(mod.ConfigurationDirectory, SettingsFileName);
                    string backupSettingsPath = Path.Combine(mod.ConfigurationDirectory, SettingsFileName + BackupExtension);

                    if (File.Exists(backupSettingsPath))
                    {
                        File.Copy(backupSettingsPath, realSettingsPath, true);
                        File.Delete(backupSettingsPath);

                        if (mod.LoadSettingsCallback != null)
                        {
                            mod.LoadSettings();
                        }
                        restoredCount++;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[DFU ModSync] Could not restore backup config for '{mod.Title}': {ex.Message}");
                }
            }

            if (restoredCount > 0)
            {
                Debug.Log($"[DFU ModSync] Restored {restoredCount} local mod configurations from backup.");
            }
        }

        #endregion
    }
}
