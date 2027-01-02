# Changelog

All notable changes to the **DFUM: Dungeon Master** project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

---

## [1.2.1-TTRPG] - 2027-01-02 (76-Mod Tier 3 Dungeon & Immersion Expansion)

### Added
- **3 New Bundled Tier 3 Community Mods (76 Mods Total — 19 Tier 1, 26 Tier 2, 31 Tier 3):**
  - **Darker Dungeons (`v1.1.10`, Ralzar):** Dynamic dungeon lighting tied to nearby humanoid spawns plus interactive wall torches, candles, oil lamps, and braziers (complements *Climates & Calories* and native `G` / `Shift + G` handheld & throwable lights).
  - **Locked Loot Containers - Chest And Loot Overhaul (`v1.05`, Kirk O / Magicono43):** Replaces static loot piles with interactive locked and trapped dungeon chests featuring inspection, lockpicking, and bash physics alongside *Skulduggery* and *Unleveled Loot*.
  - **The Penwick Papers (`v1.0.0`, DunnyOfPenwick):** Adds Enhanced Info Mode, *Dirty Tricks* (pebble distraction, blinding sand, kick, door chocking/peeping), Landmark Journal, herbalism tweaks, and utility spells integrated with *Skulduggery*.
- **Updated Documentation & QA Playbook:** Updated [`Docs/MOD_CREDITS.md`](Docs/MOD_CREDITS.md), [`Docs/TESTING_TIER3_MODS.md`](Docs/TESTING_TIER3_MODS.md), [`USER_MANUAL.md`](USER_MANUAL.md), [`PLAYER_GUIDE.md`](PLAYER_GUIDE.md), and [`README.md`](README.md) for 76-mod parity and compatibility notes.

---

## [1.2.0-TTRPG] - 2027-01-01 (Tier 3 Mod Pack & Dark Fantasy TTRPG Expansion)

### Added
- **28 Bundled Tier 3 Community Mods (73 Mods Total):** Expanded the turnkey Windows x64 pack from 44 mods (Tier 1 & 2) to **73 verified mods** across Tier 1 (19), Tier 2 (26), and Tier 3 (28), complete with companion data files (`Airships.txt`, `Decorator.txt`, *Bards & Balladeers* `Books`/`QuestPacks`, and pose `Textures`). See [`Docs/MOD_CREDITS.md`](Docs/MOD_CREDITS.md) and [`Docs/TESTING_TIER3_MODS.md`](Docs/TESTING_TIER3_MODS.md).
- **Tier 3 Multiplayer Netcode Hooks:**
  - **Mounts & Vehicles Replication:** Synchronized `mountState` with remote horse billboard / animated flying `Dragonling` visuals and overhead state badges (`[A CABALLO]`, `[EN CARRETA]`, `[EN DRAGÓN]`, `[EN BARCO]`, `[EN AERONAVE]`) for *Free Rein*, *Dragon Rider*, *Come Sail Away*, and *Airships*.
  - **Bidirectional Weather Sync (`Weathermancer`):** Client-cast weather spells propagate `Client -> Host -> All Peers` with anti-echo suppression.
  - **Runtime World Prop Sync (`DFUWorldPropSyncController`):** Replicates *Decorator* furniture/props and *Piece of Chalk* dungeon marks across peers, including deletion and cell re-entry/late-join restoration.
  - **Host-Authoritative Encounters & Bestiary:** Integrated all 50 *Daggerfall Enemy Expansion (DEE)* creatures into the DM RTS Spawner (`Mods (DEE)`) and enforced Host authority for *Warm Ashes* and *Lives of Raiders* encounters.
