# Changelog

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
