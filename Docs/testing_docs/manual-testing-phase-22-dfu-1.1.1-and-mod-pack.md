# Manual Testing Guide: Daggerfall Unity 1.1.1 Baseline, 44-Mod Pack & World Sync Hardening (Phase 22)

## Overview
This testing guide covers all engine baseline, networking, mod compatibility, and world-synchronization features introduced in **Phase 22 (`v1.1.1-TTRPG`)** of the DFUM TTRPG Master Suite:
1. **44-Mod Heavy World Load & 180s KCP Handshake Survival (`KcpTransport`, `DFUModSyncController`, `DFUNetworkManager`):**
   - Extended KCP connection timeout to **180 seconds** (`MaxRetransmit = 80`) propagated across both `KcpTransport` and `KcpServer`, preventing disconnects during 30–60+ second Tier 1 & Tier 2 modded world streaming.
   - Asynchronous background SHA-256 `.dfmod` hashing (`Task.Run` with startup pre-warming) and once-per-session manifest/settings replication, preserving `Mods: OK` parity across Lobby Ready toggles without stalling heartbeats.
   - Strict `GameManager.IsPlayingGame()` world-readiness gating eliminating premature title-screen puppet spawning and 20 Hz puppet recovery log spam.
2. **Exterior Skybox, Outdoor Fog & Audio Restoration Across Network Warps (*Dynamic Skies*, Outdoor Fog & *Better Ambience*):**
   - Clean environment teardown and re-initialization of *Dynamic Skies* (`BLBSkybox`), exterior fog density/color, and *Better Ambience* soundscapes when transitioning from dungeons/interiors to exteriors via `gather_party`, dungeon Fast Travel, or exterior save reloads, followed by authoritative Host weather sync.
3. **KCP Positive Connection ID & Bounded Road Spawn Slot:**
   - Verified positive KCP client connection IDs (`net_status`), deterministic exterior gate arrival slots bounded within **`1.5m–10.5m`** along the entrance road, bilateral `/w` whispers, bow/spell projectile replication, and remote client town guard aggro.
4. **Exterior `FloatingOrigin` / `WorldCompensation` Vertical Alignment:**
   - Compensation-aware world transform synchronization ensuring peers remain grounded at true terrain elevation regardless of differing save-load elevation histories or exterior map-pixel border crossings.
5. **Synchronized Interior & Dungeon Action Doors (`DFUNetworkDoorRegistry`):**
   - Real-time replication of `DaggerfallActionDoor` and `DaggerfallActionDoorSpecial` open, close, lock/bash interactions, audio cues, and late-join cell-entry state catchup.
6. **Downed Combatant Automatic AI De-Aggro & Pure-Client Guard/Quest Spawn Safety:**
   - Automatic `EnemySenses` target drop when a combatant enters the `0 HP` Downed state, plus binary-compatible `PlayerEntity.SpawnCityGuards(bool)` client-to-Host routing preventing `IndexOutOfRangeException` / `MissingMethodException` in modded stealth and crop-theft triggers (*DIEP*, *Harvestable Crops*).

---

## Testing Status Dashboard

| Status | Total Cases | Cases | Result |
| :--- | :---: | :--- | :---: |
| **READY TO TEST (Phase 22 — v1.1.1-TTRPG)** | **6** | Cases 1–6 | **Implemented & Ready for In-Game Verification** |

---

## Quick Reference: Active DM & UI Hotkeys (`v1.1.1-TTRPG`)