- **DM Mod Abilities & Climates & Calories Tab (`DMModAbilitiesController`):** Added an 8th Master Suite tab dedicated to *Climates & Calories* survival management plus DM controls for Tier 3 mounts/vehicles and mod archetypes (*Necromancy*, *Druid / Borrowed Skins*, *Vampirism*, *Weathermancer*).
- **Dark Fantasy Character Creator & Starting Outfitter (`DaggerfallDarkFantasyCharCreatorWindow`, `StartingEquipmentCatalog`):** Custom unified dark-fantasy character wizard with a 120 GP TTRPG starting equipment shop (including a dynamic `FOOD` tab populated from *Climates & Calories*) that cleanly returns finished characters to the Multiplayer Lobby for Ready-check launch.
- **DM Campaign Starting Location Picker (`DaggerfallCampaignSpawnPickerWindow`):** Split-screen interactive Iliac Bay map allowing the DM to assign a shared or per-character starting settlement when launching a new campaign.
- **Handheld Torches & Lanterns (`HandheldLightController`):** First-person torch/lantern toggle (`G`), throwable burning lights (`Shift + G` / `Alt + G`) with physics bounce, flickering dynamic illumination, ground pickup (`IPlayerActivable`), and full multiplayer synchronization.
- **Expanded DM Loot Forge (`DMLootForgeUI`):** Complete searchable catalog covering all vanilla Daggerfall item categories plus custom mod items, material selector, multi-item drop basket, direct inventory delivery, and 1-click random surprise loot generator.
- **Class/Gender Crouch-Walk & Sitting Poses (`X` / `/sit`):** Generated 204 directional pixel-art sprites across all 17 class/gender archetypes (`TEXTURE.399`, `475`–`490`) with smooth local camera lowering and synced remote poses.
- **Complete User Manual (`USER_MANUAL.md`):** Added a comprehensive Player & Dungeon Master manual documenting all controls, lobby flows, cooperative mechanics, all 8 Master Suite tabs, and all 73 bundled mods.

### Changed
- **Collision-Free DM Hotkey Standard:** Standardized all DM shortcuts to `Ctrl + Shift + <Key>` (`Ctrl+Shift+F7/F8/F10/F11/F12/H/R`) and chat toggle to `Y` so native Daggerfall Unity bindings (`F8`, `H`, `R`, `F11`, `Enter`) never collide.
- **Testing & Build Automation (`StandaloneBuildHelper`):** Automatically syncs `Tier1_Windows`, `Tier3_Windows`, `Books`, `QuestPacks`, and pose `Textures` across local test builds.

### Fixed
- **Multiplayer Character Creation Flow:** Fixed wizard step navigation stalls and prevented newly created characters from launching immediately into single-player instead of returning to the Multiplayer Lobby.
- **Exterior Coordinate Normalization & Transition Sync:** Improved floating-origin exterior coordinate wire normalization (`NormalizeExteriorPositionForWire`) and cell transition synchronization across heavily modded worlds.

---

## [1.1.1-TTRPG] - 2026-12-23 (Phase 22)

### Added
- **Synchronized Action Doors (`DFUNetworkDoorRegistry`):** Fully networked door interactions across multiplayer sessions. Opening, closing, and bashing action doors now synchronizes state, animations, and sound effects across host and clients. Includes late-join catchup on interior cell transitions.
- **De-Aggro on Downed Combatants:** Enemies dynamically de-aggro and drop unconscious or downed party members from their target queue, re-focusing combat threat strictly onto conscious companions or entering idle wandering if all party members are down.
- **Daggerfall Unity 1.1.1 Baseline:** Full native compatibility with official Daggerfall Unity 1.1.1 release and modern community mods (44 verified Tier 1 & Tier 2 `.dfmod` packages).
- **Community Mod Credits (`Docs/MOD_CREDITS.md`):** Complete author and version attribution for all 44 bundled Tier 1 & Tier 2 community mods.

### Fixed
- **Heavy Modded World Load Disconnects (`KcpTransport` & `DFUNetworkManager`):** Increased KCP timeout to 180 seconds (`MaxRetransmit = 80`) and propagated the timeout directly to `KcpServer`, preventing silent disconnects while peers load heavy Tier 2 world/city mods.
- **Lobby Handshake Stall & Async Mod Hashing (`DFUModSyncController`):** Moved SHA-256 `.dfmod` manifest hashing off Unity's main thread (`Task.Run` with startup pre-warming), limited manifest reporting and authoritative `modsettings.json` replication to once per session, and eliminated lobby Ready-toggle stalls.
- **Lobby vs. 3D World Puppet Synchronization (`DFUNetworkManager`):** Replaced `PlayerObject == null` title-screen checks with `IsInActive3DWorld()` (`GameManager.IsPlayingGame()`), stopping premature title-screen puppet spawning/transform spam and guaranteeing automatic remote player puppet creation and refresh upon world load.
- **Mod Binary Compatibility (`PlayerEntity.SpawnCityGuards`):** Restored the exact vanilla `SpawnCityGuards(bool)` overload alongside the multiplayer overload to resolve `MissingMethodException` in compiled `.dfmod` hooks during exterior transitions.

---

