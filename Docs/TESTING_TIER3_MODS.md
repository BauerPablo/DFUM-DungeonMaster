# Tier 3 Mods — Multiplayer QA & Verification Playbook

This playbook verifies all **31 bundled Tier 3 mods** (Waves 3A–3D) plus **Eye of the Beholder** (Tier 1) across a two-instance **DFUM: Dungeon Master** multiplayer session (`Host/DM` + `Client`), with focus on custom netcode hooks, Host authority, and 1:1 mod parity.

---

## Quick Path (5-Minute Smoke Test)

Run this minimum sequence after every build before diving into the full suites:

1. **Build & Auto-Sync:** In Unity, run `Daggerfall Tools -> Build Testing Standalone Player (z_Testing_compilation)`. This compiles the updated binaries and automatically syncs `Tier1_Windows`, `Tier3_Windows`, `Books`, `QuestPacks`, and `Textures` into `z_Testing_compilation_player_2`.
2. **Launch Both Instances:** Start `z_Testing_compilation` (Host/DM) and `z_Testing_compilation_player_2` (Client).
3. **Verify Mod Parity:** Enable the same Tier 1/2/3 mods in both **Mods** menus, launch a Lobby session, and confirm the **Phase 18 Mod Catcher** reports **0 conflicts** (76 mods total: 19 Tier 1, 26 Tier 2, 31 Tier 3).
4. **Spot-Check the 4 Custom Hooks:**
   - **Mounts:** Client mounts a horse (*Free Rein*) or dragon (*Dragon Rider*) -> Host sees the mount visual and `[A CABALLO]` / `[EN DRAGÓN]` tag.
   - **Weather:** Client casts a *Weathermancer* spell -> Host and Client transition to the same weather without flickering.
   - **Props:** Client draws a *Piece of Chalk* mark -> Host sees the mark appear within ~1 second.
   - **Bestiary:** Host spawns a *Daggerfall Enemy Expansion* (DEE) creature via DM RTS Spawner (`Ctrl+Shift+F11` -> `Mods (DEE)`) -> Client sees and can fight the exact creature.

---

## Pre-Flight Checklist

Verify these prerequisites before running the test suites:

- [ ] Both `z_Testing_compilation` and `z_Testing_compilation_player_2` contain **19** `.dfmod` files in `Mods/Tier1_Windows`, **26** in `Mods/Tier2_Windows`, and **31** in `Mods/Tier3_Windows`.
- [ ] Companion data files are present in both builds:
  - `StreamingAssets/Mods/Tier3_Windows/Airships.txt`
  - `StreamingAssets/Mods/Tier3_Windows/Decorator.txt`
  - `StreamingAssets/Books/` (Bards & Balladeers books) and `StreamingAssets/QuestPacks/Harbinger451/`
- [ ] **Load Order:** In the **Mods** menu on both instances, **`Skulduggery - A Thief Overhaul`** is ordered **above** **`Skulduggery Fixer`**.
- [ ] **Negative Parity Test (once):** Disable 1 Tier 3 mod on the Client only, attempt to join the Host Lobby, and verify the **Mod Catcher** blocks launch and names the mismatched `.dfmod`. Re-enable it afterward.

---

## Suite A — Custom Multiplayer Netcode Hooks (High Priority)

These tests exercise the C# hooks built specifically for Tier 3 multiplayer replication.

### A1. Mounts & Vehicles (`Free Rein`, `Dragon Rider`, `Come Sail Away`, `Airships`)

Verified code paths: `MsgPlayerTransform.mountState`, `DFUNetworkManager.DetectLocalMountState()`, `NativePlayerPuppet.ApplyTransform()`.

| Case | Actor & Action | Expected Result on Remote Peer | Status |
| :--- | :--- | :--- | :---: |
| **Horse / Free Rein** | Client mounts a horse (`TransportModes.Horse` or *Free Rein* active) and rides around Host. | Host sees remote puppet seated atop the horse billboard (archive `184`, record `34`) with overhead badge `[A CABALLO]`. | [ ] |
| **Cart** | Client switches to Cart transport. | Host sees horse billboard + overhead badge `[EN CARRETA]`. | [ ] |
| **Dragon Rider** | Client summons/mounts a dragon and takes flight. | Host sees remote puppet in seated pose above an animated flying `Dragonling` visual with badge `[EN DRAGÓN]`, tracking vertical elevation smoothly. | [ ] |
| **Come Sail Away** | Client boards/sails a ship on open water. | Host sees remote puppet moving over water with overhead badge `[EN BARCO]`. | [ ] |
| **Airships** | Client pilots an airship aloft. | Host sees remote puppet elevated with overhead badge `[EN AERONAVE]`. | [ ] |
| **Dismount Cleanup** | Client dismounts back to foot (`mountState = 0`). | Horse/dragon visual and overhead badge disappear immediately on Host; standing/walking sprite restores cleanly. | [ ] |

