# Changelog

## 1.8.1 — Community Hub Hotfix & Polish

### Bug Fixes & Polish
- **Eliminated `iamgri` Font Jumping (`CoreBridge.cs`, `PressRoom.cs`):**
  - Named Community `TMP_Text` nodes `"EMText · GridLabel"` to honor `iamgri`'s built-in `SkipObjectsNamed = GridLabel, BarLabel` opt-out, preventing `iamgri`'s periodic `SizeMultiplier = 0.85` font sweep from shrinking/jumping labels half a second after rendering.
  - Resolved both `Inter` Regular (`CoreBridge.Font`) and `Inter SemiBold / Bold` (`CoreBridge.BoldFont`) directly from `iamgri` UI scopes and loaded font assets so bold headings render in native `SemiBold`/`Bold` weight from frame 0 with zero fake-bold flashing.
- **Fixed Layer Bleed Behind Community Hub (`PressRoom.Channels.cs`):**
  - Computed the exact bottom edge of `HeaderTop` in host canvas coordinates and stretched the opaque `_pageBg` backdrop across 100% of the content region from `EMSidebar` to the right edge and `HeaderTop` bottom to screen bottom, preventing underlying native/`iamgri` card borders from peeking above the 3 Community panes.
- **Preserved Feed Scroll Position (`PressRoom.Channels.cs`):**
  - Saved and restored pixel-exact feed scroll position (`anchoredPosition.y` + `verticalNormalizedPosition`) when opening posts, clicking through multiple stories, loading older batches, or returning from match box scores — no more jumping back to the top of the feed.
  - Reset scroll cleanly only when switching channels, changing topic/unread filters, or running a new search; reset the reader pane scroll automatically when opening a different post.
- **Channel Rail Badge Alignment (`PressRoom.Channels.cs`):**
  - Fixed `RefreshRailBadges()` right-alignment and label width when unread counters grow from 1–2 digits to `99+`.

## 1.8.0 — Redesigned CS2 Community Hub & Channels

### New Features & UI Overhaul
- **Dedicated `Community` / `Сообщество` Career Tab:** All CS2 news, transfer insiders, analyst breakdowns, watch parties, and chopper's personal notes now live in a dedicated **Community** tab mounted natively in the **Career** sidebar right below **Talk** (`Разговор`), keeping your career Mail clean while preserving older inbox history.
- **Native `iamgri mod` Sidebar & Header Integration (`PressRoom.Navigation.cs`):**
  - Matches `iamgri`'s exact dark glassmorphism palette, sampled idle label/icon colors, player accent color (`ButtonSkin.Accent`), minimalist paper-plane outline icon, hover glow/fade animations (`UiClicks.OnHover`), and dynamic unread badge pill — with guaranteed bottom clearance above **Settings** and zero vertical `localScale.y` distortion.
  - Updates both the main top header title (`Сообщество` / `Community`) and the `iamgri` eyebrow (`<CLUB> · <ACTIVE CHANNEL>`) while browsing, restoring both cleanly on exit.
  - Closes automatically when navigating to any native or custom `iamgri` screen (`Home`, `Mail`, `Talk`, `Club`, `CSTV`, `Crest`, etc.).
- **Redesigned 3-Pane CS2 Media Hub (`PressRoom.Channels.cs`):**
  - **Left Channel Rail:** Official channels with pixel-baked antialiased **circular avatars** (zero Unity stencil mask glitches / zero square avatars), unread badges, quick topic filters (`All`, `Transfers`, `Matches`, `Takes`, `Rosters`), `Unread only` toggle, and `Mark read`.
    - **RETAKE NEWS** (`@retakenews`) — transfer insiders, rumours, and analyst takes.
    - **CS2 NEWS** (`@newcsgo`) — match reports, rankings, awards, and confirmed roster moves.
    - **CS3 NEWS** (`@cs3news`) — tournament brackets, Swiss runs, watch parties, and streamers.
    - **chopper:O** (`@chopperis`) — chopper's personal channel with post-match & lineup notes (linked directly into match story threads).
  - **Center Rich Media Feed:** Type-aware CS2 Telegram-style cards with channel avatars, auto-fit non-truncating rubric & status pills (`ИНСАЙД`, `СОГЛАСОВАНО`, `ОФИЦИАЛЬНО`, `АРЕНДА`, `МАТЧ`, `АПСЕТ`, `МНЕНИЕ`, `CHOPPER`), inline mini-scoreboards, RETAKE transfer strips, and circular-avatar quote callouts, plus search and smooth incremental loading.
  - **Right Live Editorial Reader:** Always-visible reading pane alongside the feed (with responsive 2-pane fallback on narrow screens), featuring full SDF rounded editorial covers, broadcast KPI stat cards (for bench days, HLTV Top 20 maps & K–D), live in-game player portraits for broadcast hosts (`StRoGo`, `m3wsu`), Telegram-style speaker quote cards, auto-wrapping clickable mention chips (`Player ↗`, `Team ↗`, `Tournament ↗`), inline responsive match box scores, and cross-channel story threads.
