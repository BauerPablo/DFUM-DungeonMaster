# DFUM: Dungeon Master — Player Quick Start Guide

Welcome, adventurer! This guide will get you connected to a **DFUM: Dungeon Master** cooperative session in just a few minutes.

---

## 🛠️ Step 1: Requirements

1. **DFUM Compiled Release:** Download the latest release ZIP (`DFUM-DungeonMaster-v1.1.1-TTRPG-Windows-x64.zip`) from the [GitHub Releases](https://github.com/BauerPablo/DFUM-DungeonMaster/releases) page and extract it.
   - The release includes the **44 pre-verified Tier 1 & Tier 2 community mods** inside `Daggerfall Unity_Data/StreamingAssets/Mods/` for automatic 1:1 parity (see [Docs/MOD_CREDITS.md](Docs/MOD_CREDITS.md)).
2. **Daggerfall Game Data:** Daggerfall's original game assets are free. Download the Daggerfall Game Files from [Daggerfall Workshop](https://www.dfworkshop.net/) and extract them into a folder (e.g. `C:\Games\Daggerfall`).

---

## 🎮 Step 2: First Launch

1. Launch `Daggerfall Unity.exe`.
2. On the first launch, point the setup wizard to your Daggerfall game data directory (`arena2`).
3. Ensure all bundled Tier 1 & Tier 2 mods are enabled in the Mods menu so your checksum matches the Host 1:1.

---

## 🌐 Step 3: Connecting to a Session (LAN & Radmin VPN)

DFUM supports peer-to-peer multiplayer over local LAN or virtual LAN (Radmin VPN):

### Option A: Via Radmin VPN (Recommended for Internet Play)
1. Download and install [Radmin VPN](https://www.radmin-vpn.com/) (free, no registration).
2. **Host:** Click **Network -> Create New Network**, set a name and password, and share them with your party.
3. **Clients:** Click **Network -> Join an existing network** using the Host's credentials.
4. **Clients:** Right-click the Host's computer name in Radmin VPN and click **Copy IP Address** (`26.x.x.x`).

### Option B: Via Local LAN (Same Wi-Fi / Router)
1. **Host:** Open Command Prompt (`cmd`), run `ipconfig`, and note your IPv4 Address (e.g. `192.168.1.X`).
2. **Clients:** Use that local IPv4 Address to connect.

### Pre-Game Lobby Steps:
1. On the Daggerfall title screen, click **`MULTIPLAYER LOBBY`**.
2. **Host:** Open the **`HOST`** tab, confirm your IP/Port (`7777`), and start hosting.
3. **Clients:** Open the **`JOIN`** tab, enter the Host's IP and Port (`7777`), and connect.
4. In the **`LOBBY`** tab:
   - Wait a moment for the automatic SHA-256 **Mod Catcher** to verify 1:1 mod parity (`Mods: OK`).
   - Choose **`NEW CHARACTER`** or **`LOAD CHARACTER`** to select your adventurer.
   - Click **`MARK AS READY`**.
5. Once every player shows `[READY]`, the Host clicks **`LOAD PARTY GAME (DM)`** / **`START NEW GAME (DM)`** to launch everyone into the 3D world together.

---

## ⚔️ Player Controls & Co-op Features

- **TTRPG Master Suite (`Ctrl + F11`):** Opens the tabbed multiplayer/DM suite (DM tools remain locked for non-DM players).
- **Multi-Channel Chat & Languages:** Chat across `/say`, `/p`, `/w`, `/dm`, `/ooc`, and `/roll`, with in-character Tamrielic language ciphers.
- **D20 Dice Tray:** Interactive animated D20 rolls and DM skill DC challenges.
- **Proximity Player Interaction (`F`):** Approach a party member and press `F` to inspect, whisper, trade, or assist them.
- **Downed State & Co-op Revives:** Dropping to 0 HP starts a 3-minute bleedout timer; teammates can heal, bandage, or apply potions to revive you.
- **Quest & Rest Consensus:** Quests, fast travel, and tavern rest trigger live party voting windows so everyone moves together.
- **Synchronized Doors & Loot:** Opening/bashing doors and looting chests/corpses synchronize across all players in real time.