## [0.9.16] - 2026-10-24 (Phase 16)

### Added
- **Tactical RTS Spawner (`DMRtsPlacementController`):** Real-time raycast placement of bestiary creatures, NPCs, and monsters from 1st-person avatar, FreeCam, and tactical cenital camera up to 150m.
- **Local Ghost Puppet Preview:** 100% client-side ghost preview with spectral ghost shader rendering, circular ground indicator ring, and forward facing orientation pointer. Zero network traffic during preview.
- **Dynamic Rotation & Multi-Spawn Queue:** Mouse scroll wheel and `Q`/`E` keys adjust entity facing angle in 15° increments. Holding `Shift` allows continuous chain spawning without leaving placement mode.
- **Real-Time Validation (Green / Red):** Automatic slope checking (≤ 50°) and `Physics.OverlapCapsule` collision bounds validation tinting green when valid and red when obstructed by obstacles or other characters.
- **Suite & Hotkey Integration:** Instant activation via `Ctrl + R` hotkey or dedicated button in the Master Suite (*Spawns & NPCs* tab). Authoritative replication to all clients via `SpawnEnemyAtPlacement()`.

---

## [0.9.15] - 2026-10-24 (Phase 15)

### Added
- **DM NPC Possession (`DMNpcController`):** Full inhabit and live control of spawned creatures and town NPCs via `Ctrl + H` or crosshair raycast targeting. Includes 3rd-person chase camera and 1st-person eye view toggle (`Tab`), WASD locomotion, sprint, jump, and primary attack. Clean release via `Esc` or `F8` restoring original camera and state.
- **Hierarchical Bestiary & Instant Search Filter:** 5 categorized monster & NPC tabs (*No-Muertos*, *Monstruos*, *Daedra*, *Humanoides*, *Fauna*) with real-time text query filtering, custom HP scaling multipliers (1.0x - 5.0x), and front/cursor terrain spawning.
- **Synchronized Loot Forge:** Forge custom weapons and armors with selective materials (Iron to Daedric). Public drop spawns authoritative containers registered in `DFUNetworkLootRegistry` and replicated via `BroadcastLootSpawn`. Direct delivery targets selected party members or the entire party via `MsgGrantForgedItem`.
- **World Cataclysms & Ambient Audio Broadcasting:** Networked earthquake simulation (`MsgEarthquake`) with screen-shake and rolling thunder. Ambient sound triggers (`MsgPlayWorldSound`) for Thunder, Monster Roars, Howls, War Drums, Screams, and Ghost Wails.
- **Party-Aware Economy & Legal Pardon:** DM toolbar selector allowing gold minting (`+1,000`, `+10,000`, `+50,000`) and crime bounties pardon (`MsgGrantGold`, `MsgPardonCrimes`) for individual clients or party-wide.
- **PRD Evolution (Phase 19):** Added Downed State (3-minute bleedout countdown), cooperative healing resuscitation, and FreeCam spectator transition to eliminate vanilla single-player death reload desyncs.

### Fixed
- **Enemy AI Target Recognition:** Corrected DM invisibility checks in `EnemySenses.cs` and `EnemyMotor.cs` that previously caused enemies to ignore non-DM clients.
- **Camera Teardown & Hotkey Collisions:** Cached camera and mouse look references in `FreeCamController.cs` and `DMNpcController.cs`, preventing `MainCamera` lookups on scene unload. Centralized possession activation to `Ctrl + H` with frame-guard preventing 0ms self-release.
- **Audio Clip Reference:** Replaced missing `SoundClips.ItemPickup` with native `SoundClips.MakeItem` for forged inventory delivery.

---

## [0.9.14] - 2026-10-17 (Phase 14)

### Added
- **Dual-Mode DM Entity:** Seamless switching between Spectator Spirit (intangible, zero physics, invisible) and Physical Admin Avatar (`Ctrl + F8`).
- **God Flight & Tactical Cameras:** Enhanced 6-DOF noclip flight controls, orthogonal/cenital top-down tactical battlefield camera with zoom.
- **Click-to-Teleport:** Shift+Click on world terrain to instantly move the DM or party members.
- **Parametric Nametags & Overhead Health Bars:** Configurable billboard tags for party members and enemies with role and distance falloff.

---

## [0.9.13] - 2026-10-16 (Phase 13)

