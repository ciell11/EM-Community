using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;

namespace CS2Wire;

internal sealed class WireEngine
{
	private sealed record Pitch(string Id, string Subject, string Fact, int Priority = 3);

	private sealed record HistoricalMove(string Key, string Nick, string Destination, int Month, int Day, bool Loan, string ExpectedOrigin = "");

	private sealed record MarketLead(DataPlayer Player, DataTeam Buyer, string Stage, bool Loan, int Round, int Months, int EffectiveDay, int Fee);

	private sealed record MarketTake(string Title, string Body, string Voice, string Kind, string Rubric);

	private static readonly Contributor[] CommunityGuests;

	private static readonly MethodInfo Announced = typeof(PlayerOfYearEngine).GetMethod("IsPlaceAnnounced", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

	private static bool _announcedWarned;

	private static readonly Contributor[] Contributors;

	private static readonly HistoricalMove[] FaZeTimeline;

	private static readonly string[] ScoutVoices;

	private readonly Dictionary<string, string> _spotlight = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	private int _spotlightCursor;

	private bool _spotlightComplete;

	private static readonly HashSet<string> SpotlightNames;

	private readonly WireStore _store;

	private int _day;

	private bool _baseline;

	private bool _pendingMail;

	private bool _retiredDigestChecked;

	private int _rankingDay = -1;

	private Il2CppSystem.Collections.Generic.List<DataTeam> _ranking;

	internal WireState State => _store.State;

	internal int Revision { get; private set; }

	internal string Club => GlobalValues.TeamId ?? "";

	internal string ClubName => GlobalValues.DataTeam?.Name ?? Plugin.L("Club", "Клуб");

	private static string RuYears(int n)
	{
		int abs = Math.Abs(n) % 100;
		int last = abs % 10;
		if (abs >= 11 && abs <= 14)
		{
			return $"{n} лет";
		}
		return last switch
		{
			1 => $"{n} год",
			2 or 3 or 4 => $"{n} года",
			_ => $"{n} лет",
		};
	}

	private static string RuPlayers(int n)
	{
		int abs = Math.Abs(n) % 100;
		int last = abs % 10;
		if (abs >= 11 && abs <= 14)
		{
			return $"{n} игроков";
		}
		return last switch
		{
			1 => $"{n} игрок",
			2 or 3 or 4 => $"{n} игрока",
			_ => $"{n} игроков",
		};
	}

	private static string LowerLead(string text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return "";
		}
		if (text.Length >= 2 && char.IsUpper(text[0]) && char.IsLower(text[1]))
		{
			return char.ToLowerInvariant(text[0]) + text.Substring(1);
		}
		return text;
	}

	private bool TryCommunityEdition(Article topic, DataTeam team)
	{
		Pitch[] array = Pitches(topic, team).Where(p => CommunityCopy.Catalog.ContainsKey(p.Id)).ToArray();
		if (array.Length == 0)
		{
			return false;
		}
		Article[] recent = State.Feed.Where(a =>
		{
			int age = _day - a.Day;
			return age >= 0 && age <= 42 && !string.IsNullOrEmpty(a.CommunityAngle);
		}).ToArray();
		Pitch pitch = array
			.Where(p => !recent.Any(a => a.CommunityAngle == p.Id && a.ReportTeam == topic.ReportTeam))
			.OrderBy(p => recent.Count(a => a.CommunityAngle == p.Id))
			.ThenByDescending(p => p.Priority)
			.FirstOrDefault();
		if (pitch == null)
		{
			return false;
		}
		CommunityCue cue = CommunityCopy.Catalog[pitch.Id];
		EditorialBeat beat = PitchBeat(pitch.Id);
		string topicAuthor = BylineFor(topic);
		List<Contributor> pool = Contributors
			.Where(author => author.Name != topicAuthor && author.Beats.Contains(beat))
			.ToList();
		if (cue.HasWatchParty)
		{
			foreach (Contributor wp in Contributors.Where(c => c.Name != topicAuthor && (c.Name == "StRoGo" || c.Name == "Evelone")))
			{
				if (!pool.Contains(wp))
				{
					pool.Add(wp);
				}
			}
		}
		bool watchPartyDue = cue.HasWatchParty && !recent.Any(a => (a.SenderId == "StRoGo" || a.SenderId == "Evelone") && _day - a.Day < 14);
		Contributor contributor = pool
			.OrderBy(c => recent.Count(a => a.SenderId == c.Name))
			.ThenByDescending(c => watchPartyDue && (c.Name == "StRoGo" || c.Name == "Evelone"))
			.ThenBy(c => State.Feed.Count(a => a.SenderId == c.Name && _day - a.Day >= 0 && _day - a.Day < 21))
			.FirstOrDefault() ?? PickContributor(beat, topicAuthor);
		if ((pitch.Id == "market-fit" || pitch.Id == "market-crowded") && topicAuthor != "OverDrive" && !recent.Any(a => a.SenderId == "OverDrive" && _day - a.Day < 14))
		{
			contributor = Contributors.First(author => author.Name == "OverDrive");
		}
		else if ((pitch.Id == "roster-sixth" || pitch.Id == "match-sweep2") && topicAuthor != "RETAKE NEWS" && !recent.Any(a => a.SenderId == "RETAKE NEWS" && _day - a.Day < 14))
		{
			contributor = Contributors.First(author => author.Name == "RETAKE NEWS");
		}
		string title = pitch.Subject + " · " + Plugin.L(cue.English, cue.Russian);
		string take = VoiceTake(contributor, cue, pitch.Id);
		string body = pitch.Fact + "\n\n" + take;
		CardFigure[] figures = (topic.Card?.Figures ?? Array.Empty<CardFigure>()).Where(f => f != null).Take(5).ToArray();
		if (figures.Length == 0 && team != null)
		{
			figures = new CardFigure[1] { ClubFigure(team, Plugin.L("Club", "Клуб")) };
		}
		string senderKind = contributor.Kind;
		string senderId = contributor.Name;
		string byline = contributor.Name;
		if (senderKind == "player")
		{
			DataPlayer realPlayer = SpotlightPlayer(contributor.Name);
			if (realPlayer != null)
			{
				senderId = realPlayer.Id;
				byline = realPlayer.Nick ?? contributor.Name;
			}
			else
			{
				KeyValuePair<string, PlayerSnapshot> snap = State.Players.FirstOrDefault(p => p.Value?.Name != null && p.Value.Name.Equals(contributor.Name, StringComparison.OrdinalIgnoreCase));
				if (snap.Key != null)
				{
					senderId = snap.Key;
					byline = snap.Value.Name;
				}
				else
				{
					senderKind = "streamer";
				}
			}
		}
		string label = senderKind switch
		{
			"streamer" => Plugin.L("WATCH PARTY", "РЕАКЦИЯ В ЭФИРЕ"),
			"media" => Plugin.L("EDITORIAL", "ИЗ РЕДАКЦИИ"),
			"creator" => Plugin.L("REPLAY REVIEW", "РАЗБОР ПОВТОРА"),
			"insider" => Plugin.L("MARKET TAKE", "МНЕНИЕ О СДЕЛКЕ"),
			"player" => Plugin.L("PLAYER TAKE", "МНЕНИЕ ИГРОКА"),
			_ => Plugin.L("DESK TAKE", "СЛОВО АНАЛИТИКУ"),
		};
		return Add(new Article("reaction:" + topic.Key, _day, Desk.Community, NewsSource.CS2News, title, body, topic.MyClub, 3, PendingMail: true, senderKind, senderId, Outgoing: false, Direct: false, topic.ReportTeam, new StoryCard(label, pitch.Subject, title, figures), TopicKey(topic), -1, byline, "opinion", topic.TournamentId ?? "", null, null, pitch.Id));
	}

	private static EditorialBeat PitchBeat(string id)
	{
		if (id == "career-coach" || id == "career-breakup")
		{
			return EditorialBeat.Roster;
		}
		string prefix = id.Split('-', 2)[0];
		return prefix switch
		{
			"match" => EditorialBeat.Performance,
			"swiss" => EditorialBeat.Swiss,
			"market" => id.Contains("loan", StringComparison.Ordinal) ? EditorialBeat.Loan : EditorialBeat.Agreement,
			"roster" or "open" => EditorialBeat.Roster,
			"career" => EditorialBeat.Competition,
			_ => EditorialBeat.Competition,
		};
	}

	private static string VoiceTake(Contributor voice, CommunityCue cue, string id)
	{
		string category = id.Split('-', 2)[0];
		if (cue.HasWatchParty)
		{
			string enCue = LowerLead(cue.English);
			if (voice.Name == "StRoGo")
			{
				string en = category switch
				{
					"market" => $"Worth watching how this plays out on the server — {enCue}. Give me their first official before we judge.",
					"swiss" => $"Pull up the deciding maps from that stage — {enCue}. The veto tells half the story.",
					"open" => $"First note for the season: {enCue}. I want to see how it holds up in their opening series.",
					_ => $"Pull up the replay. The part I want to see again: {enCue}.",
				};
				return Plugin.L(en, cue.StRoGo);
			}
			if (voice.Name == "Evelone")
			{
				string en = category switch
				{
					"market" => $"Chat, are we buying this move or waiting for the first official? {cue.English}.",
					"swiss" => $"Chat, check your Pick'Em — {enCue}. Who saw that run coming?",
					"open" => $"Season check-in, chat: {enCue}. What are we watching first?",
					_ => $"Chat, settle this one: {enCue}. What are we watching next?",
				};
				return Plugin.L(en, cue.Evelone);
			}
		}
		if (voice.Name == "OverDrive")
		{
			if (id == "market-fit")
			{
				return Plugin.L("Strong move on paper. The AWP role has a clear owner now. Show me their first official.", "Вот это уже замена по делу. В пятёрке одна штатная AWP, роль понятная. Теперь покажите первую официалку.");
			}
			if (id == "market-crowded")
			{
				return Plugin.L("On paper this looks like a real mess. Who gives up the role? Until they answer that, the name alone proves nothing.", "На бумаге пока полный бардак: кто отдаёт роль? Без ответа на этот вопрос громкий ник сам по себе ничего не решает.");
			}
			return category switch
			{
				"rank" or "form" or "career" => Plugin.L("The table reflects the recent stretch, not just the names on the roster. Let's see if it holds across the next event.", "Таблица отражает последний отрезок, а не громкость тегов. Посмотрим, удержат ли они это на следующем турнире."),
				_ => Plugin.L("Show me who plays and who sits; then we can talk about whether it's an upgrade.", "Покажите, кто играет и кто садится. Тогда поговорим, апгрейд это или просто смена ников."),
			};
		}
		if (voice.Name == "RETAKE NEWS")
		{
			if (id == "roster-sixth")
			{
				return Plugin.L("Unofficial office statement: all five chairs are still occupied. We will review after the first match.", "Шуточное заявление редакции: все пять кресел заняты. За шестым следим по ближайшим официалкам.");
			}
			if (id == "match-sweep2")
			{
				return Plugin.L("Editorial notice: today's third map has been cancelled for lack of demand.", "Шуточное заявление редакции: третья карта сегодня отменена за отсутствием спроса.");
			}
			return Plugin.L("Keep this one for the next comparison. Which side would you take today?", "Сохраняем для следующего сравнения. Как бы вы сейчас поставили эту пару?");
		}
		return voice.Name switch
		{
			"Shadowkek" => Plugin.L("Put it in the predictions. I want to see how many people change their pick after this one.", "Несите в прогнозы. Хочу посмотреть, сколько человек после этого поменяет свой пик."),
			"Freya" => Plugin.L("The useful question for the desk is what carries over when they face their next opponent.", "Вопрос для студии: что из этого переносится на следующего соперника?"),
			"BanKs" => category switch
			{
				"market" => Plugin.L("My first question to both sides would be how fast this deal turns into actual server time.", "Первый вопрос к сторонам: как быстро эта договорённость превратится в реальные матчи в основе?"),
				_ => Plugin.L("My first question to the team would be which part was discussed before the change.", "Первый вопрос команде: о чём договорились до перестановки и что ещё предстоит решить?"),
			},
			"Hawka" => Plugin.L("Start with the maps each side was willing to leave in. It gives you a better question for the next veto.", "Я бы начал с карт, которые обе стороны оставили на вето. На следующем вето будет что сравнить."),
			"steel" => category switch
			{
				"career" => Plugin.L("A staff or lineup reset takes structure before it shows up in results. Watch the map pool after the dust settles.", "Перестройка штаба или состава сначала проявляется в структуре, а уже потом в результатах. Смотрим, как изменится маппул."),
				_ => Plugin.L("Look for who calls the reset when the first plan breaks down.", "Посмотрите, кто перехватывает коллы, когда первый план раунда уже развалился."),
			},
			"Machine" => Plugin.L("Replay the stretch when the score could still swing. That is where the result gets its shape.", "Пересмотрел бы отрезок, когда счёт ещё мог качнуться в обе стороны. Там и решалась серия."),
			"Scrawny" => category switch
			{
				"rank" or "form" or "career" => Plugin.L("Zoom out to the full stretch of events — that is where this story gets its weight.", "Отдалите масштаб на весь отрезок турниров — именно там эта история обретает вес."),
				_ => Plugin.L("Keep the two score lines beside each other. The difference is where this story starts.", "Откройте оба счёта рядом. История начинается с того, насколько разными получились эти цифры."),
			},
			"n0thing" => category switch
			{
				"roster" or "open" or "career" => Plugin.L("Give a new setup a few officials to settle in — structure and chemistry show up first in the messy mid-rounds.", "Обновлённой команде нужно несколько официалок, чтобы всё улеглось — структура и химия первыми видны в сложных мидраундах."),
				_ => Plugin.L("Watch the player beside the first contact. The trade usually explains more than the highlight.", "Смотрите на игрока рядом с первым контактом. По размену часто видно больше, чем по хайлайту."),
			},
			"voo" => Plugin.L("Take one playable situation from the replay and test how often it repeats.", "Выберите одну ситуацию из повтора и проверьте, сколько раз она реально повторилась."),
			"CS3NEWS" => category switch
			{
				"rank" or "form" => Plugin.L("Updated standings and recent series streaks are already on the career table.", "Обновлённые позиции и серии матчей уже зафиксированы в таблице карьеры."),
				_ => Plugin.L("Next stops and possible opponents are on the tournament page.", "Кто ждёт дальше, уже можно посмотреть в сетке турнира."),
			},
			"Mokrivskyi" => Plugin.L("I'd watch the next match with this in mind; that's the one I'd put on stream.", "Следующий матч я бы включил именно из-за этого. Вот там и посмотрим, куда всё повернёт."),
			"Thorin" => Plugin.L("Put this result next to the rest of the season before writing the headline — context is what separates a peak from a run.", "Поставьте этот результат рядом с остальным сезоном, прежде чем делать выводы — контекст отличает вспышку от стабильной серии."),
			"Zeus" => Plugin.L("When the plan breaks down mid-round, you see immediately whether the five actually trust the caller.", "Когда план ломается посреди раунда, сразу видно, доверяет ли пятёрка капитану на самом деле."),
			"Marsel" => Plugin.L("Look at the roles and positions before the names — fit decides whether the five gets stronger.", "Смотрите на роли и позиции, а не только на громкость ников — именно баланс решает, станет ли пятёрка сильнее."),
			"SPUNJ" => Plugin.L("Give it two tournaments before crowning or writing anyone off — the map pool always catches up.", "Дайте этому составу пару турниров, прежде чем выносить приговор — маппул всегда расставляет всё по местам."),
			"Pimp" => Plugin.L("One data point is a story, two in a row is a trend. Let's see what shows up in the next series.", "Один матч — это повод, два подряд — уже тенденция. Посмотрим, что они покажут в следующей серии."),
			"launders" => Plugin.L("The box score is the start, not the finish — check how much space was created before the kills happened.", "Таблица — это только начало. Интереснее, сколько пространства команда создала до самих фрагов."),
			"Bleh" => Plugin.L("Track the map veto into the next event — teams rarely hide their comfort picks for long.", "Следите за вето на следующем турнире — команды редко долго прячут свои удобные карты."),
			"YNk" => Plugin.L("The real test is the first match after opponents have had time to prepare for this exact look.", "Настоящая проверка — первый матч, когда соперники уже успеют подготовиться именно под этот расклад."),
			"kassad" => Plugin.L("Either the structure works under pressure or changes come sooner than people expect.", "Либо структура держится под давлением, либо перемены придут быстрее, чем все думают."),
			"Mauisnake" => Plugin.L("Match the roles against the top contenders — that tells you the real ceiling here.", "Сравните распределение ролей с главными фаворитами — так сразу понятен реальный потолок команды."),
			"striker" => Plugin.L("Worth keeping in the notebook for the season review once a larger sample is in.", "Стоит отложить эту заметку до обзора сезона, когда наберётся дистанция покрупнее."),
			"chopper" => Plugin.L("On the server it comes down to communication in the tight rounds — we'll see how they handle it next time.", "На сервере всё упирается в коммуникацию в близких раундах — посмотрим, как они справятся в следующей игре."),
			"KRL" or "NeL" or "harumi" or "Alejandro Gomis" or "DRAFT5" => Plugin.L("Keep an eye on the next official roster sheet — that is where paper plans become reality.", "Следим за ближайшей официальной заявкой — именно там планы на бумаге становятся реальностью."),
			_ => Plugin.L("Worth revisiting once the next official match gives us another point of comparison.", "К этому раскладу стоит вернуться после следующей официалки — будет с чем сравнить."),
		};
	}

	private void CoverOpeningEdition(DataTeam team)
	{
		int num = _day - State.StartDay;
		if (State.StartDay <= 0 || num < 1 || num > 9)
		{
			return;
		}
		string key = $"opening-edition:{(num - 1) / 3}";
		if (State.Feed.Any(a => a.Key == "reaction:" + key || (a.Key.StartsWith("reaction:", StringComparison.Ordinal) && _day - a.Day >= 0 && _day - a.Day < 3)))
		{
			return;
		}
		Article article = State.Feed.FirstOrDefault(a => a.Key == "community:opening" && a.Day - State.StartDay >= 0 && a.Day - State.StartDay <= 2);
		if (article != null)
		{
			TryCommunityEdition(article with
			{
				Key = key,
				Thread = article.Key
			}, team);
		}
	}

	private List<Pitch> Pitches(Article topic, DataTeam team)
	{
		List<Pitch> pitches = new List<Pitch>();
		string teamName = team?.Name ?? topic.Card?.Title ?? topic.ReportTeam;
		CardFigure[] array = topic.Card?.Figures ?? Array.Empty<CardFigure>();
		CardFigure playerFigure = array.FirstOrDefault(f => f?.Kind == "player");
		CardFigure coachFigure = array.FirstOrDefault(f => f?.Kind == "coach");
		string playerOrTeam = playerFigure?.Label ?? teamName;
		string lead = topic.Title ?? "";
		if (topic.Key.StartsWith("match:", StringComparison.Ordinal))
		{
			MatchPitches(topic, pitches);
		}
		else if (topic.Market != null)
		{
			MarketPitches(topic, teamName, playerOrTeam, pitches);
		}
		else if (topic.Key.StartsWith("opening-edition:", StringComparison.Ordinal))
		{
			OpeningPitches(team, teamName, pitches);
		}
		else if (topic.Key.StartsWith("swiss:", StringComparison.Ordinal) && array.Length >= 3)
		{
			string recordText = array[1]?.Label?.Replace('–', ':').Replace('-', ':');
			string scoreDetail = array[2]?.Detail;
			Dictionary<string, string> map = new Dictionary<string, string>
			{
				["3:0"] = "swiss-clean",
				["3:1"] = "swiss-one-loss",
				["3:2"] = "swiss-last-life",
				["2:3"] = "swiss-short",
				["1:3"] = "swiss-one-win",
				["0:3"] = "swiss-out"
			};
			if (recordText != null && map.TryGetValue(recordText, out string id))
			{
				pitches.Add(new Pitch(id, teamName, $"{lead}\n{array[2]?.Label} · {scoreDetail}", 8));
			}
		}
		else if (topic.RosterEditorial is { } roster)
		{
			Flag("roster-swap", roster.Added == 1 && roster.Removed == 1);
			Flag("roster-reset", roster.Added >= 3);
			Flag("roster-core", roster.Core == 4 && roster.Added == 1);
			Flag("roster-caller", roster.ChangedCaller && !string.IsNullOrEmpty(roster.Captain), $"IGL: {roster.Captain}");
			Flag("roster-sniper", roster.Added >= 1 && !string.IsNullOrEmpty(roster.Sniper), $"AWPer: {roster.Sniper}");
			Flag("roster-sixth", roster.ReserveOnly && roster.Core == 5);
			Flag("roster-depth", roster.Bench >= 2, Plugin.L($"{roster.Bench} players outside the five.", $"Вне основы: {RuPlayers(roster.Bench)}."));
			Flag("roster-vacancy", roster.Core + roster.Added < 5);
		}
		else if (topic.Key.StartsWith("rank:", StringComparison.Ordinal))
		{
			int[] ranks = (topic.Card?.Subtitle ?? "").Split('→').Select(part => int.TryParse(part.Trim(' ', '#'), out int r) ? r : 0).ToArray();
			if (ranks.Length == 2 && ranks.All(r => r > 0))
			{
				int before = ranks[0];
				int after = ranks[1];
				Flag("rank-top5", before > 5 && after <= 5);
				Flag("rank-top10", before > 10 && after <= 10);
				Flag("rank-leader", before > 1 && after == 1, null, null, 6);
				Flag("rank-drop", before <= 10 && after > 10);
				Flag("rank-jump", before - after >= 6);
				Flag("rank-fall", after - before >= 6);
			}
		}
		else if (topic.Key.StartsWith("form:", StringComparison.Ordinal))
		{
			if (array.Length != 0 && array[0]?.Id == topic.ReportTeam)
			{
				Flag("form-hot", array[0].Detail == "5–0");
				Flag("form-cold", array[0].Detail == "0–5");
			}
		}
		else
		{
			bool isCoachAward = topic.Key.StartsWith("awards:", StringComparison.Ordinal) && coachFigure != null;
			Flag("career-coach", topic.Key.StartsWith("coach:", StringComparison.Ordinal));
			Flag("career-retired", topic.Key.StartsWith("retired:", StringComparison.Ordinal), null, playerOrTeam);
			Flag("career-breakup", topic.Key.StartsWith("pause:", StringComparison.Ordinal));
			Flag("career-trophy", topic.Key.StartsWith("winner:", StringComparison.Ordinal));
			Flag("career-mvp", topic.Key.StartsWith("winner:", StringComparison.Ordinal) && playerFigure != null, $"MVP: {playerFigure?.Label}", playerOrTeam, 4);
			Flag("career-coach-award", isCoachAward, null, coachFigure?.Label ?? teamName, 5);
			Flag("career-award", topic.Key.StartsWith("awards:", StringComparison.Ordinal) && topic.Evidence == "record" && !isCoachAward, null, playerOrTeam);
		}
		return pitches;

		void Flag(string id, bool condition, string extra = null, string subject = null, int priority = 3)
		{
			if (condition)
			{
				pitches.Add(new Pitch(id, subject ?? teamName, string.IsNullOrWhiteSpace(extra) ? lead : (lead + "\n" + extra), priority));
			}
		}
	}

	private void MatchPitches(Article topic, List<Pitch> pitches)
	{
		SeriesBoxScore score = topic.BoxScore;
		MatchEditorial match = topic.MatchEditorial;
		if (score?.Winner == null || score.Loser == null)
		{
			return;
		}
		ScorePlayer[] winners = score.Winner.Players?.Where(p => p != null).ToArray() ?? Array.Empty<ScorePlayer>();
		ScorePlayer[] losers = score.Loser.Players?.Where(p => p != null).ToArray() ?? Array.Empty<ScorePlayer>();
		ScorePlayer[] all = winners.Concat(losers).ToArray();
		ScorePlayer top = all.OrderByDescending(p => p.Kills).FirstOrDefault();
		ScorePlayer topAdr = all.Where(p => float.IsFinite(p.Adr)).MaxBy(p => p.Adr);
		ScorePlayer topDiff = all.MaxBy(p => p.Kills - p.Deaths);
		ScorePlayer mvp = all.FirstOrDefault(p => p.Id == match?.Mvp);
		string scoreLine = $"{score.Winner.Name} {score.Result ?? ""} {score.Loser.Name}".Trim();
		string mapsLine = string.Join(" · ", match?.Maps ?? Array.Empty<string>());
		string fact = mapsLine.Length == 0 ? scoreLine : (scoreLine + "\n" + mapsLine);
		string[] parts = (score.Result ?? "").Split(':');
		int won = (parts.Length == 2 && int.TryParse(parts[0], out int w)) ? w : 0;
		int lost = (parts.Length == 2 && int.TryParse(parts[1], out int l)) ? l : 0;
		int totalMaps = won + lost;
		Flag("match-bo1", won == 1 && lost == 0);
		Flag("match-sweep2", won == 2 && lost == 0);
		Flag("match-sweep3", won == 3 && lost == 0);
		Flag("match-decider3", won == 2 && lost == 1);
		Flag("match-decider5", won == 3 && lost == 2);
		Flag("match-long4", won == 3 && lost == 1);
		Flag("match-reverse2", match?.ReverseSweep == true && won == 2, null, null, 7);
		Flag("match-reverse3", match?.ReverseSweep == true && won == 3, null, null, 9);
		Flag("match-ot", match?.Overtime ?? false, null, null, 6);
		Flag("match-final", match?.Final ?? false, null, null, 7);
		Flag("match-playoffs", match?.Playoff == true && !match.Final);
		Flag("match-major", match?.Major ?? false);
		Flag("match-upset", match?.Upset ?? false, null, (match != null && match.WinnerRank > 0 && match.LoserRank > 0) ? $"#{match.WinnerRank} ↔ #{match.LoserRank}" : null, 8);
		Flag("match-top5", match != null && match.WinnerRank >= 1 && match.WinnerRank <= 5 && match.LoserRank >= 1 && match.LoserRank <= 5);
		Flag("match-rematch", State.Feed.Any(previous =>
		{
			int delta = topic.Day - previous.Day;
			return delta > 0 && delta <= 45 && previous.BoxScore?.Winner?.Id == score.Loser.Id && previous.BoxScore?.Loser?.Id == score.Winner.Id;
		}), null, null, 7);
		Flag("match-mvp", mvp != null, mvp);
		Flag("match-losing-mvp", mvp != null && losers.Contains(mvp), mvp, null, 8);
		Flag("match-top-loser", top != null && losers.Contains(top), top);
		Flag("match-plus20", topDiff != null && topDiff.Kills - topDiff.Deaths >= 20, topDiff);
		Flag("match-adr100", topAdr != null && topAdr.Adr >= 100f, topAdr);
		Flag("match-50", top != null && top.Kills >= 50 && totalMaps >= 1 && totalMaps <= 3, top, null, 6);
		Flag("match-carry", TryCarry(score, out ScorePlayer carryLead, out int share, out _), carryLead, Plugin.L($"{share}% of team kills", $"{share}% фрагов команды"), 8);
		Flag("match-duo", winners.Count(p => p.Kills - p.Deaths >= 10) == 2);
		Flag("match-five", winners.Length == 5 && winners.All(p => p.Kills >= p.Deaths));
		Flag("match-edge", winners.Length == 5 && winners.Count(p => p.Kills > p.Deaths) == 1);
		Flag("match-adr-loser", topAdr != null && topAdr.Adr >= 70f && losers.Contains(topAdr), topAdr);
		int mvpAge = mvp == null ? 0 : (DataBase<DataPlayers, DataPlayer>.Get(mvp.Id)?.Age ?? (State.Players.TryGetValue(mvp.Id, out PlayerSnapshot mvpSnap) ? mvpSnap.Age : 0));
		Flag("match-age", mvp != null && mvpAge > 0 && mvpAge <= 20, mvp, mvpAge > 0 ? Plugin.L($"Age {mvpAge}", RuYears(mvpAge)) : null);
		bool diffIsIgl = topDiff != null && (DataBase<DataPlayers, DataPlayer>.Get(topDiff.Id)?.IsIGL ?? (State.Players.TryGetValue(topDiff.Id, out PlayerSnapshot iglSnap) && iglSnap.Captain));
		Flag("match-igl", topDiff != null && topDiff.Kills - topDiff.Deaths >= 10 && diffIsIgl, topDiff);
		bool adrIsAwp = topAdr != null && (IsAwper(DataBase<DataPlayers, DataPlayer>.Get(topAdr.Id)?.MainRole ?? PlayerMainRole.None) || (State.Players.TryGetValue(topAdr.Id, out PlayerSnapshot awpSnap) && (awpSnap.Role?.Contains("AWPer", StringComparison.Ordinal) ?? false)));
		Flag("match-awp", topAdr != null && topAdr.Adr >= 85f && adrIsAwp, topAdr);
		Flag("match-low-adr", all.Length == 10 && topAdr != null && topAdr.Adr > 0f && topAdr.Adr < 90f, topAdr);
		Flag("match-quiet-mvp", mvp != null && top != null && top.Id != mvp.Id && mvp.Kills < top.Kills, mvp);
		ScorePlayer[] tiedTop = (top != null && top.Kills > 0) ? all.Where(p => p.Kills == top.Kills).ToArray() : Array.Empty<ScorePlayer>();
		Flag("match-tied-frags", tiedTop.Length > 1, top, tiedTop.Length > 1 ? Plugin.L($"Tied on {top.Kills} kills: {string.Join(", ", tiedTop.Select(p => p.Name))}", $"Делят первое место ({top.Kills} фрагов): {string.Join(", ", tiedTop.Select(p => p.Name))}") : null);

		void Flag(string id, bool condition, ScorePlayer player = null, string extra = null, int priority = 3)
		{
			if (condition)
			{
				string line = player == null ? "" : $"\n{player.Name} · {player.Kills}–{player.Deaths} · {player.Adr:F1} ADR";
				pitches.Add(new Pitch(id, player?.Name ?? score.Winner.Name, fact + line + (string.IsNullOrWhiteSpace(extra) ? "" : ("\n" + extra)), priority));
			}
		}
	}

	private void MarketPitches(Article topic, string team, string player, List<Pitch> pitches)
	{
		MarketDetails market = topic.Market;
		if (market == null)
		{
			return;
		}
		MarketStory marketStory = State.MarketStories.FirstOrDefault(story => story.Key == TopicKey(topic));
		bool registered = market.Status == "registered" && topic.Evidence == "record";
		bool agreed = market.Status == "agreed";
		bool activeTalks = market.Status == "talks" || market.Status == "agreed" || market.Status == "listed";
		bool loan = market.Loan;
		PlayerSnapshot[] destStarters = State.Players.Values.Where(p => p.Main && p.Team == market.To).ToArray();
		State.Players.TryGetValue(market.Player, out PlayerSnapshot profile);
		bool hasRole = !string.IsNullOrEmpty(profile?.Role) && profile.Role != "unspecified" && profile.Role != "роль не указана";
		bool destCovered = !string.IsNullOrEmpty(market.To) && State.CoveredTeams.Contains(market.To);
		bool isAwp = profile?.Role?.Contains("AWPer", StringComparison.Ordinal) == true;
		int sameRoleCount = hasRole ? destStarters.Count(p => p.Name != profile.Name && p.Role == profile.Role) : 0;
		bool atDestMain = profile != null && profile.Main && profile.Team == market.To;
		string context = topic.Title ?? "";
		bool showArrow = (registered || agreed || market.Status == "talks") && !string.IsNullOrEmpty(market.From) && !string.IsNullOrEmpty(market.To);
		if (showArrow)
		{
			context += "\n" + TeamName(market.From) + " → " + TeamName(market.To);
		}
		Flag("market-official", registered && !loan);
		Flag("market-loan-on", registered && loan);
		Flag("market-loan-agreed", agreed && loan);
		Flag("market-agreed", agreed && !loan);
		Flag("market-talks", market.Status == "talks" && !loan);
		Flag("market-loan-talks", market.Status == "talks" && loan);
		Flag("market-listed", market.Status == "listed" && !loan);
		Flag("market-loan-list", market.Status == "listed" && loan);
		Flag("market-two", market.Status == "talks" && marketStory?.Suitors?.Length >= 2, 6);
		Flag("market-renewed", market.Status == "renewed");
		Flag("market-closed", market.Status == "closed");
		Flag("market-fit", registered && !loan && destCovered && atDestMain && isAwp && destStarters.Length == 5 && sameRoleCount == 0 && destStarters.Count(p => p.Role?.Contains("AWPer", StringComparison.Ordinal) ?? false) == 1, 9);
		Flag("market-crowded", registered && !loan && destCovered && atDestMain && isAwp && destStarters.Length == 5 && destStarters.Count(p => p.Role?.Contains("AWPer", StringComparison.Ordinal) ?? false) >= 2, 9);
		Flag("market-fee", !loan && market.Fee > 0 && (agreed || registered), 5, Plugin.L($"Fee: {market.Fee:N0}", $"Сумма сделки: {market.Fee:N0}"));
		Flag("market-loan-fee", market.Fee > 0 && loan && (agreed || registered), 6, Plugin.L($"Loan fee: {market.Fee:N0}", $"Сумма аренды: {market.Fee:N0}"));
		Flag("market-loan-short", loan && (activeTalks || registered) && market.Months > 0 && market.Months <= 3, 4, Plugin.L($"{market.Months} mo.", $"{market.Months} мес."));
		Flag("market-loan-season", loan && (activeTalks || registered) && market.Months >= 6, 4, Plugin.L($"{market.Months} mo.", $"{market.Months} мес."));
		Flag("market-date", agreed && market.EffectiveDay > topic.Day, 4, DisplayDate(market.EffectiveDay));
		Flag("market-vacancy", destCovered && agreed && destStarters.Length >= 3 && destStarters.Length < 5, 4, Plugin.L($"{destStarters.Length}/5 starters", $"{destStarters.Length}/5 в основе"));
		string ageExtra = profile == null ? null : Plugin.L($"Age {profile.Age}", RuYears(profile.Age));
		Flag("market-rookie", registered && profile != null && profile.Age > 0 && profile.Age <= 20, 4, ageExtra);
		Flag("market-veteran", registered && profile != null && profile.Age >= 30, 4, ageExtra);
		Flag("market-bench", registered && profile != null && !profile.Main && profile.Team == market.To);
		Flag("market-bench-origin", activeTalks && profile != null && !profile.Main && profile.Team == market.From);
		Flag("market-caller", registered && profile != null && profile.Captain && profile.Team == market.To);

		void Flag(string id, bool condition, int priority = 3, string text = null)
		{
			if (condition)
			{
				pitches.Add(new Pitch(id, player ?? team, context + (string.IsNullOrWhiteSpace(text) ? "" : ("\n" + text)), priority));
			}
		}
	}