| Action | Shortcut | Notes |
| :--- | :---: | :--- |
| **TTRPG Master Suite Toggle** | `Ctrl + Shift + F10` / `Ctrl + Shift + F11` | Accessible to all peers (DM tabs locked on non-DM clients) |
| **Quests Tab Direct (DM)** | `Ctrl + Shift + F7` | Host / DM only (`net_quest` via console) |
| **Loot & Forge Tab Direct (DM)** | `Ctrl + Shift + F12` | Host / DM only |
| **DM Dual Mode (Spirit / FreeCam <-> Avatar)** | `Ctrl + Shift + F8` | Avoids DFU's `F8` screenshot key |
| **Cenital Top-Down Tactical View** | `B` | While in FreeCam (`Scroll` zooms tactical altitude) |
| **Click-to-Teleport** | `Shift + Left Click` / `Ctrl + Shift + Left Click` | `Shift + Left Click` in FreeCam; `Ctrl + Shift + Left Click` in DM Physical Avatar |
| **DM NPC Possession** | `Ctrl + Shift + H` | `Tab` toggles 1st/3rd person; `Esc`, `F8`, or `Ctrl + Shift + H` releases |
| **DM Tactical RTS Ghost Spawner** | `Ctrl + Shift + R` | `Scroll` or `Q`/`E` rotates `15°`; `Shift + Left Click` multi-spawns; `Right Click` / `Esc` cancels |
| **Multi-Channel Chat** | `Y` | `Esc` closes; `Enter` outside chat remains DFU's `ActivateCursor` toggle; suppressed while a Party Vote modal is active |

---

## Detailed Test Cases & Step-by-Step Instructions

### [ ] Case 1: 44-Mod Heavy World Load & 180s KCP Handshake Survival
- [ ] **Setup:**
  - Launch two standalone instances (`z_Testing_compilation/Daggerfall Unity.exe` or `Builds/StandaloneWindows64/DaggerfallUnity.exe`) with all **44 bundled Tier 1 & Tier 2 `.dfmod` packages** enabled in the **Mods** menu on both Host and Client.
  - On Instance 1 (Host), open **`MULTIPLAYER LOBBY`** -> **`HOST`** tab -> start server on UDP port `7777`.
  - On Instance 2 (Client), open **`MULTIPLAYER LOBBY`** -> **`JOIN`** tab -> connect to `127.0.0.1:7777` (or LAN/Radmin IP).
- [ ] **Execution:**
  - Wait for the automatic SHA-256 Mod Catcher evaluation in the **`LOBBY`** tab.
  - On Client, select a character and click **`MARK AS READY`**, toggle back to unready, and click **`MARK AS READY`** again 3–4 times while keeping `Player.log` open.
  - Keep both peers waiting in the Pre-Game Lobby for 15–20 seconds, then select a heavy exterior city save (e.g., Daggerfall City) on Host and click **`LOAD PARTY GAME (DM)`**.
- [ ] **Verification:**
  - [ ] **SHA-256 Parity Persistence Across Ready Toggles:** Roster displays `Mods: OK` (`1:1` parity across all 44 mods). Toggling Ready repeatedly causes zero main-thread UI freeze, zero redundant `MsgModManifestReport` / `MsgModSettingsSync` re-transmissions, and `Mods: OK` remains green without resetting.
  - [ ] **Zero 20 Hz Puppet Recovery Log Flood:** Inspect both Host and Client `Player.log` files during the Pre-Game Lobby staging phase and confirm **zero** premature puppet spawn warnings or 20 Hz puppet recovery log floods while on the title screen.
  - [ ] **180s KCP World Load Survival:** Even if initial 3D asset streaming takes 30–90+ seconds with all 44 mods active, neither peer times out or drops back to offline mode. Once both peers enter the 3D world, remote puppets instantiate and synchronize automatically.

---

### [ ] Case 2: *Dynamic Skies* (`BLBSkybox`), Outdoor Fog & *Better Ambience* Restoration Across Network Warps
- [ ] **Setup:**
  - Connect Host and Client with the 44-mod pack active (verifying *Dynamic Skies* and *Better Ambience* are enabled and using matching settings; if first-time `modsettings.json` sync updated *Dynamic Skies*, ensure Client has matching `Init()` settings).
- [ ] **Sub-Case 2A — `gather_party` from Dungeon / Interior to Exterior City:**
  - Have Client enter a dark dungeon or interior building (confirm indoor/dungeon lighting, dark dungeon fog, and *Better Ambience* dungeon audio are active on Client) while Host stands outdoors in an exterior city during daylight or clear sky.
  - On Host, run `gather_party` in console (`~`) or click **Gather Party** in `Ctrl + Shift + F11`.
  - **Verify on Client:** Client warps outdoors next to Host; *Dynamic Skies* (`BLBSkybox`) sky dome renders clouds/sun/stars properly (no pitch-black void sky), outdoor fog distance/color restores (no lingering dungeon fog wall), and *Better Ambience* switches cleanly back to exterior city/nature audio.
