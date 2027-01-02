# DFUM: Dungeon Master — Complete User Manual (`v1.2.1-TTRPG`)

Everything you can do as an **Adventurer (Player)** or **Dungeon Master (Host)** in **DFUM: Dungeon Master** — from creating a party and camping in the Iliac Bay to flying dragons, throwing torches, running D20 skill checks, and directing live tabletop RPG sessions across **76 bundled Tier 1, 2 & 3 community mods**.

> Looking for the 3-minute install steps? Start with [PLAYER_GUIDE.md](PLAYER_GUIDE.md).
> Looking for console commands? See [Docs/CONSOLE_COMMANDS.md](Docs/CONSOLE_COMMANDS.md).
> Looking for all 76 mod credits? See [Docs/MOD_CREDITS.md](Docs/MOD_CREDITS.md).

---

## 1. Quick Controls Cheat Sheet

### Adventurers (All Players)

| Action | Key / Command | Notes |
| :--- | :--- | :--- |
| **Open TTRPG Master Suite** | `Ctrl + Shift + F10` / `Ctrl + Shift + F11` | Clients have access to the *Network & Session* tab; DM tabs are visible in read-only mode. |
| **Multi-Channel Chat** | `Y` (`Esc` to close) | Supports `/say`, `/party`, `/w [player]`, `/dm`, `/ooc`, `/roll [formula]`, `/sit`. |
| **Proximity Player Menu** | `F` (facing a teammate) | Inspect character sheet, whisper, open bilateral trade, or revive a downed ally. |
| **Toggle Torch / Lantern** | `G` | Equips/unequips your handheld light source in first-person with synced remote glow. |
| **Throw Lit Torch / Lantern** | `Shift + G` or `Alt + G` | Throws your burning light with physics bounce; stays lit on the ground and can be picked back up by anyone. |
| **Sit Down / Stand Up** | `X` or `/sit` | Lowers camera and plays class/gender-accurate seated sprites across peers; moving or attacking stands you up. |
| **Crouch / Sneak** | Native DFU Crouch key | Plays class/gender-accurate crouch & crouch-walk sprites visible to all peers. |
| **Toggle 3rd-Person Camera** | `Eye of the Beholder` hotkey (`Tab`) | Local 3rd-person view without breaking remote puppets or handheld lights. |

### Dungeon Master (Host Exclusive)

All DM chords use **`Ctrl + Shift + <Key>`** so they never conflict with vanilla Daggerfall Unity bindings (`F8`, `H`, `R`, `F11`, `Enter`).

| Action | Key / Command | Notes |
| :--- | :--- | :--- |
| **TTRPG Master Suite (Full DM Access)** | `Ctrl + Shift + F11` | Opens all 8 DM tabs (Network, Spawns, World, Quests, Loot & Forge, Party & DM, Justice, Climates & Calories). |
| **Direct to Quests & Dialogues Tab** | `Ctrl + Shift + F7` | Jump straight into quest creation, party votes, and NPC speech bubbles. |
| **Direct to Loot & Forge Tab** | `Ctrl + Shift + F12` | Jump straight into the full vanilla + mod item catalog and loot drop basket. |
| **Spirit FreeCam <-> Physical Avatar** | `Ctrl + Shift + F8` | Toggle 6-DOF noclip flight (invisible & intangible) vs. physical DM avatar. |
| **Cenital Top-Down Tactical View** | `B` (while in FreeCam) | Switches to an overhead tabletop battlefield camera with zoom. |
| **Click-to-Teleport** | `Shift + Left Click` (FreeCam) / `Ctrl + Shift + Left Click` (Avatar) | Instantly teleports to the targeted terrain point. |
| **Possess Any NPC / Monster** | `Ctrl + Shift + H` | Inhabit the creature/NPC under crosshair (`Tab` toggles 1st/3rd person; `Esc`, `F8`, or `Ctrl + Shift + H` releases). |
| **Tactical RTS Ghost Spawner** | `Ctrl + Shift + R` | Ghost preview on ground: `Scroll` or `Q`/`E` rotates 15°, `Shift + Left Click` multi-spawns, `Right Click`/`Esc` cancels. |

---

## 2. Pre-Game Lobby, Character Creation & Campaign Launch