	private void OpeningPitches(DataTeam club, string team, List<Pitch> pitches)
	{
		PlayerSnapshot[] squad = State.Players.Values.Where(p => p.Team == Club && !p.Retired).ToArray();
		PlayerSnapshot[] starters = squad.Where(p => p.Main).ToArray();
		PlayerSnapshot[] bench = squad.Where(p => !p.Main).ToArray();
		PlayerSnapshot captain = starters.FirstOrDefault(p => p.Captain);
		PlayerSnapshot[] awpers = starters.Where(p => p.Role?.Contains("AWPer", StringComparison.Ordinal) ?? false).ToArray();
		int[] ages = starters.Where(p => p.Age > 0).Select(p => p.Age).ToArray();
		string starterNames = string.Join(", ", starters.Select(p => p.Name));
		int rank = State.Ranks.GetValueOrDefault(Club);
		int loans = squad.Count(p => !string.IsNullOrEmpty(p.LoanParent) && p.LoanParent != Club);
		int youngCount = ages.Count(age => age <= 21);
		int vetCount = ages.Count(age => age >= 29);
		int daySinceStart = _day - State.StartDay;
		Flag("open-five", daySinceStart == 1 && starters.Length == 5, starterNames);
		Flag("open-caller", captain != null, captain?.Name);
		Flag("open-awp", awpers.Length == 1, awpers.FirstOrDefault()?.Name);
		Flag("open-no-awp", awpers.Length == 0 && starters.Length == 5, starterNames);
		Flag("open-two-awp", awpers.Length >= 2, string.Join(", ", awpers.Select(p => p.Name)));
		Flag("open-short", starters.Length > 0 && starters.Length < 5, Plugin.L($"{starters.Length}/5 starters", $"{starters.Length}/5 в основе"));
		Flag("open-bench", bench.Length >= 1, string.Join(", ", bench.Select(p => p.Name).Take(6)));
		Flag("open-youth", youngCount >= 3, Plugin.L($"{youngCount} players aged 21 or younger.", $"Игроков не старше 21 года: {youngCount}."));
		Flag("open-veterans", vetCount >= 3, Plugin.L($"{vetCount} players aged 29 or older.", $"Игроков от 29 лет: {vetCount}."));
		Flag("open-mix", youngCount >= 1 && vetCount >= 1, Plugin.L($"Starter ages: {string.Join(", ", ages)}", $"Возраст основы: {string.Join(", ", ages)}"));
		Flag("open-top", rank > 0 && rank <= 5, Plugin.L($"World rank: #{rank}", $"Мировой рейтинг: #{rank}"));
		Flag("open-challenger", rank >= 6 && rank <= 20, Plugin.L($"World rank: #{rank}", $"Мировой рейтинг: #{rank}"));
		Flag("open-unranked", rank == 0 && State.Ranks.Count > 0, Plugin.L("Outside the ranking sample.", "Клуб вне текущей выборки рейтинга."));
		Flag("open-loan", loans > 0, Plugin.L($"Players on loan: {loans}.", $"Игроков в аренде: {loans}."));
		Flag("open-no-bench", starters.Length == 5 && bench.Length == 0, starterNames);
		Flag("open-flex", starters.Any(p => p.Role == "AWPer / Rifler"), string.Join(", ", starters.Where(p => p.Role == "AWPer / Rifler").Select(p => p.Name)));
		if (daySinceStart >= 4 && club?.RecentSeriesResults?.Count >= 3)
		{
			Flag("open-form", condition: true, RecentForm(club));
		}

		void Flag(string id, bool condition, string text)
		{
			if (condition && !string.IsNullOrWhiteSpace(text))
			{
				pitches.Add(new Pitch(id, team, team + "\n" + text));
			}
		}
	}

	private static string MarketHeadline(string voice, string player, string from, string to, string stage, bool loan, bool rivals, string fallback)
	{
		if (stage == "listed")
		{
			if (voice == "harumi" && !loan)
			{
				return Plugin.L(from + " put " + player + " on the market", from + " выставляет " + player + " на трансферный лист");
			}
			if (voice == "OverDrive" && !loan)
			{
				return Plugin.L(player + " is available. Who has a spot?", player + " доступен. У кого есть место в основе?");
			}
			return fallback;
		}
		if (stage == "agreed")
		{
			if (voice == "KRL" && loan)
			{
				return Plugin.L(to + " agree loan terms for " + player, $"{to} и {from} согласовали аренду {player}");
			}
			if (voice == "NeL" && !loan)
			{
				return Plugin.L(player + " to " + to + ": clubs agree terms", player + " → " + to + ". Клубы договорились");
			}
			return fallback;
		}
		if (loan || rivals || string.IsNullOrWhiteSpace(to))
		{
			return fallback;
		}
		return voice switch
		{
			"OverDrive" => Plugin.L(to + " want " + player + ". Where does he fit?", to + " нацелилась на " + player + ". Куда его ставить?"),
			"harumi" => Plugin.L($"{to} in talks with {from} for {player}", $"{to} ведёт переговоры с {from} по {player}"),
			"KRL" => Plugin.L(player + " on the radar at " + to, player + " в поле зрения " + to),
			"Alejandro Gomis" => Plugin.L($"{to} approach {from} over {player}", $"{to} связалась с {from} по трансферу {player}"),
			_ => fallback,
		};
	}

	private static string MarketLedger(string voice, string facts, string fit, string terms, string otherSide, string form)
	{
		string[] parts = voice switch
		{
			"OverDrive" => new string[4] { facts, fit, otherSide, terms },
			"KRL" => new string[4] { facts, Block(Plugin.L("Terms", "Условия"), terms), fit, otherSide },
			"harumi" => new string[4] { facts, otherSide, Block(Plugin.L("Starting five", "Что с основой"), fit), terms },
			"NeL" => new string[4] { facts, terms, otherSide, fit },
			"Alejandro Gomis" => new string[3] { facts, terms, Block(Plugin.L("Squad context", "Что это значит для состава"), fit) },
			"DRAFT5" => new string[4] { facts, form, fit, terms },
			_ => new string[4] { facts, fit, terms, otherSide },
		};
		return string.Join("\n\n", parts.Where(p => p.Length > 0).Distinct());

		static string Block(string name, string value)
		{
			return value.Length != 0 ? (name + "\n" + value) : "";
		}
	}

	private static void AddMarketPerspectives(DataPlayer player, DataTeam origin, DataTeam buyer, DataPlayer captain, DataPlayer awper, int size, MarketDetails file, Action<string, string, string, string> note)
	{
		if (buyer == null)
		{
			return;
		}
		string nick = player.Nick;
		string name = buyer.Name;
		if (!file.Loan && size == 5)
		{
			string rolePartEn = player.MainRole != PlayerMainRole.None ? $" as {RoleName(player.MainRole)}" : "";
			string rolePartRu = player.MainRole != PlayerMainRole.None ? $" как {RoleName(player.MainRole)}" : "";
			note("Marsel", "analyst", Plugin.L($"Would {nick} improve {name}'s five?", $"Усилит ли {nick} пятёрку {name}?"), Plugin.L($"I would compare the jobs before comparing the names. {name} already have a full five. If the idea is to add {nick}{rolePartEn}, decide which job changes on the server and what the incoming player will actually get to do.", $"На бумаге у {name} уже есть пятёрка. Если брать {nick}{rolePartRu}, мне интересно, какая задача в команде изменится. Сравнивать двоих по никам бессмысленно, пока мы не знаем, кто будет открывать раунд, а кто играть на размене."));
		}
		if (captain != null && player.IsIGL)
		{
			note("Zeus", "analyst", Plugin.L(name + ": who makes the call at 30 seconds?", name + " — кто коллит, когда остаётся 30 секунд?"), Plugin.L(captain.Nick + " is the current caller and " + nick + " has the same designation. They can share preparation, but somebody still has to own the decision when the default breaks down.", $"Сейчас коллит {captain.Nick}, а у {nick} тоже есть опыт IGL. Подготовку можно делить хоть на двоих. Посмотрим, кто будет решать, куда идти, когда дефолт развалился и на таймере 30 секунд."));
		}
		if (!file.Loan && awper == null && IsAwper(player.MainRole))
		{
			note("Thorin", "analyst", Plugin.L(name + "'s opening with the AWP", "Что " + name + " может получить с новым AWPer"), Plugin.L(name + " have no designated AWPer in the current five. That gives " + nick + " a clear purpose on paper. The test is whether the team's strongest maps give the AWP time and space before the first duel.", $"У {name} сейчас нет штатного AWPer в основе. У варианта с {nick} хотя бы есть понятная логика. На сильных картах сразу будет видно, сколько пространства команда готова отдать снайперу до первой дуэли."));
		}
		if (size == 5 && !file.Loan && file.Status != "agreed")
		{
			note("StRoGo", "streamer", Plugin.L(nick + " to " + name + "? I'd see the five first", nick + " в " + name + "? Сначала покажите пятёрку"), Plugin.L($"This is still a move to discuss. {origin.Name} have the player and {name} have five starters. Give me their first map with {nick} and I can tell you which pair I actually want to watch.", $"Пока обсуждаем вариант. {nick} всё ещё в {origin.Name}, у {name} пять игроков основы. Вот когда выйдут с ним на карту, будет что смотреть: кого поставят рядом и как эта пара сыграет на размене."));
		}
	}

	private static bool TryCarry(SeriesBoxScore score, out ScorePlayer lead, out int share, out int gap)
	{
		lead = null;
		share = (gap = 0);
		ScorePlayer[] players = score?.Winner?.Players?.Where(p => p != null && p.Kills >= 0).OrderByDescending(p => p.Kills).ToArray();
		if (players == null || players.Length != 5)
		{
			return false;
		}
		int total = players.Sum(p => p.Kills);
		if (total < 50)
		{
			return false;
		}
		lead = players[0];
		share = (int)Math.Round(100.0 * (double)lead.Kills / (double)total);
		gap = lead.Kills - players[1].Kills;
		return share >= 29 && gap >= 8 && lead.Kills - lead.Deaths >= 8;
	}

	private (string Title, string Body, string Label) SeriesVoice(Contributor contributor, Article topic, string player, string verifiedStats, string defaultTake)
	{
		SeriesBoxScore score = topic.BoxScore;
		string winnerName = score?.Winner?.Name ?? "";
		string loserName = score?.Loser?.Name ?? "";
		string result = score?.Result ?? "";
		if (TryCarry(score, out ScorePlayer lead, out int share, out int gap))
		{
			string carryLine = Plugin.L($"{lead.Name} put up {lead.Kills} kills, {share}% of {winnerName}'s total and {gap} ahead of the next teammate.", $"{lead.Name} сделал {lead.Kills} фрагов. Это {share}% всех убийств {winnerName} и на {gap} больше, чем у ближайшего тиммейта.");
			return (Plugin.L(lead.Name + " pulls ahead of the five", lead.Name + " оторвался от всей пятёрки"), carryLine + "\n\n" + Plugin.L($"{winnerName} beat {loserName} {result}. ", $"{winnerName} закрыла {loserName} со счётом {result}. ") + defaultTake, Plugin.L("CARRY WATCH", "КТО ТАЩИЛ"));
		}
		if (score?.Winner != null && score.Loser != null)
		{
			Article prev = State.Feed
				.Where(a => a.Key.StartsWith("match:", StringComparison.Ordinal) && topic.Day - a.Day > 0 && topic.Day - a.Day <= 45 && a.BoxScore?.Winner?.Id == score.Loser.Id && a.BoxScore?.Loser?.Id == score.Winner.Id)
				.MaxBy(a => a.Day);
			if (prev != null)
			{
				return (Plugin.L(winnerName + " take their revenge against " + loserName, winnerName + " берёт реванш у " + loserName), Plugin.L($"On {DisplayDate(prev.Day)}, {loserName} won {prev.BoxScore.Result}. This time {winnerName} win {result}.", $"{DisplayDate(prev.Day)} сильнее была {loserName} — {prev.BoxScore.Result}. Теперь серию забрала {winnerName} — {result}.") + "\n\n" + defaultTake, Plugin.L("THE REMATCH", "РЕВАНШ"));
			}
		}
		if (winnerName.Length > 0 && loserName.Length > 0 && (result == "2:1" || result == "3:2"))
		{
			string deciderLine = contributor.Kind == "streamer"
				? Plugin.L("I'd put the replay straight on the decider. Which of these two would you take in a rematch?", "Я бы включил сразу десайдер. Кого забрали бы в прогноз на реванш?")
				: Plugin.L("Keep the map split beside the individual numbers. The decider tells you more about this matchup than the overall frag lead.", "Сверьте личные цифры с результатами по картам. Для этой пары десайдер даст больше контекста, чем общий топ по фрагам.");
			return (Plugin.L(winnerName + " needed all the maps against " + loserName, winnerName + " дожала " + loserName + " на десайдере"), Plugin.L("The series ended " + result + ". ", "Серия закончилась " + result + ". ") + deciderLine + "\n\n" + verifiedStats, Plugin.L("THE DECIDER", "НА ДЕСАЙДЕРЕ"));
		}
		return contributor.Lens switch
		{
			"historical" => (Plugin.L(player + ": put this series in context", player + " · куда поставить эту серию"), verifiedStats + "\n\n" + Plugin.L("Keep this one as a reference for the next meeting. It is easy to remember the box score and forget which opponent brought it out.", "Эту серию стоит отложить до следующей встречи: через месяц все вспомнят цифры, а соперника и счёт по картам уже забудут."), Plugin.L("THE LONG VIEW", "В КОНТЕКСТЕ СЕЗОНА")),
			"damage" => (Plugin.L(player + " by damage, not just the kill feed", "Сколько урона принёс " + player), defaultTake + "\n\n" + verifiedStats, Plugin.L("BY THE NUMBERS", "В ЦИФРАХ")),
			"close" or "scene" => (Plugin.L("Replay pick: " + player, player + " · что пересмотреть"), defaultTake + "\n\n" + verifiedStats, Plugin.L("WATCH PARTY", "СМОТРИМ ПОВТОР")),
			_ => (Plugin.L(player + " in the series breakdown", player + " в разборе серии"), verifiedStats + "\n\n" + defaultTake, Plugin.L("SERIES ANALYSIS", "РАЗБОР СЕРИИ")),
		};
	}

	private static (string Title, string Body, string Label) SwissVoice(Contributor voice, string team, CardFigure record, CardFigure opponent, string previousTake)
	{
		string lead = Plugin.L($"{team}: {record.Label} in the stage. Last match: {opponent.Detail} against {opponent.Label}.", $"{team} завершила этап со счётом {record.Label}. Последняя серия — {opponent.Detail} против {opponent.Label}.");
		string label = Plugin.L("STAGE REVIEW", "РАЗБОР ЭТАПА");
		if (voice.Lens == "bracket")
		{
			return (team + " · " + record.Label, lead + "\n\n" + Plugin.L("The stage record is set. Follow the tournament page for the next pairings.", "Баланс этапа уже финальный. Следующие пары ищите в сетке турнира."), Plugin.L("SWISS SCORE", "ИТОГ ШВЕЙЦАРКИ"));
		}
		if (voice.Lens == "calling" && record.Label == "0–3")
		{
			return (Plugin.L(team + " after three losses", team + " после трёх поражений"), lead + "\n\n" + Plugin.L("I'd discuss the first decisions in rounds before looking for a scapegoat. Start with the openings you can actually repeat.", "Я бы сначала посмотрел, с чего команда начинала раунды. Если первые решения каждый раз ставят пятёрку в плохое положение, одним киком это не чинится."), label);
		}
		if (voice.Lens == "close" && record.Label == "3–2")
		{
			return (Plugin.L(team + " survive the 2–2 lobby", team + " вытаскивает серию на 2–2"), lead + "\n\n" + Plugin.L("One life left and they made it through. Give me that last series on replay before the playoffs.", "Последняя жизнь в сетке, а они всё-таки прошли. Вот эту серию я бы включил перед плей-офф ещё раз."), Plugin.L("LAST CHANCE", "ПОСЛЕДНИЙ ШАНС"));
		}
		if (voice.Lens == "historical")
		{
			return (Plugin.L($"How far can {team} go after {record.Label}?", $"Что говорит о {team} результат {record.Label}?"), lead + "\n\n" + Plugin.L("The next opponent changes the test. A clean record is useful only with the strength of those opponents in view.", "Дальше будет другой тест. Даже чистый проход стоит оценивать по тому, с кем пришлось играть и какие карты соперники навязали."), label);
		}
		return (Plugin.L(team + ": the route through Swiss", team + " · путь по швейцарке"), lead + "\n\n" + previousTake, label);
	}

	private static string StaffDisplayName(DataStaff staff, string fallback = "")
	{
		if (staff == null)
		{
			return fallback;
		}
		if (!string.IsNullOrWhiteSpace(staff.Nick))
		{
			return staff.Nick.Trim();
		}
		string fullName = ((staff.Name ?? "") + " " + (staff.Surname ?? "")).Trim();
		return fullName.Length > 0 ? fullName : fallback;
	}

	private static bool IsAwper(PlayerMainRole role)
	{
		return (role & PlayerMainRole.AWPer) != 0;
	}

	private void CoverAnnualAwards()
	{
		Il2CppSystem.DateTime currentDate = GlobalValues.CurrentDate;
		if (currentDate.Month != 1)
		{
			return;
		}
		PlayerOfYearEngine instance = PlayerOfYearEngine.Instance;
		if ((object)instance == null)
		{
			return;
		}
		int num = currentDate.Year - 1;
		Il2CppSystem.Collections.Generic.List<string> topIds = instance._topIds;
		if (instance._frozenYear == num && topIds != null && Announced != null)
		{
			for (int num2 = Math.Min(20, topIds.Count); num2 >= 1; num2--)
			{
				if (State.AwardsSeen.Contains($"top:{num}:{num2}"))
				{
					continue;
				}
				bool announced = false;
				try
				{
					object obj = Announced.Invoke(instance, new object[2] { num, num2 });
					announced = obj is bool b && b;
				}
				catch (Exception ex)
				{
					if (!_announcedWarned)
					{
						_announcedWarned = true;
						Plugin.Logger.LogWarning($"EM Community PlayerOfYearEngine.IsPlaceAnnounced: {ex.GetBaseException().Message}");
					}
					break;
				}
				if (announced)
				{
					CoverTopPlace(num, num2, topIds[num2 - 1], _day, instance);
				}
			}
		}
		foreach (CareerAward current in Plugin.Core.PublishedAwards(num))
		{
			CoverRoleAward(current);
		}
	}

