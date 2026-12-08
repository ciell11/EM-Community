<p align="center">
  <img src="docs/media/banner.jpg" alt="EM Community — Esports Manager 2026 Mod" width="100%">
</p>

<h1 align="center">EM Community</h1>

<p align="center">
  <strong>A living CS2 media ecosystem inside Esports Manager 2026</strong><br>
  BepInEx 6 (IL2CPP) mod turning your career inbox into a dynamic feed of transfer rumors, insider reports, analyst breakdowns, streamer takes, and an interactive news archive.
</p>

<p align="center">
  <a href="../../releases"><img src="https://img.shields.io/badge/Release-v1.0.0-1f6feb?style=flat-square" alt="Release"></a>
  <a href="https://store.steampowered.com/"><img src="https://img.shields.io/badge/Game-Esports%20Manager%202026-2ea043?style=flat-square" alt="Game"></a>
  <a href="https://github.com/BepInEx/BepInEx"><img src="https://img.shields.io/badge/BepInEx-6%20IL2CPP-512bd4?style=flat-square" alt="BepInEx 6 IL2CPP"></a>
  <a href="#configuration"><img src="https://img.shields.io/badge/Languages-EN%20%7C%20RU-orange?style=flat-square" alt="Languages EN | RU"></a>
</p>

> [!WARNING]
> **Early Release (`v1.0.0`):** This build has been audited and bug-fixed at the code level, but **has not been extensively playtested in long careers**, so **bugs may still occur**. Back up your save files before installing on an active career. If you run into an issue, please open an Issue and attach your `BepInEx/LogOutput.log`.

---

## Visual Preview

> *Concept previews illustrating the Inbox story cards and the EM Community archive UI.*

| Inbox Story Card | EM Community Archive & Box Score |
| :---: | :---: |
| ![Inbox Story Card Preview](docs/media/preview-inbox.jpg) | ![EM Community Archive Preview](docs/media/preview-archive.jpg) |

---

## Features

- **20+ CS2 Scene Voices with Embedded Portraits & Distinct Lenses**
  - **Insiders:** `OverDrive`, `harumi`, `KRL`, `NeL`, `Alejandro Gomis`, `DRAFT5`
  - **Analysts & Casters:** `SPUNJ`, `Pimp`, `Bleh`, `launders`, `YNk`, `kassad`, `Mauisnake`, `striker`
  - **Streamers & Players:** `StRoGo`, `m3wsu`, `SHOKE`, `deko`, `chopper`, `fl0m`, `ohnePixel`
  - **Editorial Desks:** `HLTV`, `CS2 News`, `RETAKE NEWS`, `Dust2`
- **Dynamic Career Coverage Driven by Live Game Data**
  - **Transfer Market:** active negotiations, multi-club races, loan moves, transfer-listed players, agreed deals, and rumor follow-ups.
  - **Rosters & Coaching Staff:** starting five changes, roster breakups, coaching appointments/departures, player retirements, and coach/captain notes.
  - **Scout Desk:** expiring contracts and loans, long-term benching, and academy call-ups.
  - **Tournaments & Matches (Tier 1 / Major):** upsets, overtimes, BO3/BO5 reverse sweeps, MVPs, Major Swiss stage runs, world rankings, 5–0 / 0–5 form streaks, **HLTV Top 20**, and annual role awards.
  - **2026 Historical Timeline (optional):** real-scene archive notes and native `AiDealSettlement` attempts for historical FaZe / s1mple / EliGE moves on `01.01.2026` starts.
- **In-Game `EM Community` Press Room & Inbox Story Cards**
  - Visual story cards inside emails with player/team/coach/tournament portraits and clickable links to in-game profiles.
  - Full series box scores (**K–D**, **+/–**, **ADR**) accessible directly from match emails and the archive.
  - Filters (`All`, `My club`, `Events`, `Market`, `Awards`), search by player/team/author, and story timelines.

---

## Mod Compatibility

| Mod / Environment | Status | Details |
| :--- | :--- | :--- |
| **BepInEx 6 (Unity IL2CPP)** | Required | Core mod loader required to run `CS2Wire.dll`. |
| **Vanilla Esports Manager 2026** | Supported | Works standalone out of the box using the vanilla `InboxWindow`. |
| **iamgri / EMSkin (`com.gri.emskin`)** | Integrated (`SoftDependency`) | Automatically detected via a read-only bridge (`CoreBridge` -> `EMSkin` / `EMSkinCore`). Syncs theme colors, fonts, `iamgri` Inbox layout, clickable navigation (`Player`, `Team`, `Tournament`, `Staff`), `Watchlist`, and `YearAwards`. |
| **bONE Better (`local.iamgri.better`)** | Compatible (`SoftDependency`) | Declared as a soft dependency for clean load ordering; no file conflicts. |

---

## Installation

1. Install **BepInEx 6 (Unity IL2CPP)** for *Esports Manager 2026*.
2. Download **`EM-Community-1.0.zip`** from [Releases](../../releases) and extract it into your game's root folder so the DLL is located at:
   ```text
   Esports Manager 2026/
   └── BepInEx/
       └── plugins/
           └── CS2Wire.dll
   ```
3. Launch the game. Career news archives are stored in `BepInEx/config/CS2Wire/careers-v03/` (the internal plugin ID `local.cs2wire` is preserved for full compatibility with existing configs and saves).

---

## Configuration

On first launch, a config file is generated at `BepInEx/config/local.cs2wire.cfg`:

| Section | Key | Default | Description |
| :--- | :--- | :--- | :--- |
| `Interface` | `Language` | `Auto` | `Auto` (follows game locale), `EN`, or `RU` |
| `Career` | `HistoricalFaZeMoves2026` | `true` | Attempts historical FaZe moves via native AI settlement on `01.01.2026` career starts |

---

## Project Structure

```text
CS2Wire/
├── Plugin.cs          # BepInEx entry point, Harmony hooks, and main Tick() loop
├── WireEngine.cs      # Editorial engine: market, rosters, matches, rankings, awards, mail delivery
├── PressRoom.cs       # In-game UI: Inbox story cards, EM Community archive window, box scores
├── CoreBridge.cs      # Read-only soft bridge to iamgri / EMSkinCore (theme, navigation, watchlist, awards)
├── WireStore.cs       # Atomic JSON career archive persistence and legacy migration
├── WireState.cs       # Career state model and deserialization normalization
├── AuthorProfiles.cs  # Contributor registry, colors, initials, and embedded portrait slugs
└── *.cs               # Immutable record models (Article, StoryCard, MatchReport, DealNote, etc.)
```

---

## Building from Source

Requirements: **.NET 6.0 SDK** (or newer with C# 12 support) and a local *Esports Manager 2026* installation with **BepInEx 6 IL2CPP** (`BepInEx/core` and `BepInEx/interop` assemblies).

1. Update `<HintPath>` entries in [`CS2Wire.csproj`](CS2Wire.csproj) if your game is installed in a different directory.
2. Build in Release configuration:
   ```bash
   dotnet build CS2Wire.csproj -c Release
   ```
3. The compiled plugin will be output to `bin/Release/net6.0/CS2Wire.dll`.

---

## Changelog

See [`CHANGELOG.md`](CHANGELOG.md) for the full list of fixes and changes.
