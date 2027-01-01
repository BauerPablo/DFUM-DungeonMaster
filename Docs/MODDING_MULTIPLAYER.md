# Daggerfall Unity Multiplayer — Modding & Native Sync Guide

This guide explains how third-party Daggerfall Unity mods integrate with the **DFUM: Dungeon Master** multiplayer runtime, covering custom state synchronization via `DFUBridgeComponent` and authoritative configuration replication via `DFUModSyncController`.

---

## 1. Architecture: Server-Authoritative / Passive Client

1. **Server (Host):** Owns the authoritative source of truth for world and gameplay state. Executes simulation logic and broadcasts serialized state updates via `SendStateUpdate(byte[] data)`.
2. **Client:** Remains passive with respect to authoritative mutations. Applies incoming server snapshots inside `ApplyState(byte[] state)`.

---

## 2. Auto-Bridged Lifecycle (`DFUBridgeComponent` & `DFUNetworkManager`)

`DaggerfallWorkshop.Game.Network.DFUBridgeComponent` inherits from Mirror's `NetworkBehaviour` (`IDFU_NetworkBridge`, `IDFU_NetworkObject`) and bridges custom mod components into the active multiplayer session managed by `DaggerfallWorkshop.Game.Networking.DFUNetworkManager`:

- **Session Startup & Auto-Registration:** When `DaggerfallWorkshop.Game.Networking.DFUNetworkManager` starts a Host or Client session over KCP, the Network Abstraction Layer (`DaggerfallWorkshop.Game.Network.DFUNetworkManager.Instance`) is automatically ensured and persisted (`DontDestroyOnLoad`). On Mirror `OnStartServer()` and `OnStartClient()`, `DFUBridgeComponent` runs `RegisterWithRetry()` until `DFUNetworkManager.Instance` is ready and registers its `NetworkId` (`Guid`) into `DFUNetworkManager.Instance.Registry`.
- **Session Teardown:** On `OnStopServer()`, `DFUBridgeComponent` automatically invokes `UnregisterBridge()` to remove its `NetworkId` from the registry without manual cleanup code.
- **Mirror Requirement:** Because `DFUBridgeComponent` extends `NetworkBehaviour`, attach it to a Mirror-spawned prefab/GameObject with a `NetworkIdentity` so `[ClientRpc]` state updates (`RpcReceiveState`) route across connected peers.

---

## 3. Creating a Synchronized Mod Component

1. **Inherit from `DFUBridgeComponent`:**

   ```csharp
   using System;
   using DaggerfallWorkshop.Game.Network;

   public class CustomModSyncComponent : DFUBridgeComponent
   {
       private int syncedCounter;

       public override byte[] GetState()
       {
           return BitConverter.GetBytes(syncedCounter);
       }

       public override void ApplyState(byte[] state)
       {
           if (state == null || state.Length < sizeof(int))
               return;

           syncedCounter = BitConverter.ToInt32(state, 0);
       }

       public void IncrementAuthoritative()
       {
           if (!isServer)
               return;

           syncedCounter++;
           SendStateUpdate(GetState());
       }
   }
   ```

2. **Implement `GetState()` and `ApplyState(byte[] state)`:**
   Serialize compact binary snapshots in `GetState()` and apply them deterministically in `ApplyState(byte[] state)`.
3. **Dispatch Updates Exclusively from the Server:**
   Guard mutations with `if (isServer)` before calling `SendStateUpdate(GetState())`. Calling `SendStateUpdate` on a pure client logs a warning and is ignored.

---

## 4. Mod Parity & `modsettings.json` Replication Caveats

During the Pre-Game Lobby handshake, `DaggerfallWorkshop.Game.Networking.DFUModSyncController` verifies 1:1 `.dfmod` SHA-256 parity against the Host and replicates active `modsettings.json` files (`MsgModSettingsSync`):

- **Non-Destructive Session Backup:** Before writing the Host's `modsettings.json`, the client backs up its local configuration to `modsettings.json.mp_backup.json` and automatically restores it when disconnecting (`RestoreLocalModSettings()`).
- **Live Reload via `LoadSettingsCallback`:** Mods that register `Mod.LoadSettingsCallback` (for example, *Climates & Calories*) apply replicated Host settings immediately in memory when `mod.LoadSettings()` is invoked.
- **`Init()`-Cached Settings Caveat (Restart Required on First Sync):** Mods that read and cache `Mod.GetSettings()` **only once during `Init()`** without registering a `LoadSettingsCallback` (for example, *Dynamic Skies*) cannot hot-reload replicated values in memory. If a client's local configuration differed from the Host's on first-time `modsettings.json` replication, the client must restart the game (or align its local `modsettings.json` with the Host beforehand) for those `Init()`-cached settings to take effect.