### 2.1 Hosting & Joining
1. Click **`MULTIPLAYER LOBBY`** from the Daggerfall title screen.
2. **Host (DM):** Open **`HOST`**, confirm IP/Port (`7777` UDP) and PvP setting, and start the server.
3. **Clients:** Open **`JOIN`** (or pick a saved entry in **`HISTORY`**), enter the Host's LAN (`192.168.x.x`) or Radmin VPN (`26.x.x.x`) IP, and connect.
4. **Automatic Phase 18 Mod Catcher:** While in the **`LOBBY`** tab, DFUM hashes every enabled `.dfmod` asynchronously using SHA-256 and verifies 1:1 parity against the Host (`Mods: OK`).
   - If a mismatch is detected, the diagnostic modal names the exact missing, extra, or outdated `.dfmod`.
   - The Host's active `modsettings.json` configurations (such as *Climates & Calories*) replicate automatically to clients, with a non-destructive backup (`modsettings.json.mp_backup.json`) restored upon disconnect.

### 2.2 Dark Fantasy Character Creator & Starting Outfitter
- Click **`NEW CHARACTER`** in the Lobby to launch the custom **Dark Fantasy Character Creator**:
  - Pick your Race, Gender, Class (preset or custom), Attributes, Skills, Biography, and Face/Portrait in a unified dark-fantasy interface.
  - **Starting Equipment Outfitter (120 GP Budget):** Gear up your adventurer before entering the world, including a dynamic **`FOOD`** tab automatically populated with *Climates & Calories* rations and waterskins.
  - When finished, your character is saved and you **return cleanly to the Lobby** (instead of dropping prematurely into single-player) so you can click **`MARK AS READY`**.
- Returning adventurers can click **`LOAD CHARACTER`** to select an existing save with live previews of name, level, race, and class.

### 2.3 DM Campaign Starting Location Picker
- When launching a **New Campaign**, the DM opens the split-screen **Campaign Spawn Picker**:
  - **Interactive Iliac Bay Map:** Click any region or settlement directly on the map or use the synchronized Region & Settlement dropdowns.
  - **Same-for-All vs. Per-Character:** Start the entire party together outside a chosen city/village, or assign individual starting locations for each player.
- When launching an **Existing Campaign**, every player loads at their last saved position.

---

## 3. Adventurer Gameplay & Cooperative Systems

### 3.1 Multi-Channel Chat & Tamrielic Language Ciphers (`Y`)
Press **`Y`** to open the chat bar (`Esc` to close). Available channels and commands:

| Command | Channel / Effect |
| :--- | :--- |
| `/say <msg>` or `/s <msg>` | Proximity in-character speech (3D overhead speech bubbles with acoustic distance falloff). |
| `/party <msg>` or `/p <msg>` | Party-wide channel visible to all companions regardless of distance. |
| `/w <PlayerName> <msg>` | Private whisper to a specific player. |
| `/dm <msg>` (Player) / `/dm <PlayerName> <msg>` (DM) | Secret roleplay notes between a player and the Dungeon Master. |
| `/ooc <msg>` | Out-of-character table chatter. |
| `/roll <formula>` | Rolls dice (e.g. `/roll 1d20`, `/roll 2d6+3`) and announces the result. |
| `/sit` or `/sentarse` | Toggles sitting pose (same as pressing `X`). |

- **Language Ciphers:** Speaking in Tamrielic languages (*Orcish*, *Daedric*, *Dragonish*, *Giantish*, *Nedic*, etc.) automatically scrambles text for listeners whose character sheet lacks that language proficiency.

### 3.2 Animated D20 Dice Tray & Skill Challenges
- When the DM issues a skill check or saving throw (or during a `/roll` / jailbreak check), an animated BG3-style 3D D20 dice tray opens with physics bounces, modifiers, and **Nat 20** / **Nat 1** dramatic banners visible to the table.

### 3.3 Handheld Torches & Lanterns (`G` / `Shift + G`)
- Press **`G`** to raise or extinguish a handheld torch or lantern in first-person. Remote players see your light source and dynamic glow around your avatar.
- Press **`Shift + G`** (or **`Alt + G`**) to **throw** your lit torch or lantern into a dark corridor or pit:
  - The thrown light bounces with real physics, flickers on the ground, and illuminates the area for every connected player.
  - Any player can approach and activate the fallen torch/lantern to pick it back up (synchronized removal across all peers).

### 3.4 Proximity Interaction & Bilateral Trading (`F`)
Look at a nearby party member and press **`F`** to open the radial/action menu:
- **Inspect:** View their character details and status.
- **Trade:** Open a two-way synchronized trading screen with gold/item slots, offer locking, and mutual confirmation.
- **Whisper:** Start a private message.
- **Revive / First Aid:** Administer healing spells, potions, or bandages to an injured or downed teammate.

