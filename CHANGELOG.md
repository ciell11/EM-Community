# Changelog

## 1.0.0 — EM Community

> **Примечание:** ранний публичный релиз — проведена полная ревизия и исправление найденных багов в коде, но длительное игровое тестирование ещё не проводилось, поэтому возможны ошибки.

### Брендинг и совместимость
- Мод переименован в **EM Community 1.0** (кнопка в игровой почте, заголовок архива, карточки-постеры и логи).
- Внутренний идентификатор плагина (`local.cs2wire`) и имя сборки (`CS2Wire.dll`) сохранены для полной совместимости с существующими настройками и архивами карьер.

### Стабильность и сохранность данных
- Исправлен Use-After-Free в `CoreBridge.SelectedEmail`: выбранное письмо ищется в живом списке `DataEmails.Emails` по `Pointer`.
- Добавлена идентификация карьеры (`StartDay`, `WorldSeed`) в `WireState`, чтобы новая карьера в том же слоте не смешивалась со старым архивом, а старые сохранения мягко мигрировались.
- Исправлен откат сейва в `WireEngine.SetDate`: очищаются откаченные записи `CalendarNotes` (`archive:`, `broadcast:`, `spotlight:`) и пересчитывается `_pendingMail`.
- Усилена защита `WireStore.Open`, `Flush` и `ImportStatements` от `IOException`/`UnauthorizedAccessException`, битых JSON и `.tmp`-остатков; добавлен retry backoff и сохранение архива на `Unload()` / возврате в меню.
- Добавлена `WireState.Normalize()` и null-защиты в `WireEngine` и `PressRoom`.
- Все вызовы рефлексии (`CoreBridge`, `PlayerOfYearEngine.IsPlaceAnnounced`) обёрнуты в `try/catch`.
- Чтение `_epoch` переведено на `Volatile.Read`, детали матча (`SeriesSnapshot`) снимаются сразу в `MatchRecorded` без хранения живой IL2CPP-ссылки `DataMatch` между кадрами.
- Замедлен опрос `CoreBridge.Poll` до 15 секунд при отсутствии `EMSkin`.

### Геймплей, новости и интеграция с игрой
- Исправлена фильтрация `Plugin.MatchRecorded`: групповые/швейцарские матчи `TournamentType.Major` больше не теряются.
- Исправлены `Plugin.BeforeRosterRelease` (фильтрация только `DataPlayer`) и `Plugin.StageRecorded` (пропуск `ByTechicalIssue`).
- Добавлена корректная работа с `[Flags]`-перечислениями `PlayerMainRole` (включая гибрид `AWPer / Rifler`) и `TypeMatch`.
- Добавлен `StaffDisplayName()` с fallback на `Name + Surname` при пустом `DataStaff.Nick` (для награды «Тренер года» и новостей о штабе).
- Исправлены поиск клубов вида `Team Liquid` в `TimelineClub`, индексация spotlight (`EnsureSpotlightComplete`), срок жизни будущих трансферов (`DealNote.EffectiveDay`), овертаймы и BO5-камбэки в `ReadSeries`, флаг `MyClub` и 60-дневный кулдаун серий в `Rankings`, приоритет выбора на трансферном листе, декабрьские письма наград в `PublishedAwards`, форматирование `DisplayDate`/`DateShort`, очистка устаревших `weekly:`-дайджестов и добавлены 8 недостающих профилей в `AuthorProfiles`.

### UI и ресурсы (`PressRoom`)
- Исправлена утечка `Texture2D` в `_authorPortraits` и кэширование `null` при временных `IOException`.
- Восстановление вьюпортов переведено на дельты; `RefreshStoryCard` реагирует на смену языка и высоты окна, кнопки адаптируют ширину.
- Хронология в `Reader` переведена на скользящее окно из 16 записей вокруг текущей.
- Исправлены `InputField` placeholder, масштаб `Build()`, загрузка портретов `"tournament"` (`ImageLoaderType.TOURNAMENT`) и проверка кириллических шрифтов с кроссплатформенным fallback.
