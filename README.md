<p align="center">
  <img src="docs/media/v18-header.jpg" alt="EM Community v1.8 — Esports Manager 2026 Mod" width="760">
</p>

<p align="center">
  <strong>A living CS2 media ecosystem inside Esports Manager 2026</strong><br>
  BepInEx 6 (IL2CPP) mod adding a native <strong>Community</strong> tab with CS2 Telegram-style channels (RETAKE NEWS, CS2 NEWS, CS3 NEWS, chopper:O), transfer insiders, analyst breakdowns, streamer takes, and interactive match cards.
</p>

<p align="center">
  <a href="../../releases"><img src="https://img.shields.io/badge/Release-v1.8.1-10b981?style=flat-square" alt="Release"></a>
  <a href="https://store.steampowered.com/"><img src="https://img.shields.io/badge/Game-Esports%20Manager%202026-1f6feb?style=flat-square" alt="Game"></a>
  <a href="https://github.com/BepInEx/BepInEx"><img src="https://img.shields.io/badge/BepInEx-6%20IL2CPP-6366f1?style=flat-square" alt="BepInEx 6 IL2CPP"></a>
  <a href="#configuration"><img src="https://img.shields.io/badge/Languages-EN%20%7C%20RU-6effb2?style=flat-square&labelColor=14171d" alt="Languages EN | RU"></a>
</p>

> [!NOTE]
> **Release `v1.8.1`:** Redesigned from the ground up with a native `iamgri`-styled **Community** sidebar tab, top header title/eyebrow sync, circular channel & author avatars, and a 3-pane CS2 Media Hub (plus v1.8.1 hotfix for opaque backdrop layering, zero `iamgri` font-size jumping, and preserved feed scroll position). Tested with `Esports Manager 2026`, `iamgri mod 3.0.0`, `Broadcast HUD 1.3.0`, and `bONE Better 2.0.4`. Back up your save files before updating an active career; if you hit any issue, attach your `BepInEx/LogOutput.log`.

---

## Visual Preview

| 3-Pane CS2 Media Hub | Rich Cards, KPI Stats & Native Sync |
| :---: | :---: |
| <img src="docs/media/v18-hub-preview.jpg" alt="EM Community v1.8 3-Pane Media Hub" width="420"> | <img src="docs/media/v18-cards-preview.jpg" alt="EM Community v1.8 Rich Cards & iamgri Sync" width="420"> |

---

## Features

- **38 CS2 Scene Voices with Embedded & EMSkin Portraits & Distinct Lenses**
  - **Insiders:** `OverDrive`, `harumi`, `KRL`, `NeL`, `Alejandro Gomis`, `DRAFT5`
  - **Analysts & Casters:** `SPUNJ`, `Pimp`, `Bleh`, `launders`, `YNk`, `kassad`, `Mauisnake`, `striker`, `Zeus`, `Marsel`, `Thorin`, `Freya`, `BanKs`, `Machine`, `Scrawny`, `Hawka`, `steel`
  - **Video Creators:** `voo`, `n0thing`
  - **Streamers & Players:** `StRoGo`, `m3wsu`, `Evelone`, `SHOKE`, `deko`, `chopper`, `fl0m`, `ohnePixel`, `Shadowkek`, `Mokrivskyi`
  - **Editorial Desks:** `HLTV`, `CS2 News`, `RETAKE NEWS`, `CS3NEWS`, `Dust2`
- **102 Community Story Angles & Balanced Editorial Reactions**
  - Dedicated match, transfer, Swiss stage, roster reshuffle, ranking, form streak, and season-opening commentary alternating between deep role/series breakdowns and watch-party community takes.
- **Dynamic Career Coverage Driven by Live Game Data**
  - **Transfer Market:** active negotiations, multi-club races, loan moves, transfer-listed players, agreed deals, and rumor follow-ups.
  - **Rosters & Coaching Staff:** starting five changes, roster breakups, coaching appointments/departures, player retirements, and coach/captain notes.
  - **Scout Desk:** expiring contracts and loans, long-term benching, and academy call-ups.
  - **Tournaments & Matches (Tier 1 / Major):** upsets, overtimes, BO3/BO5 reverse sweeps, carry watch, rematches, MVPs, Major Swiss stage runs, world rankings, 5–0 / 0–5 form streaks, **HLTV Top 20**, and annual role awards.
- **4 Dedicated CS2 Media Channels (`Community` / `Сообщество` Tab)**
  - **RETAKE NEWS** (`@retakenews`) — transfer insiders, negotiations, and analyst opinions.
  - **CS2 NEWS** (`@newcsgo`) — match reports, rankings, awards, and confirmed roster moves.
  - **CS3 NEWS** (`@cs3news`) — tournament brackets, Swiss runs, watch parties, and streamers.
  - **chopper:O** (`@chopperis`) — chopper's personal channel reacting to his own matches and roster changes.
- **3-Pane Editorial Media Hub (`PressRoom`)**
  - Native **Career** sidebar tab mounted right below **Talk** (`Разговор`) with a minimalist paper-plane outline icon, sampled `iamgri` idle/active colors, hover glow, unread counter pill, and synced top header title + eyebrow.
  - Pixel-baked antialiased circular channel & author avatars, SDF rounded cards with crisp hairline borders, centered broadcast KPI stat cards (bench days, Top 20 maps & K–D), live in-game player portraits for broadcast hosts (`StRoGo`, `m3wsu`), type-aware feed cards (inline scoreboards, transfer strips, Telegram quote blocks), auto-wrapping clickable `Player ↗` / `Team ↗` / `Tournament ↗` mention chips, responsive match box scores (**K–D**, **+/–**, **ADR**), and cross-channel story threads.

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
2. Download **`EM-Community-1.8.1.zip`** from [Releases](../../releases) and extract it into your game's root folder so the DLL is located at:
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

---

## Project Structure

```text
CS2Wire/
├── Plugin.cs                # BepInEx entry point, Harmony hooks, and main Tick() loop
├── WireEngine.cs            # Editorial engine: market, rosters, matches, rankings, awards, channel routing
├── CommunityChannel.cs      # Channel enum (All, RETAKE NEWS, CS2 NEWS, CS3 NEWS, chopper:O)
├── PressRoom.cs             # Shared theme, SDF sprite builders, editorial posters, KPI stat cards & portraits
├── PressRoom.Navigation.cs  # Native iamgri sidebar mounting (below Talk), icon glyph, and header title/eyebrow sync
├── PressRoom.Channels.cs    # 3-pane CS2 Media Hub: channel rail, feed cards, live reader & responsive box scores
├── CoreBridge.cs            # Read-only soft bridge to iamgri / EMSkinCore (theme, font, navigation, watchlist, awards)
├── WireStore.cs             # Atomic JSON career archive persistence and legacy migration
├── WireState.cs             # Career state model and deserialization normalization
├── AuthorProfiles.cs        # 38 contributor profiles, colors, initials, and embedded/EMSkin portrait slugs
└── *.cs                     # Immutable record models (Article, StoryCard, MatchReport, DealNote, etc.)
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