### 3.5 Combat, Downed State, Co-op Revives & Support Spells
- **Multi-Target AI & Material Immunities:** Host-authoritative enemies evaluate threat across the whole party and enforce silver/mithril/Daedric weapon immunities.
- **Downed Bleedout (No Desync Reloads):** Reaching 0 HP puts you in an unconscious **Downed** state for **3 minutes** instead of reloading single-player. Enemies automatically **de-aggro** downed players and retarget conscious party members.
- **Resuscitation:** Teammates can revive you with targeted healing spells, inventory potions, field medicine bandages, or DM Divine Resurrect.
- **Smart Support Spells:** Vanilla caster-only buffs/heals (*Cure Poison*, *Cure Paralysis*, *Heal*, *Levitate*, *Water Breathing*) can be cast directly onto targeted allies.
- **Spectator Mode:** If the 3-minute bleedout expires, you enter FreeCam spectator mode while staying connected to chat and the session until revived by the DM or party.

### 3.6 Shared Quests, Doors, Loot, Resting & Justice
- **Quest & Rest Consensus:** Accepting quests, resting/camping, and coordinated transitions trigger live party voting windows.
- **Synchronized Action Doors & Loot:** Opening, closing, and bashing doors sync state, animations, and sound (including late-join catchup). Slain enemies and DM-dropped chests are lootable simultaneously by the party.
- **Party Justice & CYOA Jailbreaks:** Surrendering to guards puts the party into safe courtroom stasis with broadcasted verdicts. Instead of destructive time-skips in jail, players choose between Communal Waiting, Solo Escape Rolls, or a 3-stage **Party Jailbreak** adjudicated by the DM with D20 checks.

### 3.7 Roleplay Poses (`X` & Crouch)
- Press **`X`** (or `/sit`) to sit anywhere; crouch to sneak. All 17 class/gender archetypes render dedicated pixel-art directional sprites (front, back, left, right) on remote peers.

---

## 4. Dungeon Master Handbook (The 8-Tab Master Suite)

Press **`Ctrl + Shift + F11`** as Host/DM to open the **TTRPG Master Suite**. The 8 tabs give you complete live tabletop control:

| # | Tab | Capabilities |
| :-: | :--- | :--- |
| **1** | **Network & Session** | Live connected player roster, connection diagnostics, ping/role status, and network log filters. *(Only tab interactive for non-DM clients.)* |
| **2** | **Spawns & NPCs** | Categorized bestiary (*Undead*, *Monsters*, *Daedra*, *Humanoids*, *Fauna*, plus **`Mods (DEE)`** for all 50 *Daggerfall Enemy Expansion* creatures), instant text search, custom HP multipliers (`1.0x–5.0x`), RTS Ghost Spawner trigger (`Ctrl + Shift + R`), despawn controls, and **Mounts & Vehicles** DM controls (*Free Rein*, *Dragon Rider*, *Come Sail Away*, *Airships*). |
| **3** | **World & Weather** | Shift time of day (Dawn, Noon, Dusk, Midnight), override weather across all peers (Clear, Rain, Snow, Storm, Fog), trigger networked **Earthquakes** with screen shake, and broadcast ambient sound cues (Thunder, Roars, Howls, War Drums, Screams, Ghost Wails). |
| **4** | **Quests & Dialogues** | Compose custom quests with objectives and rewards, trigger party consensus votes, monitor active quest states, and project custom NPC overhead speech bubbles. |
| **5** | **Loot & Forge** | Full **DM Loot Forge (`DMLootForgeUI`)** browsing every vanilla item (weapons, armor, artifacts, magic items, potions, books, clothing, jewellery, gems, alchemy ingredients, misc) **plus all custom mod items**, with category foldouts, search filter, material dropdown (Iron to Daedric), multi-item drop basket (spawns a shared world chest), direct inventory delivery to 1 player or the whole party, and a **1-click Random Surprise Loot** generator. |
| **6** | **Party & DM** | Toggle **DM Spirit/Avatar** (`Ctrl + Shift + F8`), **DM True Invisibility**, **DM God Mode**, **Divine Resurrect**, party teleport/gathering, gold minting (`+1k / +10k / +50k`), crime bounty pardons, D20 **Skill Challenge Composer**, and **Mod Archetypes** controls (*Necromancy*, *Druid / Borrowed Skins*, *Vampirism*, *Weathermancer*). |
| **7** | **Justice & Stasis** | Manage courtroom stasis, arrest/trial states, and adjudicate 3-stage **Party Jailbreak** D20 escape rolls. |
| **8** | **Climates & Calories** | Dedicated DM survival control panel for *Climates & Calories*: monitor and adjust party temperature, hunger, thirst, fatigue/sleep, and camp survival conditions with live multiplayer sync. |

---

## 5. Bundled Community Mod Pack (76 Mods Across 3 Tiers)

