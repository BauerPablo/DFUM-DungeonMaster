# DFUM: Dungeon Master — Player Quick Start & Installation Guide

Welcome, adventurer! Follow this step-by-step guide to install **DFUM: Dungeon Master** and join a cooperative session in just a few minutes.

---

## 🛠️ Step 1: Prerequisites (Required & 100% Free)

1. **Original Daggerfall Game Data (`arena2`) — Required:**
   Because Daggerfall Unity is an open-source engine recreation, you need the free original Daggerfall assets. Get them from **any one** of these official sources:
   - **Option 1 (Recommended — `DaggerfallGameFiles.zip`):** Download via the [Official Daggerfall Unity Installation Wiki](https://github.com/Interkarma/daggerfall-unity/wiki/Installing-Daggerfall-Unity) and extract to a clean folder (e.g. `C:\Games\Daggerfall`).
   - **Option 2 (Steam — Free):** Install [The Elder Scrolls II: Daggerfall on Steam](https://store.steampowered.com/app/1812390/The_Elder_Scrolls_II_Daggerfall/). Your data folder will be `...\Steam\steamapps\common\The Elder Scrolls Daggerfall\DF\DAGGER`.
   - **Option 3 (GOG.com — Free):** Install [The Elder Scrolls II: Daggerfall on GOG](https://www.gog.com/game/the_elder_scrolls_ii_daggerfall) and use its `DAGGER` folder.
2. **DFUM Compiled Release:**
   Download **`DFUM-DungeonMaster-v1.2.0-TTRPG-Windows-x64.zip`** from the [GitHub Releases](https://github.com/BauerPablo/DFUM-DungeonMaster/releases/latest) page.
   - Includes **73 pre-verified Tier 1, Tier 2 & Tier 3 community mods** inside `Daggerfall Unity_Data/StreamingAssets/Mods/` for automatic 1:1 parity (see [Docs/MOD_CREDITS.md](Docs/MOD_CREDITS.md)).

---

## 📦 Step 2: Installation & First Launch

1. Extract `DFUM-DungeonMaster-v1.2.0-TTRPG-Windows-x64.zip` into its **own clean folder** (e.g. `C:\Games\DFUM-DungeonMaster`).
   > **Important:** Never extract the release into your original `Daggerfall` (`arena2`) folder or over an older Daggerfall Unity build.
2. Open the extracted folder and launch **`Daggerfall Unity.exe`**.
3. On first launch, the setup prompt asks for your Daggerfall data path. Browse to the folder containing `arena2` (from Step 1). When valid, the indicator turns **green** — click **OK**.
4. Configure your resolution/graphics settings, then open the **Mods** menu and confirm all **73 bundled Tier 1, Tier 2 & Tier 3 mods** are enabled so your SHA-256 checksum matches the Host 1:1.
   > **Load Order Note:** Keep **`Skulduggery - A Thief Overhaul`** ordered **above** **`Skulduggery Fixer`** on both Host and Clients.

---

## 🌐 Step 3: Connecting to a Session (LAN & Radmin VPN)

DFUM supports peer-to-peer multiplayer over local LAN or virtual LAN (Radmin VPN) on UDP port `7777`:

### Option A: Online via Radmin VPN (Recommended — No Port Forwarding)
1. Download and install [Radmin VPN](https://www.radmin-vpn.com/) (free, no registration).
2. **Host:** Click **Network -> Create New Network**, set a name and password, and share them with your party.
3. **Clients:** Click **Network -> Join an existing network** using the Host's credentials.
4. **Clients:** Right-click the Host's computer name in Radmin VPN and click **Copy IP Address** (`26.x.x.x`).

### Option B: Local LAN (Same Wi-Fi / Router)
1. **Host:** Open Command Prompt (`cmd`), run `ipconfig`, and note your IPv4 Address (e.g. `192.168.1.X`).
2. **Clients:** Use that local IPv4 Address to connect.

### Pre-Game Lobby Steps
1. On the Daggerfall title screen, click **`MULTIPLAYER LOBBY`**.
2. **Host:** Open the **`HOST`** tab, confirm your IP/Port (`7777`), and start hosting.
3. **Clients:** Open the **`JOIN`** tab, enter the Host's IP and Port (`7777`), and connect.
4. In the **`LOBBY`** tab:
   - Wait a moment for the automatic SHA-256 **Mod Catcher** to verify 1:1 mod parity (`Mods: OK`).
   - Choose **`NEW CHARACTER`** or **`LOAD CHARACTER`** to select your adventurer.
   - Click **`MARK AS READY`**.
5. Once every player shows `[READY]`, the Host clicks **`LOAD PARTY GAME (DM)`** / **`START NEW GAME (DM)`** (and picks shared or per-character starting locations on new campaigns) to launch everyone into the 3D world together.
   > **Note on First Load:** Loading all 73 Tier 1–3 mods can take **30–60 seconds**; KCP uses a 180-second timeout so nobody disconnects while loading.

---

## ⚔️ Player Controls & Co-op Features

- **TTRPG Master Suite (`Ctrl + Shift + F10` / `Ctrl + Shift + F11`):** Opens the tabbed multiplayer/DM suite (DM tools remain locked for non-DM players; DM direct shortcuts: `Ctrl + Shift + F7` Quests, `Ctrl + Shift + F12` Loot & Forge).
- **DM Tactical Controls (Host / DM):** `Ctrl + Shift + F8` toggles Spirit/FreeCam vs. Physical Avatar (`B` toggles Cenital Top-Down View in FreeCam; `Shift + Left Click` teleports in FreeCam or `Ctrl + Shift + Left Click` in Physical Avatar), `Ctrl + Shift + H` possesses targeted NPCs (`Tab` 1st/3rd person; `Esc` / `F8` / `Ctrl + Shift + H` releases), and `Ctrl + Shift + R` enters Tactical RTS Ghost Spawner (`Scroll` or `Q`/`E` rotates 15°; `Shift + Left Click` multi-spawns; `Right Click` / `Esc` cancels).
- **Multi-Channel Chat & Languages (`Y`):** Press `Y` to open chat (`Esc` to close; `Enter` outside chat remains DFU's `ActivateCursor` toggle; `Y` is suppressed while a Party Vote modal is active on top) across `/say`, `/p`, `/w`, `/dm`, `/ooc`, and `/roll`, with in-character Tamrielic language ciphers.
- **D20 Dice Tray:** Interactive animated D20 rolls and DM skill DC challenges.
- **Proximity Player Interaction (`F`):** Approach a party member and press `F` to inspect, whisper, trade, or revive them.
- **Downed State & Co-op Revives:** Dropping to 0 HP starts a 3-minute bleedout timer; teammates can heal, bandage, or apply potions to revive you.
- **Quest & Rest Consensus:** Quests, fast travel, and tavern rest trigger live party voting windows so everyone moves together.
- **Handheld Torches & Lanterns (`G` / `Shift + G`):** Toggle a first-person torch or lantern with `G`, or throw your lit light (`Shift + G` / `Alt + G`) down dark corridors with synced illumination and ground pickup.
- **Sitting & Crouch-Walk Poses (`X` / `/sit`):** Sit down anywhere or crouch-sneak with class/gender-accurate directional sprites visible to all teammates.
- **Synchronized Doors, Props & Loot:** Opening/bashing doors, placing *Decorator*/*Piece of Chalk* marks, riding mounts/dragons/ships, and looting chests/corpses synchronize across all players in real time.

> For the full breakdown of all controls, chat commands, all 8 DM Master Suite tabs, and all 73 bundled mods, read **[USER_MANUAL.md](USER_MANUAL.md)**.