### A2. Bidirectional Weather (`Weathermancer`)

Verified code paths: `DFUNetworkManager.OnClientLocalWeatherChanged()`, `OnServerReceiveClientWeatherRequest()`, `suppressClientWeatherEcho`.

| Step | Action | Expected Result | Status |
| :---: | :--- | :--- | :---: |
| **1** | Host and Client stand outdoors in the same region (clear sky). | Both show matching sky/weather. | [ ] |
| **2** | **Client** casts a *Weathermancer* spell (e.g., Rain, Storm, or Snow). | Client log shows `[DFU Weather] Client Weathermancer changed weather to ...`; Host log shows `[DFU Weather] Server applying Weathermancer spell...`. | [ ] |
| **3** | Wait 5–10 seconds without casting again. | Both Host and Client remain on the new weather with **no infinite echo loop** or flicker. | [ ] |
| **4** | **Host** overrides weather via DM Tools (`Ctrl+Shift+F11`) or a *Weathermancer* spell. | Client updates to Host's new weather cleanly. | [ ] |

### A3. Runtime Props & Dungeon Marks (`Piece of Chalk`, `Decorator`)

Verified code paths: `DFUWorldPropSyncController`, `MsgWorldPropSync`, `MsgWorldPropRemove`.

| Case | Action | Expected Result | Status |
| :--- | :--- | :--- | :---: |
| **Chalk Placement** | Inside a dungeon, Client draws 2 chalk marks on walls/floors. | Host sees both marks appear at matching positions/orientations within ~1 second. | [ ] |
| **Decorator Placement** | Inside a player house or ship, Host places furniture/light via *Decorator*. | Client sees the placed prop replicated in the same interior cell. | [ ] |
| **Prop Removal** | Original placer deletes/erases a prop or chalk mark. | Remote replica is destroyed on the other peer (`MsgWorldPropRemove`). | [ ] |
| **Cell Transition / Late Join** | Client leaves the dungeon/interior and re-enters (or reconnects mid-session). | Previously placed props in that cell are restored from `serverPropRegistry` / `knownRemoteProps`. | [ ] |

### A4. Host-Authoritative Bestiary & Encounters (`DEE`, `Warm Ashes`, `Lives of Raiders`)

Verified code paths: `GameObjectHelper.CreateEnemy()`, `EnemyMotor.cs` (`GameObjectHelper.EnemyDict`), `DMRtsPlacementController.cs`.

| Case | Action | Expected Result | Status |
| :--- | :--- | :--- | :---: |
| **DM Bestiary Spawn** | Host opens DM Suite (`Ctrl+Shift+F11`), selects category **`Mods (DEE)`**, and spawns 2 different DEE enemies. | Enemies spawn on Host and replicate as combat-capable proxies on Client with accurate display names and zero `InvalidOperationException` in logs. | [ ] |
| **Wilderness Ambush** | Travel outdoors together until *Warm Ashes* or *Lives of Raiders* triggers an encounter. | Encounter spawns authoritatively from Host; **no duplicate/ghost enemies** spawn independently on Client. | [ ] |
| **Combat & Death Sync** | Client kills a DEE / encounter enemy. | Enemy dies and drops loot/corpse consistently on both peers. | [ ] |

### A5. Survival & Starting Outfitter (`Climates & Calories`)

Verified code paths: `StartingEquipmentCatalog.RefreshDynamicModItems()`, `ItemHelper.AssignStartingGear()`, `DFUModSyncController`.

| Case | Action | Expected Result | Status |
| :--- | :--- | :--- | :---: |
| **Character Creator Shop** | Create a new character in the Dark Fantasy Character Creator and open the Starting Equipment step. | **`FOOD` tab** is populated dynamically with *Climates & Calories* rations/waterskin items and deducts from the 120 GP budget. | [ ] |
| **Settings Sync** | Host changes a *Climates & Calories* setting before hosting; Client joins Lobby. | Host's `modsettings.json` replicates to Client and applies via `LoadSettingsCallback`; Client's original file restores on disconnect (`modsettings.json.mp_backup.json`). | [ ] |