All **76 verified `.dfmod` packages** ship pre-installed in `Daggerfall Unity_Data\StreamingAssets\Mods\` with 1:1 SHA-256 verification.

### Tier 1 — Visuals, UI, Audio & Camera (19 Mods)
Client-side visual, audio, HUD, and QoL enhancements including *Vanilla Enhanced*, *Daggerfall Expanded Textures*, *Diverse Weapons*, *Real Grass*, *Dynamic Skies*, *Better Ambience*, *BloodFall*, *Dramatic Deaths*, *Paperdoll Overhaul*, *ConvenientQuestLog*, *DaggerStats*, *Shield Widget*, *DraftySecretDoors*, *Readied Spellcasting Hands*, *Eye of the Beholder* (3rd-person camera), and *Falling Down*.

### Tier 2 — Deterministic World, Cities & Terrain (26 Mods)
Shared world geometry verified 1:1 across peers: *World of Daggerfall* (+ Biomes & Terrain), *BasicRoads*, *Beautiful Cities* & *Beautiful Villages*, *Lively Cities*, *DIEP*, *Elves & Beastfolk*, *Finding My Religion*, *Windmills of Daggerfall*, *Detailed Ships*, *Seat of the Direnni*, *Orsinium Belongs to the Orcs!*, *Village of Fishguard*, *Harvestable Crops*, and *Location Loader*.

### Tier 3 — Simulation, Survival, Mounts, Magic & Synced Props (31 Mods)

| Category | Bundled Mods | Multiplayer Behavior & Netcode Hooks |
| :--- | :--- | :--- |
| **Mounts & Vehicles** | *Free Rein*, *Dragon Rider*, *Come Sail Away*, *Airships* (`+ Airships.txt`) | Synced via `MsgPlayerTransform.mountState` with remote horse billboard / flying `Dragonling` visuals and overhead badges (`[A CABALLO]`, `[EN CARRETA]`, `[EN DRAGÓN]`, `[EN BARCO]`, `[EN AERONAVE]`). |
| **Survival, Dungeon Lighting & Economy** | *Climates & Calories*, *Darker Dungeons*, *Locked Loot Containers*, *Roleplay & Realism - Items*, *Unleveled Loot*, *Guaranteed Ingredient Lootdrops*, *Bards and Balladeers* (`+ Books` & `QuestPacks`) | Host `modsettings.json` sync + dedicated DM **Climates & Calories** tab + dynamic **FOOD** tab in Character Creator outfitter + interactive dark dungeons pairing with `G`/`Shift+G` handheld lights and locked/trapped loot chests. |
| **Encounters & Bestiary** | *Daggerfall Enemy Expansion (DEE)*, *Warm Ashes*, *Lives of Raiders* | Host-authoritative spawning (no ghost client duplicates) + all 50 DEE creatures selectable in DM RTS Spawner under **`Mods (DEE)`**. |
| **Weather Magic** | *Weathermancer* | Bidirectional **Client -> Host -> All Peers** weather spell sync with anti-echo loop guard. |
| **Runtime Props & Marks** | *Decorator* (`+ Decorator.txt`), *Piece of Chalk* | Synced placement, deletion, and cell-reentry/late-join restoration via `DFUWorldPropSyncController`. |
| **Combat, Stealth & Archetypes** | *Tome of Battle*, *Arrow Variety*, *Killer Instincts*, *Skulduggery* + *Skulduggery Fixer*, *The Penwick Papers*, *Language Skills Overhaul*, *Astrid's Guide to Necromancy*, *Astrid's Guide to Vampirism*, *Borrowed Skins*, *Monster-University*, *Paints and Dyes*, *Sit And Loiter*, *Useful Console Commands* | Integrated with DM Mod Abilities controls, synchronized combat/AI, Dirty Tricks/Info Mode, and pose/sitting support. |

> **Important Load Order Note:** In the launcher **Mods** menu, make sure **`Skulduggery - A Thief Overhaul`** is ordered **above** **`Skulduggery Fixer`** on both Host and Clients.

---

## 6. Troubleshooting & Quick Tips

- **Mod Catcher blocks launch:** Open the **Mods** menu on both Host and Client, verify all **76 mods** match, and check the Mod Catcher modal for the exact `.dfmod` name causing the mismatch.
- **First 3D World Load takes 30–60 seconds:** Normal with 76 Tier 1–3 mods enabled. KCP uses a 180-second timeout (`MaxRetransmit = 80`) so nobody drops during loading.
- **`modsettings.json` change didn't apply immediately on Client:** Mods that read settings only once during `Init()` (without a `LoadSettingsCallback`) require one quick Client restart after the first sync.
- **Where are logs located?** Check `%USERPROFILE%\AppData\LocalLow\Daggerfall Workshop\Daggerfall Unity\Player.log` when reporting issues.
- **Full QA Verification Checklist:** See [Docs/TESTING_TIER3_MODS.md](Docs/TESTING_TIER3_MODS.md).