- [ ] **Sub-Case 2B — Fast Travel from Inside a Dungeon:**
  - Have both Host and Client enter a dungeon together.
  - Initiate a Party Fast Travel vote to an exterior settlement and approve the vote on all peers.
  - **Verify on Host & Client:** Upon arriving at the exterior destination, `BLBSkybox`, outdoor fog, directional sunlight, and *Better Ambience* outdoor soundscapes restore cleanly on both instances.
- [ ] **Sub-Case 2C — Exterior Save Reload After Visiting a Dungeon:**
  - While both peers are inside a dungeon (or immediately after visiting one), have the Host load an exterior save game.
  - **Verify on Host & Client:** Both instances purge indoor/dungeon environment flags and render *Dynamic Skies* (`BLBSkybox`), outdoor fog, and exterior ambience without residual indoor darkness.
- [ ] **Sub-Case 2D — Post-Load Authoritative Host Weather Override:**
  - Immediately after completing an exterior load or warp, have Host run `set_weather Thunder` and then `set_weather Sunny` (or toggle weather in `Ctrl + Shift + F11` -> `Mundo & Clima`).
  - **Verify on Client:** Authoritative Host weather overrides local post-load weather immediately, updating *Dynamic Skies* sky state, precipitation particles, outdoor fog density, and *Better Ambience* weather audio in lockstep.

---

### [ ] Case 3: KCP Positive Connection ID & Bounded Road Spawn Slot
- [ ] **Setup:**
  - Host and remote Client connected via KCP transport, arriving together at an exterior city gate (via Fast Travel or synchronized save load).
- [ ] **Execution & Verification:**
  - [ ] **`net_status` Positive Connection ID:** Open console (`~`) and execute `net_status` on both peers. Confirm the remote Client has a strictly positive KCP connection ID (`connectionId > 0`, never `-1` or `0`), and Host lists connected peer IDs cleanly.
  - [ ] **Bounded `1.5m–10.5m` Exterior Gate Road Offset:** Measure/observe Client's arrival position relative to Host at the city gate. Confirm Client lands grounded along the approach road at a deterministic slot offset bounded strictly between **`1.5m` and `10.5m`** from Host (never overlapping Host at `0m` and never displaced off-road into walls, water, or steep cliffs).
  - [ ] **Bilateral `/w` Whispers:** Press **`Y`** to open Multi-Channel Chat. Send `/w <ClientName> Road check` from Host and `/w <HostName> Copy that` (or `/w dm Copy that`) from Client. Verify each private whisper routes to the exact recipient and displays **once** without duplicate echoes or lookup failures.
  - [ ] **Bow & Spell Projectiles:** Have both Host and Client fire arrows from a bow and cast ranged missile spells (e.g., *Fireball* or *Ice Bolt*). Confirm projectile visuals, trajectories, impact SFX, and authoritative enemy hit damage work identically in both directions.
  - [ ] **Town Guard Aggro:** On the remote Client (and separately on Host), provoke city guards (e.g., strike a guard or commit an audible assault). Confirm city guards acquire aggro, shout `"Halt!"`, pursue, and melee-attack the remote Client rather than ignoring positive-ID client targets.

---

### [ ] Case 4: Exterior `FloatingOrigin` / `WorldCompensation` Alignment
- [ ] **Setup:**
  - Before joining, give Host and Client **different prior world elevation histories** (for example: have Instance 1 load an offline save in a high-elevation mountain settlement before hosting, while Instance 2 starts fresh or loads a coastal low-elevation save before joining, producing different initial `StreamingWorld.WorldCompensation` values).
- [ ] **Execution & Verification:**
  - [ ] **Cross-Save Elevation History Alignment:** Launch or load the multiplayer session on sloped exterior terrain (city gate ramp, hill, or wilderness ridge) and stand side-by-side. Verify on **both** Host and Client screens that the remote player puppet stands flush on the true ground surface—neither floating in mid-air nor sunken underground.
  - [ ] **Walking Across an Exterior Map Pixel Border:** Walk together on foot across an exterior map-pixel boundary (`819.2m` streaming terrain cell border where `FloatingOrigin` shifts world coordinates and updates `WorldCompensation`). Confirm remote puppets transition smoothly across the border with **zero** vertical snap, floating offset, or terrain clipping.