### A6. Poses & Sitting (`Sit and Loiter` + Native Sit/Crouch)

Verified code paths: `MsgPlayerTransform.isSitting`, `NativePlayerPuppet` (`TEXTURE.399`, `475`–`490` frames `25-0..25-8` & `26-0..26-2`).

| Case | Action | Expected Result | Status |
| :--- | :--- | :--- | :---: |
| **Native Sit (`X` / `/sit`)** | Client presses `X` (or types `/sit`), then Host walks around Client (front, side, back). | Client camera lowers smoothly; Host sees class/gender-accurate seated sprite (`26-0..26-2`) rotating across 4 views. Moving/jumping stands Client back up. | [ ] |
| **Furniture Sit (*Sit and Loiter*)** | Client interacts with a tavern chair/bench via *Sit and Loiter*. | No camera lock or conflict with `X` key; standing up restores normal movement cleanly. | [ ] |
| **Class-Accurate Crouch** | Test with at least 2 distinct classes (e.g., Mage vs. Warrior). | Each peer sees the matching class/gender crouch and crouch-walk animation (never Warrior fallback for a Mage). | [ ] |

---

## Suite B — Gameplay, Economy, Magic, Stealth & Camera Mods

Verify each mod initializes without exceptions in `Player.log` and does not desync or crash either peer during play:

