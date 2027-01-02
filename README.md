<p align="center">
  <img src="Assets/DFUM-TTRPG_banner.jpeg" alt="DFUM: Dungeon Master Banner" width="100%">
</p>

# DFUM: Dungeon Master
### *Native Multiplayer & Tabletop RPG Virtual Engine for Daggerfall Unity*

[![Unity](https://img.shields.io/badge/Unity-2019.4%20LTS-blue.svg?logo=unity)](https://unity.com/)
[![Networking](https://img.shields.io/badge/Mirror-KCP%20UDP-orange.svg)](https://mirror-networking.gitbook.io/docs)
[![Version](https://img.shields.io/badge/Version-v1.2.1--TTRPG-gold.svg)]()
[![Bundled Mods](https://img.shields.io/badge/Bundled%20Mods-76%20(Tier%201%2C%202%20%26%203)-brightgreen.svg)](Docs/MOD_CREDITS.md)
[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/Platform-Windows%20%7C%20Linux%20%7C%20macOS-lightgrey.svg)]()

**DFUM: Dungeon Master** transforms [Daggerfall Unity](https://www.dfworkshop.net/) into an immersive, collaborative **Tabletop RPG (TTRPG) Virtual Engine**. One player steps into the role of the **Dungeon Master (DM)** with authoritative real-time control over encounters, world events, weather, and narrative pacing, while adventurers explore the 15,000+ cities, dungeons, and wilderness of the Iliac Bay together in true cooperative multiplayer.

---

## 🌟 Core Gameplay Pillars

### 🏰 1. Pre-Game Lobby, Dark Fantasy Character Creator & Campaign Spawn Picker
- **Native Start Menu Integration:** Launch, host, and join multiplayer sessions directly from Daggerfall's retro title screen without needing external launchers or console setup.
- **Pre-Game Assembly Room:** Gather your adventuring party in a synchronized lobby before stepping foot in the Iliac Bay.
- **Dark Fantasy Character Creator & 120 GP Outfitter:** Build new adventurers in a unified dark-fantasy wizard with a curated starting equipment shop (including a dynamic *Climates & Calories* `FOOD` tab) that returns cleanly to the Lobby for Ready-check launch, or load existing local saves with live previews.
- **DM Campaign Starting Location Picker:** Split-screen interactive Iliac Bay map letting the DM start the whole party together or place each adventurer outside a different city/village when launching a new campaign.
- **Server History & Mod Diagnostic:** Automatically saves favorite connections for 1-click rejoining and validates 1:1 SHA-256 parity across all **76 bundled Tier 1, 2 & 3 mods**.

### 🎭 2. Comprehensive Dungeon Master Suite (8 Tabs)
- **Live Creature & NPC Spawning:** Summon vanilla bestiary creatures, undead, Daedra, town guards, civilians, **and all 50 *Daggerfall Enemy Expansion (DEE)* monsters** anywhere in the world.
- **Expanded Loot & Forge (`Ctrl + Shift + F12`):** Searchable catalog of every vanilla item plus custom mod items, material picker (Iron to Daedric), multi-item drop basket, direct delivery, and 1-click random surprise loot.
- **Environmental, Weather & Survival Mastery:** Shift time of day, override weather (with bidirectional *Weathermancer* sync), trigger earthquakes and ambient sound cues, and manage *Climates & Calories* survival parameters from a dedicated 8th tab.
- **DM Mod Abilities, Mounts & Archetypes:** Direct DM controls for Tier 3 mounts/vehicles (*Free Rein*, *Dragon Rider*, *Come Sail Away*, *Airships*) and mod archetypes (*Necromancy*, *Druid*, *Vampirism*).
- **Party Teleportation, Stealth & Role Security:** Gather scattered adventurers, toggle DM invisibility/God Mode, and keep non-DM clients safely locked to the *Network & Session* tab (`Ctrl + Shift + F10` / `Ctrl + Shift + F11`).

### 📜 3. Cooperative Quests & Consensus Contracts
- **Party Consensus Voting:** When a player or NPC offers an adventure, the party receives a parchment contract with an opt-in voting window so everyone decides together.
- **Synchronized Objectives & Dungeons:** Quests generate deterministic dungeon sites, targets, and NPC turn-ins synchronized across every party member.
- **Shared Boss Battles:** Quest targets and legendary foes intelligently replicate combat states, advancing objectives and quest logs party-wide upon defeat.

### 💬 4. Proximity Socializing & Acoustic Dialogue
- **3D Overhead Speech Bubbles:** Conversations with town NPCs and other players appear as floating dialogue bubbles naturally anchored over speakers' heads.
- **Acoustic Distance Falloff:** Speech volume and bubble opacity fade naturally based on distance, creating realistic room acoustics inside bustling taverns and cavernous dungeons.
- **Bilateral Player Trading:** Approach fellow party members in the world to open an interactive trading window for exchanging gold, weapons, armor, and enchanted gear.

### ⚔️ 5. Authoritative Combat, Looting & Resting
- **Multi-Target Combat AI:** Enemies dynamically assess threat and proximity across the entire party, coordinating attacks against melee fighters, archers, and spellcasters alike.
- **Material Hit Immunities:** Server-authoritative material checks guarantee that only appropriate metal types (silver, mithril, Daedric) can pierce magical beasts, ghosts, and werewolves.
- **Synchronized Corpse Looting:** Defeated monsters and bandits leave persistent, lootable corpses that party members can search simultaneously.
- **Party Rest Voting:** Coordinate resting and camping in taverns or around wilderness campfires with synchronized blackout transitions and natural health recovery.

### 🦅 6. Tactical DM Observation, Possession & RTS Placement
- **Decoupled Flight Mode (`Ctrl + Shift + F8`):** The DM can decouple their view into 6-DOF freecam flight (`B` toggles Cenital Top-Down Tactical View; `Shift + Left Click` teleports) to scout upcoming dungeon chambers or oversee large open-field battles from above.
- **Full NPC Body Possession (`Ctrl + Shift + H`):** Inhabit any living creature, guard, or civilian (`Tab` toggles 1st/3rd person; `Esc`, `F8`, or `Ctrl + Shift + H` releases) to control movement, melee attacks, and speak in-character with custom speech bubbles.
- **Tactical RTS Ghost Spawner (`Ctrl + Shift + R`):** Preview creature placement with ground-projected colored bounds, `15°` rotation (`Scroll` or `Q`/`E`), multi-spawn (`Shift + Left Click`), and terrain validation before committing spawns.

### 🎲 7. BG3-Style D20 Dice Tray & RPG Language Ciphers (Phase 17)
- **Interactive D20 Dice Tray:** Animated 3D tumbling icosahedron with realistic felt bounces, sound effects, Nat 20 critical triumphs, and Nat 1 fumbles.
- **Live DM Challenge Composer:** The DM issues party-wide or target DC skill challenges with dramatic outcome banners.
- **Multi-Channel Chat (`Y`):** Press `Y` to open (`Esc` to close) across `/say`, `/party`, `/whisper`, `/dm`, `/ooc`, `/roll`, and `/system`.
- **In-Character Language Decryption:** Real-time ciphering of Tamrielic tongues (*Orcish*, *Daedric*, *Dragonish*, *Giantish*, *Nedic*, etc.) based on character sheet linguistic proficiencies.

### 📦 8. Strict 1:1 Mod Catcher & Config Sync (Phase 18)
- **Cryptographic Mod Verification:** SHA-256 hash validation during lobby handshake prevents desyncs caused by mod version mismatches.
- **Interactive Diagnostic Modal:** Pinpoints missing, extra, or modified `.dfmod` files with clear remediation guidance.
- **Authoritative Configuration Sync:** Replicates gameplay parameters (such as *Climates & Calories* temperature and nutritional requirements) from host to connecting clients.

### 🩸 9. Downed State, Co-op Revives & Spectator FreeCam (Phase 19)
- **Unconscious Bleedout State:** Eliminates single-player death reload desyncs; dropping to 0 HP initiates a 3-minute heartbeat bleedout countdown.
- **Cooperative Resuscitation:** Allies can revive fallen companions using targeted healing spells, inventory potions, field first aid, or DM Divine Resurrect.
- **Seamless Spectator Mode:** If the timer expires, the player smoothly transitions to an invisible freecam spectator while maintaining active chat and network sessions.

### 🩹 10. Cooperative Party Restoration & Smart Support Spells (Phase 20)
- **Smart Support Spell Adapter:** Re-routes vanilla caster-only beneficial spells (Cure Poison/Paralysis, Heal, Levitate, Water Breathing) directly to targeted allies.
- **Non-Magical Field Medicine:** Non-caster classes can administer healing potions or apply bandages directly to companions in melee range.

### ⚖️ 11. Party Justice, Narrative Prison Escapes & World Stasis (Phase 21)
- **Guard Stand-Down & Combat Stasis:** Surrendering to city guards initiates combat stasis and damage immunity during court trials and arrest dialogue.
- **Synchronized Courtroom Broadcasts:** Trials display live proceedings to the accused while broadcasting verdicts and fines to the rest of the party.
- **Choose Your Own Adventure Jailbreak:** Suppresses destructive time-skips in jail; inmates and parties choose between Communal Waiting, Inmate Solo Escape Rolls, or a 3-stage branching Party Jailbreak with DM-adjudicated D20 checks.
- **Anti-Skip Narrative Lifecycles:** Real-time non-destructive progress for Vampirism and Lycanthropy lethargy, Daedric invocations, and main quest cutscenes with damage stasis.

### 🔥 12. Tier 3 Mod Integration, Handheld Lights & Roleplay Poses (`v1.2.1-TTRPG`)
- **76 Bundled Mods (Tier 1, 2 & 3):** Adds **31 Tier 3 gameplay mods** including *Darker Dungeons*, *Locked Loot Containers*, *The Penwick Papers*, and dedicated multiplayer netcode hooks for mounts/vehicles (*Free Rein*, *Dragon Rider*, *Come Sail Away*, *Airships*), bidirectional *Weathermancer* spells, synced *Decorator* & *Piece of Chalk* runtime props, Host-authoritative *DEE* / *Warm Ashes* / *Lives of Raiders* encounters, and *Climates & Calories* survival.
- **Handheld & Throwable Torches/Lanterns (`G` / `Shift + G`):** Toggle first-person torches or lanterns, throw lit lights down dark dungeon corridors with physics bounce and synced illumination, and pick them back up.
- **Directional Crouch-Walk & Sitting Poses (`X` / `/sit`):** 204 pixel-art sprites across all 17 class/gender archetypes so teammates see you crouch, sneak, sit, and ride mounts/dragons in real time.

---

## 🏗️ Architecture & Engine Integration

```
   ┌─────────────────────────────────────────────────────────┐
   │                   Daggerfall Unity Engine               │
   └────────────────────────────┬────────────────────────────┘
                                │
                 ┌──────────────┴──────────────┐
                 ▼                             ▼
       Authoritative Host              Remote Clients
     ┌─────────────────────┐       ┌─────────────────────┐
     │  DFUNetworkManager  │       │  DFUNetworkManager  │
     │  DFUNetworkRegistry │       │  DFUNetworkRegistry │
     │  Authoritative AI   │       │  Client Enemy Proxy │
     │  Authoritative Loot │       │  Client Puppet Sync │
     │  DM Master Suite    │       │  Party Consensus    │
     │  DMDiceTrayControl  │       │  DMDiceTrayControl  │
     │  DFUModSyncControl  │       │  DFUModSyncControl  │
     │  DFUPlayerLifecycle │       │  DFUPlayerLifecycle │
     └──────────┬──────────┘       └──────────▲──────────┘
                │   Mirror Networking (KCP)   │
                └───────────────►─────────────┘
```

- **Zero External Dependencies:** Built directly into native DFU engine hooks, bypassing external mod injectors to ensure rock-solid determinism and stability.
- **High-Performance UDP Transport:** Powered by Mirror KCP UDP networking for low-latency player replication, smooth entity transforms, and reliable packet delivery.
- **Cell Context Awareness:** Remote puppets and entities dynamically transition across Exterior, Interior Buildings, and Dungeons without desyncing.

---

## 🚀 Quick Start & Step-by-Step Installation

### 1. Prerequisites (Required & 100% Free)
Daggerfall Unity is an open-source engine recreation and requires the original **Daggerfall game assets (`arena2`)**. Grab them free from **any one** of these official sources:
- **Recommended (`DaggerfallGameFiles.zip`):** Follow the [Official Daggerfall Unity Installation Wiki](https://github.com/Interkarma/daggerfall-unity/wiki/Installing-Daggerfall-Unity) and extract to a clean folder (e.g. `C:\Games\Daggerfall`).
- **Steam (Free):** Install [The Elder Scrolls II: Daggerfall on Steam](https://store.steampowered.com/app/1812390/The_Elder_Scrolls_II_Daggerfall/) (`...\Steam\steamapps\common\The Elder Scrolls Daggerfall\DF\DAGGER`).
- **GOG.com (Free):** Install [The Elder Scrolls II: Daggerfall on GOG](https://www.gog.com/game/the_elder_scrolls_ii_daggerfall) (select its `DAGGER` folder).
- **Online Multiplayer (Optional):** Install [Radmin VPN](https://www.radmin-vpn.com/) (free) to play over the internet without configuring router port forwarding (UDP `7777`).

### 2. Play Now (Compiled Windows x64 Release)
1. Download **`DFUM-DungeonMaster-v1.2.1-TTRPG-Windows-x64.zip`** from the **[GitHub Releases](https://github.com/BauerPablo/DFUM-DungeonMaster/releases/latest)** page.
   - Comes pre-bundled with **76 verified Tier 1, Tier 2 & Tier 3 community mods** for instant 1:1 multiplayer parity (see [Mod Credits](Docs/MOD_CREDITS.md)).
2. Extract the ZIP into its **own clean folder** (e.g. `C:\Games\DFUM-DungeonMaster`) — never extract on top of your original `Daggerfall` folder.
3. Run **`Daggerfall Unity.exe`**, point the first-run wizard to your Daggerfall `arena2` folder (path indicator turns green), click **OK**, and confirm the bundled mods are enabled in the **Mods** menu (keep `Skulduggery - A Thief Overhaul` above `Skulduggery Fixer`).

### 3. Launching a Multiplayer Session
1. On the main title screen, click **`MULTIPLAYER LOBBY`**.
2. **To Host (Dungeon Master):** Open the **`HOST`** tab, confirm your IP/Port (default `7777` UDP), and start the server.
3. **To Join (Adventurer):** Open the **`JOIN`** tab, enter the Host's IP address (LAN `192.168.x.x` or [Radmin VPN](https://www.radmin-vpn.com/) `26.x.x.x`) and Port (`7777`), and connect.
4. In the **`LOBBY`** tab, wait for `Mods: OK`, select **`NEW CHARACTER`** (Dark Fantasy Creator) or **`LOAD CHARACTER`**, click **`MARK AS READY`**, and let the Host launch the party into the Iliac Bay (with per-character or shared starting location selection on new campaigns).
   > **Note:** Initial 3D world loading with all 76 Tier 1–3 mods can take **30–60 seconds**; KCP uses a 180-second timeout so peers stay connected throughout loading.

### 4. Building From Source (Optional)
- **Unity Editor:** `2019.4 LTS` (recommended: `2019.4.40f1`) + **Daggerfall Unity Baseline `v1.1.1`**.

For the quick setup guide see [PLAYER_GUIDE.md](PLAYER_GUIDE.md); for the full Player & Dungeon Master handbook see **[USER_MANUAL.md](USER_MANUAL.md)**.

---

## 🗺️ Roadmap: The Path to TTRPG Engine

- [x] **Phase 12:** Core Standalone Decoupling & Cleanup
- [x] **Phase 13 (v0.9.13):** Tabbed Retro UI Suite, Multiplayer Lobby Hub & Dark Fantasy Pixel-Art Framing
- [x] **Phase 14 (v0.9.14):** DM Dual Entity (Spectator Spirit vs Admin Avatar), God Flight & Tactical View
- [x] **Phase 15 (v0.9.15):** NPC Body Possession, Expanded Spawner & Dynamic World Events
- [x] **Phase 16 (v0.9.16):** Tactical RTS Spawner & Ghost Placement Preview
- [x] **Phase 17 (v0.9.17):** Multi-Channel Chat, Language Decryption & BG3 D20 Dice Tray
- [x] **Phase 18 (v0.9.18):** Strict 1:1 Mod Catcher & Authoritative Configuration Sync (*Climates & Calories*)
- [x] **Phase 19 (v0.9.19):** Downed State, Cooperative Revive & FreeCam Spectator
- [x] **Phase 20 (v0.9.20):** Cooperative Party Restoration, Smart Support Spells & Field Medic First Aid
- [x] **Phase 21 (v0.9.21):** Party Justice, World Stasis & Narrative Prison Escapes (CYOA Jailbreak)
- [x] **Phase 22 (v1.1.1-TTRPG):** Engine Baseline 1.1.1, Action Door Synchronization & Downed Aggro De-targeting
- [x] **Phase 23 (v1.2.0-TTRPG / v1.2.1-TTRPG):** 76-Mod Tier 3 Pack & Custom Netcode Hooks, Dark Fantasy Character Creator, Campaign Spawn Picker, Handheld/Throwable Lights, Expanded DM Loot Forge & Crouch/Sit Poses

*For detailed technical specifications of all milestones, see [Docs/PRD_TTRPG_MASTER_SUITE.md](Docs/PRD_TTRPG_MASTER_SUITE.md).*

---

## 📄 Documentation

- **[Complete User Manual (Players & Dungeon Masters)](USER_MANUAL.md)**
- [Player Quick Start Guide](PLAYER_GUIDE.md)
- [Bundled Mod Credits (76 Mods — Tier 1, 2 & 3)](Docs/MOD_CREDITS.md)
- [Tier 3 Mods Multiplayer QA Playbook](Docs/TESTING_TIER3_MODS.md)
- [Console Commands & Hotkeys Reference](Docs/CONSOLE_COMMANDS.md)
- [Modding & Native Sync Guide](Docs/MODDING_MULTIPLAYER.md)
- [Changelog & Release History](CHANGELOG.md)
- [TTRPG Master Suite PRD (Phases 13-21)](Docs/PRD_TTRPG_MASTER_SUITE.md)
- [Phase 17 Testing: Multi-Channel Chat & Languages](Docs/testing_docs/manual-testing-phase-17-multi-channel-chat-and-languages.md)
- [Phase 18 Testing: Mods Catcher & Config Sync](Docs/testing_docs/manual-testing-phase-18-mods-catcher-and-config-sync.md)
- [Phase 19 Testing: Downed State & Spectator](Docs/testing_docs/manual-testing-phase-19-downed-state-and-spectator.md)
- [Phase 20 Testing: Cooperative Restoration & Buffs](Docs/testing_docs/manual-testing-phase-20-cooperative-restoration-and-buffs.md)
- [Phase 21 Testing: Party Justice & World Stasis](Docs/testing_docs/manual-testing-phase-21-party-justice-and-world-stasis.md)
- [Phase 22 Testing: DFU 1.1.1 & 44-Mod Pack](Docs/testing_docs/manual-testing-phase-22-dfu-1.1.1-and-mod-pack.md)
- [Multiplayer Architecture & Networking Protocol](Docs/PRD_NATIVE_MULTIPLAYER.md)

---

## 🤝 Acknowledgements & Mod Credits

This project is 100% free and non-commercial. Full credit belongs to the creators of the engine, transport, and community mods that make this experience possible:

- **[Daggerfall Workshop](https://github.com/Interkarma/daggerfall-unity)** by Gavin "Interkarma" Clayton and the Daggerfall Unity community.
- **[Mirror Networking](https://github.com/MirrorNetworking/Mirror)** for robust open-source network transport.
- **Bethesda Softworks** for the timeless world of *The Elder Scrolls II: Daggerfall*.
- **Daggerfall Unity Modding Community (76 Bundled Tier 1, 2 & 3 Mods):** Massive thanks to *carademono*, *Cliffworms*, *Hazelnut*, *Ralzar*, *Kirk O*, *Magicono43*, *DunnyOfPenwick*, *Harbinger451*, *kaboissonneault*, *Ninelan-Ruinar*, *TheLacus*, *Kamer*, *WilhelmBlack*, *Marius Munier*, *RosyTheRascal*, *PRAEst76*, *BenGamey974*, *AlexanderSig*, *RedRoryOTheGlen*, *RealAKP*, *BadLuckBurt*, *Cabra*, *Joshua Steinhauer*, *Macadaynu*, *Jagget*, *rithessa*, *Kaedius*, *jefetienne*, *Uncanny_Valley*, *Kokey*, *numidium3rd*, *dotWayton*, *monobelisk*, *Freak2121*, *Kab the Bird Ranger*, the *World of Daggerfall Team*, and every Nexus Mods & Daggerfall Workshop community author. See the complete per-mod attribution table in **[Docs/MOD_CREDITS.md](Docs/MOD_CREDITS.md)**.

<p align="center">
  <b>Built with passion for cooperative tabletop role-playing in classic Tamriel.</b>
</p>