### Added
- **Native Multiplayer Main Menu Hub (`DaggerfallMultiplayerWindow`):**
  - Integrated directly into Daggerfall's opening title screen with retro 320x200 pixel-virtual scaling.
  - Sub-menu tabs for Join (direct connect), Host (server setup & PvP settings), History (recent server auto-fill), and Mod Compatibility checking.
- **Pre-Game Multiplayer Lobby:**
  - Real-time player roster synchronization before entering the 3D world.
  - Live character selection: choose to create a brand new character via the classic wizard or select an existing saved character with full name, level, race, and class previews.
  - Host-to-client readiness and synchronized world launch.
- **Unified In-Game TTRPG Master Suite (`Ctrl + F11`):**
  - Consolidated all disparate debug windows into a unified tabbed suite with Dark Fantasy pixel-art framing.
  - 6 dedicated master tabs: *Red & Sesión*, *Spawns & NPCs*, *Mundo & Clima*, *Quests & Diálogos*, *Loot & Forja*, and *Party & DM*.
- **Role-Based DM Security Enforcement:**
  - Non-DM clients opening the Master Suite have full visibility of all tabs, but all DM-specific tabs are locked (`GUI.enabled = false` with `(DM)` indicators).
  - Clients can only interact with the *Red & Sesión* tab.
  - Keyboard shortcuts (`Ctrl+F7`, `Ctrl+F12`) are strictly restricted to the Host/DM.
- **Dark Fantasy Pixel-Art UI Aesthetic:**
  - Custom pixel-art title logo banner (*"The Elder Scrolls II: Daggerfall Multiplayer TTRPG"*) with dragon, dagger, and ribbon crest extracted with clean transparency.
  - Compact 120px start menu positioned to keep the campfire scene and adventurers completely visible.
  - Custom 9-sliced beveled borders, gold/crimson/emerald/iron button styles, and custom radio button textures.

### Fixed
- **Radio Button Horizontal Line:** Resolved an IMGUI 9-slice issue where radio button textures were stretched across label text, replacing it with a 28x18 texture with a transparent stretch region.
- **Quest Action Button Widths:** Widened *Cancel* (72px), *Complete* (84px), and *View/Hide* (52px) buttons in the Quests tab to prevent text truncation.
- **Client Auto-Movement & Puppet Collision:** Resolved continuous movement on client connect by making remote puppet colliders triggers, ignoring them in player motor controllers, and preventing self-puppet duplication.
- **Remote Puppet Dependency Error:** Resolved `Can't remove CharacterController because EnemyMotor depends on it` by stripping puppet components in reverse dependency order.
- **QuickLoad Shortcut Collision:** Prevented `Ctrl + F11` from unintentionally triggering DFU's default QuickLoad.
- **EnemyDeath NullReferenceException:** Added safe fallback for `EnemyMotor` references in enemy death logic.

---

## [0.9.12] - 2026-10-15 (Phase 12)

### Added
- **Core Standalone Decoupling:** Fully decoupled multiplayer systems from legacy TanguyMultiplayer mod dependencies, integrating them directly into native DFU engine namespaces.
- **Automated Standalone Build Helper:** Integrated build script for compiling production standalone clients with embedded multiplayer assets.

---

## [0.9.11] - 2026-10-14 (Phase 11)

### Added
- **Proximity Player Interaction & Bilateral Trading:**
  - Press `F` near other players to open the interaction menu (inspect profile, invite to trade, whisper).
  - Two-way synchronized trading window with offer validation, locking, and confirmation.

---

## [0.9.10] - 2026-10-13 (Phase 10)

### Added
- **Multiplayer Quest Consensus System:**
  - 60-second opt-in voting parchment popup for party quest offers.
  - Deterministic quest site, dungeon, and NPC turn-in synchronization.
  - Synchronized boss battle encounters and party-wide objective tracking.

---

## [0.9.9] - 2026-10-11 (Phase 9)

### Added
- **3D Overhead Speech Bubbles & Acoustic Dialogue:**
  - Dynamic floating text bubbles positioned over speaking NPCs and player puppets.
  - Natural volume/opacity falloff based on acoustic distance (< 3.5m full opacity, fading out past 16m).

---

## [0.9.8] - 2026-10-09 (Phase 8)

### Added
- **Authoritative Combat & Loot Synchronization:**
  - Server-authoritative AI targeting, damage calculation, and metal weapon hit immunities (silver/mithril/daedric).
  - Multi-target AI aggro across party members.
  - Synchronized corpse containers and concurrent inventory looting.