| Mod | Tier / Wave | Quick Verification Action | Expected Result | Status |
| :--- | :---: | :--- | :--- | :---: |
| **Eye of the Beholder** | T1 | Toggle 3rd-person camera on Client (`Tab` / configured hotkey). | Local camera switches cleanly without breaking remote puppet rendering or nameplate position on Host. | [ ] |
| **Roleplay & Realism - Items** | T3 / 3A | Open a shop and inspect new armor/weapon/potion items. | Custom items render, buy/sell properly, and show no missing-template errors. | [ ] |
| **Unleveled Loot** | T3 / 3A | Loot a dungeon chest or slain enemy. | Loot tables generate without scaling errors or null references. | [ ] |
| **Guaranteed Ingredient Lootdrops** | T3 / 3A | Kill a creature/monster and inspect corpse inventory. | Expected alchemy ingredients appear reliably on looted corpse. | [ ] |
| **Bards and Balladeers** | T3 / 3A | Visit a tavern, check bard NPC/books/performance options. | Mod books and `QuestPacks/Harbinger451` load without missing-file warnings. | [ ] |
| **Darker Dungeons** | T3 / 3A | Enter a dungeon on Host and Client; interact with wall torches/lamps/braziers and toggle native handheld torch (`G` / `Shift+G`). | Dungeons darken cleanly (lit near humanoids), wall lights can be taken/lit without conflicting with *Climates & Calories* or `HandheldLightController`. | [ ] |
| **Locked Loot Containers** | T3 / 3A | Enter a dungeon and inspect, lockpick, or bash a locked chest alongside *Skulduggery* and *Unleveled Loot*. | Custom chest inspection/lockpick/bash/trap menu works without throwing exceptions; note any per-client chest state divergence if a future Host-authority sync hook is desired. | [ ] |
| **The Penwick Papers** | T3 / 3D | Use Info mode on an NPC/enemy, test a Dirty Trick (pebble/boot/sand) and herbalism/Landmark Journal alongside *Skulduggery*. | Mod initializes cleanly with *Skulduggery*; note *The Penwick Papers* lockpick minigame intentionally does not override *Locked Loot Containers* chests. | [ ] |
| **Arrow Variety** | T3 / 3D | Equip and fire a special arrow type in combat. | Projectile fires, applies special effect/damage, and does not throw serialization errors. | [ ] |
| **Tome of Battle** | T3 / 3D | Trigger a martial ability/stance in melee combat. | Ability executes cleanly; weapon attacks still animate on remote peer. | [ ] |
| **Killer Instincts** | T3 / 3D | Engage bandits/monsters in melee on Host and Client. | AI combat behaviors run on Host without breaking multi-target aggro (`DFUNetworkManager.ConnectedPlayers`). | [ ] |
| **Skulduggery + Fixer** | T3 / 3D | Pickpocket an NPC or pick a locked door/chest. | Thief overhaul UI/mechanics work cleanly with `Skulduggery Fixer` loaded after base mod. | [ ] |
| **Language Skills Overhaul** | T3 / 3D | Attempt diplomacy/pacification on a hostile creature. | Pacified creature stops attacking without breaking `EnemyMotor` or client proxy state. | [ ] |
| **Astrid's Guide to Necromancy** | T3 / 3D | Perform a necromancy ritual / raise an undead minion. | Minion functions cleanly; verify whether Host/Client see it and note any entity-cap lag. | [ ] |
| **Astrid's Guide to Vampirism** | T3 / 3D | Verify mod loads cleanly and test vampire feeding/powers (via console or infected save). | Vampirism mechanics run without crashing HUD or health sync. | [ ] |
| **Borrowed Skins** | T3 / 3D | Cast/trigger a druid shapeshift transformation on Client and move/attack. | Shapeshift stats/camera/movement work locally without crashing `NativePlayerPuppet` or `DFUNetworkManager` transform streaming. | [ ] |
| **Monster-University** | T3 / 3D | Check mod initialization and creature/NPC interactions. | Loads cleanly alongside *DEE* and *Language Skills Overhaul* without asset ID collisions. | [ ] |
| **Paints and Dyes** | T3 / 3D | Dye a piece of clothing/armor and equip it. | Local paperdoll/equipment updates cleanly; no errors in `PlayerProfile` sync. | [ ] |
| **Useful Console Commands** | T3 / 3D | Open console (`~` / `` ` ``) and run a mod command (e.g., `help`). | Commands register alongside native `net_*` / `dm_*` commands without name collisions. | [ ] |

---

## Known Edge Cases & Troubleshooting

| Symptom | Likely Cause | Resolution / Expected Behavior |
| :--- | :--- | :--- |
| **Mod Catcher blocks Lobby launch** | One peer has a `.dfmod` disabled or outdated after a build. | Re-run `Build Testing Standalone Player (z_Testing_compilation)` and match enabled checkboxes in both **Mods** menus. |
| **Client doesn't reflect a replicated `modsettings.json` change immediately** | Some mods read `Mod.GetSettings()` only once during `Init()` without a `LoadSettingsCallback`. | Restart the Client once after first sync so the written `modsettings.json` loads on startup (see [MODDING_MULTIPLAYER.md](MODDING_MULTIPLAYER.md)). |
| **Skulduggery exceptions on startup** | `Skulduggery Fixer` loaded before `Skulduggery - A Thief Overhaul`. | Move `Skulduggery Fixer` below `Skulduggery - A Thief Overhaul` in the Mods menu on both instances. |
| **Remote player's dyed armor (`Paints and Dyes`) or shapeshift (`Borrowed Skins`) shows default class sprite** | Remote puppets render class/gender billboard sprites (`TEXTURE.399`, `475`–`490`), not per-item layers or mod-specific creature swaps. | Expected behavior in current build; note the exact active effect/form name in `Player.log` if you want a dedicated remote creature-sprite hook in a follow-up patch. |
| **Airships fails to locate config/routes** | `Airships.txt` missing from `StreamingAssets/Mods/Tier3_Windows`. | Confirm `Airships.txt` exists alongside `Airships.dfmod` in both builds. |
| **Necromancy / Mod-spawned companion invisible on remote peer** | Mod spawns non-standard GameObject outside `GameObjectHelper.CreateEnemy()`. | Log the exact GameObject/component name from `Player.log` so it can be added to a dedicated sync hook in a follow-up patch. |

---

## Log Inspection Quick Check

After finishing a test session, inspect `%USERPROFILE%\AppData\LocalLow\Daggerfall Workshop\Daggerfall Unity\Player.log` for:

- **Zero** unhandled `NullReferenceException` / `MissingMethodException` from Tier 3 `.dfmod` assemblies.
- Clean `[DFU Weather]` handshakes (1 Client request -> 1 Server broadcast per spell cast).
- Clean `[DFU Puppet] Pose sprite archive` lines showing the expected `TEXTURE.xxx` per class/gender.

---

## Sign-Off

- [ ] **Quick Path Smoke Test** passed (76-mod parity, 0 conflicts).
- [ ] **Suite A (Custom Netcode Hooks)** passed with no desyncs or log errors.
- [ ] **Suite B (Gameplay Mods)** passed with no crashes or load-order conflicts.
- [ ] Any mod-specific edge cases or follow-up hooks logged in [TODO.md](TODO.md).