---

### [ ] Case 5: Synchronized Interior & Dungeon Action Doors (`DFUNetworkDoorRegistry`)
- [ ] **Setup:**
  - Bring Host and Client into the same tavern interior or dungeon block containing standard swinging `DaggerfallActionDoor` doors (including at least one locked door).
- [ ] **Execution & Verification:**
  - [ ] **Open & Close Replication:** Client clicks a closed interior/dungeon door to open it, waits for the swing to complete, and clicks again to close it. Verify the exact door matched by `DFUNetworkDoorRegistry` (`LoadID` + `1.5m` position fallback) animates open and closed smoothly on Host's screen (and repeat in reverse from Host -> Client).
  - [ ] **Door Bash & Forced Open Sync:** Approach a locked interior/dungeon action door and bash/attack it until it breaks open. Verify hit/bash attempts and the final forced-open door state replicate across both Host and Client.
  - [ ] **Synchronized Door Audio:** Confirm door open creaks, latch close sounds, locked rattles, and bash impact sounds play audibly on remote peers in proximity.
  - [ ] **Late-Join / Cell-Entry Catchup:** Have Client step outside the tavern/dungeon while Host opens 2–3 previously closed interior doors (or have a fresh Client join mid-dungeon). When Client enters the interior/dungeon cell, verify late-join catchup immediately sets those doors to their authoritative open angles so passageways are physically and visually open on both peers.

---

### [ ] Case 6: Downed Combatant Automatic AI De-Aggro & Pure-Client Guard/Quest Spawn Safety
- [ ] **Part A — Downed Combatant Automatic AI De-Aggro (`EnemySenses`):**
  - [ ] **Setup:** Host and Client stand near a hostile creature (e.g., *SkeletalWarrior* or *Orc* spawned via `dm_spawn` or encountered in a dungeon) with DM God Mode/Invisibility **OFF** on both players.
  - [ ] **Execution:** Let the enemy aggro onto Client 1 and reduce Client 1 to `0 HP` so Client 1 enters the **Unconscious / Downed** bleedout state (`03:00` countdown, prone billboard).
  - [ ] **Verification:**
    - [ ] `EnemySenses` immediately clears the downed player as a valid combat target: the monster stops attacking Client 1's unconscious body on the ground.
    - [ ] If Host (or another conscious ally) is within detection range, the enemy dynamically switches aggro onto the conscious survivor; if no conscious targets remain in range, the enemy drops out of active attack swings.
    - [ ] Revive Client 1 (via **`F`** First Aid, potion, healing spell, or DM Divine Resurrect in `Ctrl + Shift + F10` -> `Party & DM`) and confirm normal enemy threat acquisition resumes once Client 1 is conscious (`HP > 0`).
- [ ] **Part B — Pure-Client Guard & Modded Spawn Safety (*DIEP* / *Harvestable Crops*):**
  - [ ] **Setup:** Ensure *Daggerfall Interior Exterior Project (DIEP)* and *Harvestable Crops* (part of the 44-mod pack) are enabled on both Host and Pure Client. Move Pure Client to an exterior town/farm with harvestable crops or trespassing stealth checks.
  - [ ] **Execution:** As the **Pure Client** (not Host), fail a stealth/crime check or steal crops via *Harvestable Crops* / *DIEP* so the mod invokes `PlayerEntity.SpawnCityGuards(bool)`.
  - [ ] **Verification:**
    - [ ] Open Client `Player.log` / Unity console and verify **zero** `IndexOutOfRangeException` and **zero** `MissingMethodException` errors.
    - [ ] Confirm the pure client safely routes the guard spawn request to the authoritative Host instead of indexing uninitialized client-only spawn tables.
    - [ ] Verify authoritative city guards spawn via the Host, replicate onto the Pure Client's screen, and pursue/arrest the offending Client normally.