- **Expanded Contributor Dispatches:** Added `DrivePriority`, `DriveTake` (26 angles with rotating takes), and `ContributorDispatch` across `OverDrive`, `m3wsu`, `StRoGo`, `Evelone`, `SPUNJ`, `n0thing`, `Machine`, `Scrawny`, `Hawka`, `BanKs`, `Freya`, `Thorin`, `Pimp`, `SHOKE`, `Shadowkek`, `ohnePixel`, `fl0m`, `Mokrivskyi`, `voo`, `Zeus`, and `steel`.

### Bug Fixes & Stability (v1.8 Audit)
- Fixed `WireState.Normalize()` missing `Article.EditorialQuote` normalization on legacy v1.0 / v1.2 saves.
- Fixed `WireEngine.ContributorDispatch()` calling `angle.Split(...)` prior to null check and added null guards to `WireEngine.ChannelOf()` and `PublishChopperMatch()`.
- Populated `EditorialQuote` on fallback opinion reactions in `CommunityReplies()` and fixed `RenderEditorialCover()` dangling separator and empty lower-left block when no quote was present.
- Linked `PublishChopperMatch()` posts into the corresponding `match:<id>` story thread.
- Replaced Unity stencil `Mask` inside `RectMask2D` scroll views with CPU pixel-baked antialiased circular `Texture2D` avatars (fixing square avatar artifacts) and tracked all generated SDF sprites & textures for clean destruction in `PressRoom.Dispose()`.
- Fixed `CoreBridge.Font()` falling back to OS Arial when opening Community before visiting Mail (now resolves `iamgri`'s UI font directly from `SidebarRoot` / `HeaderTop`), eliminating layout/font jumping across screens, and added dynamic `HeaderTop` height detection + host-size tracking in `OpenChannels()` / `TickChannels()`.
- Fixed reader headline right-edge clipping by replacing auto-sized titles with consistent wrapped `20.5f` typography and forced TMP mesh measurement, widened transfer/rubric pills (`СОГЛАСОВАНО`, etc.) so badges never ellipsis-truncate, and improved `PostPreview()` to skip single-club header lines.
- Fixed `BroadcastPoster` (`StRoGo × m3wsu`) to load real in-game `DataPlayer` portraits via `ImageLoaderType.PLAYER` (with clickable profile links) and removed the `UsesHostHead` override that forced floating head cutouts over `bodies\WW__StRoGo.jpg`.
- Fixed `LineupPoster` stat tiles (bench days, HLTV Top 20 maps & K–D) to render bold centered broadcast KPI cards instead of empty portrait frames, and fixed `TournamentLink()` populating an empty label (`[ ↗ ]`) under `MENTIONED IN POST`.
- Fixed remaining legacy `"em wire"` log prefixes to `"EM Community"`.
- Verified live game launch alongside `iamgri mod 3.0.0`, `Broadcast HUD 1.3.0`, and `bONE Better 2.0.4` with zero EM Community warnings or errors.

## 1.2.0 — Community Edition & Polish

### New Features
- Expanded the voice roster from 23 to **38 CS2 scene profiles**, adding `Zeus`, `Marsel`, `Thorin`, `Evelone`, `CS3NEWS`, `Freya`, `BanKs`, `Machine`, `Scrawny`, `Hawka`, `steel`, `voo`, `n0thing`, `Shadowkek`, and `Mokrivskyi`, plus the new `"creator"` sender role (*Video breakdown* / *Видеоразбор*).
- Added **102 bilingual community story cues** (`CommunityCopy`) covering matches, transfer market moves, Swiss runs, career openings, roster changes, rankings, form streaks, and career milestones, including `StRoGo` and `Evelone` watch-party takes.
- Added specialized editorial systems: `AddMarketPerspectives` (`Marsel`, `Zeus`, `Thorin`, `StRoGo`), `MarketHeadline` / `MarketLedger`, `SeriesVoice` (carry watch, rematches, deciders, historical & damage lenses), `SwissVoice`, `MatchEditorial`, `RosterEditorial`, and `CoverOpeningEdition`.
- Added dedicated **Market** and **Discussion** Inbox story cards in `PressRoom`, plus masked `EMSkin` Face Megapack portrait support (`heads/` and `bodies/`).

### Bug Fixes & Stability (v1.2 Audit)
- **Balanced reaction routing:** Fixed `TryCommunityEdition` shadowing `AddMarketPerspectives`, `SeriesVoice`, `SwissVoice`, `MarketReaction`, and dedicated `club-deal:` / `pause:` / `retired:` / `winner:` / `scout:` breakdowns; all 36 active contributors now rotate fairly.
- **Context-accurate commentary:** Fixed `PitchBeat` and `VoiceTake` so retirements, roster breakups, coaching changes, and Coach of the Year awards are handled by appropriate voices instead of off-topic gameplay/replay lines.
- **Eliminated duplicate reactions:** Prevented `CommunityReplies` from double-reacting to `awards:` (`:take:`) and Tier 1 `winner:` (`stream:final:`) stories, and fixed Coach of the Year pitch subject/priority.
- **Live market validation:** Prevented stale "negotiations in talks" reactions when a player has already transferred or retired during market cooldown, fixed false `From → To` arrows on contract renewals and collapsed talks, and separated `"retired"` / `"free-agent"` close states from `"closed"`.
- **Portrait fallback & caching:** Restored all 20 embedded PNG portraits (including `StRoGo` and `m3wsu`) as automatic fallbacks when `EMSkin` Face Megapack is not installed, split `head` vs `body` texture cache keys for `StRoGo`, removed dead `chopper.p.png` handling, and fixed duplicate `MS` mark (`Marsel` → `MR`).
- **UI polish (`PressRoom`):** Added `"creator"` role label in `AuthorRail`, enabled multi-line auto-sized title wrapping + `AuthorRail` on `DiscussionPoster`, removed duplicate body headers, fixed `↗` icon overlap on `MarketPoster` / `DiscussionPoster` tiles, and restored tournament names on `SwissPoster` reaction headers.
- **Save compatibility & null-safety:** Extended `WireState.Normalize()` to normalize `CommunityAngle`, `BoxScore.Result`, `MatchEditorial`, and `RosterEditorial` when loading v1.0 or malformed saves; resolved `chopper` (`player`) sender IDs inside `TryCommunityEdition`.
- **Pitch logic & localization:** Fixed `match-50` map count check, `match-low-adr` zero-ADR guard, `match-tied-frags` zero-kill guard & tied-player list, full-DB lookup for `match-age`/`igl`/`awp`, `market-crowded` starter check, `roster-sixth` 5-starter check, labeled bare numbers/nicks, preserved uppercase CS acronyms (`BO3`/`BO5`/`MVP`/`ADR`/`AWP`/`IGL`) in English watch-party lines, fixed Russian pluralization (`год`/`года`/`лет`, `игрок`/`игрока`/`игроков`) and `PlayerMainRole.None` phrasing, prioritized real events over `CoverOpeningEdition`, and guarded opening-mail resets on long-career rollbacks.
- Verified **0 broken interop references** against the latest *Esports Manager 2026* update (`2026-12-09`).

## 1.0.0 — EM Community

> **Note:** Early public release — the codebase has been audited and bug-fixed, but long-term in-game playtesting is still limited, so bugs may occur.

### Branding & Compatibility
- Rebranded the mod to **EM Community 1.0** (Inbox button, archive header, story cards, and log messages).
- Preserved the internal plugin GUID (`local.cs2wire`) and assembly name (`CS2Wire.dll`) for full backward compatibility with existing configs and career archives.
- Maintained soft-dependency integration with **EMSkin** (`com.gri.emskin`) and load-order compatibility with **bONE Better** (`local.iamgri.better`), while working standalone in the vanilla Inbox.

### Stability & Data Safety
- Fixed a native IL2CPP use-after-free in `CoreBridge.SelectedEmail` by resolving the active `DataEmail` from live `DataEmails.Emails` instead of wrapping a cached pointer.
- Added career identity tracking (`StartDay`, `WorldSeed`) in `WireState` so starting a new career in a reused save slot cleanly resets the news archive while migrating existing saves seamlessly.
- Fixed save rollback handling in `WireEngine.SetDate` to prune rolled-back `CalendarNotes` (`archive:`, `broadcast:`, `spotlight:`) and recompute pending mail state.
- Hardened `WireStore.Open`, `Flush`, and `ImportStatements` against `IOException`/`UnauthorizedAccessException`, corrupt JSON archives, and leftover `.tmp` files; added retry backoff and store flush on `Unload()` / returning to menu.
- Added `WireState.Normalize()` and null guards across `WireEngine` and `PressRoom`.
- Wrapped all reflection calls (`CoreBridge`, `PlayerOfYearEngine.IsPlaceAnnounced`) in `try/catch` with one-shot warning logs.
- Switched `_epoch` reads to `Volatile.Read` and captured `SeriesSnapshot` eagerly in `MatchRecorded` instead of queueing live IL2CPP `DataMatch` references across frames.
- Added a 15-second poll backoff in `CoreBridge.Poll` when `EMSkin` is not installed.

### Gameplay, Coverage & Interop Fixes
- Fixed `Plugin.MatchRecorded` dropping non-playoff `TournamentType.Major` matches (Swiss / group stages).
- Fixed `Plugin.BeforeRosterRelease` triggering on staff contracts instead of players only.
- Fixed `Plugin.StageRecorded` processing technical forfeit matches (`ByTechicalIssue`).
- Added `[Flags]` enum support for `PlayerMainRole` (including hybrid `AWPer / Rifler` roles) and `TypeMatch`.
- Added `StaffDisplayName()` fallback (`Name + Surname`) when `DataStaff.Nick` is empty so Coach of the Year awards and coaching news are not dropped.
- Fixed `WireEngine.TimelineClub` matching for multi-word club names such as `Team Liquid` with full database fallback.
- Fixed `AdvanceSpotlightIndex` / `EnsureSpotlightComplete` so spotlight players and historical moves are indexed before the first snapshot.
- Fixed `PublishClubActions` expiration for future-dated transfers using `DealNote.EffectiveDay`.
- Fixed `ReadSeries` overtime detection (Map 1 / BO1, loser-won OT maps, `Dust2` naming) and added BO5 reverse-sweep detection.
- Fixed `Rankings` setting `MyClub = false` on user club rank changes and extended the 60-day `form:` cooldown to all teams featured on the card.
- Fixed `CoverMarket` pricelist candidate selection priority, missing Russian spacing, and raw `MainRole.ToString()` formatting.
- Fixed `CoreBridge.PublishedAwards` to accept December award emails matching the award year.
- Fixed `DisplayDate` / `DateShort` bounds checks to prevent `01.01.0001` formatting.
- Fixed `RemoveRetiredDigest` to remove legacy `weekly:` digest entries from `State.Feed` and removed the redundant double flush in `WireEngine.Flush`.
- Added 8 missing contributor entries to `AuthorProfiles` (`fl0m`, `kassad`, `launders`, `Mauisnake`, `ohnePixel`, `SPUNJ`, `striker`, `YNk`).

### UI & Resources (`PressRoom`)
- Fixed `Texture2D` leak for `_authorPortraits` on `Dispose()` and stopped caching `null` on transient `IOException`.
- Replaced fragile exact-equality viewport restoration with delta-based `_listDelta` / `_storyAppliedDelta`.
- Updated `RefreshStoryCard` to react to language changes and viewport height changes, with adaptive widths for `Tournament ↗` and `Full match stats` buttons.
- Fixed `Reader` story timeline to render a 16-entry sliding window centered on the current article.
- Fixed `InputField` placeholder ordering, `Build()` scale clamp when layout has not initialized, `Portrait()` handling for `"tournament"` (`ImageLoaderType.TOURNAMENT`), and Cyrillic font checks with cross-platform OS font fallbacks.