	internal void CoverTopPlace(int year, int place, string id, int day, PlayerOfYearEngine calendar)
	{
		if (year < 1900 || place < 1 || place > 20 || string.IsNullOrEmpty(id))
		{
			return;
		}
		DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(id);
		if (dataPlayer != null && State.AwardsSeen.Add($"top:{year}:{place}"))
		{
			_store.Changed();
			string nick = dataPlayer.Nick ?? id;
			DataTeam dataTeam = (string.IsNullOrEmpty(dataPlayer.TeamId) ? null : DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId));
			string text = $"HLTV TOP 20 · {year}";
			string title = ((place == 1) ? Plugin.L(nick + " wins Player of the Year", nick + " — игрок года по версии HLTV") : Plugin.L($"{nick} takes #{place} in the HLTV Top 20", $"{nick} занимает #{place} в топ‑20 HLTV"));
			string text2 = Plugin.L($"The career's {year} countdown has revealed #{place}: {nick}.", $"В опубликованном рейтинге карьеры за {year} год место #{place} занял {nick}.");
			List<CardFigure> val = new List<CardFigure> { PlayerFigure(dataPlayer, $"#{place}") };
			if (calendar != null && calendar._frozenScores != null && calendar._frozenScores.TryGetValue(id, out var value) && value != null && value.Maps > 0)
			{
				text2 += Plugin.L($"\n\nScored sample: {value.Maps} maps, {value.Kills}–{value.Deaths} K–D, {value.Trophies} titles and {value.TournamentMvps} tournament MVPs.", $"\n\nВ зачёте {value.Maps} карт, {value.Kills}–{value.Deaths} K–D, трофеев: {value.Trophies}, наград MVP турнира: {value.TournamentMvps}.");
				val.Add(new CardFigure(value.Maps.ToString(), Plugin.L("Maps", "Карт в зачёте")));
				val.Add(new CardFigure($"{value.Kills}–{value.Deaths}", "K–D"));
			}
			string key = $"awards:{year}:top:{place}";
			Add(new Article(key, day, Desk.Community, NewsSource.EMTV, title, text2, dataTeam?.Id == Club, 5, place == 1 || place == 2 || place == 3 || place == 5 || place == 10 || place == 20, "", "", Outgoing: false, Direct: false, dataTeam?.Id ?? "", new StoryCard(text, nick, $"#{place} · {year}", val.ToArray()), "", -1, "HLTV", "record"));
			string text4 = ((place <= 10) ? ((place > 6) ? "Bleh" : (place switch
			{
				1 => "SPUNJ",
				2 => "Pimp",
				3 => "launders",
				_ => "YNk",
			})) : ((place > 15) ? "striker" : "RETAKE NEWS"));
			string body = ((place <= 3) ? ((place != 1) ? Plugin.L($"For #{place}, I'd compare the credited maps and tournament MVPs with the other podium players. A podium finish is about a year of events, and the three players can get there in different ways.", $"На месте #{place} я бы сравнил число зачётных карт и турнирных MVP с остальными игроками тройки. До подиума можно добраться разными путями за один и тот же сезон.") : Plugin.L(nick + " has the top spot. The season to compare next year is the one in which he earned it: which events went into the rating and how much of the year the current starting five played together.", nick + " забирает первое место. Для сравнения на следующий год важны турниры, на которых он это место заработал, и то, сколько времени нынешняя пятёрка провела вместе.")) : ((place > 10) ? Plugin.L(nick + " is in the published twenty. The size of the credited match sample helps put this place in context. I'd compare that sample before treating two adjacent rankings as a head-to-head result.", nick + " попал в двадцатку. Число зачётных карт помогает понять, откуда взялось это место. Соседние позиции полезнее сравнивать вместе с объёмом сыгранных карт.") : Plugin.L(nick + " is inside the top ten. Look at which lineups and tournament stages contributed to the season, especially if the player's current team differs from the one he started with.", nick + " вошёл в десятку. Интересно, в каких составах и на каких стадиях турниров он собирал этот сезон, особенно если сейчас играет уже в другом клубе.")));
			PublishAwardReaction(key, day, text4, text, nick, dataTeam?.Id, val.ToArray(), Plugin.L($"{text4} on {nick}'s #{place}", $"{text4} о месте #{place} для {nick}"), body, place <= 3);
			if (place == 1)
			{
				PublishAwardReaction(key, day, "StRoGo", text, nick, dataTeam?.Id, val.ToArray(), Plugin.L(nick + " tops the countdown: broadcast wrap", "Итог эфира: " + nick + " возглавил топ‑20"), Plugin.L("The awards stream is over. The fun part now is going back to the winner's event by event results and picking the match you would actually show to someone who missed the year.", "Топ закрыт. Теперь интересно пересмотреть турнирные карточки победителя и выбрать одну серию, которую показал бы человеку, пропустившему весь сезон."), send: false);
			}
		}
	}

	private void CoverRoleAward(CareerAward award)
	{
		if (!State.AwardsSeen.Add($"role:{award.Year}:{award.Kind}"))
		{
			return;
		}
		string text = ((!award.Staff) ? DataBase<DataPlayers, DataPlayer>.Get(award.Id)?.Nick : StaffDisplayName(DataBase<DataStaffs, DataStaff>.Get(award.Id)));
		if (string.IsNullOrEmpty(text))
		{
			State.AwardsSeen.Remove($"role:{award.Year}:{award.Kind}");
			return;
		}
		_store.Changed();
		string kind = award.Kind;
		(string item, string item2, string item3) = kind switch
		{
			"Coach" => (Plugin.L("Coach of the Year", "Тренер года"), "SPUNJ", Plugin.L("Team results give a starting point. Look at how often that staff got the same five into the last stages of events.", "Итоги команды дают точку отсчёта. Стоит посмотреть, как часто с этим штабом пятёрка добиралась до последних стадий турниров.")),
			"Igl" => ("IGL", "chopper", Plugin.L("Calling becomes visible when the original plan breaks down. The matches I'd revisit are the close maps and the ones with a change in pace after the break.", "Работу IGL особенно видно, когда стартовый план ломается. Я бы пересмотрел близкие карты и те, где команда после перерыва резко меняла темп.")),
			"Awper" => ("AWPer", "deko", Plugin.L("For an AWPer I'd compare the rounds with a first buy and the ones where he has to make do until the economy picks up.", "У AWPer я бы сравнил раунды с первой полноценной закупкой и те, где приходится играть до восстановления экономики.")),
			"Rookie" => (Plugin.L("Rookie of the Year", "Новичок года"), "Pimp", Plugin.L("The next question for a rookie is whether the same impact survives when opponents start preparing for him specifically.", "Следующий вопрос к новичку — сохранится ли такой вклад, когда соперники начнут готовиться именно к нему.")),
			"Opener" => ("Opener", "launders", Plugin.L("The opening pick matters more when the rest of the team can turn it into space before the defence resets.", "Первый фраг особенно ценен, когда пятёрка успевает забрать пространство до перестройки защиты.")),
			"Closer" => ("Closer", "m3wsu", Plugin.L("The best test is the late round: what he does with low time and how well the support utility gives him a playable duel.", "Самое интересное в концовках — как он играет при малом времени и какую дуэль ему оставляют гранаты партнёров.")),
			_ => ("Support", "Bleh", Plugin.L("Some of the key work here takes place a second before the duel. Rewatch the supporting flash and the path available for the trade.", "Часть работы видна за секунду до дуэли. Стоит пересмотреть флешку под партнёра и путь, по которому можно было выйти на размен.")),
		};
		CardFigure[] figures = new CardFigure[1]
		{
			new CardFigure(text, item, award.Id, award.Staff ? "coach" : "player")
		};
		string text2 = $"HLTV AWARDS · {award.Year}";
		string text3 = $"awards:{award.Year}:ceremony";
		string title = Plugin.L(text + " takes the " + item + " award", text + " получает награду " + item);
		string text4 = Plugin.L($"The career ceremony named {text} in the {item} category.", $"На церемонии в карьере победителем в категории {item} назван {text}.");
		if (award.Maps > 0)
		{
			text4 += Plugin.L($"\n\nThe award record lists {award.Maps} maps.", $"\n\nВ данных премии учтено {award.Maps} карт.");
		}
		Add(new Article(text3 + ":" + award.Kind, award.Day, Desk.Community, NewsSource.EMTV, title, text4, award.Team == Club, 5, PendingMail: false, "", "", Outgoing: false, Direct: false, award.Team, new StoryCard(text2, text, item, figures), text3, -1, "HLTV", "record"));
		PublishAwardReaction(text3 + ":" + award.Kind, award.Day, item2, text2, text, award.Team, figures, Plugin.L($"{item2} on {text}'s {item} award", $"{item2} о награде {item} для {text}"), item3, send: false, text3);
	}

	private void PublishAwardReaction(string key, int day, string voice, string rubric, string player, string team, CardFigure[] figures, string title, string body, bool send, string thread = null)
	{
		string text = ((voice == "RETAKE NEWS") ? "media" : ((voice == "deko" || voice == "m3wsu" || voice == "StRoGo") ? "streamer" : "analyst"));
		string text2 = voice;
		if (voice == "chopper")
		{
			DataPlayer dataPlayer = SpotlightPlayer(voice);
			if (dataPlayer != null)
			{
				text2 = dataPlayer.Id;
				text = "player";
			}
		}
		string key2 = key + ":take:" + AuthorProfiles.Slug(voice);
		bool myClub = team == Club;
		string senderKind = text;
		string senderId = text2;
		string reportTeam = team ?? "";
		string thread2 = thread ?? key;
		Add(new Article(key2, day, Desk.Community, NewsSource.EMTV, title, body, myClub, 4, send, senderKind, senderId, Outgoing: false, Direct: false, reportTeam, new StoryCard(rubric, player, title, figures), thread2, -1, voice, "opinion"));
	}

	private void CoverCareerCalendar(int day)
	{
		Il2CppSystem.DateTime startGameDate = GlobalValues.StartGameDate;
		int num = day - Plugin.DayOf(startGameDate);
		if (num < 0)
		{
			return;
		}
		if (startGameDate.Month == 1 && startGameDate.Day == 1 && startGameDate.Year >= 2026)
		{
			if (num >= 1 && num <= 7)
			{
				ArchiveNote("s1mple-loan", "s1mple", "05.05.2025", Plugin.L("A loan built around two events", "Зачем FaZe арендовала s1mple перед Остином"), Plugin.L("FaZe brought in s1mple on loan from NAVI ahead of IEM Dallas and the Austin Major. Dallas gave the lineup one event together before the Major. A temporary signing gave FaZe an experienced AWPer for two dates on the calendar while leaving the longer-term roster question open.\n\nSource: HLTV, 5 May 2025.", "В мае 2025 года FaZe взяла s1mple у NAVI в аренду перед IEM Dallas и мейджором в Остине. До мейджора состав получил один турнир, чтобы привыкнуть к новому AWPer. Клуб решал задачу на два конкретных старта, а разговор о постоянном составе оставил на потом.\n\nИсточник: HLTV, 5 мая 2025 года."));
			}
			if (num >= 9 && num <= 13)
			{
				ArchiveNote("elige-faze", "EliGE", "10.01.2025", Plugin.L("How FaZe filled the gap left by ropz", "Как FaZe закрывала место ropz с помощью EliGE"), Plugin.L("FaZe signed EliGE in January 2025 after ropz left for Vitality. The move gave the team another experienced rifle lead. The early question at BLAST Bounty was how to split the work across the remaining four and a player used to a different system at Complexity.\n\nSource: HLTV, 10 January 2025.", "В январе 2025 года FaZe подписала EliGE после ухода ropz в Vitality. На бумаге место в пятёрке занял опытный Rifler. На сервере требовалось понять, какие обязанности перейдут к новичку из Complexity, а какие возьмёт прежняя четвёрка. Первым тестом был BLAST Bounty.\n\nИсточник: HLTV, 10 января 2025 года."));
			}
			if (num >= 15 && num <= 22)
			{
				ArchiveNote("overdrive-scout", "OverDrive", "19.02.2025", Plugin.L("What OverDrive looks for in a prospect", "Как OverDrive отличает сильного игрока от удачной статистики"), Plugin.L("In a 2025 interview, the Spirit scout described how he went from evaluating FACEIT players to arranging opportunities with professional teams. The interview offers useful context for why trial reports and signed deals belong in separate parts of the story.\n\nSource: HLTV, 19 February 2025.", "В интервью 2025 года скаут Spirit рассказал, как от оценки игроков на FACEIT перешёл к поиску просмотров в профессиональных командах. У истории про молодого игрока может быть несколько разных этапов: скаут увидел потенциал, команда проверила его на практике, клуб предложил контракт. Самый интересный вопрос в каждом материале — до какого этапа дошло дело.\n\nИсточник: HLTV, 19 февраля 2025 года."));
			}
			if (num >= 24 && num <= 30)
			{
				ArchiveNote("gla1ve-coaching", "gla1ve", "24.11.2025", Plugin.L("What an IGL can bring from the server to coaching", "От коллов к тренерской работе: история gla1ve"), Plugin.L("gla1ve announced his retirement as a player in November 2025 and moved into coaching. His years leading Astralis made him a familiar name, but the change moved his influence from calling mid-round to preparing how the five would handle decisions themselves.\n\nSource: HLTV, 24 November 2025.", "В ноябре 2025 года gla1ve завершил карьеру игрока и объявил о переходе в тренеры. В Astralis его работа была слышна внутри раунда. С тренерского места задачи другие: заранее дать пятёрке способы принимать решения, когда на сервере всё пошло не по плану.\n\nИсточник: HLTV, 24 ноября 2025 года."));
			}
			if (num >= 32 && num <= 40)
			{
				ArchiveNote("dupreeh-desk", "dupreeh", "03.09.2025", Plugin.L("From the server to the desk: dupreeh in 2025", "Из пятёрки в студию: что dupreeh нашёл в аналитике"), Plugin.L("dupreeh began doing broadcast analysis at BLAST Bounty and announced his competitive retirement at the Austin Major. In a later HLTV interview, he discussed learning a new job and how a player's experience shapes his reading of the current meta.\n\nSource: HLTV, 3 September 2025.", "dupreeh начал работать в студии на BLAST Bounty, а на мейджоре в Остине объявил об уходе из соревновательной игры. В интервью HLTV он рассказал, что ему даёт новая работа и как бывший игрок читает изменения меты. Показательный пример того, как опыт игрока остаётся полезным сцене после последней серии.\n\nИсточник: интервью dupreeh для HLTV, 3 сентября 2025 года."));
			}
		}
		if (startGameDate.Month == 11 && num >= 0 && num <= 3)
		{
			BroadcastNote(null, day);
		}
		if (startGameDate.Year == 2026 && startGameDate.Month == 11 && startGameDate.Day == 17 && num >= 4 && num <= 12)
		{
			ArchiveNote("singapore-eligibility", "s1mple", "07.10.2026", Plugin.L("The ruling that opened BC.Game's route to Singapore", "Как BC.Game открыла себе путь на мейджор в Сингапуре"), Plugin.L("Valve allowed the real BC.Game roster with s1mple, Magisk, asap, Senzu and mzinho to qualify through Asia after a regional-assignment question. The ruling changed where the team could qualify. Its results and selection in the current career follow the game's own tournament record.\n\nSource: HLTV, 7 October 2026.", "В реальной сцене Valve разрешила составу BC.Game с s1mple, Magisk, asap, Senzu и mzinho претендовать на приглашение через Азию. Клубу открыли путь через другой регион после вопроса о региональной принадлежности заявки. В этой карьере участие и результаты проверяются по её собственному календарю.\n\nИсточник: HLTV, 7 октября 2026 года."));
		}
	}

	private void ArchiveNote(string key, string subject, string date, string title, string body)
	{
		key = "archive:" + key;
		if (State.CalendarNotes.Add(key))
		{
			string key2 = State.Players.FirstOrDefault(p => p.Value?.Name != null && p.Value.Name.Equals(subject, StringComparison.OrdinalIgnoreCase)).Key;
			CardFigure[] figures = (string.IsNullOrEmpty(key2) ? Array.Empty<CardFigure>() : new CardFigure[1]
			{
				new CardFigure(subject, Plugin.L("Archive", "Архив"), key2)
			});
			Add(new Article(key, _day, Desk.Community, NewsSource.EMTV, title, body, MyClub: false, 3, PendingMail: true, "", "", Outgoing: false, Direct: false, "", new StoryCard(Plugin.L("CS ARCHIVE", "АРХИВ СЦЕНЫ"), subject, date, figures), "", -1, "HLTV", "archive"));
		}
	}

	private void BroadcastNote(DataTournament tournament, int day)
	{
		string text = ((tournament == null) ? "broadcast:season" : ("broadcast:" + tournament.Id));
		if (State.CalendarNotes.Add(text))
		{
			string text2 = tournament?.Name;
			string title = ((tournament == null) ? Plugin.L("StRoGo and m3wsu will cast the Major playoffs in career mode", "StRoGo и m3wsu разберут плей-офф мейджора в эфире") : Plugin.L("StRoGo and m3wsu preview the " + text2 + " playoffs", "StRoGo и m3wsu готовят эфир к плей-офф " + text2));
			string body = ((tournament == null) ? Plugin.L("Career broadcast schedule. StRoGo and m3wsu plan to cast the Major playoffs together. The pair will look at who took the long route through Swiss and what the first bracket matchups mean for the veto.", "Анонс эфира в карьере. StRoGo и m3wsu планируют вместе кастить плей-офф мейджора. До первых матчей разберут, кто прошёл швейцарку через решающую серию и что ждёт команды на вето в первых парах.") : Plugin.L("Career stream preview. Stage 3 is underway at " + text2 + ". As soon as the bracket is set, StRoGo will look at the teams that had to play all five Swiss rounds; m3wsu will go through the map pool and possible deciders.", "Эфир в карьере. На " + text2 + " уже идёт третья стадия. Когда сложится сетка, StRoGo разберёт путь команд, которым понадобились все пять раундов швейцарки. m3wsu посмотрит, какие карты могут уйти в бан сразу и где вероятна третья карта."));
			Add(new Article(text, day, Desk.Tournaments, NewsSource.CS2News, title, body, MyClub: false, 3, PendingMail: true, "streamer", (tournament == null) ? "StRoGo" : "m3wsu", Outgoing: false, Direct: false, "", new StoryCard(Plugin.L("PLAYOFF PREVIEW", "ЭФИР ПЕРЕД ПЛЕЙ-ОФФ"), "StRoGo × m3wsu", text2 ?? Plugin.L("Major broadcast schedule", "Анонс трансляции мейджора"), new CardFigure[2]
			{
				new CardFigure("StRoGo", Plugin.L("Swiss and bracket", "Швейцарка и сетка"), "StRoGo", "author"),
				new CardFigure("m3wsu", Plugin.L("Veto and maps", "Вето и карты"), "m3wsu", "author")
			}), "", -1, "", "broadcast", tournament?.Id ?? ""));
		}
	}

	internal void ObserveUserContract(DealNote deal)
	{
		if (!(deal.From == deal.To))
		{
			State.ClubActions[deal.PlayerId] = deal;
			_store.Changed();
		}
	}

	private void ReadUserRosterChanges(Dictionary<string, PlayerSnapshot> previous, Dictionary<string, PlayerSnapshot> observed)
	{
		if (State.Day < 0 || !State.CoveredTeams.Contains(Club))
		{
			return;
		}
		foreach (var (text2, playerSnapshot2) in observed)
		{
			if (playerSnapshot2.Retired || playerSnapshot2.Team != Club)
			{
				continue;
			}
			previous.TryGetValue(text2, out var playerSnapshot3);
			if (playerSnapshot3?.Team == Club || State.ClubActions.ContainsKey(text2))
			{
				continue;
			}
			if (playerSnapshot3 == null)
			{
				MemberContract memberContract = DataBase<DataPlayers, DataPlayer>.Get(text2)?.Contract;
				if (memberContract == null || !memberContract.IsContract || Plugin.DayOf(memberContract.StartDate) <= State.Day || Plugin.DayOf(memberContract.StartDate) > _day)
				{
					continue;
				}
			}
			string text3 = playerSnapshot3?.Team ?? playerSnapshot2.LoanParent ?? "";
			ObserveUserContract(new DealNote(text2, text3, Club, 0, !string.IsNullOrEmpty(playerSnapshot2.LoanParent), _day));
		}
		PublishClubActions();
	}

	internal void PublishClubActions()
	{
		if (State.ClubActions.Count == 0)
		{
			return;
		}
		DealNote[] array = State.ClubActions.Values.OrderBy(d => d.Day).ToArray();
		foreach (DealNote dealNote in array)
		{
			int anchorDay = dealNote.EffectiveDay > 0 ? Math.Max(dealNote.Day, dealNote.EffectiveDay) : dealNote.Day;
			if (_day - anchorDay > 3)
			{
				State.ClubActions.Remove(dealNote.PlayerId);
				_store.Changed();
				continue;
			}
			DataPlayer player = DataBase<DataPlayers, DataPlayer>.Get(dealNote.PlayerId);
			if (player == null || player.TeamId != dealNote.To || player.Retired)
			{
				continue;
			}
			DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(dealNote.To);
			DataTeam dataTeam2 = (string.IsNullOrEmpty(dealNote.From) ? null : DataBase<DataTeams, DataTeam>.Get(dealNote.From));
			if (dataTeam == null)
			{
				continue;
			}
			MemberContract contract = player.Contract;
			int num2 = ((contract != null && contract.IsContract) ? Plugin.DayOf(contract.StartDate) : dealNote.Day);
			string key = $"club-deal:{player.Id}:{dataTeam.Id}:{num2}";
			if (!State.Feed.Any(a => a.Key == key))
			{
				bool flag = dealNote.Loan || !string.IsNullOrEmpty(player.Contract?.LoanParentTeamId);
				bool flag2 = dataTeam.Id == Club;
				string text = RoleName(player.MainRole);
				DataPlayer[] array2 = StartingFive(dataTeam);
				bool flag3 = array2.Any(p => p.Id == player.Id);
				State.Players.TryGetValue(player.Id, out var valueOrDefault);
				string title = ((flag2 && valueOrDefault?.LoanParent == dataTeam.Id && !flag) ? Plugin.L(player.Nick + " returns from loan to " + dataTeam.Name, player.Nick + " возвращается в " + dataTeam.Name + " из аренды") : (flag ? Plugin.L(dataTeam.Name + " register " + player.Nick + " on loan", dataTeam.Name + " оформляет аренду " + player.Nick) : Plugin.L(player.Nick + " is now registered with " + dataTeam.Name, player.Nick + " теперь в " + dataTeam.Name)));
				string text2 = (flag3 ? Plugin.L($"The new lineup already lists {player.Nick} as a starter. His registered role is {text}.", player.Nick + " уже в основе. Его роль в профиле — " + text + ".") : Plugin.L(player.Nick + " is on the squad list. The current lineup has yet to use him as a starter.", player.Nick + " добавлен в заявку клуба. Место в стартовой пятёрке за ним пока не закреплено."));
				string text3 = (flag2 ? ReadIncoming(dataTeam, player, array2, flag3) : ((dataTeam2 == null) ? "" : RoleFit(player, dataTeam2, null)));
				int loanEndDay = (flag && player.Contract != null) ? Plugin.DayOf(player.Contract.EndDate) : -1;
				string loanEndText = DisplayDate(loanEndDay);
				string text4 = ((flag && loanEndText.Length > 0) ? Plugin.L("The active loan is scheduled to end on " + loanEndText + ".", "По действующему контракту аренда рассчитана до " + loanEndText + ".") : "");
				List<CardFigure> val = new List<CardFigure>
				{
					PlayerFigure(player, text),
					ClubFigure(dataTeam, Plugin.L("Current club", "Текущий клуб"))
				};
				if (dataTeam2 != null)
				{
					val.Insert(1, ClubFigure(dataTeam2, Plugin.L("Previous club", "Предыдущий клуб")));
				}
				Add(new Article(key, _day, Desk.Club, NewsSource.EMTV, title, string.Join("\n\n", new string[3] { text2, text4, text3 }.Where(s => s.Length > 0)), MyClub: true, 6, PendingMail: true, "", "", Outgoing: false, Direct: true, dataTeam.Id, new StoryCard(flag ? Plugin.L("LOAN REGISTERED", "АРЕНДА ОФОРМЛЕНА") : Plugin.L("CLUB REGISTRATION", "НОВАЯ ЗАЯВКА"), player.Nick, (dataTeam2 == null) ? dataTeam.Name : (dataTeam2.Name + " → " + dataTeam.Name), val.ToArray()), "", -1, "HLTV", "record", "", null, new MarketDetails(player.Id, dataTeam2?.Id ?? "", dataTeam.Id, "registered", flag, 0, loanEndDay > 0 ? loanEndDay : -1, dealNote.Fee, "HLTV")));
				Plugin.Logger.LogInfo($"EM Community covered club registration ({(flag ? "loan" : "contract")}, {(flag2 ? "incoming" : "outgoing")}).");
			}
			State.ClubActions.Remove(dealNote.PlayerId);
			_store.Changed();
		}
	}

	private static string ReadIncoming(DataTeam team, DataPlayer player, DataPlayer[] five, bool starter)
	{
		DataPlayer dataPlayer = five.FirstOrDefault(p => p.Id != player.Id && IsAwper(p.MainRole));
		if (!starter && dataPlayer != null && IsAwper(player.MainRole))
		{
			return Plugin.L(dataPlayer.Nick + " currently starts with the AWP. The first official lineup with " + player.Nick + " will tell us how the club splits that role.", $"В нынешней основе с AWP играет {dataPlayer.Nick}. Первый официальный состав с {player.Nick} покажет, как клуб разделит эту роль.");
		}
		if (starter && five.Length > 1)
		{
			string text = string.Join(", ", five.Where(p => p.Id != player.Id).Select(p => p.Nick));
			return Plugin.L("The players alongside him on the current team sheet: " + text + ".", "Вместе с ним в сегодняшней основе заявлены " + text + ".");
		}
		if (five.Length >= 5)
		{
			return Plugin.L(team.Name + " already have a full five. The question for the first match is who keeps his place.", "У " + team.Name + " уже есть пятёрка. По первой серии станет видно, зайдёт ли новичок в состав и кто уступит место.");
		}
		return Plugin.L(team.Name + " have an open starting slot before the next series.", "У " + team.Name + " остаётся вакансия в основе перед следующей серией.");
	}

	private void CoverClubStaff(IReadOnlyDictionary<string, DataTeam> clubs)
	{
		if (State.LastStaffReview >= 0 && _day - State.LastStaffReview < 4)
		{
			return;
		}
		State.LastStaffReview = _day;
		Dictionary<string, StaffSnapshot> val = new Dictionary<string, StaffSnapshot>();
		foreach (var (text2, dataTeam2) in clubs)
		{
			DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, text2);
			StaffSnapshot staffSnapshot = (val[text2] = ((byRoleAndTeam == null) ? new StaffSnapshot("", "") : new StaffSnapshot(byRoleAndTeam.Id, StaffDisplayName(byRoleAndTeam, Plugin.L("Coach", "Тренер")))));
			if (!State.Coaches.TryGetValue(text2, out var staffSnapshot3) || staffSnapshot3.Id == staffSnapshot.Id)
			{
				continue;
			}
			bool myClub = text2 == Club;
			string title = ((byRoleAndTeam == null) ? Plugin.L(dataTeam2.Name + " are between coaches", dataTeam2.Name + " осталась без тренера") : Plugin.L(staffSnapshot.Nick + " takes the coaching role at " + dataTeam2.Name, staffSnapshot.Nick + " возглавил тренерский штаб " + dataTeam2.Name));
			bool hasPrevious = staffSnapshot3.Id.Length > 0;
			bool hasCurrent = byRoleAndTeam != null;
			string text3 = ((!hasPrevious) ? Plugin.L(staffSnapshot.Nick + " fills the vacant coaching role.", staffSnapshot.Nick + " занял вакантную должность.") : ((!hasCurrent) ? Plugin.L(staffSnapshot3.Nick + " is no longer registered as coach. The role is currently vacant.", staffSnapshot3.Nick + " больше не указан тренером клуба. На момент публикации должность вакантна.") : Plugin.L(staffSnapshot.Nick + " replaces " + staffSnapshot3.Nick + " in the club's coaching registration.", $"В заявке {dataTeam2.Name} главным тренером теперь значится {staffSnapshot.Nick}. До него эту должность занимал {staffSnapshot3.Nick}.")));
			Il2CppSystem.Collections.Generic.List<bool> recentSeriesResults = dataTeam2.RecentSeriesResults;
			int num2 = Math.Min(5, recentSeriesResults?.Count ?? 0);
			int num3 = 0;
			for (int i = 0; i < num2; i++)
			{
				if (recentSeriesResults[recentSeriesResults.Count - 1 - i])
				{
					num3++;
				}
			}
			List<CardFigure> val2 = new List<CardFigure>();
			StaffSnapshot staffSnapshot4 = ((byRoleAndTeam != null) ? staffSnapshot : staffSnapshot3);
			if (staffSnapshot4.Id.Length > 0)
			{
				val2.Add(new CardFigure(staffSnapshot4.Nick, Plugin.L("Coach", "Тренер"), staffSnapshot4.Id, "coach"));
			}
			val2.Add(ClubFigure(dataTeam2, Plugin.L("Current club", "Клуб")));
			if (num2 >= 3)
			{
				val2.Add(new CardFigure($"{num3}–{num2 - num3}", Plugin.L("Recent series", "Последние серии")));
				text3 += Plugin.L($"\n\nThe team went {num3}–{num2 - num3} in the last {num2} series. Those results were recorded around the appointment and are context for the transition.", $"\n\nРезультат за последние {num2} серий — {num3}–{num2 - num3}. Это контекст смены штаба. О работе нового тренера судить пока рано.");
			}
			text3 += Plugin.L("\n\nThe playing lineup in today's registration: " + Names(dataTeam2.MainSquad) + ". The next useful comparison is the first series under the new staff setup.", "\n\nУ перехода штаба есть точка отсчёта: сейчас за клуб выходят " + Names(dataTeam2.MainSquad) + ". С этой заявкой можно будет сравнить первую серию после перестановки.");
			Add(new Article($"coach:{text2}:{_day}", _day, Desk.Lineup, NewsSource.EMTV, title, text3, myClub, 4, PendingMail: false, "", "", Outgoing: false, Direct: false, text2, new StoryCard(Plugin.L("COACHING CHANGE", "ПЕРЕМЕНЫ В ШТАБЕ"), staffSnapshot4.Nick, dataTeam2.Name, val2.ToArray()), "", -1, "", "record"));
		}
		State.Coaches = val;
	}

	internal void ObserveClubReleases(RosterRelease release)
	{
		if (release.Club != Club || release.Starters.Length < 4)
		{
			return;
		}
		if (!State.RosterWatches.TryGetValue(Club, out var disbandWatch) || _day - disbandWatch.Day > 8)
		{
			State.RosterWatches[Club] = new DisbandWatch(release.Day, release.Starters);
			_store.Changed();
		}
		DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(Club);
		if (dataTeam != null)
		{
			CheckRosterWatch(dataTeam, State.RosterWatches[Club]);
		}
	}

	private void ReportClosures(Dictionary<string, PlayerSnapshot> previous, Dictionary<string, PlayerSnapshot> observed)
	{
		ILookup<string, string> val = previous.Where(p => p.Value.Main).ToLookup(p => p.Value.Team, p => p.Key, StringComparer.Ordinal);
		string[] array = State.CoveredTeams.Concat(State.RosterWatches.Keys).Distinct().ToArray();
		foreach (string id in array)
		{
			DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(id);
			if (dataTeam == null)
			{
				continue;
			}
			bool flag = id == Club;
			if (State.RosterWatches.TryGetValue(id, out var disbandWatch) && _day - disbandWatch.Day > 8)
			{
				State.RosterWatches.Remove(id);
				_store.Changed();
				disbandWatch = null;
			}
			if (disbandWatch == null)
			{
				string[] array2 = val[id].Take(5).ToArray();
				if (array2.Length < (dataTeam.IsDisbanded ? 1 : 4))
				{
					continue;
				}
				int num2 = array2.Count(player => observed.TryGetValue(player, out var ps) && ps.Team != id);
				if (!dataTeam.IsDisbanded && num2 < (flag ? 1 : 2))
				{
					continue;
				}
				disbandWatch = new DisbandWatch(_day, array2);
				State.RosterWatches[id] = disbandWatch;
				_store.Changed();
			}
			CheckRosterWatch(dataTeam, disbandWatch);
		}
	}

	internal static bool IsRosterBreakup(bool ourClub, int left, int freeAgents, int activeCount)
	{
		if (!ourClub)
		{
			if (left >= 5)
			{
				if (freeAgents < 3)
				{
					return activeCount < 3;
				}
				return true;
			}
			return false;
		}
		return left >= 4;
	}

	private void CheckRosterWatch(DataTeam team, DisbandWatch watch)
	{
		bool ours = team.Id == Club;
		DataPlayer[] array = Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>(Enumerable.Select<string, DataPlayer>((System.Collections.Generic.IEnumerable<string>)watch.Players, (Func<string, DataPlayer>)DataBase<DataPlayers, DataPlayer>.Get), (Func<DataPlayer, bool>)((DataPlayer player) => player != null)));
		DataPlayer[] array2 = Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer player) => player.TeamId != team.Id)));
		DataPlayer[] free = Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer player) => !player.Retired && string.IsNullOrEmpty(player.TeamId))));
		bool isDisbanded = team.IsDisbanded;
		bool flag = IsRosterBreakup(ours, array2.Length, free.Length, team.MainSquad?.Count ?? 0);
		if ((!isDisbanded && !flag) || (!isDisbanded && !ours && Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article a)
		{
			if (a.Key.StartsWith("pause:") && !a.MyClub)
			{
				int num = _day - a.Day;
				if (num >= 0)
				{
					return num < 45;
				}
				return false;
			}
			return false;
		})) || Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.ReportTeam == team.Id && a.Key.StartsWith("pause:") && _day >= a.Day && _day - a.Day < (ours ? 12 : 180))))
		{
			return;
		}
		DataPlayer[] array3 = Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer player) => !player.Retired && !string.IsNullOrEmpty(player.TeamId))));
		string text = (isDisbanded ? Plugin.L(team.Name + " suspend competition", team.Name + " приостанавливает выступления") : ((array2.Length >= 5) ? Plugin.L(team.Name + " releases its former starting five", team.Name + " распускает прежнюю пятёрку") : Plugin.L("Four starters leave " + team.Name, "Четыре игрока покинули основу " + team.Name)));
		string text2 = (isDisbanded ? Plugin.L($"The career now records {team.Name} as inactive. The club's last tracked lineup included {string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)))}.", $"В карьере {team.Name} отмечена как неактивная. Последняя отслеживаемая основа: {string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)))}.") : Plugin.L($"Across the last several days, {string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)))} left {team.Name}. The organisation remains active.", $"За последние несколько дней {team.Name} покинули {string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)))}. Организация продолжает работу."));
		if (free.Length != 0)
		{
			text2 = string.Concat(new string[5]
			{
				text2,
				"\n\n",
				Plugin.L("Free agents: ", "Свободные агенты: "),
				string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)free, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick))),
				"."
			});
		}
		if (array3.Length != 0)
		{
			text2 = string.Concat(new string[5]
			{
				text2,
				"\n\n",
				Plugin.L("Already registered elsewhere: ", "Уже в других командах: "),
				string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array3, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick + " → " + TeamName(p.TeamId)))),
				"."
			});
		}
		System.Collections.Generic.IEnumerable<DataPlayer> enumerable = Enumerable.Where<DataPlayer>(Enumerable.Except<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (System.Collections.Generic.IEnumerable<DataPlayer>)array2), (Func<DataPlayer, bool>)((DataPlayer p) => !p.Retired));
		if (!isDisbanded && Enumerable.Any<DataPlayer>(enumerable))
		{
			text2 = string.Concat(new string[5]
			{
				text2,
				"\n\n",
				Plugin.L("Still at the club: ", "В клубе остались: "),
				string.Join(", ", Enumerable.Select<DataPlayer, string>(enumerable, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick))),
				"."
			});
		}
		CardFigure[] figures = Enumerable.ToArray<CardFigure>(Enumerable.Concat<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)new CardFigure[1] { ClubFigure(team, isDisbanded ? Plugin.L("Inactive", "Не выступает") : Plugin.L("Roster change", "Состав распущен")) }, Enumerable.Select<DataPlayer, CardFigure>(Enumerable.Take<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)(isDisbanded ? array : array2), 4), (Func<DataPlayer, CardFigure>)((DataPlayer p) => PlayerFigure(p, Enumerable.Contains<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)free, p) ? Plugin.L("Free agent", "Свободный агент") : Plugin.L("Previous lineup", "Прежняя основа"))))));
		if (Add(new Article($"pause:{team.Id}:{_day}", _day, Desk.Community, NewsSource.CS2News, text, text2, ours, 6, PendingMail: true, "", "", Outgoing: false, Direct: false, team.Id, new StoryCard(isDisbanded ? Plugin.L("CLUB INACTIVE", "КЛУБ ПРИОСТАНОВИЛСЯ") : Plugin.L("ROSTER BREAKUP", "РОСПУСК СОСТАВА"), team.Name, text, figures), "", -1, "", "record")))
		{
			State.RosterWatches.Remove(team.Id);
			_store.Changed();
			Plugin.Logger.LogInfo($"EM Community covered a roster breakup ({array2.Length} departures; inactive={isDisbanded}; our club={ours}).");
		}
	}

	private bool IsMarketTopicLive(Article article)
	{
		if (article.Market == null)
		{
			return true;
		}
		DataPlayer p = DataBase<DataPlayers, DataPlayer>.Get(article.Market.Player);
		if (p == null || p.Retired)
		{
			return false;
		}
		return string.IsNullOrEmpty(article.Market.From) || p.TeamId == article.Market.From;
	}

	private void CommunityReplies()
	{
		if (State.Feed.Any(a => a.Key.StartsWith("reaction:", StringComparison.Ordinal) && _day - a.Day >= 0 && _day - a.Day < 3))
		{
			return;
		}
		Article lastReaction = State.Feed.LastOrDefault(a => a.Key.StartsWith("reaction:", StringComparison.Ordinal));
		IOrderedEnumerable<Article> val = State.Feed
			.Where(a =>
			{
				int num = _day - a.Day;
				return num >= 1 && num <= 5 && (a.Key.StartsWith("market:", StringComparison.Ordinal) || a.Key.StartsWith("market-update:", StringComparison.Ordinal) || a.Key.StartsWith("market-close:", StringComparison.Ordinal) || a.Key.StartsWith("winner:", StringComparison.Ordinal) || a.Key.StartsWith("retired:", StringComparison.Ordinal) || a.Key.StartsWith("club-deal:", StringComparison.Ordinal) || a.Key.StartsWith("pause:", StringComparison.Ordinal) || a.Key.StartsWith("rank:", StringComparison.Ordinal) || a.Key.StartsWith("lineup:", StringComparison.Ordinal) || a.Key.StartsWith("scout:", StringComparison.Ordinal) || a.Key.StartsWith("match:", StringComparison.Ordinal) || a.Key.StartsWith("swiss:", StringComparison.Ordinal) || a.Key.StartsWith("form:", StringComparison.Ordinal) || a.Key.StartsWith("coach:", StringComparison.Ordinal) || (a.Key.StartsWith("awards:", StringComparison.Ordinal) && a.Evidence == "record")) && !a.PendingMail;
			})
			.OrderByDescending(a => a.Key.StartsWith("club-deal:", StringComparison.Ordinal) || a.Key.StartsWith("pause:", StringComparison.Ordinal))
			.ThenBy(a => lastReaction != null && a.MyClub == lastReaction.MyClub)
			.ThenByDescending(a => a.Priority)
			.ThenByDescending(a => a.Day);
		HashSet<string> completed = new HashSet<string>(StringComparer.Ordinal);
		foreach (Article a in State.Feed)
		{
			if (a.Key.StartsWith("reaction:", StringComparison.Ordinal) || a.Key.StartsWith("market-close:", StringComparison.Ordinal))
			{
				int idx = a.Key.IndexOf(':') + 1;
				completed.Add(a.Key.Substring(idx));
			}
			else if (a.Key.StartsWith("stream:final:", StringComparison.Ordinal))
			{
				completed.Add("winner:" + a.Key.Substring("stream:final:".Length));
			}
			int takeIdx = a.Key.IndexOf(":take:", StringComparison.Ordinal);
			if (takeIdx > 0)
			{
				completed.Add(a.Key.Substring(0, takeIdx));
			}
		}
		HashSet<string> live = State.MarketStories.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
		Article[] candidates = val
			.Where(a => !string.IsNullOrEmpty(a.ReportTeam)
				&& !completed.Contains(a.Key)
				&& ((!a.Key.StartsWith("market:", StringComparison.Ordinal) && !a.Key.StartsWith("market-update:", StringComparison.Ordinal))
					|| (live.Contains(TopicKey(a)) && IsMarketTopicLive(a))))
			.Take(8)
			.ToArray();
		bool preferSpecialized = !string.IsNullOrEmpty(lastReaction?.CommunityAngle);
		Article topic = null;
		DataTeam dataTeam = null;
		foreach (Article candidate in candidates)
		{
			DataTeam candidateTeam = DataBase<DataTeams, DataTeam>.Get(candidate.ReportTeam);
			if (candidateTeam == null)
			{
				continue;
			}
			bool communityOnly = candidate.Key.StartsWith("market-close:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("form:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("coach:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("awards:", StringComparison.Ordinal);
			bool dedicatedOnly = candidate.Key.StartsWith("club-deal:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("pause:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("retired:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("winner:", StringComparison.Ordinal)
				|| candidate.Key.StartsWith("scout:", StringComparison.Ordinal);
			if (communityOnly)
			{
				if (TryCommunityEdition(candidate, candidateTeam))
				{
					return;
				}
				continue;
			}
			if (dedicatedOnly)
			{
				topic = candidate;
				dataTeam = candidateTeam;
				break;
			}
			if (!preferSpecialized && TryCommunityEdition(candidate, candidateTeam))
			{
				return;
			}
			topic = candidate;
			dataTeam = candidateTeam;
			break;
		}
		if (topic == null)
		{
			return;
		}
		string teamName = dataTeam.Name ?? topic.ReportTeam;
		string text = PickContributor(EditorialBeat.Roster, BylineFor(topic), "analyst").Name;
		string text2 = "analyst";
		List<CardFigure> val2 = new List<CardFigure> { ClubFigure(dataTeam, Plugin.L("Club", "Клуб")) };
		string label = Plugin.L("TACTICAL NOTES", "РАЗБОР СОСТАВА");
		CardFigure[] topicFigures = topic.Card?.Figures;
		CardFigure cardFigure = topicFigures?.FirstOrDefault(f => f != null && f.Kind == "player" && !string.IsNullOrEmpty(f.Id));
		DataPlayer dataPlayer = ((cardFigure == null) ? null : DataBase<DataPlayers, DataPlayer>.Get(cardFigure.Id));
		string text3;
		string text6;
		if (topic.Key.StartsWith("club-deal:", StringComparison.Ordinal) && dataPlayer != null)
		{
			bool awper = IsAwper(dataPlayer.MainRole);
			DataPlayer dataPlayer2 = SpotlightPlayer(awper ? "deko" : "chopper");
			text = dataPlayer2?.Id ?? (awper ? "deko" : "chopper");
			text2 = ((dataPlayer2 == null) ? "streamer" : "player");
			label = Plugin.L("PLAYER BREAKDOWN", "РАЗБОР ПОДПИСАНИЯ");
			text3 = Plugin.L(dataPlayer.Nick + " at " + teamName + ": what to look for in the first match", dataPlayer.Nick + " в " + teamName + ": что будет видно уже в первом матче");
			DataPlayer[] array = StartingFive(dataTeam);
			string text4 = string.Join(", ", array.Select(p => p.Nick));
			string text5 = (awper ? Plugin.L("The first clue is when they can afford the AWP and whether the rifle pair can protect the first buy. One hot map by the newcomer tells less than how they play the rounds before it.", "При первом выходе с AWP интереснее не счёт, а когда команда может дать ему винтовку и кто прикрывает первую закупку. Одна яркая карта не покажет, как пятёрка выстроила обычные раунды до неё.") : Plugin.L("Watch the first contact and the trade. If the same two players are consistently in those positions, the team already has an idea of how to use the signing.", "Посмотрите, с кем он идёт на первый контакт и кто играет на размене. Если одна и та же пара работает так несколько раундов подряд, значит у команды уже есть план, куда встроить новичка."));
			text6 = Plugin.L("The current five is " + text4 + ". " + RecentForm(dataTeam), "Текущая основа — " + text4 + ". " + RecentForm(dataTeam)) + "\n\n" + text5;
			val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
		}
		else if (topic.Key.StartsWith("pause:", StringComparison.Ordinal))
		{
			text = "RETAKE NEWS";
			text2 = "media";
			label = Plugin.L("ROSTER BREAKDOWN", "ПОСЛЕ РОСПУСКА СОСТАВА");
			text3 = Plugin.L(teamName + ": where the former five can go", teamName + ": что дальше у бывшей пятёрки");
			CardFigure[] array2 = topicFigures?.Where(f => f != null && f.Kind == "player").ToArray() ?? Array.Empty<CardFigure>();
			string text7 = string.Join(", ", array2.Select(f => f.Label ?? "").Where(s => s.Length > 0));
			text6 = Plugin.L("We are following the players from the old core: " + text7 + ". The free-agent list is useful here, but the next real update will be a player turning up in a new team's registration.", "Следим за игроками прежней основы: " + text7 + ". По списку свободных агентов видно, кто доступен сейчас. Новый повод вернуться к истории появится, когда кто-то из них присоединится к другому клубу.");
			val2.AddRange(array2);
		}
		else if (topic.Key.StartsWith("market:", StringComparison.Ordinal) || topic.Key.StartsWith("market-update:", StringComparison.Ordinal))
		{
			MarketStory marketStory = State.MarketStories.FirstOrDefault(m => m.Key == TopicKey(topic));
			if (dataPlayer == null || dataPlayer.Retired || dataPlayer.TeamId != dataTeam.Id || marketStory == null)
			{
				return;
			}
			DataTeam dataTeam2 = (string.IsNullOrEmpty(marketStory.To) ? null : DataBase<DataTeams, DataTeam>.Get(marketStory.To));
			MarketDetails marketDetails = topic.Market ?? new MarketDetails(marketStory.Player, marketStory.From, marketStory.To, marketStory.Signal, marketStory.Loan, marketStory.Months, marketStory.EffectiveDay, 0, marketStory.Voice);
			(text3, text6, text, text2, label) = MarketReaction(topic, marketStory, marketDetails, dataPlayer, dataTeam, dataTeam2);
			val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
			if (dataTeam2 != null)
			{
				val2.Add(ClubFigure(dataTeam2, marketDetails.Loan ? Plugin.L("Potential loan club", "Возможный арендатор") : Plugin.L("Club in talks", "Клуб в переговорах")));
			}
		}
		else if (topic.Key.StartsWith("match:", StringComparison.Ordinal) && dataPlayer != null)
		{
			Contributor contributor = ((teamName.Contains("Spirit", StringComparison.OrdinalIgnoreCase) && !State.Feed.Any(a => a.Byline == "chopper" && _day - a.Day >= 0 && _day - a.Day < 21)) ? Contributors.First(c => c.Name == "chopper") : PickContributor(EditorialBeat.Performance, BylineFor(topic)));
			text = contributor.Name;
			CardFigure[] array3 = topicFigures?.Where(f => f != null && string.IsNullOrEmpty(f.Id)).ToArray() ?? Array.Empty<CardFigure>();
			string text13 = string.Join(" · ", array3.Select(f => (f.Detail ?? "") + " " + (f.Label ?? "")).Where(s => s.Trim().Length > 0));
			if (text13.Length == 0)
			{
				return;
			}
			text2 = contributor.Kind;
			string defaultTake = contributor.Lens switch
			{
				"damage" => Plugin.L("I'd start with damage per round. Compare the pressure across the series before drawing a conclusion from the kill totals.", "Я бы начал с урона за раунд. Сначала сравните вклад за всю серию, а потом уже смотрите, кто закончил с большим числом фрагов."),
				"maps" => Plugin.L("The number that still matters for the team is the map score. Look at the recorded map split and ask where the performance actually converted into a win.", "Для команды по-прежнему важен счёт по картам. По разбивке серии видно, где личные цифры удалось превратить в победу, а где очков не хватило."),
				"sample" => Plugin.L("This is a single series. Put it next to the player's next performance before calling it a change in form.", "Пока это одна серия. Я бы сравнил её со следующим выступлением игрока, прежде чем говорить, что он вышел на новый уровень."),
				"roles" => Plugin.L("I would read the numbers beside the player's role. A rifler and a dedicated AWPer rarely get the same situations.", "Я бы смотрел на цифры рядом с ролью игрока. У Rifler и AWPer редко одинаковые задачи на карте."),
				"broadcast" => Plugin.L("I would look at the deciding map first and compare the result with the split after the opener.", "Разобрал бы сначала решающую карту и сравнил её с тем, как началась серия."),
				"scene" => Plugin.L("The team score makes a good lead, but check which players actually converted their rounds.", "Счёт хорош для заголовка, но в таблице видно, у кого реально получались результативные раунды."),
				"calling" => Plugin.L("For a captain the test is whether the five can repeat the same result on a different map.", "Для капитана проверка простая: сможет ли пятёрка повторить эту игру на другой карте."),
				"results" => Plugin.L("Put the individual line next to the maps. A close series and a blowout can produce very different team stories.", "Сопоставьте индивидуальную строку со счётом карт. Близкая серия и разгром оставляют совсем разные вопросы к команде."),
				_ => Plugin.L("The number on the scoreboard jumps out. If I watched one map back, I'd start with the closest one and ask which side actually finished the job.", "Цифры в глаза бросаются сразу. Если пересматривать одну карту, я бы взял самую близкую по счёту. Там интереснее всего, кто дожал концовку."),
			};
			string verifiedStats = dataPlayer.Nick + " · " + text13 + ".";
			(text3, text6, label) = SeriesVoice(contributor, topic, dataPlayer.Nick, verifiedStats, defaultTake);
			if (TryCarry(topic.BoxScore, out ScorePlayer carryLead, out int share, out int gap))
			{
				val2.Insert(0, new CardFigure(carryLead.Name, $"{share}%", carryLead.Id));
				val2.Add(new CardFigure($"+{gap}", Plugin.L("Kills over next teammate", "Фрагов отрыва")));
			}
			else
			{
				val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
				val2.AddRange(array3.Take(2));
			}
		}
		else if (topic.Key.StartsWith("swiss:", StringComparison.Ordinal) && topicFigures != null && topicFigures.Length >= 3 && topicFigures[1] != null && topicFigures[2] != null)
		{
			Contributor contributor2 = PickContributor(EditorialBeat.Swiss, BylineFor(topic));
			text = contributor2.Name;
			text2 = contributor2.Kind;
			CardFigure cardFigure2 = topicFigures[1];
			CardFigure cardFigure3 = topicFigures[2];
			string previousTake = cardFigure2.Label switch
			{
				"3–2" => Plugin.L("At 2–2 one series decided the entire stage.", "На 2–2 весь этап решала одна серия."),
				"3–0" => Plugin.L("A clean run leaves preparation time before the next stage.", "Сухой проход оставляет время на подготовку к следующему этапу."),
				"0–3" => Plugin.L("Three straight losses are a stage-wide problem.", "Три поражения подряд — это история всего этапа."),
				_ => Plugin.L("Compare the last opponent with the rest of the stage before judging the run.", "Последнюю серию стоит сравнить с остальными матчами этапа."),
			};
			(text3, text6, label) = SwissVoice(contributor2, teamName, cardFigure2, cardFigure3, previousTake);
			val2.Add(cardFigure2);
			val2.Add(cardFigure3);
		}
		else if (topic.Key.StartsWith("scout:", StringComparison.Ordinal) && dataPlayer != null)
		{
			label = Plugin.L("FROM THE COACH", "ЗАМЕТКА ТРЕНЕРА");
			DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, dataTeam.Id);
			string coachName = StaffDisplayName(byRoleAndTeam);
			if (byRoleAndTeam != null && coachName.Length > 0)
			{
				text2 = "coach";
				text = byRoleAndTeam.Id;
				val2.Insert(0, new CardFigure(coachName, Plugin.L("Coach", "Тренер"), byRoleAndTeam.Id, "coach"));
			}
			text3 = Plugin.L(dataPlayer.Nick + " and the available places in " + teamName, dataPlayer.Nick + " и места в пятёрке " + teamName);
			text6 = ScoutAngle(dataPlayer, dataTeam, null) + "\n\n" + Plugin.L("Today’s starters are " + Names(dataTeam.MainSquad) + ". Which role would you change?", "Сейчас играют " + Names(dataTeam.MainSquad) + ". Какую роль вы бы пересмотрели первой?");
			val2.Add(PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
		}
		else if (topic.Key.StartsWith("retired:", StringComparison.Ordinal) && dataPlayer != null)
		{
			label = Plugin.L("CAREER RETROSPECTIVE", "ПОСЛЕ УХОДА ИГРОКА");
			text3 = Plugin.L("What " + teamName + " have left after " + dataPlayer.Nick, "Что осталось у " + teamName + " после ухода " + dataPlayer.Nick);
			text6 = Plugin.L("The squad sheet now lists " + Names(dataTeam.MainSquad) + ". The next entry to check is who takes over the retired player's responsibilities.", $"Сейчас за клуб играют {Names(dataTeam.MainSquad)}. Теперь стоит следить за тем, кто возьмёт на себя прежнюю роль {dataPlayer.Nick}.");
			val2.Insert(0, PlayerFigure(dataPlayer, Plugin.L("Career closed", "Завершил карьеру")));
		}
		else if (topic.Key.StartsWith("winner:", StringComparison.Ordinal))
		{
			label = Plugin.L("AFTER THE FINAL", "ПОСЛЕ ФИНАЛА");
			text3 = Plugin.L(teamName + " after the trophy", teamName + " после трофея");
			text6 = Plugin.L("At the centre of this run is " + Names(dataTeam.MainSquad) + ". The next comparison is whether the same five can carry this result into their next event.", "В стартовой пятёрке сейчас " + Names(dataTeam.MainSquad) + ". Следующий турнир покажет, удастся ли этой же пятёрке удержать планку.");
			if (dataPlayer != null)
			{
				text6 += Plugin.L("\n\nThe game named " + dataPlayer.Nick + " MVP of the event.", "\n\nMVP турнира по данным игры — " + dataPlayer.Nick + ".");
				val2.Insert(0, PlayerFigure(dataPlayer, "MVP"));
			}
		}
		else if (topic.Key.StartsWith("rank:", StringComparison.Ordinal))
		{
			label = Plugin.L("RANKING REVIEW", "РАЗБОР РЕЙТИНГА");
			if (topicFigures == null || topicFigures.Length == 0)
			{
				return;
			}
			string text16 = string.Join(", ", topicFigures.Where(f => f != null).Take(3).Select(f => (f.Detail ?? "") + " " + (f.Label ?? "")));
			text3 = Plugin.L(teamName + " · why the ranking matters", teamName + " · что значит движение в рейтинге");
			text6 = Plugin.L((topic.Title ?? "") + " in the latest snapshot. Next week we will see whether the change sticks. Current five: " + Names(dataTeam.MainSquad) + ".", (topic.Title ?? "") + " в последнем срезе. Теперь интересно, удержит ли клуб новую позицию через неделю. Сейчас за клуб выходят " + Names(dataTeam.MainSquad) + ".");
			text6 += Plugin.L("\n\nThe teams to compare at the top: " + text16 + ".", "\n\nДля сравнения, кто занял верхние места в том же срезе: " + text16 + ".");
		}
		else
		{
			if (dataPlayer == null)
			{
				return;
			}
			text = "RETAKE NEWS";
			text2 = "media";
			DataPlayer[] array6 = StartingFive(dataTeam);
			DataPlayer dataPlayer3 = array6.FirstOrDefault(p => p.IsIGL);
			DataPlayer dataPlayer4 = array6.FirstOrDefault(p => IsAwper(p.MainRole));
			text3 = ((dataPlayer3 == null) ? Plugin.L(teamName + "'s rebuild still has an open question", "Что осталось открытым после замены в " + teamName) : Plugin.L(dataPlayer3.Nick + " keeps the calls in the updated " + teamName + " five", dataPlayer3.Nick + " ведёт коллы в обновлённой основе " + teamName));
			text6 = Plugin.L("The latest five is " + Names(dataTeam.MainSquad) + ".", "В основе сейчас играют " + Names(dataTeam.MainSquad) + ".") + "\n\n" + ((dataPlayer4 == null) ? Plugin.L("There is no designated AWPer in the five. We will check the first match after the change.", "Отдельный вопрос к первой игре после замены: в основе никто не указан как AWPer.") : Plugin.L("The lineup still has a designated AWP: " + dataPlayer4.Nick + ". The next series will show how the change works on the server.", "В пятёрке есть штатный AWPer — " + dataPlayer4.Nick + ". Ближайшая серия покажет, как состав распределит задачи на сервере."));
			val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
		}
		if (text2 == "player" && text.Equals("chopper", StringComparison.OrdinalIgnoreCase))
		{
			KeyValuePair<string, PlayerSnapshot> val3 = State.Players.FirstOrDefault(p => p.Value?.Name != null && p.Value.Name.Equals("chopper", StringComparison.OrdinalIgnoreCase));
			if (val3.Key != null)
			{
				text = val3.Key;
			}
			else
			{
				text2 = "streamer";
			}
		}
		string byline = ((text2 == "coach") ? StaffDisplayName(DataBase<DataStaffs, DataStaff>.Get(text), text) : ((text2 == "player") ? (State.Players.TryGetValue(text, out var playerSnapshot) ? playerSnapshot.Name : (DataBase<DataPlayers, DataPlayer>.Get(text)?.Nick ?? text)) : text));
		string title = val2.FirstOrDefault(f => f.Kind == "player")?.Label ?? teamName;
		string topicTitle = topic.Title ?? "";
		Add(new Article("reaction:" + topic.Key, _day, Desk.Community, NewsSource.EMTV, text3, text6 + "\n\n" + Plugin.L("Related story: «" + topicTitle + "».", "К новости «" + topicTitle + "»."), topic.MyClub, 3, PendingMail: true, text2, text, Outgoing: false, Direct: false, dataTeam.Id, new StoryCard(label, title, text3, val2.ToArray()), TopicKey(topic), -1, byline, "opinion", topic.TournamentId ?? ""));
	}

	private DataPlayer SceneCaptain(DataTeam team, DataTeam buyer)
	{
		KeyValuePair<string, PlayerSnapshot>[] array = State.Players
			.Where(p => p.Value != null && p.Value.Captain && p.Value.Team != Club && p.Value.Team != team.Id && p.Value.Team != buyer?.Id && !p.Value.Retired && CoreRegion(p.Value.Team, team.Country))
			.ToArray();
		if (array.Length == 0)
		{
			return null;
		}
		string key = array
			.OrderBy(p => State.Feed.Count(a => a.SenderId == p.Key && _day - a.Day < 30))
			.ThenByDescending(p => p.Value.Name != null && p.Value.Name.Equals("chopper", StringComparison.OrdinalIgnoreCase))
			.ThenBy(p => p.Value.Name ?? "", StringComparer.OrdinalIgnoreCase)
			.First().Key;
		return DataBase<DataPlayers, DataPlayer>.Get(key);
	}

	private static bool CoreRegion(string id, string country)
	{
		string text = DataBase<DataTeams, DataTeam>.Get(id)?.Country;
		if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(country))
		{
			return false;
		}
		if (text == country)
		{
			return true;
		}
		string[] array = new string[5] { "Russia", "Ukraine", "Kazakhstan", "Belarus", "Uzbekistan" };
		return array.Contains(text) && array.Contains(country);
	}

	private Contributor PickContributor(EditorialBeat beat, string exclude = null, string kind = null)
	{
		Dictionary<string, (int Count, int LastDay)> recent = State.Feed
			.Where(a => _day - a.Day >= 0 && _day - a.Day <= 45)
			.GroupBy(a => a.SenderId ?? "")
			.ToDictionary(g => g.Key, g => (g.Count(), g.Max(a => a.Day)));
		Contributor chosen = Contributors
			.Where(c => c.Name != exclude && (kind == null || c.Kind == kind) && c.Beats.Contains(beat))
			.OrderBy(c => recent.TryGetValue(c.Name, out var v) ? v.Count : 0)
			.ThenBy(c => recent.TryGetValue(c.Name, out var v) ? v.LastDay : -1)
			.FirstOrDefault();
		if (chosen != null)
		{
			return chosen;
		}
		return Contributors.FirstOrDefault(c => (kind == null || c.Kind == kind) && c.Beats.Contains(beat))
			?? Contributors.FirstOrDefault(c => kind == null || c.Kind == kind)
			?? Contributors[0];
	}

	private static string RoleName(PlayerMainRole role)
	{
		bool awper = (role & PlayerMainRole.AWPer) != 0;
		bool rifler = (role & PlayerMainRole.Rifler) != 0;
		if (awper && rifler)
		{
			return "AWPer / Rifler";
		}
		if (awper)
		{
			return "AWPer";
		}
		if (rifler)
		{
			return "Rifler";
		}
		return Plugin.L("unspecified", "роль не указана");
	}

	private static string EditorialStatus(DataPlayer player, DataTeam team)
	{
		HashSet<string> val = Ids(team.MainSquad);
		string text = (val.Contains(player.Id) ? Plugin.L("in the starting five", "в основе") : Plugin.L("outside the starting five", "вне основы"));
		string text2 = Plugin.L($"{player.Nick}, {player.Age}, is {text}. Listed role: {RoleName(player.MainRole)}.", $"{player.Nick}, {RuYears(player.Age)}, сейчас {text}. Его роль в составе — {RoleName(player.MainRole)}.");
		if (player.IsIGL && val.Contains(player.Id))
		{
			text2 += Plugin.L(" The player is also listed as the in-game leader.", " Ещё он указан капитаном пятёрки.");
		}
		return text2;
	}

	private static string DisplayDate(int day)
	{
		if (day <= 0 || day >= DateTime.MaxValue.Ticks / 864000000000L)
		{
			return "";
		}
		return new DateTime(day * 864000000000L).ToString("dd.MM.yyyy");
	}

	private static DataPlayer[] StartingFive(DataTeam club)
	{
		return Ids(club?.MainSquad).Select(DataBase<DataPlayers, DataPlayer>.Get).Where(p => p != null).ToArray();
	}

	private static string RoleFit(DataPlayer player, DataTeam origin, DataTeam buyer)
	{
		DataPlayer[] array = StartingFive(buyer ?? origin);
		DataPlayer[] array2 = array.Where(p => p.Id != player.Id).ToArray();
		DataPlayer dataPlayer = array2.FirstOrDefault(p => p.IsIGL);
		DataPlayer dataPlayer2 = array2.FirstOrDefault(p => IsAwper(p.MainRole));
		if (buyer == null)
		{
			if (!array.Any(p => p.Id == player.Id))
			{
				return Plugin.L(player.Nick + " is already outside the starting five. The players who started together can stay in place if the club finds a deal.", player.Nick + " уже вне основы. Если по нему договорятся, действующая пятёрка сможет продолжить играть без изменений.");
			}
			if (player.IsIGL)
			{
				return Plugin.L("The starting five would lose its IGL. The next roster should show who takes over calling for " + origin.Name + ".", "Из основы уйдёт IGL. Для " + origin.Name + " первый вопрос после сделки — кто заберёт коллы.");
			}
			return Plugin.L(player.Nick + " is among " + origin.Name + "'s starters. A move would open a spot in the active lineup.", player.Nick + " выходит в основе " + origin.Name + ". Если игрок уйдёт, клубу понадобится пятый на сервере.");
		}
		if (player.IsIGL && dataPlayer != null)
		{
			return Plugin.L($"{dataPlayer.Nick} is the current IGL at {buyer.Name}. {player.Nick}'s history as a caller makes the first lineup worth checking: captaincy does not travel with the deal.", $"За коллы в {buyer.Name} сейчас отвечает {dataPlayer.Nick}. У {player.Nick} тоже есть опыт IGL. Фамилия в заявке ответит, кто играет, а отметка IGL — кому доверили коллы.");
		}
		if (IsAwper(player.MainRole))
		{
			if (dataPlayer2 != null)
			{
				return Plugin.L($"{dataPlayer2.Nick} is listed as the AWPer for {buyer.Name}. If {player.Nick} joins, the first lineup will show whether {dataPlayer2.Nick} keeps the AWP, changes role or sits out.", $"AWPer у {buyer.Name} сейчас {dataPlayer2.Nick}. По первой пятёрке с {player.Nick} станет видно, останется ли у {dataPlayer2.Nick} AWP, поменяет ли он роль или сядет в запас.");
			}
			return Plugin.L(buyer.Name + " have no designated AWPer in their current lineup. This is a natural fit if the club wants a full-time AWP.", "У " + buyer.Name + " сейчас нет игрока с ролью AWPer в основе. Если клуб ищет штатного игрока с AWP, у сделки есть понятная спортивная логика.");
		}
		if (array.Length < 5)
		{
			return Plugin.L($"{buyer.Name} list {array.Length} starters. {player.Nick} could fill the vacancy while keeping the available players together.", $"У {buyer.Name} сейчас в основе {RuPlayers(array.Length)} из пяти. {player.Nick} может закрыть вакансию без ещё одной замены.");
		}
		if (dataPlayer != null)
		{
			return Plugin.L($"{buyer.Name} already have a full five with {dataPlayer.Nick} calling. For {player.Nick}, the real question is which spot opens and which duties move with it.", $"У {buyer.Name} полный состав, коллы ведёт {dataPlayer.Nick}. Стоит смотреть, чьё место освободится для {player.Nick} и что из прежних обязанностей останется у этой позиции.");
		}
		return Plugin.L(buyer.Name + " already have a full five. The listed role is " + RoleName(player.MainRole) + ". The current data do not identify a specific player to replace.", $"У {buyer.Name} уже собрана пятёрка. В профиле {player.Nick} стоит {RoleName(player.MainRole)}. По общей роли нельзя определить, чьё место он займёт.");
	}

	private static string ContractTerms(MarketDetails market)
	{
		List<string> val = new List<string>();
		if (market.Loan && market.Months > 0)
		{
			val.Add(Plugin.L($"Loan term in the file: {market.Months} mo.", $"Срок по условиям аренды — {market.Months} мес."));
		}
		string effectiveDate = DisplayDate(market.EffectiveDay);
		if (effectiveDate.Length > 0)
		{
			val.Add((market.Status == "registered") ? Plugin.L("Scheduled end: " + effectiveDate + ".", "Дата окончания по контракту — " + effectiveDate + ".") : Plugin.L("Effective date in the agreement: " + effectiveDate + ".", "Дата начала по соглашению — " + effectiveDate + "."));
		}
		if (market.Fee > 0)
		{
			val.Add(market.Loan ? Plugin.L($"Listed loan fee: {market.Fee:N0}.", $"Сумма за аренду по соглашению — {market.Fee:N0}.") : Plugin.L($"Listed transfer fee: {market.Fee:N0}.", $"Сумма трансфера по соглашению — {market.Fee:N0}."));
		}
		return string.Join(" ", val);
	}

	private string MarketAnalysis(DataPlayer player, DataTeam origin, DataTeam buyer, DataTeam rival, string format, string voice, MarketDetails market, string facts)
	{
		string terms = ContractTerms(market);
		Il2CppSystem.Collections.Generic.List<bool> list = buyer?.RecentSeriesResults;
		int num = Math.Min(5, list?.Count ?? 0);
		int num2 = 0;
		for (int i = 0; i < num; i++)
		{
			if (list[list.Count - 1 - i])
			{
				num2++;
			}
		}
		string fit = RoleFit(player, origin, buyer);
		string form = ((num >= 3) ? Plugin.L($"{buyer.Name} are {num2}–{num - num2} in their last {num} series.", $"У {buyer.Name} баланс {num2}–{num - num2} за последние {num} серий.") : "");
		string originFit = RoleFit(player, origin, null);
		string otherSide = (format == "loan-agreed" || format == "loan" || format == "loan-listed")
			? Plugin.L("The parent contract stays with " + origin.Name + ". A permanent signing would take a new agreement.", "Основной контракт остаётся у " + origin.Name + ". Для полноценного трансфера клубам понадобится отдельная сделка.")
			: (format == "race" && rival != null)
				? RoleFit(player, origin, rival)
				: (format == "listed")
					? EditorialStatus(player, origin)
					: (format == "agreed")
						? originFit
						: ((buyer == null) ? "" : form);
		return MarketLedger(voice, facts, fit, terms, otherSide, form);
	}

	private void RunHistoricalMarket()
	{
		if (!Plugin.HistoricalMarket)
		{
			return;
		}
		Il2CppSystem.DateTime startGameDate = GlobalValues.StartGameDate;
		Il2CppSystem.DateTime currentDate = GlobalValues.CurrentDate;
		if (startGameDate.Year != 2026 || startGameDate.Month != 1 || startGameDate.Day != 1 || currentDate.Year != 2026)
		{
			return;
		}
		HistoricalMove[] faZeTimeline = FaZeTimeline;
		foreach (HistoricalMove historicalMove in faZeTimeline)
		{
			if (!State.ScenarioMoves.ContainsKey(historicalMove.Key))
			{
				int num = (int)(new DateTime(2026, historicalMove.Month, historicalMove.Day).Ticks / 864000000000L);
				if (HistoricalMoveWindow(_day - num))
				{
					TryHistoricalMove(historicalMove, currentDate);
				}
			}
		}
	}

	internal static bool HistoricalMoveWindow(int daysSinceOpening)
	{
		if (daysSinceOpening >= 0 && daysSinceOpening <= 24)
		{
			return daysSinceOpening % 3 == 0;
		}
		return false;
	}

	private void TryHistoricalMove(HistoricalMove move, Il2CppSystem.DateTime date)
	{
		DataTeam dataTeam = TimelineClub(move.Destination);
		DataPlayer dataPlayer = SpotlightPlayer(move.Nick);
		if (dataTeam == null || dataTeam.Id == Club || dataPlayer == null || dataPlayer.Retired || dataPlayer.TeamId == Club)
		{
			return;
		}
		if (dataPlayer.TeamId == dataTeam.Id)
		{
			MarkCompleted(move);
			return;
		}
		if (dataTeam.IsDisbanded || dataTeam.IsAcademy)
		{
			return;
		}
		Il2CppSystem.Collections.Generic.List<string> fullSquad = dataTeam.FullSquad;
		if (fullSquad == null || fullSquad.Count >= 8 || dataTeam.RosterFreezeUntil.Ticks > date.Ticks || DataTournaments.IsInCoreFreeze(dataTeam.Id) || DataTournaments.IsTeamActiveInAnyTournament(dataTeam.Id))
		{
			return;
		}
		DataTeam dataTeam2 = (string.IsNullOrEmpty(dataPlayer.TeamId) ? null : DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId));
		if ((move.ExpectedOrigin.Length > 0 && (dataTeam2 == null || dataTeam2.Id != TimelineClub(move.ExpectedOrigin)?.Id)) || !string.IsNullOrEmpty(dataPlayer.Contract?.LoanParentTeamId) || DataOffers.HasLiveRowFor(dataPlayer.Id) || DataOffers.HasAgreedPendingDeal(dataPlayer) || DataOffers.HasActiveNegotiations(dataPlayer) || (dataTeam2 != null && (dataTeam2.Id == Club || dataTeam2.IsDisbanded || dataTeam2.RosterFreezeUntil.Ticks > date.Ticks || DataTournaments.IsInCoreFreeze(dataTeam2.Id) || DataTournaments.IsTeamActiveInAnyTournament(dataTeam2.Id) || ((dataTeam2.FullSquad?.Count ?? 0) < 6 && Ids(dataTeam2.MainSquad).Contains(dataPlayer.Id)))) || (move.Loan && dataTeam2 == null))
		{
			return;
		}
		bool useLoan;
		int loanDuration;
		int fee;
		try
		{
			if (!AiDealSettlement.TryPriceAiPurchaseOrLoan(dataTeam, dataPlayer, dataTeam2, out useLoan, out loanDuration, out fee, out var _) || useLoan != move.Loan || fee < 0 || fee > dataTeam.TransferBudget)
			{
				return;
			}
			AiDealSettlement.ApplyAIDeal(dataTeam, dataTeam2, dataPlayer, fee, useLoan, loanDuration);
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning($"EM Community historical transfer {move.Key}: {ex.GetBaseException().Message}");
			return;
		}
		if (dataPlayer.TeamId != dataTeam.Id)
		{
			return;
		}
		MarkCompleted(move);
		string nick = dataPlayer.Nick;
		string text = dataTeam2?.Name ?? Plugin.L("Free agency", "Свободные агенты");
		string title = (useLoan ? Plugin.L(dataTeam.Name + " brings in " + nick + " on loan", dataTeam.Name + " арендует " + nick) : Plugin.L(dataTeam.Name + " signs " + nick, dataTeam.Name + " подписывает " + nick));
		string text2 = Plugin.L($"{nick} is registered at {dataTeam.Name} in this career. Previous registration: {text}.", $"{nick} зарегистрирован в {dataTeam.Name} в этой карьере. Предыдущая заявка — {text}.");
		int loanEndDay = (useLoan && dataPlayer.Contract != null) ? Plugin.DayOf(dataPlayer.Contract.EndDate) : -1;
		string loanEndText = DisplayDate(loanEndDay);
		if (useLoan && loanEndText.Length > 0)
		{
			text2 += Plugin.L($"\n\nThe current contract is a loan from {text}, due to end on {loanEndText}.", $"\n\nДействующий контракт — аренда из {text}. По соглашению она заканчивается {loanEndText}.");
		}
		List<CardFigure> val = new List<CardFigure>
		{
			PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)),
			ClubFigure(dataTeam, Plugin.L("Current club", "Текущий клуб"))
		};
		if (dataTeam2 != null)
		{
			val.Insert(1, ClubFigure(dataTeam2, Plugin.L("Previous club", "Прежний клуб")));
		}
		Add(new Article("historical-move:" + move.Key, _day, Desk.Community, NewsSource.EMTV, title, text2, MyClub: false, 6, PendingMail: true, "", "", Outgoing: false, Direct: false, dataTeam.Id, new StoryCard(useLoan ? Plugin.L("LOAN REGISTERED", "АРЕНДА ОФОРМЛЕНА") : Plugin.L("TRANSFER REGISTERED", "ТРАНСФЕР ОФОРМЛЕН"), nick, text + " → " + dataTeam.Name, val.ToArray()), "", -1, "HLTV", "record", "", null, new MarketDetails(dataPlayer.Id, dataTeam2?.Id ?? "", dataTeam.Id, "registered", useLoan, useLoan ? loanDuration : 0, loanEndDay > 0 ? loanEndDay : -1, fee, "HLTV")));
		Plugin.Logger.LogInfo($"EM Community native historical move confirmed: {move.Key}.");
	}

	private void MarkCompleted(HistoricalMove move)
	{
		State.ScenarioMoves[move.Key] = _day;
		_store.Changed();
	}

	private DataTeam TimelineClub(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return null;
		}
		if (_ranking != null)
		{
			for (int i = 0; i < _ranking.Count; i++)
			{
				DataTeam dataTeam = _ranking[i];
				if (MatchesClubName(dataTeam, name))
				{
					return dataTeam;
				}
			}
		}
		Il2CppSystem.Collections.Generic.List<DataTeam> allTeams = DataBase<DataTeams, DataTeam>.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataTeam>>();
		if (allTeams != null)
		{
			for (int i = 0; i < allTeams.Count; i++)
			{
				DataTeam dataTeam = allTeams[i];
				if (MatchesClubName(dataTeam, name))
				{
					return dataTeam;
				}
			}
		}
		return null;
	}

	private static bool MatchesClubName(DataTeam team, string name)
	{
		if (team == null || team.IsAcademy || string.IsNullOrEmpty(team.Name))
		{
			return false;
		}
		return team.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
			|| team.Name.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)
			|| team.Name.EndsWith(" " + name, StringComparison.OrdinalIgnoreCase)
			|| team.Name.Contains(" " + name + " ", StringComparison.OrdinalIgnoreCase);
	}

	private static CardFigure ClubFigure(DataTeam team, string detail)
	{
		return new CardFigure(team.Name, detail, team.Id, "team");
	}

	private static CardFigure PlayerFigure(DataPlayer player, string detail)
	{
		return new CardFigure(player.Nick, detail, player.Id);
	}

	private bool IsBetterPricelistCandidate(DataPlayer current, DataPlayer candidate)
	{
		if (current == null)
		{
			return true;
		}
		bool candidateClub = candidate.TeamId == Club;
		bool currentClub = current.TeamId == Club;
		if (candidateClub != currentClub)
		{
			return candidateClub;
		}
		if (candidate.WantsTransfer != current.WantsTransfer)
		{
			return candidate.WantsTransfer;
		}
		return false;
	}

	private void CoverMarket(IReadOnlyDictionary<string, DataTeam> teams, HashSet<string> tracked)
	{
		if (State.LastMarketPost == _day || (State.LastMarketPost >= 0 && _day - State.LastMarketPost < 2))
		{
			return;
		}
		List<MarketLead> val = ReadOffers(teams, tracked);
		ILookup<string, MarketLead> val2 = val.ToLookup(o => o.Player.Id, StringComparer.Ordinal);
		MarketStory[] array = State.MarketStories.OrderBy(s => s.Opened).ToArray();
		foreach (MarketStory story in array)
		{
			DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(story.Player);
			DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(story.From);
			if (dataPlayer == null || dataTeam == null)
			{
				State.MarketStories.Remove(story);
				continue;
			}
			MarketLead[] array2 = LatestLeads(val2[story.Player]);
			DataTeam dataTeam2 = (string.IsNullOrEmpty(dataPlayer.TeamId) ? null : DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId));
			bool flag = dataTeam2 != null && dataTeam2.Id != dataTeam.Id && !dataPlayer.Retired;
			int num2 = _day - story.Opened;
			MemberContract contract = dataPlayer.Contract;
			bool flag2 = dataTeam2?.Id == dataTeam.Id && contract != null && contract.IsContract && Plugin.DayOf(contract.StartDate) > story.Opened && Plugin.DayOf(contract.StartDate) <= _day;
			if (!dataPlayer.Retired && !flag && !flag2 && dataTeam2 != null)
			{
				if (array2.Length != 0)
				{
					if (PublishMarketUpdate(story, dataPlayer, dataTeam, array2))
					{
						return;
					}
					continue;
				}
				if (num2 < 8 || DataOffers.HasAgreedPendingDeal(dataPlayer) || DataOffers.HasActiveNegotiations(dataPlayer))
				{
					continue;
				}
				if (story.Signal == "listed" && DataOffers.IsInPriceList(dataPlayer))
				{
					if (num2 >= 24)
					{
						State.MarketStories.Remove(story);
					}
					continue;
				}
			}
			bool flag3 = flag && dataPlayer.Contract?.LoanParentTeamId == dataTeam.Id;
			string label = (flag3 ? Plugin.L("LOAN REGISTERED", "АРЕНДА ВСТУПИЛА В СИЛУ") : (flag ? Plugin.L("TRANSFER REGISTERED", "ТРАНСФЕР ОФОРМЛЕН") : (flag2 ? Plugin.L("CONTRACT RENEWED", "КОНТРАКТ ПРОДЛЁН") : Plugin.L("MARKET FOLLOW-UP", "ИТОГ ПЕРЕГОВОРОВ"))));
			string title = (flag3 ? Plugin.L(dataTeam2.Name + " register " + dataPlayer.Nick + " on loan", dataTeam2.Name + " зарегистрировала " + dataPlayer.Nick + " в аренде") : (flag ? Plugin.L(dataPlayer.Nick + " lands at " + dataTeam2.Name, dataPlayer.Nick + " теперь в " + dataTeam2.Name) : (flag2 ? Plugin.L(dataPlayer.Nick + " stays after signing a new contract", dataPlayer.Nick + " остаётся после подписания нового контракта") : ((dataTeam2 == null && !dataPlayer.Retired) ? Plugin.L(dataPlayer.Nick + " enters free agency", dataPlayer.Nick + " вышел на рынок свободных агентов") : (dataPlayer.Retired ? Plugin.L(dataPlayer.Nick + " retires", dataPlayer.Nick + " завершил карьеру") : Plugin.L(dataPlayer.Nick + " stays with " + dataTeam.Name + " after talks", dataPlayer.Nick + " остаётся в " + dataTeam.Name + " после переговоров"))))));
			string openedDate = DisplayDate(story.Opened);
			string text = Plugin.L($"The initial report by {story.Voice} appeared {_day - story.Opened} days ago.", openedDate.Length > 0 ? $"Первым о сделке сообщил {story.Voice} ({openedDate})." : $"Первым о сделке сообщил {story.Voice}.");
			string text2 = ((!flag) ? (flag2 ? Plugin.L(dataTeam.Name + " and " + dataPlayer.Nick + " are now working under a new contract. The player is still in the club's registration.", dataTeam.Name + " сохранила " + dataPlayer.Nick + ". В карьере уже зарегистрирован новый контракт с прежним клубом.") : (dataPlayer.Retired ? Plugin.L("The player has retired.", "Игрок завершил карьеру.") : ((dataTeam2 == null) ? Plugin.L("Their current registration is free agency. No new club is confirmed.", "Сейчас у игрока статус свободного агента. Нового клуба пока нет.") : Plugin.L("The player remains with " + dataTeam.Name + ".", "Игрок по-прежнему числится в " + dataTeam.Name + ".")))) : ((dataTeam2.Id == story.To || story.To.Length == 0) ? Plugin.L(dataTeam.Name + " → " + dataTeam2.Name + ". The new registration is in the career database.", dataTeam.Name + " → " + dataTeam2.Name + ". Переход уже отражён в заявке клуба.") : Plugin.L($"The first lead was {TeamName(story.To)}. The signed player is now registered with {dataTeam2.Name}.", $"В первом сообщении фигурировала {TeamName(story.To)}. По факту игрок зарегистрирован за {dataTeam2.Name}.")));
			if (flag3)
			{
				text2 = Plugin.L($"{dataPlayer.Nick} can now play for {dataTeam2.Name} under the loan. {dataTeam.Name} retains the parent contract.", $"{dataPlayer.Nick} уже может играть за {dataTeam2.Name} на правах аренды. Основной контракт остаётся у {dataTeam.Name}.");
			}
			if (!flag2 && story.To.Length > 0 && !flag && !dataPlayer.Retired && State.Feed.Any(a => a.Key == story.Key))
			{
				text2 += Plugin.L(" The reported destination was " + TeamName(story.To) + ". There is no recorded signing with that club.", " В первом сообщении фигурировала " + TeamName(story.To) + ". Подписания с этим клубом в реестре нет.");
			}
			int loanEndDay = (flag3 && dataPlayer.Contract != null) ? Plugin.DayOf(dataPlayer.Contract.EndDate) : -1;
			string loanEndText = DisplayDate(loanEndDay);
			if (flag)
			{
				if (flag3)
				{
					if (loanEndText.Length > 0)
					{
						text2 = text2 + "\n\n" + Plugin.L("Scheduled end: " + loanEndText + ".", "По контракту аренда заканчивается " + loanEndText + ".");
					}
				}
				else
				{
					text2 = text2 + "\n\n" + Plugin.L($"The new active five for {dataTeam2.Name}: {Names(dataTeam2.MainSquad)}.", $"Текущая стартовая пятёрка {dataTeam2.Name}: {Names(dataTeam2.MainSquad)}.");
				}
			}
			else if (!dataPlayer.Retired && dataTeam2 != null)
			{
				text2 = text2 + "\n\n" + EditorialStatus(dataPlayer, dataTeam2);
			}
			int num4 = ((flag && State.Deals.TryGetValue(story.Player, out var dealNote) && dealNote.To == dataTeam2.Id && dealNote.From == dataTeam.Id) ? dealNote.Fee : 0);
			if (num4 > 0)
			{
				text2 += Plugin.L($"\n\nFee recorded by the game: {num4:N0}.", $"\n\nВ протоколе сделки указана сумма {num4:N0}.");
			}
			List<CardFigure> val3 = new List<CardFigure>
			{
				PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)),
				ClubFigure(dataTeam, Plugin.L("Original club", "Исходный клуб"))
			};
			if (flag)
			{
				val3.Add(ClubFigure(dataTeam2, flag3 ? Plugin.L("Loan club", "Арендатор") : Plugin.L("Current club", "Текущий клуб")));
			}
			string closeStatus = flag ? "registered" : (flag2 ? "renewed" : (dataPlayer.Retired ? "retired" : (dataTeam2 == null ? "free-agent" : "closed")));
			Add(new Article("market-close:" + story.Key, _day, Desk.Community, (flag || flag2) ? NewsSource.EMTV : NewsSource.CS2News, title, text + "\n\n" + text2, dataTeam.Id == Club || dataTeam2?.Id == Club, 4, PendingMail: true, "", "", Outgoing: false, Direct: false, dataTeam2?.Id ?? dataTeam.Id, new StoryCard(label, dataPlayer.Nick, flag ? (dataTeam.Name + " → " + dataTeam2.Name) : dataTeam.Name, val3.ToArray()), story.Key, -1, (flag || flag2) ? "HLTV" : "CS2 News", (flag || flag2 || dataPlayer.Retired || dataTeam2 == null) ? "record" : "closed", "", null, new MarketDetails(dataPlayer.Id, dataTeam.Id, flag ? dataTeam2.Id : (closeStatus == "closed" ? story.To : ""), closeStatus, flag3 || (!flag && story.Loan), story.Months, loanEndDay > 0 ? loanEndDay : -1, num4, story.Voice)));
			State.MarketStories.Remove(story);
			State.LastMarketPost = _day;
			return;
		}
		if (State.LastMarketPost >= 0 && _day - State.LastMarketPost < 3)
		{
			return;
		}
		MarketLead[] array3 = val
			.GroupBy(o => o.Player.Id)
			.Where(g => CanOpen(g.Key))
			.Select(LatestLeads)
			.OrderByDescending(g => g[0].Player.TeamId == Club || g.Any(o => o.Buyer.Id == Club))
			.ThenByDescending(g => g.Any(o => o.Stage == "agreed"))
			.ThenByDescending(g => g.Length > 1)
			.ThenByDescending(g => g[0].Round)
			.ThenBy(g => g[0].Player.Nick, StringComparer.OrdinalIgnoreCase)
			.FirstOrDefault() ?? Array.Empty<MarketLead>();
		MarketLead marketLead = array3.FirstOrDefault();
		DataPlayer dataPlayer2 = marketLead?.Player;
		DataTeam dataTeam3 = marketLead?.Buyer;
		string text3 = marketLead?.Stage;
		if (dataPlayer2 == null)
		{
			Il2CppSystem.Collections.Generic.List<string> userIdsFromPriceList = DataOffers.GetUserIdsFromPriceList();
			for (int num5 = 0; userIdsFromPriceList != null && num5 < userIdsFromPriceList.Count; num5++)
			{
				string text4 = userIdsFromPriceList[num5];
				if (tracked.Contains(text4) && CanOpen(text4))
				{
					DataPlayer dataPlayer3 = DataBase<DataPlayers, DataPlayer>.Get(text4);
					if (dataPlayer3 != null && !dataPlayer3.Retired && !string.IsNullOrEmpty(dataPlayer3.TeamId) && teams.ContainsKey(dataPlayer3.TeamId) && IsBetterPricelistCandidate(dataPlayer2, dataPlayer3))
					{
						dataPlayer2 = dataPlayer3;
					}
				}
			}
			text3 = "listed";
		}
		if (dataPlayer2 != null && teams.TryGetValue(dataPlayer2.TeamId, out var dataTeam4))
		{
			DataTeam dataTeam5 = ((text3 != "agreed" && array3.Length > 1) ? array3[1].Buyer : null);
			bool flag4 = marketLead?.Loan ?? DataOffers.IsPricelistLoanListing(dataPlayer2.Id);
			int months = marketLead?.Months ?? 0;
			if (marketLead == null && flag4)
			{
				DataOffers.TryGetPricelistLoanDuration(dataPlayer2.Id, out months);
			}
			string text5 = ((text3 == "agreed") ? (flag4 ? "loan-agreed" : "agreed") : ((text3 == "listed" && flag4) ? "loan-listed" : (flag4 ? "loan" : ((dataTeam5 != null) ? "race" : text3))));
			string text6 = PickMarketVoice(text5, dataTeam4, dataTeam3);
			string text7 = $"market:{dataPlayer2.Id}:{_day}";
			string label2 = text5 switch
			{
				"loan-agreed" => Plugin.L("LOAN AGREED", "АРЕНДА СОГЛАСОВАНА"),
				"loan-listed" => Plugin.L("AVAILABLE ON LOAN", "ДОСТУПЕН В АРЕНДУ"),
				"agreed" => Plugin.L("TRANSFER AGREED", "ТРАНСФЕР СОГЛАСОВАН"),
				"race" => Plugin.L("Two suitors", "ДВА ПРЕТЕНДЕНТА"),
				"loan" => Plugin.L("Loan watch", "ПЕРЕГОВОРЫ ОБ АРЕНДЕ"),
				"listed" => Plugin.L("Transfer list", "На трансферном листе"),
				_ => Plugin.L("Source report", "Инсайд"),
			};
			(string item, string item2) = text5 switch
			{
				"loan-agreed" => (Plugin.L(dataTeam3.Name + " agree a loan for " + dataPlayer2.Nick, dataTeam3.Name + " договорилась об аренде " + dataPlayer2.Nick), Plugin.L(dataTeam4.Name + " and " + dataTeam3.Name + " have agreed a temporary move. The agreement is awaiting registration.", $"{dataTeam4.Name} отдаёт {dataPlayer2.Nick} в аренду в {dataTeam3.Name}. Условия согласованы, регистрация пока у {dataTeam4.Name}.")),
				"loan-listed" => (Plugin.L(dataTeam4.Name + " makes " + dataPlayer2.Nick + " available on loan", dataTeam4.Name + " готова отдать " + dataPlayer2.Nick + " в аренду"), Plugin.L("The club has listed the player for a temporary move. The market lists no active bidder.", "Клуб указал аренду в трансферном листе. Открытых переговоров с конкретной командой пока нет.")),
				"race" => (Plugin.L("Two clubs have moved for " + dataPlayer2.Nick, "Два клуба вышли на " + dataPlayer2.Nick), Plugin.L($"{dataTeam3.Name} and {dataTeam5.Name} both have active approaches to {dataTeam4.Name}. The player is still registered with {dataTeam4.Name}.", $"{dataTeam3.Name} и {dataTeam5.Name} параллельно ведут переговоры с {dataTeam4.Name}. Игрок пока остаётся в заявке своего клуба.")),
				"loan" => (Plugin.L(dataTeam3.Name + " pursues a loan for " + dataPlayer2.Nick, dataTeam3.Name + " обсуждает аренду " + dataPlayer2.Nick), Plugin.L("The file lists a loan from " + dataTeam4.Name + ", which would leave the parent contract in place. No new registration yet.", "В сделке с " + dataTeam4.Name + " фигурирует аренда. Основной контракт останется у клуба, пока аренда действует.")),
				"agreed" => (Plugin.L($"{dataTeam4.Name} and {dataTeam3.Name} agree {dataPlayer2.Nick} deal", $"{dataTeam4.Name} и {dataTeam3.Name} договорились о переходе {dataPlayer2.Nick}"), Plugin.L($"The clubs have agreed the move. {dataPlayer2.Nick} will appear in the new roster once the registration is updated. For now the player still represents {dataTeam4.Name}.", $"Клубы согласовали сделку. Пока {dataPlayer2.Nick} остаётся в заявке {dataTeam4.Name}. Переход будет подтверждён, когда игрок появится в заявке {dataTeam3.Name}.")),
				"listed" => (Plugin.L(dataPlayer2.Nick + " is on the market", dataPlayer2.Nick + " выставлен на трансфер"), Plugin.L(dataTeam4.Name + " listed " + dataPlayer2.Nick + ". There is no confirmed buyer in the current record.", dataTeam4.Name + " внесла " + dataPlayer2.Nick + " в трансферный список. В данных пока нет подтверждённого покупателя.")),
				_ => (Plugin.L(dataTeam3.Name + " makes an approach for " + dataPlayer2.Nick, dataTeam3.Name + " вышла на " + dataPlayer2.Nick), Plugin.L($"{dataTeam4.Name} and {dataTeam3.Name} are in talks. The current roster still lists the player with {dataTeam4.Name}.", $"{dataTeam4.Name} и {dataTeam3.Name} ведут переговоры. По действующей заявке игрок всё ещё у {dataTeam4.Name}.")),
			};
			List<CardFigure> val6 = new List<CardFigure>
			{
				PlayerFigure(dataPlayer2, RoleName(dataPlayer2.MainRole)),
				ClubFigure(dataTeam4, Plugin.L("Current club", "Текущий клуб"))
			};
			if (dataTeam3 != null)
			{
				val6.Add(ClubFigure(dataTeam3, (text3 == "agreed") ? Plugin.L("Deal agreed", "Сделка согласована") : Plugin.L("In talks", "В переговорах")));
			}
			if (dataTeam5 != null)
			{
				val6.Add(ClubFigure(dataTeam5, Plugin.L("Second suitor", "Второй клуб")));
			}
			MarketDetails market = new MarketDetails(dataPlayer2.Id, dataTeam4.Id, dataTeam3?.Id ?? "", text3, flag4, months, marketLead?.EffectiveDay ?? -1, (text3 == "agreed") ? (marketLead?.Fee ?? 0) : 0, text6);
			string body = MarketAnalysis(dataPlayer2, dataTeam4, dataTeam3, dataTeam5, text5, text6, market, item2);
			item = MarketHeadline(text6, dataPlayer2.Nick, dataTeam4.Name, dataTeam3?.Name, text3, flag4, dataTeam5 != null, item);
			Add(new Article(text7, _day, Desk.Community, NewsSource.CS2News, item, body, dataTeam4.Id == Club || dataTeam3?.Id == Club, 4, PendingMail: true, "insider", text6, Outgoing: false, Direct: false, dataTeam4.Id, new StoryCard(label2, dataPlayer2.Nick, (dataTeam3 == null) ? dataTeam4.Name : (dataTeam4.Name + "   →   " + dataTeam3.Name), val6.ToArray()), text7, -1, text6, (text3 == "agreed") ? "agreement" : ((text3 == "listed") ? "listed" : "talks"), "", null, market));
			State.MarketStories.Add(new MarketStory(dataPlayer2.Id, dataTeam4.Id, dataTeam3?.Id ?? "", _day, text6, text7, text3, array3.Select(o => o.Buyer.Id).ToArray(), _day, marketLead?.Round ?? 0, flag4, months, marketLead?.EffectiveDay ?? -1));
			State.LastMarketPost = _day;
		}
	}

	private static MarketLead[] LatestLeads(IEnumerable<MarketLead> leads)
	{
		return leads
			.GroupBy(o => o.Buyer.Id, StringComparer.Ordinal)
			.Select(b => b.OrderByDescending(o => o.Stage == "agreed").ThenByDescending(o => o.Round).First())
			.OrderByDescending(o => o.Stage == "agreed")
			.ThenByDescending(o => o.Round)
			.ThenBy(o => o.Buyer.Id, StringComparer.Ordinal)
			.ToArray();
	}

	private bool PublishMarketUpdate(MarketStory story, DataPlayer player, DataTeam origin, MarketLead[] leads)
	{
		MarketLead marketLead = leads[0];
		if (_day - Math.Max(story.Opened, story.LastChange) < 3)
		{
			return false;
		}
		string[] previous = story.Suitors ?? ((story.To.Length == 0) ? Array.Empty<string>() : new string[1] { story.To });
		MarketLead marketLead2 = leads.FirstOrDefault(o => !previous.Contains(o.Buyer.Id, StringComparer.Ordinal));
		bool flag = marketLead.Stage == "agreed" && (story.Signal != "agreed" || marketLead.Buyer.Id != story.To);
		bool flag2 = marketLead.Buyer.Id == story.To && (marketLead.Loan != story.Loan || (marketLead.Loan && story.Months > 0 && marketLead.Months > 0 && marketLead.Months != story.Months));
		bool flag3 = story.Round > 0 && marketLead.Round >= story.Round + 2 && marketLead.Buyer.Id == story.To;
		if (!flag && !flag2 && !flag3 && marketLead2 == null)
		{
			return false;
		}
		MarketLead marketLead3 = ((flag || flag2 || marketLead2 == null) ? marketLead : marketLead2);
		DataTeam buyer = marketLead3.Buyer;
		string text = PickMarketVoice(flag ? "agreed" : ((marketLead2 == null) ? "talks" : "race"), origin, buyer);
		string title;
		string text4;
		string evidence;
		if (flag)
		{
			title = Plugin.L(buyer.Name + " reaches an agreement over " + player.Nick, buyer.Name + " согласовала сделку по " + player.Nick);
			text4 = Plugin.L("The move has entered the agreed list. The existing registration still stands until the transfer takes effect.", "Сделка появилась в списке согласованных. До регистрации перехода действует прежняя заявка.");
			evidence = "agreement";
		}
		else if (flag2)
		{
			title = Plugin.L("The terms for " + player.Nick + " change", "У сделки по " + player.Nick + " изменился формат");
			text4 = (marketLead.Loan ? Plugin.L(buyer.Name + "'s current proposal is now a loan.", "В текущем предложении " + buyer.Name + " фигурирует аренда.") : Plugin.L(buyer.Name + "'s current proposal is a permanent move.", "В текущем предложении " + buyer.Name + " фигурирует полноценный трансфер."));
			evidence = "talks";
		}
		else if (marketLead2 != null)
		{
			title = Plugin.L(buyer.Name + " joins the talks for " + player.Nick, buyer.Name + " подключилась к переговорам по " + player.Nick);
			text4 = Plugin.L($"The first report came from {story.Voice}. The records now show interest from {buyer.Name}.", $"Первое сообщение вышло у {story.Voice}. Теперь в данных есть переговоры с {buyer.Name}.");
			evidence = "talks";
		}
		else
		{
			title = Plugin.L(buyer.Name + " returns to the table over " + player.Nick, buyer.Name + " продвинулась в переговорах по " + player.Nick);
			text4 = Plugin.L($"The talks have progressed to round {marketLead.Round}. The offer is still open.", $"Переговоры дошли до {marketLead.Round}-го раунда. Окончательная запись о сделке пока отсутствует.");
			evidence = "talks";
		}
		if (marketLead3.Loan && marketLead3.Stage == "agreed" && (flag || flag2))
		{
			title = Plugin.L(buyer.Name + " agree " + player.Nick + "'s loan", buyer.Name + " согласовала аренду " + player.Nick);
			text4 = Plugin.L($"The loan is agreed. {player.Nick} remains registered to {origin.Name} until it starts.", $"Стороны согласовали аренду. До её начала {player.Nick} остаётся в заявке {origin.Name}.");
			evidence = "agreement";
		}
		if (marketLead3.Loan && marketLead3.Stage != "agreed" && flag2 && story.Loan)
		{
			title = Plugin.L("Proposed loan length changes for " + player.Nick, "Изменился срок возможной аренды " + player.Nick);
			text4 = Plugin.L("The latest proposal from " + buyer.Name + " changes the loan term.", "В последнем предложении " + buyer.Name + " указан новый срок аренды.");
			evidence = "talks";
		}
		DataTeam dataTeam = leads.FirstOrDefault(o => o.Buyer.Id != buyer.Id)?.Buyer;
		MarketDetails market = new MarketDetails(player.Id, origin.Id, buyer.Id, marketLead3.Stage, marketLead3.Loan, marketLead3.Months, marketLead3.EffectiveDay, (marketLead3.Stage == "agreed") ? marketLead3.Fee : 0, story.Voice);
		string body = MarketAnalysis(player, origin, buyer, dataTeam, (!marketLead3.Loan) ? ((marketLead3.Stage == "agreed") ? "agreed" : "talks") : ((marketLead3.Stage == "agreed") ? "loan-agreed" : "loan"), text, market, text4);
		List<CardFigure> val = new List<CardFigure>
		{
			PlayerFigure(player, RoleName(player.MainRole)),
			ClubFigure(origin, Plugin.L("Current club", "Текущий клуб")),
			ClubFigure(buyer, flag ? Plugin.L("Agreed", "Согласовано") : Plugin.L("Negotiating", "В переговорах"))
		};
		if (dataTeam != null && !flag)
		{
			val.Add(ClubFigure(dataTeam, Plugin.L("Also involved", "Тоже в деле")));
		}
		Add(new Article($"market-update:{story.Player}:{_day}", _day, Desk.Community, NewsSource.CS2News, title, body, origin.Id == Club || buyer.Id == Club, 4, PendingMail: true, "insider", text, Outgoing: false, Direct: false, origin.Id, new StoryCard((!marketLead3.Loan) ? EvidenceLabel(evidence) : ((marketLead3.Stage == "agreed") ? Plugin.L("LOAN AGREED", "АРЕНДА СОГЛАСОВАНА") : Plugin.L("LOAN TALKS", "ПЕРЕГОВОРЫ ОБ АРЕНДЕ")), player.Nick, origin.Name + " → " + buyer.Name, val.ToArray()), story.Key, -1, text, evidence, "", null, market));
		int num = State.MarketStories.IndexOf(story);
		if (num >= 0)
		{
			State.MarketStories[num] = story with
			{
				To = marketLead.Buyer.Id,
				Signal = marketLead.Stage,
				Suitors = leads.Select(o => o.Buyer.Id).ToArray(),
				LastChange = _day,
				Round = marketLead.Round,
				Loan = marketLead.Loan,
				Months = marketLead.Months,
				EffectiveDay = marketLead.EffectiveDay
			};
		}
		State.LastMarketPost = _day;
		return true;
	}

	private bool CanOpen(string id)
	{
		if (!State.MarketStories.Any(s => s.Player == id))
		{
			return !State.Feed.Any(a => a.Key.StartsWith("market:" + id + ":", StringComparison.Ordinal) && _day - a.Day < 30);
		}
		return false;
	}

	private string PickMarketVoice(string angle, DataTeam origin, DataTeam buyer)
	{
		if (origin.Country == "Brazil" || buyer?.Country == "Brazil")
		{
			return "DRAFT5";
		}
		string country = origin.Country;
		bool flag = country == "Russia" || country == "Ukraine" || country == "Belarus" || country == "Kazakhstan" || country == "Uzbekistan";
		if (!flag)
		{
			country = buyer?.Country;
			flag = country == "Russia" || country == "Ukraine" || country == "Belarus" || country == "Kazakhstan" || country == "Uzbekistan";
		}
		string[] array2 = angle switch
		{
			"agreed" => new string[3] { "NeL", "KRL", "Alejandro Gomis" },
			"loan" or "loan-listed" or "loan-agreed" => new string[2] { "KRL", "NeL" },
			"listed" => new string[2] { "harumi", "OverDrive" },
			"race" => flag ? new string[3] { "OverDrive", "harumi", "KRL" } : new string[3] { "KRL", "Alejandro Gomis", "NeL" },
			_ => flag ? new string[3] { "harumi", "OverDrive", "KRL" } : new string[3] { "Alejandro Gomis", "KRL", "NeL" },
		};
		return array2.FirstOrDefault(name => !State.Feed.Any(a => a.SenderId == name && a.SenderKind == "insider" && _day - a.Day >= 0 && _day - a.Day < 6)) ?? array2[0];
	}

	private static List<MarketLead> ReadOffers(IReadOnlyDictionary<string, DataTeam> teams, HashSet<string> tracked)
	{
		List<MarketLead> found = new List<MarketLead>();
		Inspect(DataOffers.TransferOffers, "talks");
		Inspect(DataOffers.ContractOffers, "talks");
		Inspect(DataOffers.ContractTransfers, "agreed");
		return found;

		void Inspect(Il2CppSystem.Collections.Generic.List<ContractOffer> list, string status)
		{
			for (int num = 0; list != null && num < list.Count; num++)
			{
				ContractOffer contractOffer = list[num];
				if (contractOffer != null && !contractOffer.IsStaffDeal && !contractOffer.IsRetirementReservation && !string.IsNullOrEmpty(contractOffer.UserId) && !string.IsNullOrEmpty(contractOffer.TeamInput) && tracked.Contains(contractOffer.UserId) && (!(status == "talks") || contractOffer.IsActiveNegolations || contractOffer.IsPendingContractNegotiation))
				{
					DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(contractOffer.UserId);
					if (dataPlayer != null && !dataPlayer.Retired && !string.IsNullOrEmpty(dataPlayer.TeamId) && dataPlayer.TeamId != contractOffer.TeamInput && teams.ContainsKey(dataPlayer.TeamId) && contractOffer.TeamOutput == dataPlayer.TeamId)
					{
						DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(contractOffer.TeamInput);
						if (dataTeam != null && !dataTeam.IsDisbanded)
						{
							found.Add(new MarketLead(dataPlayer, dataTeam, status, contractOffer.TypeContract == TypeContract.LOAN, contractOffer.RoundNumber, (contractOffer.TypeContract == TypeContract.LOAN) ? contractOffer.GetLoanDurationMonths() : 0, (status == "agreed") ? Plugin.DayOf(contractOffer.TransferDate) : -1, contractOffer.TransferPrice));
						}
					}
				}
			}
		}
	}

	private static string ScoutAngle(DataPlayer player, DataTeam origin, DataTeam buyer)
	{
		return RoleFit(player, origin, buyer);
	}

	private MarketTake MarketReaction(Article topic, MarketStory thread, MarketDetails file, DataPlayer player, DataTeam origin, DataTeam buyer)
	{
		string nick = player.Nick;
		string name = origin.Name;
		string text = buyer?.Name;
		DataPlayer[] array = StartingFive(buyer ?? origin);
		DataPlayer dataPlayer = array.FirstOrDefault(p => p.IsIGL);
		DataPlayer dataPlayer2 = array.FirstOrDefault(p => IsAwper(p.MainRole) && p.Id != player.Id);
		DataPlayer[] array2 = StartingFive(origin);
		bool isStarterAtOrigin = array2.Any(p => p.Id == player.Id);
		List<MarketTake> pool = new List<MarketTake>();
		if (buyer != null)
		{
			if (array.Length < 5)
			{
				Note("harumi", "insider", Plugin.L($"An open slot at {text} gives {nick} a clear route", "У " + text + " есть место в основе для " + nick), Plugin.L($"There are {array.Length} players in the current lineup. That means this move need not send someone to the bench. The more interesting call is which sites and positions the newcomer gets.", $"Сейчас в основе {RuPlayers(array.Length)}. Клуб может вписать новичка без скамейки для кого-то из действующего состава. Интереснее, какие позиции и плэнты ему дадут."));
			}
			if (array.Length == 5)
			{
				Note("OverDrive", "insider", Plugin.L("Where is the fifth slot for " + nick + "?", "Чьё место освободится для " + nick + "?"), Plugin.L(text + " already have " + Names(buyer.MainSquad) + ". Swapping a name on a sheet is easy. The harder part is deciding who keeps their spots and who plays off the new arrival.", $"У {text} уже играют {Names(buyer.MainSquad)}. Вписать ник в заявку — лёгкая часть. Сложнее решить, кому сохранять привычные позиции, а кому подстраиваться под новичка."));
			}
			if (dataPlayer2 != null && IsAwper(player.MainRole))
			{
				Note("Pimp", "analyst", Plugin.L("Two AWPs on the sheet at " + text, $"У {text} вопрос по AWP: {dataPlayer2.Nick} и {nick}"), Plugin.L("Right now the role belongs to " + dataPlayer2.Nick + ". The strongest signal will be who gets the first AWP buy on CT and whether the club keeps the other player in the five.", "Сейчас на AWP у них " + dataPlayer2.Nick + ". Посмотрел бы, кому отдадут первую закупленную AWP за CT и останется ли второй игрок в пятёрке."));
			}
			if (dataPlayer != null && player.IsIGL)
			{
				DataPlayer dataPlayer3 = SceneCaptain(origin, buyer);
				string voice = dataPlayer3?.Id ?? "chopper";
				Note(voice, (dataPlayer3 == null) ? "streamer" : "player", Plugin.L(text + " would have two players used to calling", "В " + text + " могут оказаться два игрока с опытом IGL"), Plugin.L(dataPlayer.Nick + " makes the calls now. If " + nick + " plays alongside him, look at who sets the opening plan and who takes over when the round changes.", $"Сейчас коллит {dataPlayer.Nick}. Если {nick} выйдет с ним, я бы следил за двумя вещами: кто задаёт начало раунда и кто перехватывает коллы, когда всё пошло иначе."));
			}
			if (file.Loan)
			{
				Note("KRL", "insider", Plugin.L("The parent contract behind " + nick + "'s loan", "У кого останется контракт " + nick + " при аренде"), Plugin.L($"{text} get a temporary option. {name} retain the parent contract and can plan around the end of the term. {ContractTerms(file)}", $"{text} закрывает место на время. Основной контракт остаётся у {name}, и клуб сможет планировать состав к концу аренды. {ContractTerms(file)}"));
				Note("m3wsu", "streamer", Plugin.L("What I'd watch on " + nick + "'s loan debut", "Что смотреть в первом матче " + nick + ", если аренда состоится"), Plugin.L("I'd start with the maps both sides already know well: can the new five keep its setups and trades in a match, or does it need a new starting point?", "Я бы начал с привычных карт. Интересно, сохранит ли пятёрка свои сетапы и размены, когда приедет новый игрок, или работу придётся начинать с чистого листа."));
			}
			string[] suitors = thread.Suitors;
			if (suitors != null && suitors.Length > 1)
			{
				Note("NeL", "insider", Plugin.L("Several paths are open for " + nick, "У " + nick + " остаётся несколько вариантов"), Plugin.L("The accounts name " + string.Join(", ", suitors.Select(TeamName)) + ". Keep track of which club reaches an agreement and what kind of deal it proposes. Those are separate questions.", "В переговорах фигурируют " + string.Join(", ", suitors.Select(TeamName)) + ". Теперь важно, кто договорится первым и о чём именно. У разных клубов условия могут разойтись."));
			}
			if (file.Status == "agreed")
			{
				Note("RETAKE NEWS", "media", Plugin.L(nick + " and the lineup to check next", "В какой заявке искать " + nick + " после сделки"), Plugin.L($"The agreement is in the career file. Until the registration changes, {name} still list the player. The first {text} match sheet after the update will show whether he starts.", $"Соглашение есть в карьере. Пока регистрация прежняя, {nick} остаётся в заявке {name}. По первому матчу {text} после оформления будет видно, дали ли ему место в основе."));
			}
			Note("YNk", "analyst", Plugin.L($"Which duties can {nick} take over at {text}?", "Что " + nick + " может взять на себя в " + text), RoleFit(player, origin, buyer) + "\n\n" + Plugin.L("The role field is only a starting point. I'd use the first series to check the opening pairs and the sites he covers on CT.", "Роль в профиле даёт общую картину. По первой серии я бы посмотрел, в паре с кем он выходит на открытие и какой плэнт держит за CT."));
		}
		if (isStarterAtOrigin && array2.Length == 5)
		{
			string otherFour = string.Join(", ", array2.Where(p => p.Id != player.Id).Select(p => p.Nick));
			Note("harumi", "insider", Plugin.L(name + " has its own vacancy to plan for", $"При уходе {nick} у {name} откроется место в основе"), Plugin.L("The other four starters are " + otherFour + ". If it goes ahead, their coach has to find a fifth and decide which positions need to change.", "Вместе с ним сейчас выходят " + otherFour + ". Если сделка пройдёт, тренеру нужно будет найти пятого и решить, какие позиции перераспределить."));
		}
		if (!isStarterAtOrigin)
		{
			Note("RETAKE NEWS", "media", Plugin.L(nick + "'s deal can leave " + name + "'s five intact", "Сделка по " + nick + " может пройти без замены в основе " + name), Plugin.L(nick + " is outside the starting lineup. The club can negotiate for him while its current starters prepare as usual. The question for his next club is whether the move offers actual server time.", nick + " сейчас вне основы. Клуб может вести переговоры, пока действующая пятёрка готовится в прежнем составе. Для игрока главное, предложат ли ему реальные матчи на новом месте."));
		}
		if (buyer == null)
		{
			string roleEn = player.MainRole != PlayerMainRole.None ? (" as " + RoleName(player.MainRole)) : "";
			string roleRu = player.MainRole != PlayerMainRole.None ? (" как " + RoleName(player.MainRole)) : "";
			Note("StRoGo", "streamer", Plugin.L("What an offer for " + nick + " would have to solve", "Что должен предложить клуб, если ему нужен " + nick), Plugin.L("The list shows availability. The first interesting proposal is one with an actual path to the server and a clear job" + roleEn + ".", $"Трансферный лист объясняет, почему можно обратиться к клубу. Смотреть уже интересно на предложение, где у {nick} есть реальный путь на сервер и понятная задача{roleRu}."));
		}
		AddMarketPerspectives(player, origin, buyer, dataPlayer, dataPlayer2, array.Length, file, Note);
		if (pool.Count == 0)
		{
			Note("EM Community", "media", Plugin.L(nick + " and the next lineup", "За чем следить в составе " + name), RoleFit(player, origin, buyer));
		}
		return pool
			.OrderBy(take => State.Feed.Count(a => (a.SenderId == take.Voice || a.Byline == take.Voice) && _day - a.Day < 30))
			.ThenBy(take => State.Feed.Count(a => a.Title == take.Title))
			.First();

		void Note(string voiceName, string kind, string title, string body)
		{
			if ((voiceName != topic.Byline && voiceName != topic.SenderId) || voiceName == "EM Community")
			{
				string rubric = ((kind == "player") ? Plugin.L("CAPTAIN'S BREAKDOWN", "РАЗБОР КАПИТАНА") : ((kind == "streamer") ? Plugin.L("FROM THE STREAM", "РАЗБОР В ЭФИРЕ") : ((kind == "media") ? Plugin.L("ROSTER WATCH", "РАСКЛАД ПО СОСТАВУ") : Plugin.L("MARKET BREAKDOWN", "РАЗБОР СДЕЛКИ"))));
				pool.Add(new MarketTake(title, body.Trim(), voiceName, kind, rubric));
			}
		}
	}

	internal static SeriesSnapshot CaptureSeries(DataMatch match, string winner, string loser)
	{
		if (match == null || string.IsNullOrEmpty(winner) || string.IsNullOrEmpty(loser))
		{
			return null;
		}
		var (maps, lines, turning, reverseSweep, sweep) = ReadSeries(match, winner, loser);
		return new SeriesSnapshot(maps, lines, turning, reverseSweep, sweep, match.MVPId);
	}

	internal void Match(MatchReport match)
	{
		if (string.IsNullOrEmpty(match.Id) || match.Day > _day || string.IsNullOrEmpty(match.Winner) || string.IsNullOrEmpty(match.Loser) || State.Feed.Any(a => a.Key == "match:" + match.Id))
		{
			return;
		}
		DataTournament tournament = ChunkedStorage<DataTournaments, DataTournament>.Get(match.Tournament);
		if (tournament == null)
		{
			return;
		}
		TournamentType tier = tournament.Tier;
		if (tier != TournamentType.Major && tier != TournamentType.T1)
		{
			return;
		}
		bool flag = match.Winner == Club || match.Loser == Club;
		Il2CppSystem.Collections.Generic.Dictionary<string, TeamTournamentState> participants = tournament.Participants;
		int num = 0;
		int num2 = 0;
		if (participants != null)
		{
			if (participants.TryGetValue(match.Winner, out var value) && value != null)
			{
				num = value.RankBefore;
			}
			if (participants.TryGetValue(match.Loser, out var value2) && value2 != null)
			{
				num2 = value2.RankBefore;
			}
		}
		bool flag2 = tournament.Tier == TournamentType.T1;
		TypeMatch stage = match.Stage;
		bool flag3 = (stage & (TypeMatch.FINAL | TypeMatch.UB_GRAND_FINAL)) != 0;
		bool flag4 = IsPlayoff(stage);
		if ((stage & (TypeMatch.TRAINING | TypeMatch.QUALIFICATION)) != 0)
		{
			return;
		}
		bool flag5 = IsNotableUpset(num, num2, flag);
		bool flag6 = (num >= 1 && num <= 4 && num2 >= 1 && num2 <= 12) || (num2 >= 1 && num2 <= 4 && num >= 1 && num <= 12);
		if (!flag2 && !flag5 && !flag && !flag6 && !flag4 && !flag3)
		{
			return;
		}
		int num3 = State.Feed.Count(a => a.TournamentId == tournament.Id && a.Key.StartsWith("match:") && match.Day - a.Day >= 0 && match.Day - a.Day <= 1);
		if ((!flag3 && !flag && num3 >= ((!flag4) ? 1 : 2)) || (!flag3 && flag && !flag5 && State.Feed.Any(a => a.MyClub && a.TournamentId == tournament.Id && a.Key.StartsWith("match:") && a.Day == match.Day)))
		{
			return;
		}
		string text = TeamName(match.Winner);
		string text2 = TeamName(match.Loser);
		string text3 = StageName(match.Stage);
		string text4 = $"{match.MapsWon}:{match.MapsLost}";
		SeriesSnapshot details = match.Details ?? CaptureSeries(ChunkedStorage<MatchStorage, DataMatch>.Get(match.Id), match.Winner, match.Loser);
		string[] item = details?.Maps ?? Array.Empty<string>();
		List<SeriesLine> lines = details?.Lines ?? new List<SeriesLine>();
		string item2 = details?.TurningPoint;
		bool item3 = details?.ReverseSweep ?? false;
		bool item4 = details?.Sweep ?? false;
		bool flag7 = match.MapsLost > 0 && match.MapsWon - match.MapsLost == 1;
		if (flag5 || flag4 || flag3 || flag6 || flag7 || item3 || item4 || item2 != null || flag || (flag2 && !State.Feed.Any(a => a.TournamentId == tournament.Id && a.Key.StartsWith("match:"))))
		{
			string mvpId = details?.MvpId;
			SeriesLine seriesLine = (string.IsNullOrEmpty(mvpId) ? null : lines.FirstOrDefault(line => line.Player == mvpId));
			SeriesLine seriesLine2 = lines.FirstOrDefault();
			SeriesLine seriesLine3 = seriesLine ?? seriesLine2;
			DataPlayer dataPlayer = ((seriesLine3 == null) ? null : DataBase<DataPlayers, DataPlayer>.Get(seriesLine3.Player));
			string title = (flag5
				? Plugin.L($"{text} knocks off {text2} at {tournament.Name}", $"{text} обыгрывает фаворита {text2} на {tournament.Name}")
				: (item3
					? (match.MapsWon >= 3
						? Plugin.L(text + " completes a reverse sweep from 0:2", text + " совершает камбэк с 0:2 и забирает серию")
						: Plugin.L(text + " turns the series around after losing map one", text + " отыгрывается после первой карты и забирает серию"))
					: (item4
						? Plugin.L(text + " sweeps " + text2, text + " уверенно закрывает " + text2 + " 2:0")
						: ((dataPlayer != null)
							? Plugin.L($"{text} vs {text2}: {dataPlayer.Nick} in focus", $"{text} — {text2}: в центре разбора {dataPlayer.Nick}")
							: Plugin.L($"{text} beat {text2} {text4} at {tournament.Name}", $"{text} обыгрывает {text2} {text4} на {tournament.Name}")))));
			string text5 = Plugin.L($"{tournament.Name} · {text3}\n\n{text} takes the series {text4} against {text2}.", $"{tournament.Name} · {text3}\n\n{text} закрывает серию против {text2} со счётом {text4}.");
			if (flag5)
			{
				text5 += Plugin.L($" Before the event the teams were #{num} and #{num2}.", $" Перед турниром команды занимали {num}-е и {num2}-е места.");
			}
			if (item.Length != 0)
			{
				text5 = text5 + "\n\n" + Plugin.L("Map by map", "Как шла серия") + "\n" + string.Join("\n", item);
			}
			if (item2 != null)
			{
				text5 = text5 + "\n\n" + item2;
			}
			if (item3)
			{
				text5 += (match.MapsWon >= 3
					? Plugin.L("\n\nThe winner dropped the first two maps and took the last three.", "\n\nПроиграв две первые карты, победитель забрал три следующие.")
					: Plugin.L("\n\nThe winner dropped the opener and took the last two maps.", "\n\nПосле поражения на первой карте победитель забрал две следующие."));
			}
			if (dataPlayer != null)
			{
				string text6 = ((seriesLine != null) ? Plugin.L("Game MVP", "MVP по версии игры") : Plugin.L("Player in focus", "Игрок в центре разбора"));
				text5 += Plugin.L($"\n\n{text6} — {dataPlayer.Nick}. {seriesLine3.Kills} kills, {seriesLine3.Deaths} deaths and {seriesLine3.Adr:F1} average damage per round.", $"\n\n{text6} — {dataPlayer.Nick}. За серию: {seriesLine3.Kills} убийств, {seriesLine3.Deaths} смертей и {seriesLine3.Adr:F1} среднего урона за раунд.");
			}
			if (seriesLine2?.Team == match.Loser)
			{
				text5 += Plugin.L("\n\nThe best kill differential came from the losing side. The full team comparison is in the match table.", "\n\nЛучшая разница убийств и смертей оказалась у игрока проигравшей команды. Сравнение обеих пятёрок — в таблице матча.");
			}
			SeriesBoxScore boxScore = ((lines.Count == 0) ? null : new SeriesBoxScore(text4, Pack(match.Winner, text), Pack(match.Loser, text2)));
			CardFigure[] figures = ((dataPlayer == null) ? new CardFigure[3]
			{
				new CardFigure(text, (num > 0) ? $"#{num}" : "", match.Winner, "team"),
				new CardFigure(text4, Plugin.L("Maps", "По картам")),
				new CardFigure(text2, (num2 > 0) ? $"#{num2}" : "", match.Loser, "team")
			} : new CardFigure[4]
			{
				PlayerFigure(dataPlayer, (seriesLine != null) ? "MVP" : Plugin.L("Player in focus", "Игрок в центре разбора")),
				new CardFigure($"{seriesLine3.Kills}–{seriesLine3.Deaths}", "K–D"),
				new CardFigure($"{seriesLine3.Adr:F1}", "ADR"),
				new CardFigure(text4, Plugin.L("Maps", "По картам"))
			});
			MatchEditorial matchEditorial = new MatchEditorial(item, flag4, flag3, !flag2, flag5, item3, item2 != null, mvpId ?? "", num, num2);
			if (Add(new Article("match:" + match.Id, match.Day, Desk.Tournaments, NewsSource.EMTV, title, text5, flag, flag ? 4 : 3, PendingMail: false, "", "", Outgoing: false, Direct: false, seriesLine3?.Team ?? match.Winner, new StoryCard(flag5 ? Plugin.L("UPSET", "АПСЕТ") : Plugin.L("MATCH REPORT", "РАЗБОР МАТЧА"), dataPlayer?.Nick ?? tournament.Name, $"{text}  {text4}  {text2}", figures), "", match.Day + 1, "HLTV", "data", match.Tournament, boxScore, null, "", matchEditorial)) && flag2 && !flag3 && (flag4 || flag6 || flag7 || item3))
			{
				CoverTierOneStream(tournament, match, item, item2, item3, flag);
			}
		}

		ScoreTeam Pack(string id, string name)
		{
			return new ScoreTeam(id, name, lines.Where(line => line.Team == id).Select(line => new ScorePlayer(line.Player, DataBase<DataPlayers, DataPlayer>.Get(line.Player)?.Nick ?? line.Player, line.Kills, line.Deaths, line.Adr)).ToArray());
		}
	}

	internal static Article MatchPresentation(Article article)
	{
		if (article.BoxScore != null || !article.Key.StartsWith("match:", StringComparison.Ordinal))
		{
			return article;
		}
		try
		{
			DataMatch dataMatch = ChunkedStorage<MatchStorage, DataMatch>.Get(article.Key.Substring("match:".Length));
			if (dataMatch == null || !dataMatch.IsMatchOver || string.IsNullOrEmpty(dataMatch.WinnerId) || string.IsNullOrEmpty(dataMatch.LosserId))
			{
				return article;
			}
			List<SeriesLine> lines = ReadSeries(dataMatch, dataMatch.WinnerId, dataMatch.LosserId).Lines;
			if (lines.Count == 0)
			{
				return article with { TournamentId = dataMatch.TournamentId };
			}
			string result = $"{Math.Max(dataMatch.Team1Score, dataMatch.Team2Score)}:{Math.Min(dataMatch.Team1Score, dataMatch.Team2Score)}";
			return article with
			{
				TournamentId = dataMatch.TournamentId,
				BoxScore = new SeriesBoxScore(result, Side(dataMatch.WinnerId), Side(dataMatch.LosserId))
			};

			ScoreTeam Side(string id)
			{
				return new ScoreTeam(id, TeamName(id), lines.Where(line => line.Team == id).Select(line => new ScorePlayer(line.Player, DataBase<DataPlayers, DataPlayer>.Get(line.Player)?.Nick ?? line.Player, line.Kills, line.Deaths, line.Adr)).ToArray());
			}
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning($"EM Community archived match {article.Key}: {ex.Message}");
			return article;
		}
	}

	private static (string[] Maps, List<SeriesLine> Lines, string Turning, bool ReverseSweep, bool Sweep) ReadSeries(DataMatch match, string winner, string loser)
	{
		List<string> val = new List<string>(3);
		List<(int WinnerScore, int LoserScore)> val2 = new List<(int, int)>(3);
		Dictionary<string, SeriesLine> val3 = new Dictionary<string, SeriesLine>(StringComparer.Ordinal);
		string text = null;
		try
		{
			Il2CppSystem.Collections.Generic.List<MapOverallRecord> list = match?.MapStats;
			for (int num = 0; list != null && num < Math.Min(5, list.Count); num++)
			{
				MapOverallRecord mapOverallRecord = list[num];
				if (mapOverallRecord != null)
				{
					int teamScore = mapOverallRecord.GetTeamScore(winner);
					int teamScore2 = mapOverallRecord.GetTeamScore(loser);
					if (teamScore + teamScore2 > 0)
					{
						string rawMap = mapOverallRecord.Map.ToString();
						string mapName = rawMap == "Dust" ? "Dust2" : rawMap;
						val.Add($"{mapName}   {teamScore}:{teamScore2}");
						val2.Add((teamScore, teamScore2));
						int highScore = Math.Max(teamScore, teamScore2);
						int lowScore = Math.Min(teamScore, teamScore2);
						if (highScore >= 16 && lowScore >= 12)
						{
							string mapWinner = teamScore >= teamScore2 ? TeamName(winner) : TeamName(loser);
							text = Plugin.L(
								$"{mapName} went to overtime at {highScore}:{lowScore}; {mapWinner} took the map.",
								$"На {mapName} понадобились овертаймы. Карту {highScore}:{lowScore} забрала {mapWinner}.");
						}
					}
					Il2CppSystem.Collections.Generic.Dictionary<string, MapRecord> playerStats = mapOverallRecord._playerStats;
					if (playerStats != null)
					{
						var enumerator = playerStats.GetEnumerator();
						while (enumerator.MoveNext())
						{
							var current = enumerator.Current;
							MapRecord value = current.Value;
							if (value != null && value.RoundCount > 0)
							{
								string playerTeam = mapOverallRecord.GetPlayerTeam(current.Key);
								if (playerTeam == winner || playerTeam == loser)
								{
									val3.TryGetValue(current.Key, out var existing);
									val3[current.Key] = new SeriesLine(current.Key, playerTeam, (existing?.Kills ?? 0) + value.Kills, (existing?.Deaths ?? 0) + value.Deaths, (existing?.Damage ?? 0) + value.Damage, (existing?.Rounds ?? 0) + value.RoundCount);
								}
							}
						}
					}
				}
			}
		}
		catch (Exception ex)
		{
			Plugin.Logger.LogWarning($"EM Community series detail: {ex.Message}");
			val3.Clear();
		}
		bool bo3Reverse = val2.Count == 3 && val2[0].WinnerScore < val2[0].LoserScore && val2[1].WinnerScore > val2[1].LoserScore && val2[2].WinnerScore > val2[2].LoserScore;
		bool bo5Reverse = val2.Count == 5 && val2[0].WinnerScore < val2[0].LoserScore && val2[1].WinnerScore < val2[1].LoserScore && val2[2].WinnerScore > val2[2].LoserScore && val2[3].WinnerScore > val2[3].LoserScore && val2[4].WinnerScore > val2[4].LoserScore;
		bool flag = bo3Reverse || bo5Reverse;
		bool flag2 = val2.Count == 2 && val2.All(map => map.WinnerScore > map.LoserScore && map.WinnerScore - map.LoserScore >= 7);
		return (val.ToArray(), val3.Values.OrderByDescending(p => p.Difference).ThenByDescending(p => p.Adr).ToList(), text, flag, flag2);
	}

	internal static string TopicKey(Article article)
	{
		if (!string.IsNullOrEmpty(article.Thread))
		{
			return article.Thread;
		}
		return article.Key;
	}

	internal int PublishedOn(int day)
	{
		return Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Day == day && !a.Outgoing));
	}

	internal static string EvidenceLabel(string evidence)
	{
		return evidence switch
		{
			"listed" => Plugin.L("Listed", "Выставлен на трансфер"),
			"talks" => Plugin.L("Negotiating", "Идут переговоры"),
			"agreement" => Plugin.L("Agreed", "Сделка согласована"),
			"record" => Plugin.L("Confirmed in career", "Подтверждено в карьере"),
			"archive" => Plugin.L("Scene archive", "Архив реальной сцены"),
			"broadcast" => Plugin.L("Career broadcast", "Эфир в карьере"),
			"closed" => Plugin.L("No move confirmed", "Переход не подтверждён"),
			"opinion" => Plugin.L("Opinion", "Мнение"),
			"data" => Plugin.L("Match data", "Данные игры"),
			"mail" => Plugin.L("Correspondence", "Переписка"),
			_ => Plugin.L("Report", "Материал"),
		};
	}

	internal static string EvidenceFor(Article article)
	{
		if (!string.IsNullOrEmpty(article.Evidence))
		{
			return article.Evidence;
		}
		if (article.Key.StartsWith("market:"))
		{
			return "talks";
		}
		if (article.Key.StartsWith("market-close:"))
		{
			return "closed";
		}
		if (article.Key.StartsWith("reaction:"))
		{
			return "opinion";
		}
		if (article.Desk == Desk.Tournaments)
		{
			return "data";
		}
		if (article.Key.StartsWith("sent:") || article.Key.StartsWith("reply:"))
		{
			return "mail";
		}
		if (article.Desk != Desk.Lineup)
		{
			return "";
		}
		return "record";
	}

	internal static string BylineFor(Article article)
	{
		if (!string.IsNullOrEmpty(article.Byline))
		{
			return AuthorProfiles.Canonical(article.Byline);
		}
		if (!string.IsNullOrEmpty(article.SenderId))
		{
			string senderKind = article.SenderKind;
			if (senderKind == "coach")
			{
				return StaffDisplayName(DataBase<DataStaffs, DataStaff>.Get(article.SenderId), Plugin.L("Coach", "Тренер"));
			}
			if (senderKind == "captain" || senderKind == "player")
			{
				return DataBase<DataPlayers, DataPlayer>.Get(article.SenderId)?.Nick ?? Plugin.L("Player", "Игрок");
			}
			if (senderKind == "club")
			{
				return DataBase<DataTeams, DataTeam>.Get(article.SenderId)?.Name ?? Plugin.L("Club", "Клуб");
			}
			return AuthorProfiles.Canonical(article.SenderId);
		}
		return article.Source switch
		{
			NewsSource.CS2News => "CS2 News",
			NewsSource.Draft5 => "DRAFT5",
			NewsSource.Dust2US => "Dust2 US",
			NewsSource.Dust2BR => "Dust2 Brasil",
			_ => "HLTV",
		};
	}

	internal Article SelectedLetter(DataEmail email)
	{
		if (email == null || State == null || !email.IsIncoming)
		{
			return null;
		}
		string title = email.Subject;
		string body = email.BodyBeforeContent;
		int day = Plugin.DayOf(email.Date);
		return State.Feed.LastOrDefault(a => a.Day == day && a.Title == title && a.Body == body && InArchive(a));
	}

	private static bool InArchive(Article article)
	{
		return !article.Outgoing && article.Desk != Desk.Digest && EvidenceFor(article) != "mail";
	}

	internal Article[] ReadTopic(string key)
	{
		return State.Feed
			.Where(a => InArchive(a) && a.DeliverAfter <= _day && TopicKey(a) == key)
			.OrderBy(a => a.Day)
			.ToArray();
	}

	internal Article[] NewsroomTopics(int filter, string query)
	{
		return State.Feed
			.Where(a => InArchive(a) && a.DeliverAfter <= _day)
			.GroupBy(TopicKey, StringComparer.Ordinal)
			.Where(group =>
			{
				if (filter == 1 && !group.Any(a => a.MyClub))
				{
					return false;
				}
				if (filter == 2 && !group.Any(a => a.Desk == Desk.Tournaments || (a.TournamentId?.Length ?? 0) > 0))
				{
					return false;
				}
				if (filter == 3 && !group.Any(a => a.Market != null || a.Desk == Desk.Lineup))
				{
					return false;
				}
				if (filter == 4 && !group.Any(a => a.Key?.StartsWith("awards:", StringComparison.Ordinal) ?? false))
				{
					return false;
				}
				return string.IsNullOrWhiteSpace(query) || group.Any(a =>
					(a.Title?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false) ||
					BylineFor(a).Contains(query, StringComparison.OrdinalIgnoreCase) ||
					(a.Card?.Figures?.Any(f => f != null && (f.Label?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)) ?? false));
			})
			.Select(group => group.Last())
			.OrderByDescending(a => a.Day)
			.ThenByDescending(a => a.Priority)
			.ToArray();
	}

	private void ClubProfile(DataTeam club)
	{
		DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, club.Id);
		DataPlayer dataPlayer = Ids(club.MainSquad).Select(DataBase<DataPlayers, DataPlayer>.Get).FirstOrDefault(player => player?.IsIGL ?? false);
		if (byRoleAndTeam == null && dataPlayer == null)
		{
			State.ProfileIntroduced = true;
			return;
		}
		CardFigure cardFigure = ((byRoleAndTeam != null)
			? new CardFigure(StaffDisplayName(byRoleAndTeam, Plugin.L("Coach", "Тренер")), Plugin.L("Coach", "Тренер"), byRoleAndTeam.Id, "coach")
			: PlayerFigure(dataPlayer, "IGL"));
		Il2CppSystem.Collections.Generic.List<bool> recentSeriesResults = club.RecentSeriesResults;
		int num = Math.Min(5, recentSeriesResults?.Count ?? 0);
		int num2 = 0;
		for (int num3 = 0; num3 < num; num3++)
		{
			if (recentSeriesResults[recentSeriesResults.Count - 1 - num3])
			{
				num2++;
			}
		}
		List<CardFigure> val = new List<CardFigure>
		{
			cardFigure,
			ClubFigure(club, Plugin.L("Club", "Клуб"))
		};
		string text = Plugin.L("Here is the current starting unit: " + Names(club.MainSquad) + ".", "В актуальной стартовой пятёрке: " + Names(club.MainSquad) + ".");
		if (num > 0)
		{
			val.Add(new CardFigure($"{num2}–{num - num2}", Plugin.L("Recent series", "Последние серии")));
			text += Plugin.L($"\n\nResults in the last {num} series: {num2}–{num - num2}.", $"\n\nЗа последние {num} серий команда сыграла {num2}–{num - num2}.");
		}
		Add(new Article("profile:opening", _day, Desk.Community, NewsSource.EMTV, Plugin.L(cardFigure.Label + " · checking in with " + club.Name, cardFigure.Label + " · заметка по составу " + club.Name), text, MyClub: true, 4, PendingMail: true, (byRoleAndTeam != null) ? "coach" : "captain", cardFigure.Id, Outgoing: false, Direct: false, club.Id, new StoryCard(Plugin.L("TEAM NOTEBOOK", "ИЗ КОМАНДЫ"), cardFigure.Label, club.Name, val.ToArray())));
		State.ProfileIntroduced = true;
	}

	private void ScoutDesk(Dictionary<string, DataTeam> teams, Dictionary<string, PlayerSnapshot> previous)
	{
		if (State.LastScoutReview >= 0 && _day - State.LastScoutReview < 3)
		{
			return;
		}
		State.LastScoutReview = _day;
		if (State.Feed.Any(a => a.Key.StartsWith("scout:", StringComparison.Ordinal) && _day - a.Day < 8))
		{
			return;
		}
		HashSet<string> val = State.Feed
			.Where(a => a.Key.StartsWith("scout:", StringComparison.Ordinal) && _day - a.Day < 55)
			.Select(a =>
			{
				int idx = a.Key.LastIndexOf(':');
				return idx > 0 ? a.Key.Substring(0, idx) : a.Key;
			})
			.ToHashSet(StringComparer.Ordinal);
		List<(DataPlayer Player, DataTeam Team, string Angle, int Metric, int Score)> val2 = new List<(DataPlayer, DataTeam, string, int, int)>();
		foreach (var (text2, playerSnapshot2) in State.Players)
		{
			if (playerSnapshot2.Retired || !teams.TryGetValue(playerSnapshot2.Team, out var dataTeam) || val.Contains("scout:" + text2))
			{
				continue;
			}
			DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(text2);
			MemberContract memberContract = dataPlayer?.Contract;
			if (memberContract == null || !memberContract.IsContract)
			{
				continue;
			}
			int num = Plugin.DayOf(memberContract.EndDate) - _day;
			if (!string.IsNullOrEmpty(memberContract.LoanParentTeamId) && memberContract.LoanParentTeamId != dataTeam.Id && num >= 1 && num <= 30)
			{
				val2.Add((dataPlayer, dataTeam, "loan", num, 112 - num));
				continue;
			}
			if (playerSnapshot2.Main && num >= 1 && num <= 30 && !DataOffers.HasAgreedPendingDeal(dataPlayer))
			{
				val2.Add((dataPlayer, dataTeam, "expiry", num, 94 - num));
				continue;
			}
			if (!playerSnapshot2.Main && dataPlayer.BenchedSinceDate.Ticks > 0 && playerSnapshot2.Age <= 24)
			{
				int num2 = _day - Plugin.DayOf(dataPlayer.BenchedSinceDate);
				if (num2 >= 35 && num2 <= 105)
				{
					val2.Add((dataPlayer, dataTeam, "bench", num2, 48));
					continue;
				}
			}
			if (playerSnapshot2.Main && previous.TryGetValue(text2, out var playerSnapshot3) && !playerSnapshot3.Main && playerSnapshot3.Academy && playerSnapshot2.Age < 24)
			{
				val2.Add((dataPlayer, dataTeam, "academy", playerSnapshot2.Age, 110));
			}
		}
		if (val2.Count == 0)
		{
			return;
		}
		var (item, item2, item3, item4, _) = val2
			.OrderByDescending(c => c.Score + ((c.Team.Id == Club) ? 40 : 0))
			.ThenBy(c => c.Player.Nick, StringComparer.OrdinalIgnoreCase)
			.First();
		string text3 = ScoutVoices.OrderBy(name => State.Feed.Count(a => a.SenderId == name && _day - a.Day < 35)).First();
		(string item5, string item6, string item7, string item8) = item3 switch
		{
			"loan" => (Plugin.L("LOAN CLOCK", "СРОК АРЕНДЫ"), Plugin.L(item.Nick + " · approaching the loan deadline", item.Nick + " · когда заканчивается аренда"), Plugin.L($"{item.Nick} plays for {item2.Name}, on loan from {TeamName(item.Contract.LoanParentTeamId)}. The current deal has {item4} days left. Any extension still needs an agreement.", $"{item.Nick} играет за {item2.Name} на правах аренды из {TeamName(item.Contract.LoanParentTeamId)}. По действующей записи осталось {item4} дн. Продление потребует новой договорённости."), Plugin.L("Days left", "Дней до конца аренды")),
			"expiry" => (Plugin.L("CONTRACT WATCH", "КОНТРАКТ"), Plugin.L(item2.Name + " are approaching a deadline over " + item.Nick, item2.Name + " подходит к дедлайну по " + item.Nick), Plugin.L($"{item.Nick} is still in the active five. The current contract expires in {item4} days. Here is the squad today: {Names(item2.MainSquad)}.", $"{item.Nick} играет в основе, а его действующий контракт истекает через {item4} дн. Сейчас пятёрка выглядит так: {Names(item2.MainSquad)}."), Plugin.L("Days under contract", "Дней по контракту")),
			"bench" => (Plugin.L("BENCH WATCH", "ВНЕ ОСНОВЫ"), Plugin.L("A month out of the five for " + item.Nick, item.Nick + " больше месяца вне основы"), Plugin.L($"The roster records {item4} days on the bench at {item2.Name}. At {item.Age}, the question is whether there will be a route back into this five: {Names(item2.MainSquad)}.", $"По заявке {item2.Name} игрок сидит в запасе уже {item4} дн. Ему {item.Age}. Ближайший вопрос по составу — появится ли для него место в пятёрке: {Names(item2.MainSquad)}."), Plugin.L("Days benched", "Дней в запасе")),
			_ => (Plugin.L("ACADEMY CALL-UP", "ИЗ АКАДЕМИИ"), Plugin.L(item.Nick + " gets a spot in the " + item2.Name + " five", item.Nick + " поднялся в основу " + item2.Name), Plugin.L($"The academy graduate enters the starting lineup at {item4}. Compare the new five: {Names(item2.MainSquad)}.", $"Игрок академии попал в стартовую пятёрку в {RuYears(item4)}. Вот как теперь выглядит основа: {Names(item2.MainSquad)}."), Plugin.L("Age", "Возраст")),
		};
		Add(new Article($"scout:{item.Id}:{_day}", _day, Desk.Community, NewsSource.CS2News, item6, item7, item2.Id == Club, 3, PendingMail: true, (text3 == "RETAKE NEWS") ? "media" : ((text3 == "OverDrive" || text3 == "harumi") ? "insider" : "analyst"), text3, Outgoing: false, Direct: false, item2.Id, new StoryCard(item5, item.Nick, item2.Name, new CardFigure[3]
		{
			PlayerFigure(item, RoleName(item.MainRole)),
			new CardFigure(item4.ToString(), item8),
			ClubFigure(item2, Plugin.L("Current club", "Клуб"))
		})));
	}

	internal void AdvanceSpotlightIndex()
	{
		if (_spotlightComplete)
		{
			return;
		}
		Il2CppSystem.Collections.Generic.List<DataPlayer> list = DataBase<DataPlayers, DataPlayer>.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
		if (list == null || list.Count == 0)
		{
			return;
		}
		int num = Math.Min(_spotlightCursor + 2500, list.Count);
		while (_spotlightCursor < num && _spotlight.Count < SpotlightNames.Count)
		{
			DataPlayer dataPlayer = list[_spotlightCursor];
			if (dataPlayer != null)
			{
				string nick = dataPlayer.Nick;
				if (nick != null && SpotlightNames.Contains(nick))
				{
					_spotlight.TryAdd(nick, dataPlayer.Id);
				}
			}
			_spotlightCursor++;
		}
		_spotlightComplete = _spotlightCursor >= list.Count || _spotlight.Count == SpotlightNames.Count;
	}

	private void EnsureSpotlightComplete()
	{
		if (_spotlightComplete)
		{
			return;
		}
		while (!_spotlightComplete)
		{
			int before = _spotlightCursor;
			AdvanceSpotlightIndex();
			if (_spotlightCursor == before)
			{
				break;
			}
		}
	}

	private Dictionary<string, string> Spotlight()
	{
		return _spotlight;
	}

	private DataPlayer SpotlightPlayer(string name)
	{
		if (!Spotlight().TryGetValue(name, out var id))
		{
			return null;
		}
		return DataBase<DataPlayers, DataPlayer>.Get(id);
	}

	private void CoverSpotlight(int day)
	{
		Il2CppSystem.DateTime startGameDate = GlobalValues.StartGameDate;
		int num = day - Plugin.DayOf(startGameDate);
		if (num < 1 || State.Feed.Any(a => a.Key.StartsWith("spotlight:", StringComparison.Ordinal) && day - a.Day < 5))
		{
			return;
		}
		if (startGameDate.Month == 11 && startGameDate.Day == 17 && num <= 11 && !State.CalendarNotes.Contains("major-watch"))
		{
			DataPlayer star = SpotlightPlayer("s1mple");
			if (star != null && !star.Retired && !string.IsNullOrEmpty(star.TeamId))
			{
				DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(star.TeamId);
				if (dataTeam != null)
				{
					string text = RecentForm(dataTeam);
					DataPlayer[] array = StartingFive(dataTeam);
					string teammates = string.Join(", ", array.Where(p => p.Id != star.Id).Select(p => p.Nick));
					string text2 = (array.Any(p => p.Id == star.Id) ? Plugin.L("He is in the five with " + teammates + ".", "Сейчас он в основе вместе с " + teammates + ".") : Plugin.L("The current " + dataTeam.Name + " five does not include him.", "В текущей основе " + dataTeam.Name + " его нет."));
					PublishSpotlight("major-watch", star, dataTeam, "chopper", "player", Plugin.L("How much of " + dataTeam.Name + "'s Major run depends on s1mple?", "Что может дать s1mple команде " + dataTeam.Name + " к мейджору"), Plugin.L($"{star.Nick} is registered with {dataTeam.Name} in this career. {text2} {text}\n\nA Major is a different test from a string of qualifiers. I would watch what the four players do when the AWP cannot buy or open the round. That is where you see whether the team can keep the match under control.", $"{star.Nick} числится за {dataTeam.Name} в этой карьере. {text2} {text}\n\nНа мейджоре я бы смотрел, что делает остальная четвёрка, когда AWP не может закупиться или открыть раунд. По таким раундам виднее, может ли состав подстраховать своего самого сильного игрока."));
					return;
				}
			}
		}
		if (startGameDate.Month == 1 && startGameDate.Day == 1 && num >= 6 && num <= 60 && !State.CalendarNotes.Contains("faze-options"))
		{
			DataTeam dataTeam2 = TimelineClub("FaZe");
			if (dataTeam2 != null)
			{
				PreviewFaze(dataTeam2);
			}
		}
		if (num < 4 || State.CalendarNotes.Contains("ww-stream"))
		{
			return;
		}
		DataPlayer dataPlayer = SpotlightPlayer("StRoGo");
		if (dataPlayer == null || dataPlayer.Retired)
		{
			return;
		}
		DataPlayer dataPlayer2 = SpotlightPlayer("m3wsu");
		if (dataPlayer2 == null || dataPlayer2.Retired || dataPlayer.TeamId != dataPlayer2.TeamId || string.IsNullOrEmpty(dataPlayer.TeamId))
		{
			return;
		}
		DataTeam dataTeam3 = DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId);
		if (dataTeam3 != null && !dataTeam3.IsDisbanded && dataTeam3.Name != null && dataTeam3.Name.Equals("WW", StringComparison.OrdinalIgnoreCase))
		{
			Il2CppSystem.Collections.Generic.List<bool> recentSeriesResults = dataTeam3.RecentSeriesResults;
			if (recentSeriesResults != null && recentSeriesResults.Count >= 3)
			{
				PublishSpotlight("ww-stream", dataPlayer, dataTeam3, "deko", "streamer", Plugin.L("deko on what WW take from streamer mixes into official matches", "deko о WW: что из стримерских миксов работает в официалках"), Plugin.L("StRoGo and m3wsu are still together at WW. " + RecentForm(dataTeam3) + " In mixes and show matches they can test an idea cold. In an official series I would look for the plays they can call a second time after the opponent has seen them.", "StRoGo и m3wsu по-прежнему в WW. " + RecentForm(dataTeam3) + " В миксе или шоу-матче можно позвать короткий раунд на ходу. В официалке интереснее увидеть, повторят ли такой раунд, когда соперник уже знает идею и готов её встречать.\n\nПосле серии я бы сравнил два раунда с одной и той же позицией. Если второй заход работает с другой гранатой или другим игроком на размене, это уже похоже на полноценную заготовку."));
			}
		}
	}

	private void PreviewFaze(DataTeam faze)
	{
		DataPlayer[] array = StartingFive(faze);
		DataPlayer awper = array.FirstOrDefault(p => IsAwper(p.MainRole));
		Il2CppSystem.Collections.Generic.List<bool> recent = faze.RecentSeriesResults;
		bool flag = recent != null && recent.Count >= 4 && Enumerable.Range(recent.Count - 4, 4).Count(i => !recent[i]) >= 3;
		if (array.Length != 5 || flag)
		{
			DataPlayer dataPlayer = new DataPlayer[2]
			{
				SpotlightPlayer("s1mple"),
				SpotlightPlayer("EliGE")
			}.FirstOrDefault(p => p != null && !p.Retired && p.TeamId != faze.Id && (string.IsNullOrEmpty(p.TeamId) || DataOffers.IsInPriceList(p)) && (!IsAwper(p.MainRole) || awper == null));
			if (dataPlayer != null)
			{
				string text = ((array.Length < 5) ? Plugin.L("The active five has a vacancy.", "В действующей пятёрке есть вакансия.") : Plugin.L("The club has lost at least three of its last four series.", "Клуб проиграл как минимум три из четырёх последних серий."));
				string text2 = (string.IsNullOrEmpty(dataPlayer.TeamId) ? Plugin.L(dataPlayer.Nick + " is currently a free agent.", dataPlayer.Nick + " сейчас свободный агент.") : Plugin.L(dataPlayer.Nick + " is available on the current transfer list.", dataPlayer.Nick + " доступен в действующем трансферном листе."));
				string roleEn = dataPlayer.MainRole != PlayerMainRole.None ? $" That makes {RoleName(dataPlayer.MainRole)} worth looking at." : " That makes him worth looking at.";
				string roleRu = dataPlayer.MainRole != PlayerMainRole.None ? $" Для клуба, которому нужен {RoleName(dataPlayer.MainRole)}, это повод присмотреться." : " Для клуба это повод присмотреться к кандидату.";
				PublishSpotlight("faze-options", dataPlayer, faze, "OverDrive", "insider", Plugin.L("The market gives " + faze.Name + " an option in " + dataPlayer.Nick, "Вариант для " + faze.Name + " на рынке — " + dataPlayer.Nick), Plugin.L($"{text} {text2}{roleEn} {RecentForm(faze)}\n\nThis is a roster scenario based on availability. Any real approach would come from the career's own negotiation system.", $"{text} {text2}{roleRu} {RecentForm(faze)}\n\nЭто разбор доступного варианта. О переговорах можно будет писать, когда предложение появится в самой карьере."));
			}
		}
	}

	private void PublishSpotlight(string key, DataPlayer player, DataTeam team, string voice, string kind, string title, string body)
	{
		if (State.CalendarNotes.Add(key))
		{
			string valueOrDefault = Spotlight().GetValueOrDefault(voice, voice);
			bool flag = kind == "player" && valueOrDefault != voice;
			Add(new Article("spotlight:" + key, _day, Desk.Community, NewsSource.EMTV, title, body, team.Id == Club, 4, PendingMail: true, flag ? "player" : ((kind == "player") ? "streamer" : kind), flag ? valueOrDefault : voice, Outgoing: false, Direct: false, team.Id, new StoryCard((kind == "insider") ? Plugin.L("ROSTER SCENARIO", "ВАРИАНТ ДЛЯ СОСТАВА") : Plugin.L("PLAYER PERSPECTIVE", "РАЗБОР ИГРОКА"), player.Nick, team.Name, new CardFigure[2]
			{
				PlayerFigure(player, RoleName(player.MainRole)),
				ClubFigure(team, Plugin.L("Club in focus", "Клуб в материале"))
			}), "", -1, voice, "opinion"));
		}
	}

	private static string RecentForm(DataTeam team)
	{
		Il2CppSystem.Collections.Generic.List<bool> recentSeriesResults = team.RecentSeriesResults;
		int num = Math.Min(5, recentSeriesResults?.Count ?? 0);
		if (num == 0)
		{
			return "";
		}
		int num2 = 0;
		for (int i = recentSeriesResults.Count - num; i < recentSeriesResults.Count; i++)
		{
			if (recentSeriesResults[i])
			{
				num2++;
			}
		}
		return Plugin.L($"{team.Name}'s recent form: {num2}–{num - num2} in {num} series.", $"У {team.Name} баланс {num2}–{num - num2} за последние {num} сер.");
	}

	internal void SwissResult(StageResult result)
	{
		if (result.Day > _day)
		{
			return;
		}
		DataTournament dataTournament = ChunkedStorage<DataTournaments, DataTournament>.Get(result.Tournament);
		if (dataTournament == null)
		{
			return;
		}
		string text = TeamName(result.Team);
		string text2 = TeamName(result.Opponent);
		string text3 = $"{result.Wins}–{result.Losses}";
		string text4 = $"{result.MapsWon}:{result.MapsLost}";
		bool flag = result.Stage == StageType.Stage3;
		if (flag && Math.Min(result.Wins, result.Losses) <= 1 && dataTournament.Tier == TournamentType.Major)
		{
			BroadcastNote(dataTournament, result.Day);
		}
		int num = result.Stage switch
		{
			StageType.Stage1 => 1, 
			StageType.Stage2 => 2, 
			_ => 3, 
		};
		string text5 = (flag ? Plugin.L("the playoffs", "плей-офф") : Plugin.L($"Stage {num + 1}", $"{num + 1}-й этап"));
		bool advanced = result.Advanced;
		int wins = result.Wins;
		int losses = result.Losses;
		string text6;
		if (advanced)
		{
			if (wins != 3)
			{
				goto IL_021e;
			}
			if (losses != 0)
			{
				if (losses != 2)
				{
					goto IL_021e;
				}
				text6 = Plugin.L(text + " takes a " + text5 + " spot in the decider", text + " проходит в " + text5 + " через решающий матч");
			}
			else
			{
				text6 = Plugin.L(text + " goes unbeaten into " + text5, text + " проходит в " + text5 + " с результатом 3–0");
			}
		}
		else if (wins != 0)
		{
			if (wins != 2 || losses != 3)
			{
				goto IL_02a6;
			}
			text6 = Plugin.L(text + " misses " + text5 + " in the final round", text + " остаётся без " + text5 + " после решающего матча");
		}
		else
		{
			if (losses != 3)
			{
				goto IL_02a6;
			}
			text6 = Plugin.L(text + " goes out of " + dataTournament.Name + " without a series win", text + " вылетает с " + dataTournament.Name + " без побед в сериях");
		}
		goto IL_02cf;
		IL_021e:
		text6 = Plugin.L(text + " reaches " + text5, text + " проходит в " + text5);
		goto IL_02cf;
		IL_02cf:
		string title = text6;
		string text7 = (result.Advanced ? Plugin.L($"{text} beat {text2} {text4} and finishes Stage {num} with a {text3} record. Their next stop is {text5}.", $"{text} обыграла {text2} со счётом {text4} по картам и завершила этап №{num} с результатом {text3} по сериям. Дальше — {text5}.") : Plugin.L($"{text} lost {text4} on maps to {text2}. A {text3} record ends their run in Stage {num}.", $"{text} проиграла {text2} со счётом {text4} по картам. При результате {text3} по сериям команда выбывает на этапе №{num}."));
		losses = result.Wins;
		wins = result.Losses;
		switch (losses)
		{
		case 3:
			if (wins != 0)
			{
				if (wins != 2)
				{
					goto default;
				}
				text6 = Plugin.L("They entered the fifth series at 2–2. One series separated a ticket to the next stage from elimination.", "В пятый тур клуб вошёл со счётом 2–2. Эта серия напрямую решала, кто продолжит турнир.");
				break;
			}
			text6 = Plugin.L("Three wins in three rounds secured the slot before the deciders.", "Три победы за три тура обеспечили проход ещё до решающих серий.");
			break;
		case 2:
			if (wins != 3)
			{
				goto default;
			}
			text6 = Plugin.L("They were one series away from advancing. The deciding opponent took that spot instead.", "До прохода не хватило одной победы. Место в следующей стадии забрал соперник по решающей серии.");
			break;
		case 0:
			if (wins != 3)
			{
				goto default;
			}
			text6 = Plugin.L("The third defeat cut the run short before the final two Swiss rounds.", "Третье поражение закончило выступление до двух заключительных туров швейцарской стадии.");
			break;
		default:
			text6 = "";
			break;
		}
		string text8 = text6;
		string text9 = (result.Advanced ? Plugin.L("Qualified", "Прошли дальше") : Plugin.L("Eliminated", "Выбыли"));
		CardFigure[] figures = new CardFigure[3]
		{
			new CardFigure(text, text9, result.Team, "team"),
			new CardFigure(text3, Plugin.L("Series record", "Баланс серий")),
			new CardFigure(text2, text4, result.Opponent, "team")
		};
		string key = $"swiss:{result.Tournament}:{result.Stage}:{result.Team}";
		Add(new Article(key, result.Day, Desk.Tournaments, NewsSource.EMTV, title, text7 + ((text8.Length > 0) ? ("\n\n" + text8) : ""), result.Team == Club, flag ? 5 : 3, PendingMail: false, "", "", Outgoing: false, Direct: false, result.Team, new StoryCard(text9, text, dataTournament.Name, figures), "", result.Day + 1, "HLTV", "record", result.Tournament));
		return;
		IL_02a6:
		text6 = Plugin.L(text + " is out of " + dataTournament.Name, text + " покидает " + dataTournament.Name);
		goto IL_02cf;
	}

	internal void CoverTierOneOpening(string id, int day)
	{
		if (Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article a)
		{
			if (!(a.Key == "t1-open:" + id))
			{
				if (a.Key.StartsWith("t1-open:"))
				{
					int num = day - a.Day;
					if (num >= 0)
					{
						return num < 3;
					}
					return false;
				}
				return false;
			}
			return true;
		}))
		{
			return;
		}
		DataTournament dataTournament = ChunkedStorage<DataTournaments, DataTournament>.Get(id);
		if (dataTournament != null)
		{
			string country = dataTournament.Country;
			string text = ((country == "China" || country == "Singapore" || country == "Mongolia") ? "Bleh" : "StRoGo");
			string text2 = Plugin.L(dataTournament.Name + " has started. The career coverage starts with the opening matches, then returns for the games that decide places on the bracket.", dataTournament.Name + " стартовал. В эфире начнут с первых матчей, а следом разберут серии, которые определят места в сетке.");
			if (dataTournament.IsActiveParticipant(Club))
			{
				text2 += Plugin.L("\n\n" + ClubName + " is in the field. Its fixtures are available on the tournament page.", "\n\n" + ClubName + " в числе участников. Расписание её матчей можно открыть на странице турнира.");
			}
			Add(new Article("t1-open:" + id, day, Desk.Tournaments, NewsSource.CS2News, Plugin.L(text + " opens coverage of " + dataTournament.Name, text + " открывает освещение " + dataTournament.Name), text2, dataTournament.IsActiveParticipant(Club), 3, PendingMail: false, (text == "Bleh") ? "analyst" : "streamer", text, Outgoing: false, Direct: false, "", new StoryCard(Plugin.L("TOURNAMENT START", "СТАРТ ТУРНИРА"), dataTournament.Name, "Tier 1", new CardFigure[1]
			{
				new CardFigure(text, Plugin.L("On air", "В эфире"), text, "author")
			}), "", -1, text, "broadcast", id));
		}
	}

	private void CoverTierOneStream(DataTournament tournament, MatchReport match, string[] maps, string turning, bool reverseSweep, bool ours)
	{
		string key = "stream:t1:" + tournament.Id;
		if (!Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article a)
		{
			if (!(a.Key == key))
			{
				if (a.Key.StartsWith("stream:t1:"))
				{
					int num = match.Day - a.Day;
					if (num >= 0)
					{
						return num < 3;
					}
					return false;
				}
				return false;
			}
			return true;
		}))
		{
			string text = TeamName(match.Winner);
			string text2 = TeamName(match.Loser);
			string text3 = (reverseSweep ? "StRoGo" : ((turning != null) ? "m3wsu" : (IsPlayoff(match.Stage) ? "SHOKE" : "fl0m")));
			string title = (reverseSweep ? Plugin.L($"{text3} on {text}'s comeback against {text2}", $"{text3} разбирает, как {text} вернулась в серию с {text2}") : Plugin.L($"{text3} breaks down {text} vs {text2}", $"{text3} разбирает серию {text} — {text2}"));
			string text4 = Plugin.L($"{StageName(match.Stage)} at {tournament.Name}. {text} won {match.MapsWon}:{match.MapsLost} on maps.", $"{StageName(match.Stage)} на {tournament.Name}. {text} выиграла {match.MapsWon}:{match.MapsLost} по картам.");
			if (maps.Length != 0)
			{
				text4 = text4 + "\n\n" + string.Join("\n", maps);
			}
			text4 = text4 + "\n\n" + (reverseSweep ? Plugin.L("I'd pull up the first rounds of map two. That's where you can see whether the team found another plan quickly or simply started hitting shots.", "Пересмотрел бы начало второй карты. Там можно увидеть, появилась ли у команды другая идея после проигранной карты или она просто начала попадать.") : ((turning != null) ? (turning + "\n\n" + Plugin.L("This is the part of the series worth rewatching before the next opponent.", "Вот этот отрезок я бы пересмотрел перед следующей серией. По одному счёту его не видно.")) : Plugin.L("For the next series I'd pay attention to the veto. The result on its own tells you less than the maps both sides were willing to play.", "Перед следующим соперником я бы ещё раз посмотрел вето. По готовому счёту теряется, какие карты обе команды вообще были готовы играть.")));
			Add(new Article(key, match.Day, Desk.Tournaments, NewsSource.CS2News, title, text4, ours, 4, PendingMail: false, "streamer", text3, Outgoing: false, Direct: false, match.Winner, new StoryCard(Plugin.L("STREAM REVIEW", "РАЗБОР В ЭФИРЕ"), $"{text}  {match.MapsWon}:{match.MapsLost}  {text2}", tournament.Name, new CardFigure[3]
			{
				new CardFigure(text, Plugin.L("Winner", "Победитель"), match.Winner, "team"),
				new CardFigure(text3, Plugin.L("Career stream", "Автор разбора"), text3, "author"),
				new CardFigure(text2, Plugin.L("Opponent", "Соперник"), match.Loser, "team")
			}), "match:" + match.Id, match.Day + 1, text3, "opinion", tournament.Id));
		}
	}

	private void CoverTierOneFinal(DataTournament tournament, int day, string winnerId, string runnerUpId, DataPlayer mvp)
	{
		string text = TeamName(winnerId);
		string text2 = TeamName(runnerUpId);
		string country = tournament.Country;
		string text3 = ((country == "China" || country == "Singapore" || country == "Mongolia") ? "Bleh" : ((mvp == null) ? "SPUNJ" : "Pimp"));
		string text4 = Plugin.L($"{text} took the trophy at {tournament.Name}; {text2} finished second.", $"{text} взяла трофей на {tournament.Name}, а {text2} заняла второе место.");
		Add(new Article(Body: (mvp == null) ? (text4 + Plugin.L(" The next head-to-head is worth tracking: a runner-up can keep the same roster and still change the veto after a final.", " Следующая очная встреча будет интересна уже по вето. Финалист может сохранить состав и всё равно по-другому распорядиться первым баном.")) : (text4 + Plugin.L("\n\n" + mvp.Nick + " was named tournament MVP. The award is about the event as a whole; I'd look first at how the champions distributed the work around him when a map got close.", "\n\nMVP турнира — " + mvp.Nick + ". Эта награда за весь турнир. Если смотреть финал отдельно, я бы посмотрел, кто помогал ему в самых близких отрезках.")), Key: "stream:final:" + tournament.Id, Day: day, Desk: Desk.Community, Source: NewsSource.EMTV, Title: Plugin.L(text3 + " on the " + tournament.Name + " final", text3 + " разбирает финал " + tournament.Name), MyClub: winnerId == Club || runnerUpId == Club, Priority: 4, PendingMail: true, SenderKind: "analyst", SenderId: text3, Outgoing: false, Direct: false, ReportTeam: winnerId, Card: new StoryCard(Plugin.L("AFTER THE FINAL", "ПОСЛЕ ФИНАЛА"), text, tournament.Name, new CardFigure[3]
		{
			new CardFigure(text, Plugin.L("Champion", "Чемпион"), winnerId, "team"),
			new CardFigure(text3, Plugin.L("Analyst", "Аналитик"), text3, "author"),
			new CardFigure(text2, Plugin.L("Finalist", "Финалист"), runnerUpId, "team")
		}), Thread: "winner:" + tournament.Id, DeliverAfter: day + 1, Byline: text3, Evidence: "opinion", TournamentId: tournament.Id));
	}

	internal WireEngine(WireStore store)
	{
		_store = store;
	}

	internal bool Open(string slot)
	{
		bool opened = _store.Open(slot);
		_ranking = null;
		_spotlight.Clear();
		_spotlightCursor = 0;
		_spotlightComplete = false;
		_rankingDay = -1;
		_baseline = true;
		_retiredDigestChecked = false;
		_pendingMail = State.Feed.Any(a => a.PendingMail);
		Revision++;
		return opened;
	}

	internal void FlushStoreOnly()
	{
		_store.Flush();
	}

	internal void SetDate(int day)
	{
		_day = day;
		int startDay = Plugin.DayOf(GlobalValues.StartGameDate);
		int worldSeed = GlobalValues.WorldSeed;
		if (startDay > 0)
		{
			if (State.StartDay > 0 && (State.StartDay != startDay || (State.WorldSeed != 0 && worldSeed != 0 && State.WorldSeed != worldSeed)))
			{
				_store.ResetState();
				State.StartDay = startDay;
				State.WorldSeed = worldSeed;
				_ranking = null;
				_rankingDay = -1;
				_baseline = true;
				_pendingMail = false;
				_retiredDigestChecked = false;
				Revision++;
				_store.Changed();
				return;
			}
			if (State.StartDay <= 0)
			{
				State.StartDay = startDay;
				if (worldSeed != 0)
				{
					State.WorldSeed = worldSeed;
				}
				_store.Changed();
			}
			else if (State.WorldSeed == 0 && worldSeed != 0)
			{
				State.WorldSeed = worldSeed;
				_store.Changed();
			}
		}
		if (State.Day <= day)
		{
			return;
		}
		foreach (Article future in State.Feed.Where(a => a.Day > day))
		{
			if (future.Key.StartsWith("awards:", StringComparison.Ordinal) && future.Evidence == "record")
			{
				string[] array = future.Key.Split(':');
				if (array.Length == 4)
				{
					State.AwardsSeen.Remove((array[2] == "top") ? ("top:" + array[1] + ":" + array[3]) : ("role:" + array[1] + ":" + array[3]));
				}
			}
			else if (future.Key.StartsWith("archive:", StringComparison.Ordinal) || future.Key.StartsWith("broadcast:", StringComparison.Ordinal))
			{
				State.CalendarNotes.Remove(future.Key);
			}
			else if (future.Key.StartsWith("spotlight:", StringComparison.Ordinal))
			{
				State.CalendarNotes.Remove(future.Key.Substring("spotlight:".Length));
			}
		}
		State.Feed.RemoveAll(a => a.Day > day);
		State.RosterWatches.Clear();
		string[] array2 = State.ScenarioMoves.Where(pair => pair.Value > day).Select(pair => pair.Key).ToArray();
		foreach (string text in array2)
		{
			State.ScenarioMoves.Remove(text);
		}
		State.Players.Clear();
		State.Deals.Clear();
		State.ClubActions.Clear();
		State.MarketStories.RemoveAll(s => s.Opened > day || s.LastChange > day);
		State.LastMarketPost = -1;
		State.LastScoutReview = -1;
		State.LastStaffReview = -1;
		State.Coaches.Clear();
		State.Day = -1;
		State.LastRanking = -1;
		bool nearCareerStart = State.StartDay <= 0 || day <= State.StartDay + 2 || State.Feed.Count < 250;
		if (nearCareerStart && !State.Feed.Any(a => a.Key == "community:opening"))
		{
			State.CommunityIntroduced = false;
		}
		State.Ranks.Clear();
		_ranking = null;
		_rankingDay = -1;
		if (nearCareerStart && !State.Feed.Any(a => a.Key == "profile:opening"))
		{
			State.ProfileIntroduced = false;
		}
		State.CoveredTeams.Clear();
		_pendingMail = State.Feed.Any(a => a.PendingMail);
		Revision++;
		_store.Changed();
	}

	internal void RecordDeal(DealNote deal)
	{
		State.Deals[deal.PlayerId] = deal;
		_store.Changed();
	}

	internal void Snapshot(int day)
	{
		if (!_baseline && State.Day == day)
		{
			return;
		}
		DataTeam dataTeam = GlobalValues.DataTeam;
		if (dataTeam?.FullSquad == null || string.IsNullOrEmpty(Club))
		{
			return;
		}
		EnsureSpotlightComplete();
		if (_ranking == null || _ranking.Count == 0 || _rankingDay < 0 || day - _rankingDay >= 7)
		{
			_ranking = DataTeams.ERSTable();
			_rankingDay = day;
		}
		Il2CppSystem.Collections.Generic.List<DataTeam> ranking = _ranking;
		Dictionary<string, string> val = Spotlight();
		Dictionary<string, DataTeam> val2 = new Dictionary<string, DataTeam> { [Club] = dataTeam };
		for (int num = 0; ranking != null && num < Math.Min(30, ranking.Count); num++)
		{
			DataTeam dataTeam2 = ranking[num];
			if (dataTeam2 != null && !dataTeam2.IsDisbanded && !dataTeam2.IsAcademy)
			{
				val2[dataTeam2.Id] = dataTeam2;
			}
		}
		foreach (string spotlightId in val.Values)
		{
			DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(spotlightId);
			if (dataPlayer != null && !string.IsNullOrEmpty(dataPlayer.TeamId) && !val2.ContainsKey(dataPlayer.TeamId))
			{
				DataTeam dataTeam3 = DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId);
				if (dataTeam3 != null && !dataTeam3.IsDisbanded && !dataTeam3.IsAcademy)
				{
					val2[dataTeam3.Id] = dataTeam3;
				}
			}
		}
		HashSet<string> val3 = new HashSet<string>();
		HashSet<string> val4 = Plugin.Core.Watchlist();
		val4.UnionWith(val.Values);
		foreach (DataTeam current in val2.Values)
		{
			val4.UnionWith(Ids(current.FullSquad));
			val3.UnionWith(Ids(current.MainSquad));
		}
		val4.UnionWith(Ids(dataTeam.GetAcademyTeam()?.FullSquad));
		Dictionary<string, PlayerSnapshot> players = State.Players;
		Dictionary<string, PlayerSnapshot> val5 = new Dictionary<string, PlayerSnapshot>(val4.Count);
		Dictionary<string, PlayerSnapshot> val6 = new Dictionary<string, PlayerSnapshot>();
		foreach (string current2 in val4.Concat(players.Keys).Distinct())
		{
			DataPlayer dataPlayer2 = DataBase<DataPlayers, DataPlayer>.Get(current2);
			if (dataPlayer2 != null)
			{
				string text = dataPlayer2.TeamId ?? "";
				DataTeam dataTeam4 = ((text.Length == 0) ? null : (val2.GetValueOrDefault(text) ?? DataBase<DataTeams, DataTeam>.Get(text)));
				PlayerSnapshot playerSnapshot = (val6[current2] = new PlayerSnapshot(dataPlayer2.Nick ?? current2, text, dataTeam4?.Name ?? "", dataPlayer2.Age, dataPlayer2.Retired, dataTeam4?.IsAcademy ?? false, dataPlayer2.IsIGL && val3.Contains(current2), val3.Contains(current2), dataPlayer2.RetirementStaffPlan, dataPlayer2.WantsTransfer, dataPlayer2.Contract?.LoanParentTeamId ?? "", RoleName(dataPlayer2.MainRole)));
				if (val4.Contains(current2))
				{
					val5[current2] = playerSnapshot;
				}
			}
		}
		if (State.CoveredTeams.Count > 0 && State.Day < day)
		{
			ReportClosures(players, val6);
			ReadUserRosterChanges(players, val6);
			ILookup<string, KeyValuePair<string, PlayerSnapshot>> val7 = players.ToLookup(p => p.Value.Team, StringComparer.Ordinal);
			ILookup<string, KeyValuePair<string, PlayerSnapshot>> val8 = val6.ToLookup(p => p.Value.Team, StringComparer.Ordinal);
			HashSet<string> val9 = State.CoveredTeams.ToHashSet(StringComparer.Ordinal);
			foreach (DataTeam current3 in val2.Values.OrderByDescending(t => t.Id == Club))
			{
				if (val9.Contains(current3.Id))
				{
					Lineup(current3, val6, val7[current3.Id], val8[current3.Id]);
				}
			}
			foreach (var (playerId, snap) in val6)
			{
				if (snap.Retired && State.Players.TryGetValue(playerId, out var prevSnap) && !prevSnap.Retired)
				{
					Retirement(playerId, prevSnap, snap);
				}
			}
		}
		string[] array = State.Deals.Where(p => day - p.Value.Day > 3).Select(p => p.Key).ToArray();
		foreach (string text2 in array)
		{
			State.Deals.Remove(text2);
		}
		State.CoveredTeams = val2.Keys.ToList();
		State.Players = val5;
		if (ranking != null && ranking.Count > 0)
		{
			Rankings(ranking);
		}
		if (!State.CommunityIntroduced)
		{
			DataPlayer[] array2 = Ids(dataTeam.MainSquad).Select(DataBase<DataPlayers, DataPlayer>.Get).Where(p => p != null).ToArray();
			string text3 = string.Join(", ", array2.Select(p => p.Nick));
			string text4 = string.Join(", ", Ids(dataTeam.FullSquad).Except(array2.Select(p => p.Id)).Select(id => DataBase<DataPlayers, DataPlayer>.Get(id)?.Nick).Where(nick => !string.IsNullOrEmpty(nick)));
			string text5 = ((ranking == null || ranking.Count <= 0) ? null : ranking[0]?.Name);
			string text6 = Plugin.L($"The team sheet for {ClubName} lists {text3}.", $"В заявке {ClubName} на сегодня: {text3}.");
			if (text4.Length > 0)
			{
				text6 += Plugin.L(" The bench lists " + text4 + ".", " В резерве " + text4 + ".");
			}
			if (!string.IsNullOrEmpty(text5))
			{
				text6 += Plugin.L("\n\n" + text5 + " lead the current world ranking.", "\n\nВ текущем мировом рейтинге лидирует " + text5 + ".");
			}
			Add(new Article("community:opening", day, Desk.Community, NewsSource.CS2News, Plugin.L("The " + ClubName + " team sheet", ClubName + " · первая пятёрка"), text6, MyClub: true, 4, PendingMail: true, "", "", Outgoing: false, Direct: false, dataTeam.Id, new StoryCard(Plugin.L("EM Community  /  TEAM SHEET", "EM Community  /  ЗАЯВКА КЛУБА"), dataTeam.Name, Plugin.L("Current starters", "Кто выходит в основе"), array2.Select(p => PlayerFigure(p, p.IsIGL ? "IGL" : RoleName(p.MainRole))).ToArray())));
			State.CommunityIntroduced = true;
		}
		if (!State.ProfileIntroduced && !State.Feed.Any(a => a.Key == "community:opening" && a.Day == day))
		{
			ClubProfile(dataTeam);
		}
		CoverClubStaff(val2);
		int lastMarketPost = State.LastMarketPost;
		CoverMarket(val2, val4);
		if (State.LastMarketPost == lastMarketPost)
		{
			ScoutDesk(val2, players);
		}
		CoverAnnualAwards();
		CoverCareerCalendar(day);
		RunHistoricalMarket();
		CoverSpotlight(day);
		CommunityReplies();
		CoverOpeningEdition(dataTeam);
		State.Day = day;
		_baseline = false;
		_store.Changed();
	}

	private static HashSet<string> Ids(Il2CppSystem.Collections.Generic.List<string> list)
	{
		HashSet<string> val = new HashSet<string>();
		for (int num = 0; list != null && num < list.Count; num++)
		{
			if (!string.IsNullOrEmpty(list[num]))
			{
				val.Add(list[num]);
			}
		}
		return val;
	}

	private static string Names(Il2CppSystem.Collections.Generic.List<string> list)
	{
		return string.Join(", ", Ids(list).Select(id => DataBase<DataPlayers, DataPlayer>.Get(id)?.Nick).Where(n => !string.IsNullOrEmpty(n)));
	}

	private void Lineup(DataTeam team, Dictionary<string, PlayerSnapshot> observed, IEnumerable<KeyValuePair<string, PlayerSnapshot>> previousRoster, IEnumerable<KeyValuePair<string, PlayerSnapshot>> currentRoster)
	{
		string id = team.Id;
		Dictionary<string, PlayerSnapshot> old = previousRoster.ToDictionary(p => p.Key, p => p.Value);
		Dictionary<string, PlayerSnapshot> now = currentRoster.ToDictionary(p => p.Key, p => p.Value);
		if (old.Count == 0 || now.Count == 0)
		{
			return;
		}
		List<string> val = new List<string>();
		List<string> val2 = new List<string>();
		foreach (var (text2, playerSnapshot2) in now)
		{
			old.TryGetValue(text2, out var playerSnapshot3);
			if (playerSnapshot3 != null && !playerSnapshot3.WantsMove && playerSnapshot2.WantsMove)
			{
				string text3 = (playerSnapshot2.Main ? Plugin.L("first team", "основа") : Plugin.L("bench", "скамейка"));
				string body = Plugin.L($"{playerSnapshot2.Name} has asked {team.Name} for a move. The player is still registered with the club.\n\nRoster file\nAge: {playerSnapshot2.Age}\nCurrent status: {text3}\n\nThe request opens the story. A destination or deal has yet to be confirmed.", $"{playerSnapshot2.Name} запросил переход из {team.Name}. Игрок всё ещё числится в заявке клуба.\n\nДосье игрока\nВозраст: {playerSnapshot2.Age}\nМесто в составе: {text3}\n\nЗапрос подан. Куда может перейти игрок и на каких условиях, пока неизвестно.");
				Add(new Article($"request:{text2}:{_day}", _day, Desk.Lineup, NewsSource.CS2News, Plugin.L(playerSnapshot2.Name + " asks to leave " + team.Name, playerSnapshot2.Name + " запросил трансфер из " + team.Name), body, id == Club, 3, PendingMail: false, "", "", Outgoing: false, Direct: false, id, new StoryCard(Plugin.L("MARKET WATCH", "ТРАНСФЕРНЫЙ РЫНОК"), playerSnapshot2.Name, team.Name, new CardFigure[2]
				{
					new CardFigure(playerSnapshot2.Name, text3, text2),
					ClubFigure(team, Plugin.L("Current club", "Текущий клуб"))
				})));
			}
			string text4;
			if (playerSnapshot3 == null)
			{
				PlayerSnapshot valueOrDefault = State.Players.GetValueOrDefault(text2);
				text4 = ((valueOrDefault?.LoanParent == team.Id && string.IsNullOrEmpty(playerSnapshot2.LoanParent)) ? Plugin.L("returns from a loan at " + valueOrDefault.Club, "вернулся из аренды в " + valueOrDefault.Club) : ((!string.IsNullOrEmpty(playerSnapshot2.LoanParent)) ? Plugin.L("joins on loan from " + TeamName(playerSnapshot2.LoanParent), "переходит в аренду из " + TeamName(playerSnapshot2.LoanParent)) : ((valueOrDefault != null && valueOrDefault.Club.Length > 0) ? Plugin.L("joins from " + valueOrDefault.Club, "приходит из " + valueOrDefault.Club) : Plugin.L("joins the roster", "добавлен в заявку"))));
			}
			else if (playerSnapshot2.Main != playerSnapshot3.Main)
			{
				text4 = (playerSnapshot2.Main ? Plugin.L("steps into the starting five", "возвращается в игру со скамейки") : Plugin.L("moves to the bench", "переходит на скамейку"));
			}
			else
			{
				if (!playerSnapshot2.Captain || playerSnapshot3.Captain)
				{
					continue;
				}
				text4 = Plugin.L("takes the IGL role", "берёт роль капитана");
			}
			if (!old.ContainsKey(text2) && State.Deals.TryGetValue(text2, out var dealNote) && dealNote.To == id && _day - dealNote.Day <= 3)
			{
				string text5 = (string.IsNullOrEmpty(dealNote.From) ? "" : Plugin.L(" from " + TeamName(dealNote.From), " из " + TeamName(dealNote.From)));
				text4 = (dealNote.Loan ? Plugin.L("joins on loan", "приходит в аренду") : Plugin.L("signs", "переходит")) + text5;
				val2.Add(playerSnapshot2.Name + " " + text4);
				if (dealNote.Fee > 0)
				{
					text4 += Plugin.L($" · fee {dealNote.Fee:N0}", $" · сумма сделки {dealNote.Fee:N0}");
				}
			}
			else
			{
				val2.Add(playerSnapshot2.Name + " " + text4);
			}
			val.Add(playerSnapshot2.Name + " " + text4 + ".");
		}
		foreach (var (text6, playerSnapshot4) in old)
		{
			if (!now.ContainsKey(text6) && observed.TryGetValue(text6, out var playerSnapshot5) && !playerSnapshot5.Retired)
			{
				string text7 = ((playerSnapshot5.LoanParent == id && playerSnapshot5.Club.Length > 0) ? Plugin.L("goes on loan to " + playerSnapshot5.Club, "уходит в аренду в " + playerSnapshot5.Club) : ((playerSnapshot4.LoanParent.Length > 0 && playerSnapshot4.LoanParent == playerSnapshot5.Team) ? Plugin.L("returns to " + playerSnapshot5.Club + " from loan", "возвращается из аренды в " + playerSnapshot5.Club) : ((playerSnapshot5.Club.Length > 0) ? Plugin.L("joins " + playerSnapshot5.Club, "уходит в " + playerSnapshot5.Club) : Plugin.L("enters free agency", "выходит на рынок свободных агентов"))));
				val.Add(playerSnapshot4.Name + " " + text7 + ".");
				val2.Add(playerSnapshot4.Name + " " + text7);
			}
		}
		if (val.Count == 0)
		{
			return;
		}
		string text8 = string.Join(", ", now.Values.Where(p => p.Main).Select(p => p.Name));
		KeyValuePair<string, PlayerSnapshot>[] array = now.Where(p => p.Value.Main && (!old.TryGetValue(p.Key, out var prev) || !prev.Main)).ToArray();
		KeyValuePair<string, PlayerSnapshot>[] array2 = old.Where(p => p.Value.Main && (!now.TryGetValue(p.Key, out var curr) || !curr.Main)).ToArray();
		bool flag = array.Length != 0 || array2.Length != 0;
		string[] array3 = now.Where(p => p.Value.Main && old.TryGetValue(p.Key, out var prev) && prev.Main).Select(p => p.Value.Name).ToArray();
		string title = ((array.Length == 1 && array2.Length == 1) ? Plugin.L($"{array[0].Value.Name} replaces {array2[0].Value.Name} in {team.Name}'s five", $"{array[0].Value.Name} занимает место {array2[0].Value.Name} в основе {team.Name}") : ((val.Count == 1) ? (team.Name + " · " + val2[0]) : ((array.Length != 0) ? Plugin.L(team.Name + " brings " + string.Join(", ", array.Select(p => p.Value.Name)) + " into the five", team.Name + " вводит в основу " + string.Join(", ", array.Select(p => p.Value.Name))) : Plugin.L(team.Name + " adjusts its roster", team.Name + " меняет заявку состава"))));
		List<string> val3 = new List<string> { string.Join("\n", val) };
		PlayerSnapshot playerSnapshot6 = now.Values.FirstOrDefault(p => p.Main && p.Captain);
		PlayerSnapshot playerSnapshot7 = old.Values.FirstOrDefault(p => p.Main && p.Captain);
		if (playerSnapshot6 != null && playerSnapshot7 != null && playerSnapshot6.Name != playerSnapshot7.Name)
		{
			val3.Add(Plugin.L($"Calling passes from {playerSnapshot7.Name} to {playerSnapshot6.Name}.", $"Коллы переходят от {playerSnapshot7.Name} к {playerSnapshot6.Name}."));
		}
		else if (playerSnapshot6 != null && flag)
		{
			val3.Add(Plugin.L(playerSnapshot6.Name + " keeps the IGL role.", "За коллы по-прежнему отвечает " + playerSnapshot6.Name + "."));
		}
		if (array.Length == 1 && array2.Length == 1 && !string.IsNullOrEmpty(array[0].Value.Role) && !string.IsNullOrEmpty(array2[0].Value.Role))
		{
			PlayerSnapshot value = array[0].Value;
			PlayerSnapshot value2 = array2[0].Value;
			val3.Add((value.Role == value2.Role) ? Plugin.L("Both profiles list " + value.Role + ". The squad keeps the same role on the sheet, with its first match showing how the positions change.", "В обоих профилях указано " + value.Role + ". Роль в заявке сохранилась, а кто заберёт конкретные позиции, покажет первый матч.") : Plugin.L($"{value2.Name} was listed as {value2.Role}; {value.Name} is listed as {value.Role}. That changes the role balance before the next match.", $"У {value2.Name} в профиле стояло {value2.Role}, у {value.Name} — {value.Role}. Баланс ролей в заявке изменился перед следующим матчем."));
		}
		if (array3.Length != 0 && flag)
		{
			val3.Add(Plugin.L("The core that stays together: " + string.Join(", ", array3) + ".", "Из прежней основы вместе остаются " + string.Join(", ", array3) + "."));
		}
		if (text8.Length > 0)
		{
			val3.Add(Plugin.L("Current starters: " + text8 + ".", "Текущая основа: " + text8 + "."));
		}
		string text9 = string.Join(", ", now.Values.Where(p => !p.Main).Select(p => p.Name));
		if (text9.Length > 0)
		{
			val3.Add(Plugin.L("Reserve: " + text9 + ".", "Запас: " + text9 + "."));
		}
		string subtitle = ((array.Length == 1 && array2.Length == 1) ? (array2[0].Value.Name + "  →  " + array[0].Value.Name) : (flag ? Plugin.L("New starting lineup", "Новая стартовая пятёрка") : Plugin.L("Current roster", "Текущий состав")));
		KeyValuePair<string, PlayerSnapshot> reserveAdded = now.FirstOrDefault(p => !p.Value.Main && !old.ContainsKey(p.Key));
		bool reserveOnly = !flag && val.Count == 1 && reserveAdded.Value != null;
		string cardTitle = team.Name;
		string cardLabel = Plugin.L("ROSTER CHANGE", "ПЕРЕСТАНОВКА В СОСТАВЕ");
		CardFigure[] figures;
		if (reserveOnly)
		{
			cardTitle = reserveAdded.Value.Name;
			subtitle = team.Name + " · " + Plugin.L("Reserve", "Запас");
			cardLabel = Plugin.L("ROSTER ADDITION", "ПОПОЛНЕНИЕ СОСТАВА");
			figures = new CardFigure[2]
			{
				new CardFigure(cardTitle, Plugin.L("Reserve", "Запас"), reserveAdded.Key),
				ClubFigure(team, Plugin.L("Club", "Клуб"))
			};
		}
		else
		{
			figures = now.Where(p => p.Value.Main).OrderByDescending(p => !old.TryGetValue(p.Key, out var prev) || !prev.Main).Select(p => new CardFigure(p.Value.Name, p.Value.Captain ? "IGL" : p.Value.Role, p.Key)).ToArray();
		}
		PlayerSnapshot currentSniper = now.Values.FirstOrDefault(p => p.Main && (p.Role?.Contains("AWPer", StringComparison.Ordinal) ?? false));
		RosterEditorial rosterEditorial = new RosterEditorial(array.Length, array2.Length, array3.Length, now.Values.Count(p => !p.Main), playerSnapshot6?.Name ?? "", currentSniper?.Name ?? "", reserveOnly && array3.Length == 5, playerSnapshot6 != null && playerSnapshot7?.Name != playerSnapshot6.Name);
		Add(new Article($"lineup:{id}:{_day}", _day, Desk.Lineup, NewsSource.CS2News, title, string.Join("\n\n", val3), id == Club, (id == Club) ? 5 : 3, PendingMail: false, "", "", Outgoing: false, Direct: false, id, new StoryCard(cardLabel, cardTitle, subtitle, figures), "", -1, "", "record", "", null, null, "", null, rosterEditorial));
		if (id != Club && val.Count >= 2 && !State.Feed.Any(a => a.Key.StartsWith("dispatch:") && _day - a.Day < 14))
		{
			KeyValuePair<string, PlayerSnapshot> val4 = now.FirstOrDefault(p => p.Value.Captain);
			if (val4.Value != null)
			{
				string[] array4 = now.Where(p => p.Value.Main && old.TryGetValue(p.Key, out var prev) && prev.Main).Select(p => p.Value.Name).ToArray();
				string text10 = Plugin.L("Here is our five for the next practice: " + text8 + ".", "На ближайшую тренировку у нас такая пятёрка: " + text8 + ".");
				if (array4.Length != 0)
				{
					text10 += Plugin.L("\n\nFrom the old starters we kept " + string.Join(", ", array4) + ".", "\n\nИз прежней основы вместе продолжают " + string.Join(", ", array4) + ".");
				}
				Add(new Article($"dispatch:{id}:{_day}", _day, Desk.Club, NewsSource.EMTV, Plugin.L(val4.Value.Name + " on the new " + team.Name + " lineup", val4.Value.Name + " — о новой пятёрке " + team.Name), text10, MyClub: false, 0, PendingMail: true, "captain", val4.Key, Outgoing: false, Direct: false, id, Thread: $"lineup:{id}:{_day}", Card: new StoryCard(Plugin.L("CAPTAIN'S TAKE", "СЛОВО КАПИТАНУ"), val4.Value.Name, team.Name, new CardFigure[1]
				{
					new CardFigure(val4.Value.Name, "IGL", val4.Key)
				})));
			}
		}
		if (id == Club && !State.Feed.Any(a => a.Key.StartsWith("notebook:") && _day - a.Day < 7))
		{
			DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, id);
			if (byRoleAndTeam != null)
			{
				string coachName = StaffDisplayName(byRoleAndTeam, Plugin.L("Coach", "Тренер"));
				Add(new Article($"notebook:{id}:{_day}", _day, Desk.Club, NewsSource.CS2News, Plugin.L("Training notes after the reshuffle", "После перестановки · записка тренера"), Plugin.L($"I have updated the team sheet.\n\n{string.Join("\n", val)}\n\nThe next practice is planned around {text8}.", $"Обновил заявку к тренировке.\n\n{string.Join("\n", val)}\n\nБлижайшую тренировку планирую с пятёркой {text8}."), MyClub: true, 0, PendingMail: true, "coach", byRoleAndTeam.Id, Outgoing: false, Direct: false, id, Thread: $"lineup:{id}:{_day}", Card: new StoryCard(Plugin.L("TEAM NOTEBOOK", "ЗАПИСКА ТРЕНЕРА"), coachName, team.Name, new CardFigure[1]
				{
					new CardFigure(coachName, Plugin.L("Coach", "Тренер"), byRoleAndTeam.Id, "coach")
				})));
			}
		}
	}

	private void Retirement(string key, PlayerSnapshot old, PlayerSnapshot p)
	{
		string text = p.Retirement switch
		{
			RetirementStaffOutcome.Coach => Plugin.L("The next chapter is coaching.", "Следующая глава — работа тренером."),
			RetirementStaffOutcome.Analyst => Plugin.L("The next chapter is work as an analyst.", "Дальше планирует работать аналитиком."),
			_ => Plugin.L("A new role has yet to be announced.", "О новой роли пока ничего не объявлено."),
		};
		string text2 = ((old.Club.Length == 0) ? Plugin.L("Free agent", "Свободный агент") : old.Club);
		Add(new Article($"retired:{key}:{_day}", _day, Desk.Lineup, NewsSource.CS2News, Plugin.L(p.Name + " calls time on competitive play", p.Name + " завершает игровую карьеру"), Plugin.L($"{p.Name} retires at {p.Age}. Status before retirement: {text2}.", $"{p.Name} уходит из профессионального CS в возрасте {RuYears(p.Age)}. Перед уходом из игры: {text2}.") + "\n\n" + text, old.Team == Club, 4, PendingMail: false, "", "", Outgoing: false, Direct: false, old.Team, new StoryCard(Plugin.L("CAREER", "КАРЬЕРА"), p.Name, text2, new CardFigure[2]
		{
			new CardFigure(p.Name, Plugin.L("Retired", "Завершил карьеру"), key),
			new CardFigure(p.Age.ToString(), Plugin.L("Age", "Возраст"))
		})));
	}

	private void Rankings(Il2CppSystem.Collections.Generic.List<DataTeam> table)
	{
		if (State.LastRanking >= 0 && _day - State.LastRanking < 7)
		{
			return;
		}
		Dictionary<string, int> val = new Dictionary<string, int>();
		for (int i = 0; i < Math.Min(30, table.Count); i++)
		{
			DataTeam dataTeam = table[i];
			if (dataTeam != null)
			{
				val[dataTeam.Id] = i + 1;
			}
		}
		KeyValuePair<string, int> val2 = val.Where(p => State.Ranks.ContainsKey(p.Key)).OrderByDescending(p => Math.Abs(State.Ranks[p.Key] - p.Value)).FirstOrDefault();
		if (val2.Key != null && Math.Abs(State.Ranks[val2.Key] - val2.Value) >= 3)
		{
			string text = string.Join("\n", val.Take(5).Select(p => $"{p.Value}. {TeamName(p.Key)}"));
			int num = State.Ranks[val2.Key];
			Add(new Article($"rank:{_day}", _day, Desk.Tournaments, NewsSource.EMTV, $"{TeamName(val2.Key)} · #{num} → #{val2.Value}", Plugin.L($"World ranking · seven-day review\n\n{TeamName(val2.Key)} moved from #{num} to #{val2.Value}.\n\nTop five\n{text}", $"Мировой рейтинг · обзор изменений\n\n{TeamName(val2.Key)} переместилась с {num}-й строчки на {val2.Value}-ю.\n\nПервая пятёрка\n{text}"), MyClub: val2.Key == Club, 3, PendingMail: false, "", "", Outgoing: false, Direct: false, val2.Key, new StoryCard(Plugin.L("WORLD RANKING", "МИРОВОЙ РЕЙТИНГ"), TeamName(val2.Key), $"#{num}  →  #{val2.Value}", val.Take(5).Select(p => new CardFigure(TeamName(p.Key), $"#{p.Value}", p.Key, "team")).ToArray())));
		}
		if (State.LastRanking >= 0)
		{
			List<(DataTeam Team, bool WinStreak, string Lineup)> val3 = new List<(DataTeam, bool, string)>();
			for (int num2 = 0; num2 < Math.Min(15, table.Count); num2++)
			{
				DataTeam dataTeam2 = table[num2];
				Il2CppSystem.Collections.Generic.List<bool> recent = dataTeam2?.RecentSeriesResults;
				if (recent == null || recent.Count < 5)
				{
					continue;
				}
				bool last = recent[recent.Count - 1];
				if (!Enumerable.Range(recent.Count - 5, 5).All(k => recent[k] == last))
				{
					continue;
				}
				string prefix = $"form:{dataTeam2.Id}:{last}:";
				string streakDetail = last ? "5–0" : "0–5";
				bool recentlyCovered = State.Feed.Any(a =>
					_day >= a.Day && _day - a.Day < 60 && (
						a.Key.StartsWith(prefix, StringComparison.Ordinal) ||
						(a.Key.StartsWith("form:", StringComparison.Ordinal) && a.Card?.Figures != null &&
						 a.Card.Figures.Any(f => f != null && f.Kind == "team" && f.Id == dataTeam2.Id && f.Detail == streakDetail))));
				if (!recentlyCovered)
				{
					val3.Add((dataTeam2, last, Names(dataTeam2.MainSquad)));
					if (val3.Count == 3)
					{
						break;
					}
				}
			}
			if (val3.Count > 0 && !State.Feed.Any(a => a.Key.StartsWith("form:", StringComparison.Ordinal) && _day - a.Day < 14))
			{
				var val4 = val3[0];
				IEnumerable<string> enumerable = val3.Select(r => $"{r.Team.Name}  ·  {(r.WinStreak ? "5–0" : "0–5")}\n{r.Lineup}");
				string title = (val4.WinStreak ? Plugin.L(val4.Team.Name + " strings together five wins", "Пять побед подряд у " + val4.Team.Name) : Plugin.L(val4.Team.Name + " goes five series without a win", val4.Team.Name + " проиграла пять серий подряд"));
				Add(new Article($"form:{val4.Team.Id}:{val4.WinStreak}:{_day}", _day, Desk.Tournaments, NewsSource.CS2News, title, Plugin.L("Form watch · last five series\n\n", "Серии недели · последние пять матчей\n\n") + string.Join("\n\n", enumerable), val3.Any(r => r.Team.Id == Club), 3, PendingMail: false, "", "", Outgoing: false, Direct: false, val4.Team.Id, new StoryCard(Plugin.L("SERIES STREAKS", "СЕРИИ НЕДЕЛИ"), val4.Team.Name, Plugin.L("Last five series", "Последние пять серий"), val3.Select(r => ClubFigure(r.Team, r.WinStreak ? "5–0" : "0–5")).ToArray())));
			}
		}
		State.Ranks = val;
		State.LastRanking = _day;
	}

	internal static bool IsPlayoff(TypeMatch stage)
	{
		const TypeMatch playoffFlags =
			TypeMatch.QUARTER | TypeMatch.SEMI_FINAL |
			TypeMatch.UB_QUARTER | TypeMatch.UB_SEMI_FINAL | TypeMatch.UB_FINAL |
			TypeMatch.LB_QUARTER | TypeMatch.LB_SEMI_FINAL | TypeMatch.LB_FINAL;
		return (stage & playoffFlags) != 0;
	}

	internal static bool IsNotableUpset(int winnerRank, int loserRank, bool ours)
	{
		if (loserRank > 0 && loserRank <= (ours ? 12 : 8) && winnerRank > loserRank)
		{
			return winnerRank - loserRank >= (ours ? 15 : 20);
		}
		return false;
	}

	private static string StageName(TypeMatch stage)
	{
		if ((stage & (TypeMatch.FINAL | TypeMatch.UB_GRAND_FINAL)) != 0)
		{
			return Plugin.L("Grand final", "Гранд-финал");
		}
		if ((stage & TypeMatch.UB_FINAL) != 0)
		{
			return Plugin.L("Upper bracket final", "Финал верхней сетки");
		}
		if ((stage & TypeMatch.LB_FINAL) != 0)
		{
			return Plugin.L("Lower bracket final", "Финал нижней сетки");
		}
		if ((stage & TypeMatch.SEMI_FINAL) != 0)
		{
			return Plugin.L("Semifinal", "Полуфинал");
		}
		if ((stage & TypeMatch.UB_SEMI_FINAL) != 0)
		{
			return Plugin.L("Upper bracket semifinal", "Полуфинал верхней сетки");
		}
		if ((stage & TypeMatch.LB_SEMI_FINAL) != 0)
		{
			return Plugin.L("Lower bracket semifinal", "Полуфинал нижней сетки");
		}
		if ((stage & TypeMatch.QUARTER) != 0)
		{
			return Plugin.L("Quarterfinal", "Четвертьфинал");
		}
		if ((stage & TypeMatch.UB_QUARTER) != 0)
		{
			return Plugin.L("Upper bracket quarterfinal", "Четвертьфинал верхней сетки");
		}
		if ((stage & TypeMatch.LB_QUARTER) != 0)
		{
			return Plugin.L("Lower bracket quarterfinal", "Четвертьфинал нижней сетки");
		}
		if ((stage & TypeMatch.LB_ROUND_1) != 0)
		{
			return Plugin.L("Lower bracket", "Нижняя сетка");
		}
		return Plugin.L("Group stage", "Групповой этап");
	}

	internal void Title(string id, int day, string winner, string runnerUp)
	{
		if (string.IsNullOrEmpty(id) || day > _day)
		{
			return;
		}
		DataTournament dataTournament = ChunkedStorage<DataTournaments, DataTournament>.Get(id);
		bool flag = winner == Club || runnerUp == Club;
		if (dataTournament == null)
		{
			return;
		}
		if (!flag)
		{
			TournamentType tier = dataTournament.Tier;
			if (tier != TournamentType.Major && tier != TournamentType.T1)
			{
				return;
			}
		}
		string text = TeamName(winner);
		string text2 = TeamName(runnerUp);
		string name = dataTournament.Name;
		string title = Plugin.L(text + " takes the " + name + " title", text + " выигрывает " + name);
		string text3 = ((dataTournament.Tier == TournamentType.Major) ? "Major" : dataTournament.Tier.ToString());
		string text4 = Plugin.L($"{name} · {text3}\n\n{text} finishes first, with {text2} taking second place in the final standings.", $"{name} · {text3}\n\n{text} занимает первое место в итоговой таблице. {text2} завершает турнир на втором месте.");
		Il2CppSystem.Collections.Generic.List<TournamentFinalData> finalList = dataTournament.FinalList;
		List<string> val = new List<string>();
		for (int num = 0; finalList != null && num < finalList.Count; num++)
		{
			TournamentFinalData tournamentFinalData = finalList[num];
			if (tournamentFinalData != null && tournamentFinalData.Place >= 1 && tournamentFinalData.Place <= 4 && !string.IsNullOrEmpty(tournamentFinalData.TeamId))
			{
				string text5 = $"{tournamentFinalData.Place}. {TeamName(tournamentFinalData.TeamId)}";
				if (tournamentFinalData.RankBefore > 0)
				{
					text5 += Plugin.L($" · entered #{tournamentFinalData.RankBefore}", $" · перед стартом #{tournamentFinalData.RankBefore}");
				}
				val.Add(text5);
			}
		}
		if (val.Count > 0)
		{
			text4 = text4 + "\n\n" + string.Join("\n", val.OrderBy(line => line));
		}
		DataPlayer dataPlayer = (string.IsNullOrEmpty(dataTournament.MVPId) ? null : DataBase<DataPlayers, DataPlayer>.Get(dataTournament.MVPId));
		if (dataPlayer != null)
		{
			text4 = text4 + "\n\nMVP · " + dataPlayer.Nick;
			if (dataTournament.PlayersStats != null && dataTournament.PlayersStats.TryGetValue(dataPlayer.Id, out var value))
			{
				GameStats gameStats = value?.Stats;
				if (gameStats != null && gameStats.RoundsPlayed > 0)
				{
					text4 += Plugin.L($"\n{gameStats.MapPlayed} maps · {gameStats.Kills} kills / {gameStats.Deaths} deaths · {gameStats.AverageDamagePerRound:F1} ADR", $"\nКарт: {gameStats.MapPlayed} · убийств: {gameStats.Kills} · смертей: {gameStats.Deaths} · ADR: {gameStats.AverageDamagePerRound:F1}");
				}
			}
		}
		Add(new Article("winner:" + id, day, Desk.Tournaments, NewsSource.Draft5, title, text4, flag, 4, PendingMail: false, "", "", Outgoing: false, Direct: false, winner, new StoryCard(Plugin.L("TOURNAMENT FINAL", "ИТОГИ ТУРНИРА"), name, text3, (dataPlayer != null) ? new CardFigure[3]
		{
			new CardFigure(text, "#1", winner, "team"),
			PlayerFigure(dataPlayer, "MVP"),
			new CardFigure(text2, "#2", runnerUp, "team")
		} : new CardFigure[2]
		{
			new CardFigure(text, "#1", winner, "team"),
			new CardFigure(text2, "#2", runnerUp, "team")
		}), "", -1, "HLTV", "record", id));
		if (dataTournament.Tier == TournamentType.T1)
		{
			CoverTierOneFinal(dataTournament, day, winner, runnerUp, dataPlayer);
		}
	}

	private static string TeamName(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return "";
		}
		return DataBase<DataTeams, DataTeam>.Get(id)?.Name ?? id;
	}

	private bool Add(Article article)
	{
		if (State.Feed.Any(a => a.Key == article.Key))
		{
			return false;
		}
		if (article.SenderKind == "insider" && string.IsNullOrEmpty(article.CommunityAngle))
		{
			article = article with
			{
				Body = article.Body + Plugin.L("\n\nBest,\n", "\n\nС уважением,\n") + AuthorProfiles.Name(article)
			};
		}
		Desk desk = article.Desk;
		if (desk == Desk.Lineup || desk == Desk.Tournaments)
		{
			int num = State.Feed.Count(a => a.Day == article.Day && !a.MyClub && (a.Desk == Desk.Lineup || a.Desk == Desk.Tournaments) && a.Direct);
			bool direct = article.MyClub || article.Evidence == "broadcast" || num < 2;
			article = article with
			{
				Direct = direct,
				PendingMail = direct
			};
		}
		State.Feed.Add(article);
		_pendingMail |= article.PendingMail;
		if (State.Feed.Count > 300)
		{
			HashSet<string> protectedTopics = State.MarketStories.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
			Article article2 = State.Feed.Where(a => !a.PendingMail && !protectedTopics.Contains(TopicKey(a))).MinBy(a => a.Day)
				?? State.Feed.Where(a => !a.PendingMail).MinBy(a => a.Day);
			if (article2 != null)
			{
				State.Feed.Remove(article2);
			}
		}
		Revision++;
		_store.Changed();
		return true;
	}

	private void RemoveRetiredDigest()
	{
		if (_retiredDigestChecked)
		{
			return;
		}
		Il2CppSystem.Collections.Generic.List<DataEmail> emails = DataEmails.Emails;
		if (emails == null)
		{
			return;
		}
		HashSet<(int Day, string Title, string Body)> val = State.Feed
			.Where(a => a.Desk == Desk.Digest && a.Key.StartsWith("weekly:", StringComparison.Ordinal))
			.Select(a => (a.Day, a.Title, a.Body))
			.ToHashSet();
		if (val.Count > 0)
		{
			List<DataEmail> val2 = new List<DataEmail>();
			for (int num = 0; num < emails.Count; num++)
			{
				DataEmail dataEmail = emails[num];
				if (dataEmail != null && dataEmail.IsIncoming && val.Contains((Plugin.DayOf(dataEmail.Date), dataEmail.Subject, dataEmail.BodyBeforeContent)))
				{
					val2.Add(dataEmail);
				}
			}
			foreach (DataEmail email in val2)
			{
				DataEmails.Delete(email);
			}
			int removedFeed = State.Feed.RemoveAll(a => a.Desk == Desk.Digest && a.Key.StartsWith("weekly:", StringComparison.Ordinal));
			if (removedFeed > 0)
			{
				Revision++;
				_store.Changed();
			}
			if (val2.Count > 0)
			{
				Plugin.Logger.LogInfo($"EM Community removed {val2.Count} retired weekly summaries.");
			}
		}
		_retiredDigestChecked = true;
	}

	internal void Flush()
	{
		RemoveRetiredDigest();
		if (!_pendingMail)
		{
			_store.Flush();
			return;
		}
		bool pendingMail = false;
		HashSet<(int Day, string Title, string Body)> existing = null;
		try
		{
			for (int i = 0; i < State.Feed.Count; i++)
			{
				Article article = State.Feed[i];
				if (!article.PendingMail)
				{
					continue;
				}
				if (article.Desk == Desk.Digest || article.Outgoing || article.Evidence == "mail")
				{
					State.Feed[i] = article with { PendingMail = false };
					_store.Changed();
					continue;
				}
				if (article.DeliverAfter > _day)
				{
					pendingMail = true;
					continue;
				}
				if (existing == null)
				{
					Il2CppSystem.Collections.Generic.List<DataEmail> list = DataEmails.Emails;
					if (list == null)
					{
						pendingMail = true;
						break;
					}
					existing = new HashSet<(int, string, string)>();
					for (int j = 0; j < list.Count; j++)
					{
						DataEmail dataEmail = list[j];
						if (dataEmail != null)
						{
							existing.Add((Plugin.DayOf(dataEmail.Date), dataEmail.Subject, dataEmail.BodyBeforeContent));
						}
					}
				}
				if (existing.Add((article.Day, article.Title, article.Body)))
				{
					Deliver(article);
				}
				State.Feed[i] = article with { PendingMail = false };
				_store.Changed();
			}
			_pendingMail = pendingMail;
		}
		finally
		{
			_store.Flush();
		}
	}

	private void Deliver(Article article)
	{
		string senderKind = article.SenderKind;
		EmailAuthor emailAuthor2 = null;
		if (senderKind == "captain" || senderKind == "player")
		{
			DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(article.SenderId);
			if (dataPlayer != null)
			{
				emailAuthor2 = EmailAuthorFactory.Create(dataPlayer);
			}
		}
		else if (senderKind == "coach")
		{
			DataStaff dataStaff = DataBase<DataStaffs, DataStaff>.Get(article.SenderId);
			if (dataStaff != null)
			{
				emailAuthor2 = EmailAuthorFactory.Create(dataStaff);
			}
		}
		else if (senderKind == "club")
		{
			DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(article.SenderId);
			if (dataTeam != null)
			{
				emailAuthor2 = EmailAuthorFactory.Create(dataTeam);
			}
		}
		if (emailAuthor2 == null)
		{
			emailAuthor2 = EmailAuthorFactory.CreateNews((article.SenderId == "DRAFT5") ? NewsSource.Draft5 : article.Source);
		}
		if (AuthorProfiles.Virtual(article))
		{
			emailAuthor2.Name = AuthorProfiles.Name(article);
			emailAuthor2.Address = AuthorProfiles.Address(emailAuthor2.Name);
			emailAuthor2.AuthorId = "emwire-" + AuthorProfiles.Slug(emailAuthor2.Name);
			emailAuthor2.ImageId = emailAuthor2.AuthorId;
			emailAuthor2.NewsTag = "";
			emailAuthor2.Role = article.SenderKind switch
			{
				"insider" => Plugin.L("Career insider", "Инсайдер карьеры"),
				"streamer" => Plugin.L("Career stream", "Стрим в карьере"),
				"creator" => Plugin.L("Video breakdown", "Видеоразбор"),
				"media" => Plugin.L("Editorial desk", "Редакция"),
				_ => Plugin.L("Career analyst", "Аналитик карьеры"),
			};
		}
		DataEmails.Add(new DataEmail(emailAuthor2, isIncoming: true)
		{
			Subject = article.Title,
			BodyBeforeContent = article.Body,
			Date = GlobalValues.CurrentDate.AddDays(article.Day - _day),
			IsIncoming = !article.Outgoing
		});
		Plugin.Logger.LogInfo($"EM Community delivered {article.Desk} mail.");
	}

	static WireEngine()
	{
		CommunityGuests = new Contributor[10]
		{
			new Contributor("Freya", "analyst", "desk", EditorialBeat.Swiss, EditorialBeat.Competition),
			new Contributor("BanKs", "analyst", "interview", EditorialBeat.Roster, EditorialBeat.Agreement, EditorialBeat.Loan),
			new Contributor("Machine", "analyst", "decider", EditorialBeat.Performance, EditorialBeat.Swiss),
			new Contributor("Scrawny", "analyst", "scoreline", EditorialBeat.Performance, EditorialBeat.Competition),
			new Contributor("Hawka", "analyst", "veto", EditorialBeat.Performance, EditorialBeat.Swiss),
			new Contributor("steel", "analyst", "calling", EditorialBeat.Roster, EditorialBeat.Performance),
			new Contributor("voo", "creator", "practice", EditorialBeat.Development, EditorialBeat.Performance),
			new Contributor("n0thing", "creator", "trade", EditorialBeat.Development, EditorialBeat.Roster),
			new Contributor("Shadowkek", "streamer", "prediction", EditorialBeat.Swiss, EditorialBeat.Performance),
			new Contributor("Mokrivskyi", "streamer", "watch", EditorialBeat.Swiss, EditorialBeat.Roster)
		};
		Contributor[] array = new Contributor[26];
		array[0] = new Contributor("KRL", "insider", "register", EditorialBeat.Negotiation, EditorialBeat.Competition, EditorialBeat.Agreement, EditorialBeat.Loan);
		array[1] = new Contributor("Alejandro Gomis", "insider", "timeline", EditorialBeat.Competition, EditorialBeat.Negotiation);
		array[2] = new Contributor("harumi", "insider", "bench", EditorialBeat.Listing, EditorialBeat.Negotiation, EditorialBeat.Roster);
		array[3] = new Contributor("OverDrive", "insider", "roles", EditorialBeat.Competition, EditorialBeat.Negotiation, EditorialBeat.Roster);
		array[4] = new Contributor("NeL", "insider", "timeline", EditorialBeat.Agreement, EditorialBeat.Competition, EditorialBeat.Loan);
		array[5] = new Contributor("DRAFT5", "insider", "region", EditorialBeat.Negotiation, EditorialBeat.Competition, EditorialBeat.Loan);
		array[6] = new Contributor("RETAKE NEWS", "media", "results", EditorialBeat.Roster, EditorialBeat.Listing, EditorialBeat.Performance, EditorialBeat.Swiss);
		array[7] = new Contributor("Bleh", "analyst", "maps", EditorialBeat.Performance, EditorialBeat.Swiss);
		array[8] = new Contributor("launders", "analyst", "damage", EditorialBeat.Performance, EditorialBeat.Development);
		array[9] = new Contributor("SPUNJ", "analyst", "maps", EditorialBeat.Performance, EditorialBeat.Roster);
		array[10] = new Contributor("Pimp", "analyst", "sample", EditorialBeat.Performance, EditorialBeat.Roster, EditorialBeat.Swiss);
		array[11] = new Contributor("Mauisnake", "analyst", "roles", EditorialBeat.Performance, EditorialBeat.Roster);
		array[12] = new Contributor("YNk", "analyst", "roles", EditorialBeat.Roster, EditorialBeat.Development);
		array[13] = new Contributor("kassad", "analyst", "bench", EditorialBeat.Roster, EditorialBeat.Development);
		array[14] = new Contributor("striker", "analyst", "sample", EditorialBeat.Performance, EditorialBeat.Development);
		array[15] = new Contributor("StRoGo", "streamer", "close", EditorialBeat.Performance, EditorialBeat.Swiss);
		array[16] = new Contributor("m3wsu", "streamer", "broadcast", EditorialBeat.Performance, EditorialBeat.Swiss);
		array[17] = new Contributor("SHOKE", "streamer", "scene", EditorialBeat.Swiss, EditorialBeat.Roster, EditorialBeat.Performance);
		array[18] = new Contributor("chopper", "player", "calling", EditorialBeat.Performance, EditorialBeat.Swiss, EditorialBeat.Roster);
		array[19] = new Contributor("fl0m", "streamer", "maps", EditorialBeat.Performance);
		array[20] = new Contributor("ohnePixel", "streamer", "close", EditorialBeat.Performance);
		array[21] = new Contributor("Zeus", "analyst", "calling", EditorialBeat.Roster, EditorialBeat.Swiss);
		array[22] = new Contributor("Marsel", "analyst", "fit", EditorialBeat.Roster, EditorialBeat.Development);
		array[23] = new Contributor("Thorin", "analyst", "historical", EditorialBeat.Performance, EditorialBeat.Swiss);
		array[24] = new Contributor("Evelone", "streamer", "close", EditorialBeat.Performance, EditorialBeat.Swiss);
		array[25] = new Contributor("CS3NEWS", "media", "bracket", EditorialBeat.Swiss, EditorialBeat.Competition);
		Contributors = array.Concat(CommunityGuests).ToArray();
		FaZeTimeline = new HistoricalMove[4]
		{
			new HistoricalMove("elige-faze", "EliGE", "FaZe", 1, 10, Loan: false),
			new HistoricalMove("s1mple-faze", "s1mple", "FaZe", 5, 5, Loan: true),
			new HistoricalMove("s1mple-bcgame", "s1mple", "BC.Game", 7, 28, Loan: false),
			new HistoricalMove("elige-liquid", "EliGE", "Liquid", 9, 26, Loan: false, "FaZe")
		};
		ScoutVoices = new string[5] { "RETAKE NEWS", "OverDrive", "harumi", "YNk", "Marsel" };
		SpotlightNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"s1mple",
			"EliGE",
			"chopper",
			"deko",
			"StRoGo",
			"m3wsu",
			"dupreeh",
			"device",
			"gla1ve"
		};
	}
}
