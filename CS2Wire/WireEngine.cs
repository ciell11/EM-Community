using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using BepInEx.Core.Logging.Interpolation;
using BepInEx.Logging;

using DateTime = Il2CppSystem.DateTime;

namespace CS2Wire;

internal sealed class WireEngine
{
	private sealed record Pitch(string Id, string Subject, string Fact, int Priority = 3);

	private sealed record HistoricalMove(string Key, string Nick, string Destination, int Month, int Day, bool Loan, string ExpectedOrigin = "");

	private sealed record MarketLead(DataPlayer Player, DataTeam Buyer, string Stage, bool Loan, int Round, int Months, int EffectiveDay, int Fee);

	private sealed record MarketTake(string Title, string Body, string Voice, string Kind, string Rubric);

	private static readonly Contributor[] CommunityGuests;

	private static readonly MethodInfo Announced;

	private static bool _announcedWarned;

	private static readonly Contributor[] Contributors;

	private static readonly HistoricalMove[] FaZeTimeline;

	private static readonly string[] ScoutVoices;

	private readonly Dictionary<string, string> _spotlight = new Dictionary<string, string>((IEqualityComparer<string>)(object)StringComparer.OrdinalIgnoreCase);

	private int _spotlightCursor;

	private bool _spotlightComplete;

	private static readonly HashSet<string> SpotlightNames;

	private readonly WireStore _store;

	private int _day;

	private bool _baseline;

	private bool _pendingMail;

	private int _rankingDay = -1;

	private Il2CppSystem.Collections.Generic.List<DataTeam> _ranking;

	internal int ChannelDay => _day;

	internal WireState State => _store.State;

	[field: CompilerGenerated]
	internal int Revision
	{
		[CompilerGenerated]
		get;
		[CompilerGenerated]
		private set;
	}

	internal string Club => GlobalValues.TeamId ?? "";

	internal string ClubName => GlobalValues.DataTeam?.Name ?? Plugin.L("Club", "Клуб");

	internal static CommunityChannel ChannelOf(Article article)
	{
		if (article == null)
		{
			return CommunityChannel.Cs2News;
		}
		string key = article.Key ?? "";
		if (key.StartsWith("chopper-channel:", (StringComparison)4))
		{
			return CommunityChannel.Chopper;
		}
		string text = (string.IsNullOrEmpty(article.Byline) ? article.SenderId : article.Byline);
		if ((text == "RETAKE NEWS" || text == "Ретейк") ? true : false)
		{
			return CommunityChannel.Retake;
		}
		if (!(text == "CS3NEWS") && !(article.SenderKind == "streamer") && !(article.Evidence == "broadcast") && !key.StartsWith("swiss:", (StringComparison)4))
		{
			string thread = article.Thread;
			if (thread == null || !thread.StartsWith("swiss:", (StringComparison)4))
			{
				string evidence = article.Evidence;
				bool flag = ((evidence == "closed" || evidence == "record" || evidence == "data" || evidence == "archive") ? true : false);
				if (!flag && !key.StartsWith("rank:", (StringComparison)4) && !key.StartsWith("awards:", (StringComparison)4))
				{
					string thread2 = article.Thread;
					if (thread2 == null || !thread2.StartsWith("rank:", (StringComparison)4))
					{
						evidence = article.SenderKind;
						flag = ((evidence == "analyst" || evidence == "player" || evidence == "captain" || evidence == "insider" || evidence == "creator") ? true : false);
						bool flag2 = flag;
						if (!flag2)
						{
							string evidence2 = article.Evidence;
							bool flag3 = ((evidence2 == "opinion" || evidence2 == "talks" || evidence2 == "agreement" || evidence2 == "listed") ? true : false);
							flag2 = flag3;
						}
						if (!flag2)
						{
							return CommunityChannel.Cs2News;
						}
						return CommunityChannel.Retake;
					}
				}
				return CommunityChannel.Cs2News;
			}
		}
		return CommunityChannel.Cs3News;
	}

	private void PrepareChannels(int day)
	{
		if (!State.ChannelsIntroduced)
		{
			State.ChannelReadKeys.UnionWith(Enumerable.Select<Article, string>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => InArchive(a) && !a.PendingMail && a.Day <= day && a.DeliverAfter <= day)), (Func<Article, string>)((Article a) => a.Key)));
			State.ChannelsIntroduced = true;
			_store.Changed();
		}
	}

	internal Article[] ChannelPosts()
	{
		return Enumerable.ToArray<Article>((System.Collections.Generic.IEnumerable<Article>)Enumerable.OrderByDescending<Article, int>(Enumerable.Where<Article>(Enumerable.Reverse<Article>(Enumerable.AsEnumerable<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed)), (Func<Article, bool>)([CompilerGenerated] (Article a) => InArchive(a) && a.Day <= _day && a.DeliverAfter <= _day)), (Func<Article, int>)((Article a) => a.Day)));
	}

	internal bool ChannelUnread(Article article)
	{
		return !State.ChannelReadKeys.Contains(article.Key);
	}

	internal void ChannelRead(System.Collections.Generic.IEnumerable<Article> articles)
	{
		bool flag = false;
		System.Collections.Generic.IEnumerator<Article> enumerator = articles.GetEnumerator();
		try
		{
			while (((System.Collections.IEnumerator)enumerator).MoveNext())
			{
				Article current = enumerator.Current;
				if (InArchive(current) && current.Day <= _day && current.DeliverAfter <= _day)
				{
					flag |= State.ChannelReadKeys.Add(current.Key);
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator)?.Dispose();
		}
		if (flag)
		{
			Revision++;
			_store.Changed();
		}
	}

	private void PublishChopperMatch(MatchReport match, DataTournament tournament, SeriesBoxScore box, string[] maps)
	{
		if (box == null || box.Winner == null || box.Loser == null || tournament == null || !PersonalChannelDue(match.Day))
		{
			return;
		}
		ScorePlayer scorePlayer = null;
		ScoreTeam scoreTeam = null;
		ScoreTeam[] array = new ScoreTeam[2] { box.Winner, box.Loser };
		foreach (ScoreTeam scoreTeam2 in array)
		{
			object obj;
			if ((object)scoreTeam2 == null)
			{
				obj = null;
			}
			else
			{
				ScorePlayer[] players = scoreTeam2.Players;
				obj = ((players != null) ? Enumerable.FirstOrDefault<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)players, (Func<ScorePlayer, bool>)((ScorePlayer p) => p != null && string.Equals(p.Name, "chopper", (StringComparison)5))) : null);
			}
			ScorePlayer scorePlayer2 = (ScorePlayer)obj;
			if (!(scorePlayer2 == null))
			{
				scorePlayer = scorePlayer2;
				scoreTeam = scoreTeam2;
				break;
			}
		}
		if (!(scorePlayer == null))
		{
			DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(scorePlayer.Id);
			string detail = ((dataPlayer != null && dataPlayer.IsIGL) ? "IGL" : ((dataPlayer == null) ? "" : RoleName(dataPlayer.MainRole)));
			bool flag = scoreTeam.Id == box.Winner.Id;
			bool flag2 = match.MapsLost > 0 && match.MapsWon - match.MapsLost == 1;
			string title = ((!flag) ? (flag2 ? Plugin.L("One map short", "До победы не хватило карты") : Plugin.L("Time to watch this one back", "Эту серию надо открыть ещё раз")) : (flag2 ? Plugin.L("That last map is going in the review folder", "Десайдер забираю на разбор") : Plugin.L("Good result, still a replay to watch", "Результат забрали, повтор всё равно открою")));
			string text = $"{box.Winner.Name} {box.Result} {box.Loser.Name}";
			string text2 = (flag2 ? Plugin.L("On the last map I'd rewind to the first full buy. What the five agrees to do there is more useful to me than the last kill.", "Вот прям хочу отмотать последнюю карту до первого полного закупа. Что впятером решили там, мне интереснее последнего фрага.") : (flag ? Plugin.L("We got the series. I'll look at one of the rounds where the first call went wrong and we still had to find a second plan.", "Серию забрали. На разборе хочу один раунд, где первый колл не зашёл и пришлось уже по ходу искать второй план.") : Plugin.L("I'd start with our first full buys. If nothing changes between them, there is no point looking for an answer in the final round alone.", "Начну с первых полных закупов. Если между ними ничего не менялось, искать весь ответ в последнем раунде смысла нет.")));
			CardFigure[] figures = new CardFigure[3]
			{
				new CardFigure(scorePlayer.Name, detail, scorePlayer.Id),
				new CardFigure(scoreTeam.Name, flag ? Plugin.L("Win", "Победа") : Plugin.L("Loss", "Поражение"), scoreTeam.Id, "team"),
				new CardFigure($"{scorePlayer.Kills}–{scorePlayer.Deaths}", "K–D")
			};
			Add(new Article("chopper-channel:match:" + match.Id, match.Day, Desk.Community, NewsSource.CS2News, title, ((maps.Length != 0) ? (text + "\n" + string.Join(" · ", maps)) : text) + "\n\n" + text2, scoreTeam.Id == Club, 4, PendingMail: false, "player", scorePlayer.Id, Outgoing: false, Direct: false, scoreTeam.Id, new StoryCard(Plugin.L("AFTER THE MATCH", "ПОСЛЕ МАТЧА"), scorePlayer.Name, text, figures), "match:" + match.Id, -1, "chopper", "opinion", tournament.Id, null, null, "", null, null, text2));
		}
	}

	private void PublishChopperLineup(DataTeam team, KeyValuePair<string, PlayerSnapshot> captain, string starters, bool changedFive)
	{
		if (changedFive && PersonalChannelDue(_day) && !(captain.Value == null) && string.Equals(captain.Value.Name, "chopper", (StringComparison)5))
		{
			string text = Plugin.L("First day with the updated five. I want to run the usual opening pairs again before we put the whole veto back on the table.", "Первый день с этой пятёркой. Хочу ещё раз прогнать привычные пары на открытии раунда, а уже потом садиться всей командой за вето.");
			Add(new Article($"chopper-channel:lineup:{team.Id}:{_day}", _day, Desk.Community, NewsSource.CS2News, Plugin.L("First look at the new five", "Собрали пятёрку, теперь на сервер"), Plugin.L("Starting five: ", "Основа: ") + starters + "\n\n" + text, team.Id == Club, 3, PendingMail: false, "player", captain.Key, Outgoing: false, Direct: false, team.Id, new StoryCard(Plugin.L("TEAM NOTEBOOK", "ИЗ КОМАНДЫ"), "chopper", team.Name, new CardFigure[2]
			{
				new CardFigure("chopper", "IGL", captain.Key),
				ClubFigure(team, Plugin.L("Club", "Клуб"))
			}), "", -1, "chopper", "opinion", "", null, null, "", null, null, text));
		}
	}

	private bool PersonalChannelDue(int day)
	{
		return !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("chopper-channel:", (StringComparison)4) && Math.Abs((long)day - (long)a.Day) < 5));
	}

	private static int DrivePriority(string angle)
	{
		if (angle != null)
		{
			switch (angle.Length)
			{
			case 14:
				switch (angle[13])
				{
				case '3':
					break;
				case 'd':
					goto IL_0183;
				case '2':
					goto IL_0198;
				case 'p':
					goto IL_01ad;
				case '5':
					goto IL_01c2;
				default:
					goto end_IL_0010;
				}
				if (!(angle == "match-reverse3"))
				{
					break;
				}
				goto IL_0360;
			case 9:
			{
				char c = angle[0];
				if (c != 'f')
				{
					if (c != 'r')
					{
						if (c != 's' || !(angle == "swiss-out"))
						{
							break;
						}
						goto IL_0360;
					}
					if (!(angle == "rank-fall"))
					{
						break;
					}
				}
				else if (!(angle == "form-cold"))
				{
					break;
				}
				goto IL_0368;
			}
			case 11:
				switch (angle[8])
				{
				case 's':
					break;
				case 'r':
					goto IL_0240;
				case 'd':
					goto IL_0255;
				case 'w':
					goto IL_026a;
				case 'n':
					goto IL_027f;
				case 'a':
					goto IL_0294;
				case 'e':
					goto IL_02a9;
				default:
					goto end_IL_0010;
				}
				if (!(angle == "match-upset"))
				{
					break;
				}
				goto IL_0364;
			case 15:
			{
				char c = angle[0];
				if (c != 'm')
				{
					if (c != 's' || !(angle == "swiss-last-life"))
					{
						break;
					}
					goto IL_0364;
				}
				if (!(angle == "market-official"))
				{
					break;
				}
				goto IL_036c;
			}
			case 12:
			{
				char c = angle[0];
				if (c != 'm')
				{
					if (c != 'o')
					{
						if (c != 'r' || !(angle == "roster-reset"))
						{
							break;
						}
					}
					else if (!(angle == "open-two-awp"))
					{
						break;
					}
					goto IL_0364;
				}
				if (!(angle == "match-sweep3"))
				{
					break;
				}
				goto IL_0368;
			}
			case 13:
			{
				char c = angle[0];
				if (c != 'c')
				{
					if (c != 'm')
					{
						if (c != 'r' || !(angle == "roster-caller"))
						{
							break;
						}
					}
					else if (!(angle == "match-rematch"))
					{
						break;
					}
					goto IL_036c;
				}
				if (!(angle == "career-trophy"))
				{
					break;
				}
				goto IL_0368;
			}
			case 8:
			{
				char c = angle[0];
				if (c != 'f')
				{
					if (c != 'm' || !(angle == "match-ot"))
					{
						break;
					}
				}
				else if (!(angle == "form-hot"))
				{
					break;
				}
				goto IL_036c;
			}
			case 10:
				{
					if (!(angle == "market-fit"))
					{
						break;
					}
					goto IL_0360;
				}
				IL_02a9:
				if (!(angle == "swiss-clean"))
				{
					break;
				}
				goto IL_036c;
				IL_027f:
				if (!(angle == "match-final"))
				{
					break;
				}
				goto IL_036c;
				IL_0294:
				if (!(angle == "open-no-awp"))
				{
					break;
				}
				goto IL_036c;
				IL_026a:
				if (!(angle == "roster-swap"))
				{
					break;
				}
				goto IL_036c;
				IL_0240:
				if (!(angle == "match-carry"))
				{
					break;
				}
				goto IL_0364;
				IL_036c:
				return 2;
				IL_0255:
				if (!(angle == "rank-leader"))
				{
					break;
				}
				goto IL_0368;
				IL_01ad:
				if (!(angle == "career-breakup"))
				{
					break;
				}
				goto IL_0364;
				IL_0360:
				return 5;
				IL_0198:
				if (!(angle == "match-reverse2"))
				{
					break;
				}
				goto IL_0364;
				IL_0183:
				if (!(angle == "market-crowded"))
				{
					break;
				}
				goto IL_0360;
				IL_0364:
				return 4;
				IL_0368:
				return 3;
				IL_01c2:
				if (!(angle == "match-decider5"))
				{
					break;
				}
				goto IL_036c;
				end_IL_0010:
				break;
			}
		}
		return 0;
	}

	private static int EditionVariant(string key, int day)
	{
		uint num = 2166136261u;
		string text = key ?? "";
		foreach (char c in text)
		{
			num = (num ^ c) * 16777619;
		}
		return (int)((num ^ (uint)day) % 6);
	}

	private static string DriveTake(string angle, int variant)
	{
		bool flag = (uint)variant <= 2u;
		bool flag2 = flag;
		if (angle != null)
		{
			switch (angle.Length)
			{
			case 14:
				switch (angle[13])
				{
				case 'd':
					if (!(angle == "market-crowded"))
					{
						goto end_IL_001c;
					}
					return flag2 ? Plugin.L("This fit looks like a f***ing mess. Who puts the AWP down? Start there.", "По ролям пока полная хр*нь. Кто из двух отказывается от AWP? С этого и начните.") : Plugin.L("Two AWP profiles in the five. The signing itself is clear. Distribution on the server still isn't.", "В основе двое с ролью AWPer. До первой официалки по одному составу не понять, кто с какой ролью выйдет.");
				case '3':
					if (!(angle == "match-reverse3"))
					{
						goto end_IL_001c;
					}
					goto IL_0449;
				case '2':
					if (!(angle == "match-reverse2"))
					{
						goto end_IL_001c;
					}
					goto IL_0449;
				case '5':
					break;
				case 'p':
					goto IL_0200;
				default:
					goto end_IL_001c;
					IL_0449:
					return flag2 ? Plugin.L("F***, that is a turnaround. Start the replay on the first map they took back.", "Еб*ть, вот это перевернули. Открывайте первую карту, которую отжали после провала. Там и перелом.") : Plugin.L("Start the review before the comeback. What did they have to change to stop handing the same rounds away?", "Я бы начал разбор с проигранных карт. Что они поменяли перед тем, как серия развернулась?");
				}
				if (!(angle == "match-decider5"))
				{
					break;
				}
				goto IL_0502;
			case 12:
			{
				char c = angle[0];
				if (c != 'm')
				{
					if (c != 'o')
					{
						if (c != 'r' || !(angle == "roster-reset"))
						{
							break;
						}
						goto IL_0553;
					}
					if (!(angle == "open-two-awp"))
					{
						break;
					}
					return flag2 ? Plugin.L("Two AWP profiles from day one. Who the f*** takes the rifle when the economy allows one AWP?", "Двое снайперов на старте. И кто, бл*ть, возьмёт калаш, когда денег на одну AWP? Вот это и смотрим на первой карте.") : Plugin.L("There are two AWP profiles. The first buy will tell us who takes the rifle and who keeps the AWP.", "У двоих в профиле стоит AWP. На первом полном закупе будет видно, кто с ней играет, а кто берёт винтовку.");
				}
				if (!(angle == "match-sweep3"))
				{
					break;
				}
				goto IL_052c;
			}
			case 11:
				switch (angle[8])
				{
				case 'a':
					if (!(angle == "open-no-awp"))
					{
						goto end_IL_001c;
					}
					return Plugin.L("A full five and no listed AWPer. I'd watch who volunteers for the CT rifle economy first.", "Пятёрка есть, штатного снайпера нет. На первой защите смотрите, кому вообще купят AWP.");
				case 's':
					if (!(angle == "match-upset"))
					{
						goto end_IL_001c;
					}
					return flag2 ? Plugin.L("The favourite got rolled. F*** the ranking for a second and look at the actual match.", "Фаворит отлетел. Да пох*й на рейтинг на минуту, откройте сам матч и посмотрите, кто там задавал темп.") : Plugin.L("The ranking made them favourites. The series gives us something better to discuss: where the supposed advantage disappeared.", "По рейтингу они фавориты. На сервере интереснее другое — на какой карте их преимущество вообще исчезло.");
				case 'r':
					if (!(angle == "match-carry"))
					{
						goto end_IL_001c;
					}
					return flag2 ? Plugin.L("F***, look at that share of team kills. Then look at who made his trades possible.", "Еб*ть, какая доля фрагов. Теперь включите раунды и посмотрите, кто у него в паре работал на размен.") : Plugin.L("The kill share stands out. Can they win the same match if his numbers come back to earth?", "Доля фрагов огромная. Вопрос к пятёрке: что они делают в такой же серии, когда у него обычный день?");
				case 'n':
					break;
				case 'd':
					goto IL_02a8;
				case 'e':
					goto IL_02bd;
				case 'w':
					goto IL_02d2;
				default:
					goto end_IL_001c;
				}
				if (!(angle == "match-final"))
				{
					break;
				}
				goto IL_052c;
			case 9:
			{
				char c = angle[0];
				if (c != 'f')
				{
					if (c != 'r')
					{
						if (c != 's' || !(angle == "swiss-out"))
						{
							break;
						}
						return flag2 ? Plugin.L("0–3 is a f***ing disaster for the whole run. Show me what they changed between matches.", "0–3 — проср*ли весь этап. Хочу увидеть, что они вообще пытались поменять от серии к серии.") : Plugin.L("Three losses are a stage problem. Put the vetoes and the first halves side by side.", "Три поражения — это уже весь этап. Положите рядом вето и первые половины всех трёх серий.");
					}
					if (!(angle == "rank-fall"))
					{
						break;
					}
				}
				else if (!(angle == "form-cold"))
				{
					break;
				}
				return flag2 ? Plugin.L("That run is sh*t. Put the losses side by side before you pick one person to blame.", "Отрезок говн*. Положите поражения рядом, прежде чем назначать одного крайнего.") : Plugin.L("The slide is visible. Compare the opponents and the close series first.", "Падение видно. Сначала сравните уровень соперников и самые близкие серии.");
			}
			case 15:
			{
				char c = angle[0];
				if (c != 'm')
				{
					if (c != 's' || !(angle == "swiss-last-life"))
					{
						break;
					}
					return Plugin.L("They took the last ticket. Save the series at 2–2, because that is the one with the pressure.", "Последний билет забрали. Хвалить их я буду за серию на 2–2. Там уже некуда было отступать.");
				}
				if (!(angle == "market-official"))
				{
					break;
				}
				goto IL_05b1;
			}
			case 8:
			{
				char c = angle[0];
				if (c != 'f')
				{
					if (c != 'm' || !(angle == "match-ot"))
					{
						break;
					}
					goto IL_0502;
				}
				if (!(angle == "form-hot"))
				{
					break;
				}
				goto IL_059f;
			}
			case 13:
			{
				char c = angle[0];
				if (c != 'c')
				{
					switch (c)
					{
					case 'm':
						if (!(angle == "match-rematch"))
						{
							break;
						}
						return Plugin.L("Now that is a rematch. Put the old map split beside this one before calling the matchup solved.", "Вот теперь есть реванш. Сравните карты обеих встреч, тогда будет видно, что реально поменялось.");
					case 'r':
						if (!(angle == "roster-caller"))
						{
							break;
						}
						return Plugin.L("A new name next to IGL means very little until the first bad round. That is when the calling actually changes.", "Новый ник рядом с IGL — пока бумага. Смотрите, кто успокоит пятёрку после первого отданного раунда.");
					}
					break;
				}
				if (!(angle == "career-trophy"))
				{
					break;
				}
				goto IL_052c;
			}
			case 10:
				{
					if (!(angle == "market-fit"))
					{
						break;
					}
					return flag2 ? Plugin.L("F***, that is an upgrade. One clear AWP in the five. Now show me the first official.", "Еб*ть, вот это оху*нная замена по ролям. Теперь покажите первую официалку с этой пятёркой.") : Plugin.L("The AWP role finally has a clear owner. Let's see if the riflers get the same freedom now.", "У AWP теперь понятный хозяин. Интересно, что эта пятёрка даст рифлерам.");
				}
				IL_05b1:
				return Plugin.L("Okay, the change is real. Put the old and new five side by side and tell me which job got easier.", "Замена уже состоялась. Поставьте рядом старую и новую пятёрку и скажите, какую конкретную позицию стало легче играть.");
				IL_02a8:
				if (!(angle == "rank-leader"))
				{
					break;
				}
				goto IL_059f;
				IL_059f:
				return Plugin.L("Credit where it is due. Save this run and check how they look when the next opponent gets a full veto against them.", "Тут есть за что похвалить. Сохраните этот отрезок и сравните с серией, где следующий соперник уже под них подготовится.");
				IL_0553:
				return flag2 ? Plugin.L("That is a f***ing rebuild. Start by writing down who is left to call and who can actually play next week.", "Это уже пересборка к чёрту. Сначала напишите, кто остался коллить и кто вообще выйдет на сервер на следующей неделе.") : Plugin.L("Several seats changed at once. I would start with the jobs the old core leaves behind.", "Поменялось сразу несколько мест. Сначала разберитесь, кому теперь достаются задачи прежнего костяка.");
				IL_02bd:
				if (!(angle == "swiss-clean"))
				{
					break;
				}
				goto IL_059f;
				IL_02d2:
				if (!(angle == "roster-swap"))
				{
					break;
				}
				goto IL_05b1;
				IL_052c:
				return Plugin.L("Look at the losing side's first real adjustment. A final tells you plenty about the winner once the other side tries to change the script.", "Я бы посмотрел, что проигравшие поменяли по ходу финала. Победитель лучше всего виден тогда, когда соперник уже перестроился.");
				IL_0502:
				return Plugin.L("Leave the score on screen and pull up the first buy of the last stretch. Everything gets expensive there.", "Счёт и так виден. Откройте первый закуп концовки. Вот там любой отданный раунд дорого стоит.");
				IL_0200:
				if (!(angle == "career-breakup"))
				{
					break;
				}
				goto IL_0553;
				end_IL_001c:
				break;
			}
		}
		return null;
	}

	private static string ContributorDispatch(Contributor author, string angle, int variant)
	{
		if (author == null || string.IsNullOrEmpty(angle))
		{
			return null;
		}
		if (author.Name == "OverDrive")
		{
			return DriveTake(angle, variant);
		}
		string text = angle.Split('-', 2, (StringSplitOptions)0)[0];
		bool flag = ((text == "match" || text == "swiss") ? true : false);
		bool flag2 = flag;
		flag = ((angle == "match-ot" || angle == "match-decider3" || angle == "match-decider5" || angle == "swiss-last-life" || angle == "swiss-short") ? true : false);
		bool flag3 = flag;
		flag = ((angle == "match-reverse2" || angle == "match-reverse3" || angle == "match-rematch") ? true : false);
		bool flag4 = flag;
		if (angle != null)
		{
			switch (angle.Length)
			{
			case 12:
			{
				char c = angle[6];
				if (c != 'a')
				{
					if (c != 'p' || !(angle == "match-plus20"))
					{
						break;
					}
				}
				else if (!(angle == "match-adr100"))
				{
					break;
				}
				goto IL_0188;
			}
			case 11:
				if (!(angle == "match-carry"))
				{
					break;
				}
				goto IL_0188;
			case 9:
				if (!(angle == "match-mvp"))
				{
					break;
				}
				goto IL_0188;
			case 16:
				if (!(angle == "match-losing-mvp"))
				{
					break;
				}
				goto IL_0188;
			case 15:
				if (!(angle == "match-top-loser"))
				{
					break;
				}
				goto IL_0188;
			case 8:
				{
					if (!(angle == "match-50"))
					{
						break;
					}
					goto IL_0188;
				}
				IL_0188:
				flag = true;
				goto IL_0190;
			}
		}
		flag = false;
		goto IL_0190;
		IL_0190:
		bool flag5 = flag;
		flag = ((text == "market" || text == "roster" || text == "open") ? true : false);
		bool flag6 = flag;
		string name = author.Name;
		if (name != null)
		{
			switch (name.Length)
			{
			case 5:
			{
				char c = name[0];
				if ((uint)c <= 72u)
				{
					switch (c)
					{
					case 'B':
						if (!(name == "BanKs") || !(text == "market"))
						{
							break;
						}
						return angle.Contains("loan", (StringComparison)4) ? Plugin.L("My first question to both sides is what they expect the player to have earned by the end of the loan.", "Первый вопрос обоим клубам: какого результата ждут от игрока к концу аренды?") : Plugin.L("Ask the player what they were actually promised about server time. Press releases rarely answer that.", "У самого игрока я бы спросил, что ему обещали по игровому времени. В пресс-релизах этот вопрос обычно обходят.");
					case 'F':
						if (!(name == "Freya") || !(text == "swiss"))
						{
							break;
						}
						return Plugin.L("For the desk, pair the last opponent with the earlier results. The stage record is a starting point.", "Для студии я бы поставила рядом последнего соперника и ранние серии. Сам баланс этапа показывает только начало истории.");
					case 'H':
						if (!(name == "Hawka") || !flag2)
						{
							break;
						}
						return Plugin.L("Check the map left in the veto against the one each side was prepared to remove. Then the last map makes more sense.", "Сравните оставленную карту с теми, что обе стороны готовы были убрать. Тогда концовка серии понятнее.");
					}
					break;
				}
				if (c != 'S')
				{
					if (c != 'm')
					{
						if (c != 's' || !(name == "steel"))
						{
							break;
						}
						goto IL_077a;
					}
					if (name == "m3wsu")
					{
						if (flag3)
						{
							return Plugin.L("Start from the last map's first full buy. Note the utility the teams still have left for the execute.", "Я начну с первого полного закупа на последней карте. Сколько гранат у них ещё оставалось к выходу?");
						}
						if (flag4)
						{
							return Plugin.L("Put the map order next to the veto. The turning point is the first map the other side could not close.", "Откройте порядок карт и вето рядом. Первая карта, которую не удалось закрыть, тут интереснее общего счёта.");
						}
						if (flag2)
						{
							return (variant % 2 == 0) ? Plugin.L("Watch a full half from the defender's point of view. Keep track of the bombsite they keep making rotate.", "Посмотрите целую половину от защиты. Какой плэнт они заставляют постоянно перетягиваться?") : Plugin.L("Save the veto beside this replay. On the next series you can check whether they still leave the same map open.", "Вето рядом с повтором сохраните. В следующей серии будет видно, оставят ли ту же карту.");
						}
						if (text == "market")
						{
							return angle.Contains("loan", (StringComparison)4) ? Plugin.L("Start from the overlapping map pool. There is only so much practice before the first official.", "Для аренды я бы сначала сверил общие карты. До первой официалки времени на новый маппул может и не быть.") : Plugin.L("Before judging the upgrade, check which CT sites they can keep from the old setup.", "Перед оценкой замены посмотрите, какие плэнты за CT можно оставить как были и что реально придётся менять.");
						}
					}
					break;
				}
				if (!(name == "SHOKE"))
				{
					if (name == "SPUNJ" && flag2)
					{
						return Plugin.L("I'd put the decider or the closest map on the desk with both teams' earlier maps beside it.", "В студии я бы поставил рядом ближайшую по счёту карту и то, что обе команды показывали до неё.");
					}
				}
				else if (flag5)
				{
					return Plugin.L("A clip alone can hide the setup. Find the teammate that created the opening for it.", "Хайлайт уже увидели. Найдите теперь тиммейта, который вообще дал ему этот первый контакт.");
				}
				break;
			}
			case 6:
				switch (name[0])
				{
				case 'S':
					if (name == "StRoGo")
					{
						if (angle == "open-two-awp")
						{
							return Plugin.L("Pull up their first CT buy. I want to see who actually drops the AWP to whom.", "Первый закуп за CT включаем сразу. Хочу увидеть, кто кому дропнет AWP.");
						}
						if (flag5 && variant < 2)
						{
							return Plugin.L("Give me one round I'd actually send to a friend. The stat line can wait.", "Дайте один раунд, который вы бы реально скинули другу. Таблицу я уже видел.");
						}
					}
					break;
				case 'T':
					if (!(name == "Thorin") || !flag4)
					{
						break;
					}
					return Plugin.L("Pull up their previous meeting before turning one result into a story about the whole season.", "Прежде чем делать вывод про весь сезон, откройте предыдущую встречу. Реванш имеет смысл именно рядом с первым матчем.");
				}
				break;
			case 7:
				switch (name[0])
				{
				case 'E':
					if (!(name == "Evelone") || !flag3 || variant >= 2)
					{
						break;
					}
					return Plugin.L("Chat, pick a side before the replay loads. Then we'll see who wants to change their mind.", "Чат, выбираем сторону, пока повтор грузится. Потом посмотрим, кто захочет переобуться.");
				case 'n':
					if (name == "n0thing")
					{
						if (flag5)
						{
							return Plugin.L("Follow the second rifle in the replay. A big individual number is easier to read once you see the trades around it.", "В повторе следите за вторым рифлером. Личные цифры понятнее, когда видно, кто ему разменивал.");
						}
						if (flag6)
						{
							return Plugin.L("Pair the new player with a stable second contact before rebuilding the whole default.", "Я бы сперва дал новичку постоянного партнёра по размену. Дефолт целиком можно перестроить позже.");
						}
					}
					break;
				case 'M':
					if (!(name == "Machine") || !flag3)
					{
						break;
					}
					return Plugin.L("Stay with the clock and the first rotation. That is the stretch the broadcast should replay.", "Смотрите на таймер и первую ротацию. Вот с этого отрезка и стоит запускать повтор эфира.");
				case 'S':
					if (!(name == "Scrawny") || !flag4)
					{
						break;
					}
					return Plugin.L("Put the opening score up, then the final score. The distance between the two does all the talking.", "Покажите сначала, с чего серия началась, потом чем закончилась. Между этими двумя цифрами весь сюжет.");
				}
				break;
			case 9:
				switch (name[0])
				{
				case 'S':
					if (!(name == "Shadowkek") || !flag2)
					{
						break;
					}
					return Plugin.L("Save the pre-match prediction and the final scoreboard side by side. Which pick looks funniest now?", "Кидайте предикт до матча рядом с итоговым счётом. У кого сейчас смешнее всего выглядит прогноз?");
				case 'o':
					if (!(name == "ohnePixel") || !flag5)
					{
						break;
					}
					return Plugin.L("Stop scrolling and pick one POV for the replay. I know which stat line I'm clicking first.", "Стоп, выбираем один POV на повтор. По этой таблице я уже знаю, куда нажму первым.");
				}
				break;
			case 4:
			{
				char c = name[0];
				if (c != 'P')
				{
					if (c != 'Z')
					{
						if (c != 'f' || !(name == "fl0m") || !flag3)
						{
							break;
						}
						return Plugin.L("Play the late round back without x-ray once. It changes how that rotate looks.", "Пересмотрите поздний раунд без икс-рея. С той инфой ротация выглядит совсем иначе.");
					}
					if (!(name == "Zeus"))
					{
						break;
					}
					goto IL_077a;
				}
				if (!(name == "Pimp") || !flag5)
				{
					break;
				}
				return Plugin.L("Keep the individual numbers in context. Compare the same job on the other side before calling it a gap in form.", "Сравните тех, кто выполнял одну и ту же работу с обеих сторон. Тогда станет видно, это разница в форме или в задачах.");
			}
			case 10:
				if (!(name == "Mokrivskyi") || !flag4)
				{
					break;
				}
				return Plugin.L("Put both tapes on. I'd watch the momentum change with chat before we jump to the next match.", "Две записи рядом, и можно с чатом смотреть, где качнулось. Потом уже идём на следующий матч.");
			case 3:
				{
					if (name == "voo")
					{
						if (flag3)
						{
							return Plugin.L("Pause before the first duel of the decisive round. Write down the safe option before you watch what they chose.", "Пауза перед первой дуэлью решающего раунда. Назовите безопасный вариант до того, как увидите их решение.");
						}
						if (flag2)
						{
							return Plugin.L("Take this one situation into a scrim. Keep the same positions and vary only who goes for first contact.", "Заберите одну ситуацию из повтора в пракк. Оставьте позиции и поменяйте только того, кто идёт на первый контакт.");
						}
					}
					break;
				}
				IL_077a:
				if (flag6)
				{
					return Plugin.L("Look for who resets the plan after the first contact fails. That is how you find the real caller.", "Посмотрите, кто меняет план, когда первый контакт уже проигран. Там и видно, кто по факту коллит.");
				}
				break;
			}
		}
		return null;
	}

	private static string RuYears(int n)
	{
		int num = Math.Abs(n) % 100;
		int num2 = num % 10;
		if (num >= 11 && num <= 14)
		{
			return $"{n} лет";
		}
		switch (num2)
		{
		case 1:
			return $"{n} год";
		case 2:
		case 3:
		case 4:
			return $"{n} года";
		default:
			return $"{n} лет";
		}
	}

	private static string RuPlayers(int n)
	{
		int num = Math.Abs(n) % 100;
		int num2 = num % 10;
		if (num >= 11 && num <= 14)
		{
			return $"{n} игроков";
		}
		switch (num2)
		{
		case 1:
			return $"{n} игрок";
		case 2:
		case 3:
		case 4:
			return $"{n} игрока";
		default:
			return $"{n} игроков";
		}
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

	private bool TryCommunityEdition(Article topic, DataTeam team, bool driveOnly = false)
	{
		//IL_05e6: Unknown result type (might be due to invalid IL or missing references)
		//IL_05eb: Unknown result type (might be due to invalid IL or missing references)
		Pitch[] array = Enumerable.ToArray<Pitch>(Enumerable.Where<Pitch>((System.Collections.Generic.IEnumerable<Pitch>)Pitches(topic, team), (Func<Pitch, bool>)((Pitch p) => CommunityCopy.Catalog.ContainsKey(p.Id))));
		if (array.Length == 0)
		{
			return false;
		}
		Article[] recent = Enumerable.ToArray<Article>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article a)
		{
			int num2 = _day - a.Day;
			return num2 >= 0 && num2 <= 42 && !string.IsNullOrEmpty(a.CommunityAngle);
		}));
		string topicAuthor = BylineFor(topic);
		bool num = topicAuthor != "OverDrive" && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article a)
		{
			if (a.SenderId == "OverDrive" || a.Byline == "OverDrive")
			{
				int num2 = _day - a.Day;
				if (num2 >= 0)
				{
					return num2 < 8;
				}
				return false;
			}
			return false;
		});
		System.Collections.Generic.IEnumerable<Pitch> enumerable = Enumerable.Where<Pitch>((System.Collections.Generic.IEnumerable<Pitch>)array, (Func<Pitch, bool>)((Pitch p) => !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)recent, (Func<Article, bool>)((Article a) => a.CommunityAngle == p.Id && a.ReportTeam == topic.ReportTeam))));
		Pitch pitch = (num ? Enumerable.FirstOrDefault<Pitch>((System.Collections.Generic.IEnumerable<Pitch>)Enumerable.ThenByDescending<Pitch, int>(Enumerable.OrderByDescending<Pitch, int>(Enumerable.Where<Pitch>(enumerable, (Func<Pitch, bool>)((Pitch p) => DrivePriority(p.Id) >= (driveOnly ? 4 : 2))), (Func<Pitch, int>)((Pitch p) => DrivePriority(p.Id))), (Func<Pitch, int>)((Pitch p) => p.Priority))) : null);
		if (driveOnly && pitch == null)
		{
			return false;
		}
		Pitch pitch2 = pitch ?? Enumerable.FirstOrDefault<Pitch>((System.Collections.Generic.IEnumerable<Pitch>)Enumerable.ThenByDescending<Pitch, int>(Enumerable.OrderBy<Pitch, int>(enumerable, (Func<Pitch, int>)((Pitch p) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)recent, (Func<Article, bool>)((Article a) => a.CommunityAngle == p.Id)))), (Func<Pitch, int>)((Pitch p) => p.Priority)));
		if (pitch2 == null)
		{
			return false;
		}
		CommunityCue communityCue = CommunityCopy.Catalog[pitch2.Id];
		EditorialBeat beat = PitchBeat(pitch2.Id);
		List<Contributor> val = Enumerable.ToList<Contributor>(Enumerable.Where<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)((Contributor author) => author.Name != topicAuthor && author.Name != "chopper" && Enumerable.Contains<EditorialBeat>((System.Collections.Generic.IEnumerable<EditorialBeat>)author.Beats, beat))));
		if (communityCue.HasWatchParty)
		{
			System.Collections.Generic.IEnumerator<Contributor> enumerator = Enumerable.Where<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)delegate(Contributor c)
			{
				bool flag = c.Name != topicAuthor;
				if (flag)
				{
					string name = c.Name;
					bool flag2 = ((name == "StRoGo" || name == "Evelone" || name == "m3wsu") ? true : false);
					flag = flag2;
				}
				return flag;
			}).GetEnumerator();
			try
			{
				while (((System.Collections.IEnumerator)enumerator).MoveNext())
				{
					Contributor current = enumerator.Current;
					if (!val.Contains(current))
					{
						val.Add(current);
					}
				}
			}
			finally
			{
				((System.IDisposable)enumerator)?.Dispose();
			}
		}
		bool watchPartyDue = communityCue.HasWatchParty && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)recent, (Func<Article, bool>)((Article a) => (a.SenderId == "StRoGo" || a.SenderId == "Evelone") && _day - a.Day < 14));
		Contributor contributor = Enumerable.FirstOrDefault<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Enumerable.ThenBy<Contributor, int>(Enumerable.ThenByDescending<Contributor, bool>(Enumerable.OrderBy<Contributor, int>((System.Collections.Generic.IEnumerable<Contributor>)val, (Func<Contributor, int>)((Contributor c) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)recent, (Func<Article, bool>)((Article a) => a.SenderId == c.Name)))), (Func<Contributor, bool>)((Contributor c) => watchPartyDue && (c.Name == "StRoGo" || c.Name == "Evelone"))), (Func<Contributor, int>)((Contributor c) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.SenderId == c.Name && _day - a.Day >= 0 && _day - a.Day < 21))))) ?? PickContributor(beat, topicAuthor);
		if (pitch != null)
		{
			contributor = Enumerable.First<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)((Contributor author) => author.Name == "OverDrive"));
		}
		else if ((pitch2.Id == "roster-sixth" || pitch2.Id == "match-sweep2") && topicAuthor != "RETAKE NEWS" && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)recent, (Func<Article, bool>)((Article a) => a.SenderId == "RETAKE NEWS" && _day - a.Day < 14)))
		{
			contributor = Enumerable.First<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)((Contributor author) => author.Name == "RETAKE NEWS"));
		}
		string text = pitch2.Subject + " · " + Plugin.L(communityCue.English, communityCue.Russian);
		string text2 = ContributorDispatch(contributor, pitch2.Id, EditionVariant(topic.Key, topic.Day)) ?? VoiceTake(contributor, communityCue, pitch2.Id);
		string body = pitch2.Fact + "\n\n" + text2;
		CardFigure[] array2 = Enumerable.ToArray<CardFigure>(Enumerable.Take<CardFigure>(Enumerable.Where<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)(topic.Card?.Figures ?? System.Array.Empty<CardFigure>()), (Func<CardFigure, bool>)((CardFigure f) => f != null)), 5));
		string id = pitch2.Id;
		if ((id == "open-two-awp" || id == "market-crowded") ? true : false)
		{
			string teamId = ((pitch2.Id == "open-two-awp") ? topic.ReportTeam : topic.Market?.To);
			CardFigure[] array3 = Enumerable.ToArray<CardFigure>(Enumerable.Select<KeyValuePair<string, PlayerSnapshot>, CardFigure>(Enumerable.Take<KeyValuePair<string, PlayerSnapshot>>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)State.Players, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main && p.Value.Team == teamId && (p.Value.Role?.Contains("AWPer", (StringComparison)4) ?? false))), 5), (Func<KeyValuePair<string, PlayerSnapshot>, CardFigure>)((KeyValuePair<string, PlayerSnapshot> p) => new CardFigure(p.Value.Name, "AWPer", p.Key))));
			if (array3.Length >= 2)
			{
				array2 = array3;
			}
		}
		if (array2.Length == 0 && team != null)
		{
			array2 = new CardFigure[1] { ClubFigure(team, Plugin.L("Club", "Клуб")) };
		}
		string text3 = contributor.Kind;
		string senderId = contributor.Name;
		string byline = contributor.Name;
		if (text3 == "player")
		{
			DataPlayer dataPlayer = SpotlightPlayer(contributor.Name);
			if (dataPlayer != null)
			{
				senderId = dataPlayer.Id;
				byline = dataPlayer.Nick ?? contributor.Name;
			}
			else
			{
				KeyValuePair<string, PlayerSnapshot> val2 = Enumerable.FirstOrDefault<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)State.Players, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value?.Name != null && p.Value.Name.Equals(contributor.Name, (StringComparison)5)));
				if (val2.Key != null)
				{
					senderId = val2.Key;
					byline = val2.Value.Name;
				}
				else
				{
					text3 = "streamer";
				}
			}
		}
		string text4 = text3;
		id = ((text4 == "streamer") ? Plugin.L("WATCH PARTY", "РЕАКЦИЯ В ЭФИРЕ") : ((text4 == "media") ? Plugin.L("EDITORIAL", "ИЗ РЕДАКЦИИ") : ((text4 == "creator") ? Plugin.L("REPLAY REVIEW", "РАЗБОР ПОВТОРА") : ((!(text4 == "insider")) ? ((!(text4 == "player")) ? Plugin.L("DESK TAKE", "СЛОВО АНАЛИТИКУ") : Plugin.L("PLAYER TAKE", "МНЕНИЕ ИГРОКА")) : ((!pitch2.Id.StartsWith("market-", (StringComparison)4)) ? Plugin.L("COMMENTARY", "МНЕНИЕ") : Plugin.L("MARKET TAKE", "МНЕНИЕ О СДЕЛКЕ"))))));
		string label = id;
		return Add(new Article("reaction:" + topic.Key, _day, Desk.Community, NewsSource.CS2News, text, body, topic.MyClub, 3, PendingMail: true, text3, senderId, Outgoing: false, Direct: false, topic.ReportTeam, new StoryCard(label, pitch2.Subject, text, array2), TopicKey(topic), -1, byline, "opinion", topic.TournamentId ?? "", null, null, pitch2.Id, null, null, text2));
	}

	private static EditorialBeat PitchBeat(string id)
	{
		if (id == "career-coach" || id == "career-breakup")
		{
			return EditorialBeat.Roster;
		}
		string text = id.Split('-', 2, (StringSplitOptions)0)[0];
		if (!(text == "match"))
		{
			if (!(text == "swiss"))
			{
				if (!(text == "market"))
				{
					if (!(text == "roster") && !(text == "open"))
					{
						if (text == "career")
						{
							return EditorialBeat.Competition;
						}
						return EditorialBeat.Competition;
					}
					return EditorialBeat.Roster;
				}
				return id.Contains("loan", (StringComparison)4) ? EditorialBeat.Loan : EditorialBeat.Agreement;
			}
			return EditorialBeat.Swiss;
		}
		return EditorialBeat.Performance;
	}

	private static string VoiceTake(Contributor voice, CommunityCue cue, string id)
	{
		string text = id.Split('-', 2, (StringSplitOptions)0)[0];
		if (cue.HasWatchParty)
		{
			string text2 = LowerLead(cue.English);
			if (voice.Name == "StRoGo")
			{
				string en = ((text == "market") ? ("Worth watching how this plays out on the server — " + text2 + ". Give me their first official before we judge.") : ((text == "swiss") ? ("Pull up the deciding maps from that stage — " + text2 + ". The veto tells half the story.") : ((!(text == "open")) ? ("Pull up the replay. The part I want to see again: " + text2 + ".") : ("First note for the season: " + text2 + ". I want to see how it holds up in their opening series."))));
				return Plugin.L(en, cue.StRoGo);
			}
			if (voice.Name == "Evelone")
			{
				string en = ((text == "market") ? ("Chat, are we buying this move or waiting for the first official? " + cue.English + ".") : ((text == "swiss") ? ("Chat, check your Pick'Em — " + text2 + ". Who saw that run coming?") : ((!(text == "open")) ? ("Chat, settle this one: " + text2 + ". What are we watching next?") : ("Season check-in, chat: " + text2 + ". What are we watching first?"))));
				return Plugin.L(en, cue.Evelone);
			}
		}
		if (voice.Name == "OverDrive")
		{
			if (id == "market-fit")
			{
				return Plugin.L("Hell of a move on paper. The AWP role has a clear owner. Show me their first official.", "Еб*ть, вот это уже замена по делу. В пятёрке одна штатная AWP, роль понятная. Теперь покажите первую официалку.");
			}
			if (id == "market-crowded")
			{
				return Plugin.L("On paper this is a f***ing mess. Who gives up the role? Until they answer that, the name alone proves nothing.", "На бумаге пока полная хр*нь: кто отдаёт роль? Без ответа на этот вопрос громкий ник сам по себе ничего не решает.");
			}
			if (text == "rank" || text == "form" || text == "career")
			{
				return Plugin.L("The table reflects the recent stretch, not just the names on the roster. Let's see if it holds across the next event.", "Таблица отражает последний отрезок, а не громкость тегов. Посмотрим, удержат ли они это на следующем турнире.");
			}
			return Plugin.L("Show me who plays and who sits; then we can talk about whether it's an upgrade.", "Покажите, кто играет и кто садится. Тогда поговорим, апгрейд это или просто смена ников.");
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
		string name = voice.Name;
		if (name != null)
		{
			switch (name.Length)
			{
			case 9:
				switch (name[0])
				{
				case 'S':
					if (!(name == "Shadowkek"))
					{
						break;
					}
					return Plugin.L("Put it in the predictions. I want to see how many people change their pick after this one.", "Несите в прогнозы. Хочу посмотреть, сколько человек после этого поменяет свой пик.");
				case 'M':
					if (!(name == "Mauisnake"))
					{
						break;
					}
					return Plugin.L("Match the roles against the top contenders — that tells you the real ceiling here.", "Сравните распределение ролей с главными фаворитами — так сразу понятен реальный потолок команды.");
				}
				break;
			case 5:
				switch (name[0])
				{
				case 'F':
					if (!(name == "Freya"))
					{
						break;
					}
					return Plugin.L("The useful question for the desk is what carries over when they face their next opponent.", "Вопрос для студии: что из этого переносится на следующего соперника?");
				case 'B':
					if (!(name == "BanKs"))
					{
						break;
					}
					return (!(text == "market")) ? Plugin.L("My first question to the team would be which part was discussed before the change.", "Первый вопрос команде: о чём договорились до перестановки и что ещё предстоит решить?") : Plugin.L("My first question to both sides would be how fast this deal turns into actual server time.", "Первый вопрос к сторонам: как быстро эта договорённость превратится в реальные матчи в основе?");
				case 'H':
					if (!(name == "Hawka"))
					{
						break;
					}
					return Plugin.L("Start with the maps each side was willing to leave in. It gives you a better question for the next veto.", "Я бы начал с карт, которые обе стороны оставили на вето. На следующем вето будет что сравнить.");
				case 's':
					if (!(name == "steel"))
					{
						break;
					}
					return (!(text == "career")) ? Plugin.L("Look for who calls the reset when the first plan breaks down.", "Посмотрите, кто перехватывает коллы, когда первый план раунда уже развалился.") : Plugin.L("A staff or lineup reset takes structure before it shows up in results. Watch the map pool after the dust settles.", "Перестройка штаба или состава сначала проявляется в структуре, а уже потом в результатах. Смотрим, как изменится маппул.");
				case 'S':
					if (!(name == "SPUNJ"))
					{
						break;
					}
					return Plugin.L("Give it two tournaments before crowning or writing anyone off — the map pool always catches up.", "Дайте этому составу пару турниров, прежде чем выносить приговор — маппул всегда расставляет всё по местам.");
				}
				break;
			case 7:
				switch (name[0])
				{
				case 'M':
					if (!(name == "Machine"))
					{
						break;
					}
					return Plugin.L("Replay the stretch when the score could still swing. That is where the result gets its shape.", "Пересмотрел бы отрезок, когда счёт ещё мог качнуться в обе стороны. Там и решалась серия.");
				case 'S':
					if (!(name == "Scrawny"))
					{
						break;
					}
					return (!(text == "rank") && !(text == "form") && !(text == "career")) ? Plugin.L("Keep the two score lines beside each other. The difference is where this story starts.", "Откройте оба счёта рядом. История начинается с того, насколько разными получились эти цифры.") : Plugin.L("Zoom out to the full stretch of events — that is where this story gets its weight.", "Отдалите масштаб на весь отрезок турниров — именно там эта история обретает вес.");
				case 'n':
					if (!(name == "n0thing"))
					{
						break;
					}
					return (!(text == "roster") && !(text == "open") && !(text == "career")) ? Plugin.L("Watch the player beside the first contact. The trade usually explains more than the highlight.", "Смотрите на игрока рядом с первым контактом. По размену часто видно больше, чем по хайлайту.") : Plugin.L("Give a new setup a few officials to settle in — structure and chemistry show up first in the messy mid-rounds.", "Обновлённой команде нужно несколько официалок, чтобы всё улеглось — структура и химия первыми видны в сложных мидраундах.");
				case 'C':
					if (!(name == "CS3NEWS"))
					{
						break;
					}
					return (!(text == "rank") && !(text == "form")) ? Plugin.L("Next stops and possible opponents are on the tournament page.", "Кто ждёт дальше, уже можно посмотреть в сетке турнира.") : Plugin.L("Updated standings and recent series streaks are already on the career table.", "Обновлённые позиции и серии матчей уже зафиксированы в таблице карьеры.");
				case 's':
					if (!(name == "striker"))
					{
						break;
					}
					return Plugin.L("Worth keeping in the notebook for the season review once a larger sample is in.", "Стоит отложить эту заметку до обзора сезона, когда наберётся дистанция покрупнее.");
				case 'c':
					if (!(name == "chopper"))
					{
						break;
					}
					return Plugin.L("On the server it comes down to communication in the tight rounds — we'll see how they handle it next time.", "На сервере всё упирается в коммуникацию в близких раундах — посмотрим, как они справятся в следующей игре.");
				}
				break;
			case 3:
			{
				char c = name[0];
				if ((uint)c <= 78u)
				{
					if (c != 'K')
					{
						if (c != 'N' || !(name == "NeL"))
						{
							break;
						}
					}
					else if (!(name == "KRL"))
					{
						break;
					}
					goto IL_0913;
				}
				switch (c)
				{
				case 'v':
					if (!(name == "voo"))
					{
						break;
					}
					return Plugin.L("Take one playable situation from the replay and test how often it repeats.", "Выберите одну ситуацию из повтора и проверьте, сколько раз она реально повторилась.");
				case 'Y':
					if (!(name == "YNk"))
					{
						break;
					}
					return Plugin.L("The real test is the first match after opponents have had time to prepare for this exact look.", "Настоящая проверка — первый матч, когда соперники уже успеют подготовиться именно под этот расклад.");
				}
				break;
			}
			case 6:
			{
				char c = name[0];
				if ((uint)c <= 77u)
				{
					if (c != 'D')
					{
						if (c != 'M' || !(name == "Marsel"))
						{
							break;
						}
						return Plugin.L("Look at the roles and positions before the names — fit decides whether the five gets stronger.", "Смотрите на роли и позиции, а не только на громкость ников — именно баланс решает, станет ли пятёрка сильнее.");
					}
					if (!(name == "DRAFT5"))
					{
						break;
					}
				}
				else
				{
					if (c == 'T')
					{
						if (!(name == "Thorin"))
						{
							break;
						}
						return Plugin.L("Put this result next to the rest of the season before writing the headline — context is what separates a peak from a run.", "Поставьте этот результат рядом с остальным сезоном, прежде чем делать выводы — контекст отличает вспышку от стабильной серии.");
					}
					if (c != 'h')
					{
						if (c != 'k' || !(name == "kassad"))
						{
							break;
						}
						return Plugin.L("Either the structure works under pressure or changes come sooner than people expect.", "Либо структура держится под давлением, либо перемены придут быстрее, чем все думают.");
					}
					if (!(name == "harumi"))
					{
						break;
					}
				}
				goto IL_0913;
			}
			case 4:
				switch (name[0])
				{
				case 'Z':
					if (!(name == "Zeus"))
					{
						break;
					}
					return Plugin.L("When the plan breaks down mid-round, you see immediately whether the five actually trust the caller.", "Когда план ломается посреди раунда, сразу видно, доверяет ли пятёрка капитану на самом деле.");
				case 'P':
					if (!(name == "Pimp"))
					{
						break;
					}
					return Plugin.L("One data point is a story, two in a row is a trend. Let's see what shows up in the next series.", "Один матч — это повод, два подряд — уже тенденция. Посмотрим, что они покажут в следующей серии.");
				case 'B':
					if (!(name == "Bleh"))
					{
						break;
					}
					return Plugin.L("Track the map veto into the next event — teams rarely hide their comfort picks for long.", "Следите за вето на следующем турнире — команды редко долго прячут свои удобные карты.");
				}
				break;
			case 10:
				if (!(name == "Mokrivskyi"))
				{
					break;
				}
				return Plugin.L("I'd watch the next match with this in mind; that's the one I'd put on stream.", "Следующий матч я бы включил именно из-за этого. Вот там и посмотрим, куда всё повернёт.");
			case 8:
				if (!(name == "launders"))
				{
					break;
				}
				return Plugin.L("The box score is the start, not the finish — check how much space was created before the kills happened.", "Таблица — это только начало. Интереснее, сколько пространства команда создала до самих фрагов.");
			case 15:
				{
					if (!(name == "Alejandro Gomis"))
					{
						break;
					}
					goto IL_0913;
				}
				IL_0913:
				return Plugin.L("Keep an eye on the next official lineup — that is where paper plans become reality.", "Следим за ближайшим официальным составом — именно там планы на бумаге становятся реальностью.");
			}
		}
		return Plugin.L("Worth revisiting once the next official match gives us another point of comparison.", "К этому раскладу стоит вернуться после следующей официалки — будет с чем сравнить.");
	}

	private void CoverOpeningEdition(DataTeam team)
	{
		int num = _day - State.StartDay;
		if (State.StartDay <= 0 || num < 1 || num > 9)
		{
			return;
		}
		string key = $"opening-edition:{(num - 1) / 3}";
		if (!Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == "reaction:" + key || (a.Key.StartsWith("reaction:", (StringComparison)4) && _day - a.Day >= 0 && _day - a.Day < 3))))
		{
			Article article = Enumerable.FirstOrDefault<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == "community:opening" && a.Day - State.StartDay >= 0 && a.Day - State.StartDay <= 2));
			if (article != null)
			{
				TryCommunityEdition(article with
				{
					Key = key,
					Thread = article.Key
				}, team);
			}
		}
	}

	private List<Pitch> Pitches(Article topic, DataTeam team)
	{
		List<Pitch> pitches = new List<Pitch>();
		string teamName = team?.Name ?? topic.Card?.Title ?? topic.ReportTeam;
		CardFigure[] array = topic.Card?.Figures ?? System.Array.Empty<CardFigure>();
		CardFigure cardFigure = Enumerable.FirstOrDefault<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array, (Func<CardFigure, bool>)((CardFigure f) => f?.Kind == "player"));
		CardFigure cardFigure2 = Enumerable.FirstOrDefault<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array, (Func<CardFigure, bool>)((CardFigure f) => f?.Kind == "coach"));
		string text = cardFigure?.Label ?? teamName;
		string lead = topic.Title ?? "";
		if (topic.Key.StartsWith("match:", (StringComparison)4))
		{
			MatchPitches(topic, pitches);
		}
		else if (topic.Market != null)
		{
			MarketPitches(topic, teamName, text, pitches);
		}
		else if (topic.Key.StartsWith("opening-edition:", (StringComparison)4))
		{
			OpeningPitches(team, teamName, pitches);
		}
		else if (topic.Key.StartsWith("swiss:", (StringComparison)4) && array.Length >= 3)
		{
			string text2 = array[1]?.Label?.Replace('–', ':').Replace('-', ':');
			string text3 = array[2]?.Detail;
			Dictionary<string, string> val = new Dictionary<string, string>
			{
				["3:0"] = "swiss-clean",
				["3:1"] = "swiss-one-loss",
				["3:2"] = "swiss-last-life",
				["2:3"] = "swiss-short",
				["1:3"] = "swiss-one-win",
				["0:3"] = "swiss-out"
			};
			string id = default(string);
			if (text2 != null && val.TryGetValue(text2, out id))
			{
				pitches.Add(new Pitch(id, teamName, $"{lead}\n{array[2]?.Label} · {text3}", 8));
			}
		}
		else
		{
			RosterEditorial rosterEditorial = topic.RosterEditorial;
			if ((object)rosterEditorial != null)
			{
				Flag("roster-swap", rosterEditorial.Added == 1 && rosterEditorial.Removed == 1);
				Flag("roster-reset", rosterEditorial.Added >= 3);
				Flag("roster-core", rosterEditorial.Core == 4 && rosterEditorial.Added == 1);
				Flag("roster-caller", rosterEditorial.ChangedCaller && !string.IsNullOrEmpty(rosterEditorial.Captain), "IGL: " + rosterEditorial.Captain);
				Flag("roster-sniper", rosterEditorial.Added >= 1 && !string.IsNullOrEmpty(rosterEditorial.Sniper), "AWPer: " + rosterEditorial.Sniper);
				Flag("roster-sixth", rosterEditorial.ReserveOnly && rosterEditorial.Core == 5);
				Flag("roster-depth", rosterEditorial.Bench >= 2, Plugin.L($"{rosterEditorial.Bench} players outside the five.", "Вне основы: " + RuPlayers(rosterEditorial.Bench) + "."));
				Flag("roster-vacancy", rosterEditorial.Core + rosterEditorial.Added < 5);
			}
			else if (topic.Key.StartsWith("rank:", (StringComparison)4))
			{
				int num3 = default(int);
				int[] array2 = Enumerable.ToArray<int>(Enumerable.Select<string, int>((System.Collections.Generic.IEnumerable<string>)(topic.Card?.Subtitle ?? "").Split('→', (StringSplitOptions)0), (Func<string, int>)((string part) => int.TryParse(part.Trim(new char[2] { ' ', '#' }), out num3) ? num3 : 0)));
				if (array2.Length == 2 && Enumerable.All<int>((System.Collections.Generic.IEnumerable<int>)array2, (Func<int, bool>)((int r) => r > 0)))
				{
					int num = array2[0];
					int num2 = array2[1];
					Flag("rank-top5", num > 5 && num2 <= 5);
					Flag("rank-top10", num > 10 && num2 <= 10);
					Flag("rank-leader", num > 1 && num2 == 1, null, null, 6);
					Flag("rank-drop", num <= 10 && num2 > 10);
					Flag("rank-jump", num - num2 >= 6);
					Flag("rank-fall", num2 - num >= 6);
				}
			}
			else if (topic.Key.StartsWith("form:", (StringComparison)4))
			{
				if (array.Length != 0 && array[0]?.Id == topic.ReportTeam)
				{
					Flag("form-hot", array[0].Detail == "5–0");
					Flag("form-cold", array[0].Detail == "0–5");
				}
			}
			else
			{
				bool flag = topic.Key.StartsWith("awards:", (StringComparison)4) && cardFigure2 != null;
				Flag("career-coach", topic.Key.StartsWith("coach:", (StringComparison)4));
				Flag("career-retired", topic.Key.StartsWith("retired:", (StringComparison)4), null, text);
				Flag("career-breakup", topic.Key.StartsWith("pause:", (StringComparison)4));
				Flag("career-trophy", topic.Key.StartsWith("winner:", (StringComparison)4));
				Flag("career-mvp", topic.Key.StartsWith("winner:", (StringComparison)4) && cardFigure != null, "MVP: " + cardFigure?.Label, text, 4);
				Flag("career-coach-award", flag, null, cardFigure2?.Label ?? teamName, 5);
				Flag("career-award", topic.Key.StartsWith("awards:", (StringComparison)4) && topic.Evidence == "record" && !flag, null, text);
			}
		}
		return pitches;
		[CompilerGenerated]
		void Flag(string id2, bool condition, string extra = null, string subject = null, int priority = 3)
		{
			if (condition)
			{
				pitches.Add(new Pitch(id2, subject ?? teamName, string.IsNullOrWhiteSpace(extra) ? lead : (lead + "\n" + extra), priority));
			}
		}
	}

	private void MatchPitches(Article topic, List<Pitch> pitches)
	{
		SeriesBoxScore score = topic.BoxScore;
		MatchEditorial match = topic.MatchEditorial;
		string fact;
		if (!(score?.Winner == null) && !(score.Loser == null))
		{
			ScorePlayer[] players = score.Winner.Players;
			ScorePlayer[] array = ((players != null) ? Enumerable.ToArray<ScorePlayer>(Enumerable.Where<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)players, (Func<ScorePlayer, bool>)((ScorePlayer p) => p != null))) : null) ?? System.Array.Empty<ScorePlayer>();
			ScorePlayer[] players2 = score.Loser.Players;
			ScorePlayer[] array2 = ((players2 != null) ? Enumerable.ToArray<ScorePlayer>(Enumerable.Where<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)players2, (Func<ScorePlayer, bool>)((ScorePlayer p) => p != null))) : null) ?? System.Array.Empty<ScorePlayer>();
			ScorePlayer[] array3 = Enumerable.ToArray<ScorePlayer>(Enumerable.Concat<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array, (System.Collections.Generic.IEnumerable<ScorePlayer>)array2));
			ScorePlayer top = Enumerable.FirstOrDefault<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)Enumerable.OrderByDescending<ScorePlayer, int>((System.Collections.Generic.IEnumerable<ScorePlayer>)array3, (Func<ScorePlayer, int>)((ScorePlayer p) => p.Kills)));
			ScorePlayer scorePlayer = Enumerable.MaxBy<ScorePlayer, float>(Enumerable.Where<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array3, (Func<ScorePlayer, bool>)((ScorePlayer p) => float.IsFinite(p.Adr))), (Func<ScorePlayer, float>)((ScorePlayer p) => p.Adr));
			ScorePlayer scorePlayer2 = Enumerable.MaxBy<ScorePlayer, int>((System.Collections.Generic.IEnumerable<ScorePlayer>)array3, (Func<ScorePlayer, int>)((ScorePlayer p) => p.Kills - p.Deaths));
			ScorePlayer scorePlayer3 = Enumerable.FirstOrDefault<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array3, (Func<ScorePlayer, bool>)((ScorePlayer p) => p.Id == match?.Mvp));
			string text = $"{score.Winner.Name} {score.Result ?? ""} {score.Loser.Name}".Trim();
			string text2 = string.Join(" · ", match?.Maps ?? System.Array.Empty<string>());
			fact = ((text2.Length == 0) ? text : (text + "\n" + text2));
			string[] array4 = (score.Result ?? "").Split(':', (StringSplitOptions)0);
			int num2 = default(int);
			int num = ((array4.Length == 2 && int.TryParse(array4[0], out num2)) ? num2 : 0);
			int num4 = default(int);
			int num3 = ((array4.Length == 2 && int.TryParse(array4[1], out num4)) ? num4 : 0);
			int num5 = num + num3;
			Flag("match-bo1", num == 1 && num3 == 0);
			Flag("match-sweep2", num == 2 && num3 == 0);
			Flag("match-sweep3", num == 3 && num3 == 0);
			Flag("match-decider3", num == 2 && num3 == 1);
			Flag("match-decider5", num == 3 && num3 == 2);
			Flag("match-long4", num == 3 && num3 == 1);
			MatchEditorial matchEditorial = match;
			Flag("match-reverse2", (object)matchEditorial != null && matchEditorial.ReverseSweep && num == 2, null, null, 7);
			MatchEditorial matchEditorial2 = match;
			Flag("match-reverse3", (object)matchEditorial2 != null && matchEditorial2.ReverseSweep && num == 3, null, null, 9);
			Flag("match-ot", match?.Overtime ?? false, null, null, 6);
			Flag("match-final", match?.Final ?? false, null, null, 7);
			MatchEditorial matchEditorial3 = match;
			Flag("match-playoffs", (object)matchEditorial3 != null && matchEditorial3.Playoff && !match.Final);
			Flag("match-major", match?.Major ?? false);
			Flag("match-upset", match?.Upset ?? false, null, (match != null && match.WinnerRank > 0 && match.LoserRank > 0) ? $"#{match.WinnerRank} ↔ #{match.LoserRank}" : null, 8);
			Flag("match-top5", match != null && match.WinnerRank >= 1 && match.WinnerRank <= 5 && match.LoserRank >= 1 && match.LoserRank <= 5);
			Flag("match-rematch", Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article previous)
			{
				int num7 = topic.Day - previous.Day;
				return num7 > 0 && num7 <= 45 && previous.BoxScore?.Winner?.Id == score.Loser.Id && previous.BoxScore?.Loser?.Id == score.Winner.Id;
			}), null, null, 7);
			Flag("match-mvp", scorePlayer3 != null, scorePlayer3);
			Flag("match-losing-mvp", scorePlayer3 != null && Enumerable.Contains<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array2, scorePlayer3), scorePlayer3, null, 8);
			Flag("match-top-loser", top != null && Enumerable.Contains<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array2, top), top);
			Flag("match-plus20", scorePlayer2 != null && scorePlayer2.Kills - scorePlayer2.Deaths >= 20, scorePlayer2);
			Flag("match-adr100", scorePlayer != null && scorePlayer.Adr >= 100f, scorePlayer);
			Flag("match-50", top != null && top.Kills >= 50 && num5 >= 1 && num5 <= 3, top, null, 6);
			Flag("match-carry", TryCarry(score, out var lead, out var share, out var _), lead, Plugin.L($"{share}% of team kills", $"{share}% фрагов команды"), 8);
			Flag("match-duo", Enumerable.Count<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array, (Func<ScorePlayer, bool>)((ScorePlayer p) => p.Kills - p.Deaths >= 10)) == 2);
			Flag("match-five", array.Length == 5 && Enumerable.All<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array, (Func<ScorePlayer, bool>)((ScorePlayer p) => p.Kills >= p.Deaths)));
			Flag("match-edge", array.Length == 5 && Enumerable.Count<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array, (Func<ScorePlayer, bool>)((ScorePlayer p) => p.Kills > p.Deaths)) == 1);
			Flag("match-adr-loser", scorePlayer != null && scorePlayer.Adr >= 70f && Enumerable.Contains<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array2, scorePlayer), scorePlayer);
			PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
			int num6 = ((!(scorePlayer3 == null)) ? (DataBase<DataPlayers, DataPlayer>.Get(scorePlayer3.Id)?.Age ?? (State.Players.TryGetValue(scorePlayer3.Id, out playerSnapshot) ? playerSnapshot.Age : 0)) : 0);
			Flag("match-age", scorePlayer3 != null && num6 > 0 && num6 <= 20, scorePlayer3, (num6 > 0) ? Plugin.L($"Age {num6}", RuYears(num6)) : null);
			PlayerSnapshot playerSnapshot2 = default(PlayerSnapshot);
			bool flag = scorePlayer2 != null && (DataBase<DataPlayers, DataPlayer>.Get(scorePlayer2.Id)?.IsIGL ?? (State.Players.TryGetValue(scorePlayer2.Id, out playerSnapshot2) && playerSnapshot2.Captain));
			Flag("match-igl", scorePlayer2 != null && scorePlayer2.Kills - scorePlayer2.Deaths >= 10 && flag, scorePlayer2);
			PlayerSnapshot playerSnapshot3 = default(PlayerSnapshot);
			bool flag2 = scorePlayer != null && (IsAwper(DataBase<DataPlayers, DataPlayer>.Get(scorePlayer.Id)?.MainRole ?? PlayerMainRole.None) || (State.Players.TryGetValue(scorePlayer.Id, out playerSnapshot3) && (playerSnapshot3.Role?.Contains("AWPer", (StringComparison)4) ?? false)));
			Flag("match-awp", scorePlayer != null && scorePlayer.Adr >= 85f && flag2, scorePlayer);
			Flag("match-low-adr", array3.Length == 10 && scorePlayer != null && scorePlayer.Adr > 0f && scorePlayer.Adr < 90f, scorePlayer);
			Flag("match-quiet-mvp", scorePlayer3 != null && top != null && top.Id != scorePlayer3.Id && scorePlayer3.Kills < top.Kills, scorePlayer3);
			ScorePlayer[] array5 = ((top != null && top.Kills > 0) ? Enumerable.ToArray<ScorePlayer>(Enumerable.Where<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array3, (Func<ScorePlayer, bool>)((ScorePlayer p) => p.Kills == top.Kills))) : System.Array.Empty<ScorePlayer>());
			Flag("match-tied-frags", array5.Length > 1, top, (array5.Length > 1) ? Plugin.L($"Tied on {top.Kills} kills: {string.Join(", ", Enumerable.Select<ScorePlayer, string>((System.Collections.Generic.IEnumerable<ScorePlayer>)array5, (Func<ScorePlayer, string>)((ScorePlayer p) => p.Name)))}", $"Делят первое место ({top.Kills} фрагов): {string.Join(", ", Enumerable.Select<ScorePlayer, string>((System.Collections.Generic.IEnumerable<ScorePlayer>)array5, (Func<ScorePlayer, string>)((ScorePlayer p) => p.Name)))}") : null);
		}
		void Flag(string id, bool condition, ScorePlayer player = null, string extra = null, int priority = 3)
		{
			if (condition)
			{
				string text3 = ((player == null) ? "" : $"\n{player.Name} · {player.Kills}–{player.Deaths} · {player.Adr:F1} ADR");
				pitches.Add(new Pitch(id, player?.Name ?? score.Winner.Name, fact + text3 + (string.IsNullOrWhiteSpace(extra) ? "" : ("\n" + extra)), priority));
			}
		}
	}

	private void MarketPitches(Article topic, string team, string player, List<Pitch> pitches)
	{
		MarketDetails market = topic.Market;
		string context;
		if (!(market == null))
		{
			MarketStory marketStory = Enumerable.FirstOrDefault<MarketStory>((System.Collections.Generic.IEnumerable<MarketStory>)State.MarketStories, (Func<MarketStory, bool>)((MarketStory story) => story.Key == TopicKey(topic)));
			bool flag = market.Status == "registered" && topic.Evidence == "record";
			bool flag2 = market.Status == "agreed";
			bool flag3 = market.Status == "talks" || market.Status == "agreed" || market.Status == "listed";
			bool loan = market.Loan;
			PlayerSnapshot[] array = Enumerable.ToArray<PlayerSnapshot>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)State.Players.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Main && p.Team == market.To)));
			PlayerSnapshot profile = default(PlayerSnapshot);
			State.Players.TryGetValue(market.Player, out profile);
			bool num = !string.IsNullOrEmpty(profile?.Role) && profile.Role != "unspecified" && profile.Role != "роль не указана";
			bool flag4 = !string.IsNullOrEmpty(market.To) && State.CoveredTeams.Contains(market.To);
			PlayerSnapshot playerSnapshot = profile;
			bool flag5 = (object)playerSnapshot != null && playerSnapshot.Role?.Contains("AWPer", (StringComparison)4) == true;
			int num2 = (num ? Enumerable.Count<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Name != profile.Name && p.Role == profile.Role)) : 0);
			bool flag6 = profile != null && profile.Main && profile.Team == market.To;
			context = topic.Title ?? "";
			if ((flag || flag2 || market.Status == "talks") && !string.IsNullOrEmpty(market.From) && !string.IsNullOrEmpty(market.To))
			{
				context = string.Concat(new string[5]
				{
					context,
					"\n",
					TeamName(market.From),
					" → ",
					TeamName(market.To)
				});
			}
			Flag("market-official", flag && !loan);
			Flag("market-loan-on", flag && loan);
			Flag("market-loan-agreed", flag2 && loan);
			Flag("market-agreed", flag2 && !loan);
			Flag("market-talks", market.Status == "talks" && !loan);
			Flag("market-loan-talks", market.Status == "talks" && loan);
			Flag("market-listed", market.Status == "listed" && !loan);
			Flag("market-loan-list", market.Status == "listed" && loan);
			Flag("market-two", market.Status == "talks" && (object)marketStory != null && marketStory.Suitors?.Length >= 2, 6);
			Flag("market-renewed", market.Status == "renewed");
			Flag("market-closed", market.Status == "closed");
			Flag("market-fit", flag && !loan && flag4 && flag6 && flag5 && array.Length == 5 && num2 == 0 && Enumerable.Count<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Role?.Contains("AWPer", (StringComparison)4) ?? false)) == 1, 9);
			Flag("market-crowded", flag && !loan && flag4 && flag6 && flag5 && array.Length == 5 && Enumerable.Count<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Role?.Contains("AWPer", (StringComparison)4) ?? false)) >= 2, 9);
			Flag("market-fee", !loan && market.Fee > 0 && (flag2 || flag), 5, Plugin.L($"Fee: {market.Fee:N0}", $"Сумма сделки: {market.Fee:N0}"));
			Flag("market-loan-fee", market.Fee > 0 && loan && (flag2 || flag), 6, Plugin.L($"Loan fee: {market.Fee:N0}", $"Сумма аренды: {market.Fee:N0}"));
			Flag("market-loan-short", loan && (flag3 || flag) && market.Months > 0 && market.Months <= 3, 4, Plugin.L($"{market.Months} mo.", $"{market.Months} мес."));
			Flag("market-loan-season", loan && (flag3 || flag) && market.Months >= 6, 4, Plugin.L($"{market.Months} mo.", $"{market.Months} мес."));
			Flag("market-date", flag2 && market.EffectiveDay > topic.Day, 4, DisplayDate(market.EffectiveDay));
			Flag("market-vacancy", flag4 && flag2 && array.Length >= 3 && array.Length < 5, 4, Plugin.L($"{array.Length}/5 starters", $"{array.Length}/5 в основе"));
			string text = ((profile == null) ? null : Plugin.L($"Age {profile.Age}", RuYears(profile.Age)));
			Flag("market-rookie", flag && profile != null && profile.Age > 0 && profile.Age <= 20, 4, text);
			Flag("market-veteran", flag && profile != null && profile.Age >= 30, 4, text);
			Flag("market-bench", flag && profile != null && !profile.Main && profile.Team == market.To);
			Flag("market-bench-origin", flag3 && profile != null && !profile.Main && profile.Team == market.From);
			Flag("market-caller", flag && profile != null && profile.Captain && profile.Team == market.To);
		}
		void Flag(string id, bool condition, int priority = 3, string text2 = null)
		{
			if (condition)
			{
				pitches.Add(new Pitch(id, player ?? team, context + (string.IsNullOrWhiteSpace(text2) ? "" : ("\n" + text2)), priority));
			}
		}
	}

	private void OpeningPitches(DataTeam club, string team, List<Pitch> pitches)
	{
		PlayerSnapshot[] array = Enumerable.ToArray<PlayerSnapshot>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)State.Players.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Team == Club && !p.Retired)));
		PlayerSnapshot[] array2 = Enumerable.ToArray<PlayerSnapshot>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Main)));
		PlayerSnapshot[] array3 = Enumerable.ToArray<PlayerSnapshot>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => !p.Main)));
		PlayerSnapshot playerSnapshot = Enumerable.FirstOrDefault<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array2, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Captain));
		PlayerSnapshot[] array4 = Enumerable.ToArray<PlayerSnapshot>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array2, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Role?.Contains("AWPer", (StringComparison)4) ?? false)));
		int[] array5 = Enumerable.ToArray<int>(Enumerable.Select<PlayerSnapshot, int>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array2, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Age > 0)), (Func<PlayerSnapshot, int>)((PlayerSnapshot p) => p.Age)));
		string text = string.Join(", ", Enumerable.Select<PlayerSnapshot, string>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array2, (Func<PlayerSnapshot, string>)((PlayerSnapshot p) => p.Name)));
		int valueOrDefault = CollectionExtensions.GetValueOrDefault<string, int>((IReadOnlyDictionary<string, int>)(object)State.Ranks, Club);
		int num = Enumerable.Count<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => !string.IsNullOrEmpty(p.LoanParent) && p.LoanParent != Club));
		int num2 = Enumerable.Count<int>((System.Collections.Generic.IEnumerable<int>)array5, (Func<int, bool>)((int age) => age <= 21));
		int num3 = Enumerable.Count<int>((System.Collections.Generic.IEnumerable<int>)array5, (Func<int, bool>)((int age) => age >= 29));
		int num4 = _day - State.StartDay;
		Flag("open-five", num4 == 1 && array2.Length == 5, text);
		Flag("open-caller", playerSnapshot != null, playerSnapshot?.Name);
		Flag("open-awp", array4.Length == 1, Enumerable.FirstOrDefault<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array4)?.Name);
		Flag("open-no-awp", array4.Length == 0 && array2.Length == 5, text);
		Flag("open-two-awp", array4.Length >= 2, string.Join(", ", Enumerable.Select<PlayerSnapshot, string>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array4, (Func<PlayerSnapshot, string>)((PlayerSnapshot p) => p.Name))));
		Flag("open-short", array2.Length != 0 && array2.Length < 5, Plugin.L($"{array2.Length}/5 starters", $"{array2.Length}/5 в основе"));
		Flag("open-bench", array3.Length >= 1, string.Join(", ", Enumerable.Take<string>(Enumerable.Select<PlayerSnapshot, string>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array3, (Func<PlayerSnapshot, string>)((PlayerSnapshot p) => p.Name)), 6)));
		Flag("open-youth", num2 >= 3, Plugin.L($"{num2} players aged 21 or younger.", $"Игроков не старше 21 года: {num2}."));
		Flag("open-veterans", num3 >= 3, Plugin.L($"{num3} players aged 29 or older.", $"Игроков от 29 лет: {num3}."));
		Flag("open-mix", num2 >= 1 && num3 >= 1, Plugin.L("Starter ages: " + string.Join<int>(", ", (System.Collections.Generic.IEnumerable<int>)array5), "Возраст основы: " + string.Join<int>(", ", (System.Collections.Generic.IEnumerable<int>)array5)));
		Flag("open-top", valueOrDefault > 0 && valueOrDefault <= 5, Plugin.L($"World rank: #{valueOrDefault}", $"Мировой рейтинг: #{valueOrDefault}"));
		Flag("open-challenger", valueOrDefault >= 6 && valueOrDefault <= 20, Plugin.L($"World rank: #{valueOrDefault}", $"Мировой рейтинг: #{valueOrDefault}"));
		Flag("open-unranked", valueOrDefault == 0 && State.Ranks.Count > 0, Plugin.L("Outside the ranking sample.", "Клуб вне текущей выборки рейтинга."));
		Flag("open-loan", num > 0, Plugin.L($"Players on loan: {num}.", $"Игроков в аренде: {num}."));
		Flag("open-no-bench", array2.Length == 5 && array3.Length == 0, text);
		Flag("open-flex", Enumerable.Any<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array2, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Role == "AWPer / Rifler")), string.Join(", ", Enumerable.Select<PlayerSnapshot, string>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)array2, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Role == "AWPer / Rifler")), (Func<PlayerSnapshot, string>)((PlayerSnapshot p) => p.Name))));
		if (num4 >= 4 && club != null && club.RecentSeriesResults?.Count >= 3)
		{
			Flag("open-form", condition: true, RecentForm(club));
		}
		void Flag(string id, bool condition, string text2)
		{
			if (condition && !string.IsNullOrWhiteSpace(text2))
			{
				pitches.Add(new Pitch(id, team, team + "\n" + text2));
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
		if (!(voice == "OverDrive"))
		{
			if (!(voice == "harumi"))
			{
				if (!(voice == "KRL"))
				{
					if (voice == "Alejandro Gomis")
					{
						return Plugin.L($"{to} approach {from} over {player}", $"{to} связалась с {from} по трансферу {player}");
					}
					return fallback;
				}
				return Plugin.L(player + " on the radar at " + to, player + " в поле зрения " + to);
			}
			return Plugin.L($"{to} in talks with {from} for {player}", $"{to} ведёт переговоры с {from} по {player}");
		}
		return Plugin.L(to + " want " + player + ". Where does he fit?", to + " нацелилась на " + player + ". Куда его ставить?");
	}

	private static string MarketLedger(string voice, string facts, string fit, string terms, string otherSide, string form)
	{
		string[] array = ((voice == "OverDrive") ? new string[4] { facts, fit, otherSide, terms } : ((voice == "KRL") ? new string[4]
		{
			facts,
			Block(Plugin.L("Terms", "Условия"), terms),
			fit,
			otherSide
		} : ((voice == "harumi") ? new string[4]
		{
			facts,
			otherSide,
			Block(Plugin.L("Starting five", "Что с основой"), fit),
			terms
		} : ((voice == "NeL") ? new string[4] { facts, terms, otherSide, fit } : ((voice == "Alejandro Gomis") ? new string[3]
		{
			facts,
			terms,
			Block(Plugin.L("Squad context", "Что это значит для состава"), fit)
		} : ((!(voice == "DRAFT5")) ? new string[4] { facts, fit, terms, otherSide } : new string[4] { facts, form, fit, terms }))))));
		string[] array2 = array;
		return string.Join("\n\n", Enumerable.Distinct<string>(Enumerable.Where<string>((System.Collections.Generic.IEnumerable<string>)array2, (Func<string, bool>)((string p) => p.Length > 0))));
		[CompilerGenerated]
		static string Block(string name, string value)
		{
			if (value.Length == 0)
			{
				return "";
			}
			return name + "\n" + value;
		}
	}

	private static void AddMarketPerspectives(DataPlayer player, DataTeam origin, DataTeam buyer, DataPlayer captain, DataPlayer awper, int size, MarketDetails file, Action<string, string, string, string> note)
	{
		if (buyer != null)
		{
			string nick = player.Nick;
			string name = buyer.Name;
			if (!file.Loan && size == 5)
			{
				string text = ((player.MainRole != PlayerMainRole.None) ? (" as " + RoleName(player.MainRole)) : "");
				string text2 = ((player.MainRole != PlayerMainRole.None) ? (" как " + RoleName(player.MainRole)) : "");
				note.Invoke("Marsel", "analyst", Plugin.L($"Would {nick} improve {name}'s five?", $"Усилит ли {nick} пятёрку {name}?"), Plugin.L($"I would compare the jobs before comparing the names. {name} already have a full five. If the idea is to add {nick}{text}, decide which job changes on the server and what the incoming player will actually get to do.", $"На бумаге у {name} уже есть пятёрка. Если брать {nick}{text2}, мне интересно, какая задача в команде изменится. Сравнивать двоих по никам бессмысленно, пока мы не знаем, кто будет открывать раунд, а кто играть на размене."));
			}
			if (captain != null && player.IsIGL)
			{
				note.Invoke("Zeus", "analyst", Plugin.L(name + ": who makes the call at 30 seconds?", name + " — кто коллит, когда остаётся 30 секунд?"), Plugin.L(captain.Nick + " is the current caller and " + nick + " has the same designation. They can share preparation, but somebody still has to own the decision when the default breaks down.", $"Сейчас коллит {captain.Nick}, а у {nick} тоже есть опыт IGL. Подготовку можно делить хоть на двоих. Посмотрим, кто будет решать, куда идти, когда дефолт развалился и на таймере 30 секунд."));
			}
			if (!file.Loan && awper == null && IsAwper(player.MainRole))
			{
				note.Invoke("Thorin", "analyst", Plugin.L(name + "'s opening with the AWP", "Что " + name + " может получить с новым AWPer"), Plugin.L(name + " have no designated AWPer in the current five. That gives " + nick + " a clear purpose on paper. The test is whether the team's strongest maps give the AWP time and space before the first duel.", $"У {name} сейчас нет штатного AWPer в основе. У варианта с {nick} хотя бы есть понятная логика. На сильных картах сразу будет видно, сколько пространства команда готова отдать снайперу до первой дуэли."));
			}
			if (size == 5 && !file.Loan && file.Status != "agreed")
			{
				note.Invoke("StRoGo", "streamer", Plugin.L(nick + " to " + name + "? I'd see the five first", nick + " в " + name + "? Сначала покажите пятёрку"), Plugin.L($"This is still a move to discuss. {origin.Name} have the player and {name} have five starters. Give me their first map with {nick} and I can tell you which pair I actually want to watch.", $"Пока обсуждаем вариант. {nick} всё ещё в {origin.Name}, у {name} пять игроков основы. Вот когда выйдут с ним на карту, будет что смотреть: кого поставят рядом и как эта пара сыграет на размене."));
			}
		}
	}

	private static bool TryCarry(SeriesBoxScore score, out ScorePlayer lead, out int share, out int gap)
	{
		lead = null;
		share = (gap = 0);
		object obj;
		if ((object)score == null)
		{
			obj = null;
		}
		else
		{
			ScoreTeam winner = score.Winner;
			if ((object)winner == null)
			{
				obj = null;
			}
			else
			{
				ScorePlayer[] players = winner.Players;
				obj = ((players != null) ? Enumerable.ToArray<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)Enumerable.OrderByDescending<ScorePlayer, int>(Enumerable.Where<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)players, (Func<ScorePlayer, bool>)((ScorePlayer p) => p != null && p.Kills >= 0)), (Func<ScorePlayer, int>)((ScorePlayer p) => p.Kills))) : null);
			}
		}
		ScorePlayer[] array = (ScorePlayer[])obj;
		if (array == null || array.Length != 5)
		{
			return false;
		}
		int num = Enumerable.Sum<ScorePlayer>((System.Collections.Generic.IEnumerable<ScorePlayer>)array, (Func<ScorePlayer, int>)((ScorePlayer p) => p.Kills));
		if (num < 50)
		{
			return false;
		}
		lead = array[0];
		share = (int)Math.Round(100.0 * (double)lead.Kills / (double)num);
		gap = lead.Kills - array[1].Kills;
		if (share >= 29 && gap >= 8)
		{
			return lead.Kills - lead.Deaths >= 8;
		}
		return false;
	}

	private ValueTuple<string, string, string> SeriesVoice(Contributor contributor, Article topic, string player, string verifiedStats, string defaultTake)
	{
		//IL_0290: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e0: Unknown result type (might be due to invalid IL or missing references)
		//IL_05e5: Unknown result type (might be due to invalid IL or missing references)
		//IL_06b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_0624: Unknown result type (might be due to invalid IL or missing references)
		//IL_0629: Unknown result type (might be due to invalid IL or missing references)
		//IL_0477: Unknown result type (might be due to invalid IL or missing references)
		//IL_0668: Unknown result type (might be due to invalid IL or missing references)
		//IL_066d: Unknown result type (might be due to invalid IL or missing references)
		//IL_054a: Unknown result type (might be due to invalid IL or missing references)
		//IL_06a9: Unknown result type (might be due to invalid IL or missing references)
		//IL_06ae: Unknown result type (might be due to invalid IL or missing references)
		SeriesBoxScore score = topic.BoxScore;
		string text = score?.Winner?.Name ?? "";
		string text2 = score?.Loser?.Name ?? "";
		string text3 = score?.Result ?? "";
		if (TryCarry(score, out var lead, out var share, out var gap))
		{
			string text4 = Plugin.L($"{lead.Name} put up {lead.Kills} kills, {share}% of {text}'s total and {gap} ahead of the next teammate.", $"{lead.Name} сделал {lead.Kills} фрагов. Это {share}% всех убийств {text} и на {gap} больше, чем у ближайшего тиммейта.");
			return new ValueTuple<string, string, string>(Plugin.L(lead.Name + " pulls ahead of the five", lead.Name + " оторвался от всей пятёрки"), text4 + "\n\n" + Plugin.L($"{text} beat {text2} {text3}. ", $"{text} закрыла {text2} со счётом {text3}. ") + defaultTake, Plugin.L("CARRY WATCH", "КТО ТАЩИЛ"));
		}
		if (score?.Winner != null && score.Loser != null)
		{
			Article article = Enumerable.MaxBy<Article, int>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("match:", (StringComparison)4) && topic.Day - a.Day > 0 && topic.Day - a.Day <= 45 && a.BoxScore?.Winner?.Id == score.Loser.Id && a.BoxScore?.Loser?.Id == score.Winner.Id)), (Func<Article, int>)((Article a) => a.Day));
			if (article != null)
			{
				return new ValueTuple<string, string, string>(Plugin.L(text + " take their revenge against " + text2, text + " берёт реванш у " + text2), Plugin.L($"On {DisplayDate(article.Day)}, {text2} won {article.BoxScore.Result}. This time {text} win {text3}.", $"{DisplayDate(article.Day)} сильнее была {text2} — {article.BoxScore.Result}. Теперь серию забрала {text} — {text3}.") + "\n\n" + defaultTake, Plugin.L("THE REMATCH", "РЕВАНШ"));
			}
		}
		if (text.Length > 0 && text2.Length > 0 && (text3 == "2:1" || text3 == "3:2"))
		{
			string text5 = ((contributor.Kind == "streamer") ? Plugin.L("I'd put the replay straight on the decider. Which of these two would you take in a rematch?", "Я бы включил сразу десайдер. Кого забрали бы в прогноз на реванш?") : Plugin.L("Keep the map split beside the individual numbers. The decider tells you more about this matchup than the overall frag lead.", "Сверьте личные цифры с результатами по картам. Для этой пары десайдер даст больше контекста, чем общий топ по фрагам."));
			return new ValueTuple<string, string, string>(Plugin.L(text + " needed all the maps against " + text2, text + " дожала " + text2 + " на десайдере"), Plugin.L("The series ended " + text3 + ". ", "Серия закончилась " + text3 + ". ") + text5 + "\n\n" + verifiedStats, Plugin.L("THE DECIDER", "НА ДЕСАЙДЕРЕ"));
		}
		string lens = contributor.Lens;
		if (!(lens == "historical"))
		{
			if (!(lens == "damage"))
			{
				if (lens == "close" || lens == "scene")
				{
					return new ValueTuple<string, string, string>(Plugin.L("Replay pick: " + player, player + " · что пересмотреть"), defaultTake + "\n\n" + verifiedStats, Plugin.L("WATCH PARTY", "СМОТРИМ ПОВТОР"));
				}
				return new ValueTuple<string, string, string>(Plugin.L(player + " in the series breakdown", player + " в разборе серии"), verifiedStats + "\n\n" + defaultTake, Plugin.L("SERIES ANALYSIS", "РАЗБОР СЕРИИ"));
			}
			return new ValueTuple<string, string, string>(Plugin.L(player + " by damage, not just the kill feed", "Сколько урона принёс " + player), defaultTake + "\n\n" + verifiedStats, Plugin.L("BY THE NUMBERS", "В ЦИФРАХ"));
		}
		return new ValueTuple<string, string, string>(Plugin.L(player + ": put this series in context", player + " · куда поставить эту серию"), verifiedStats + "\n\n" + Plugin.L("Keep this one as a reference for the next meeting. It is easy to remember the box score and forget which opponent brought it out.", "Эту серию стоит отложить до следующей встречи: через месяц все вспомнят цифры, а соперника и счёт по картам уже забудут."), Plugin.L("THE LONG VIEW", "В КОНТЕКСТЕ СЕЗОНА"));
	}

	private static ValueTuple<string, string, string> SwissVoice(Contributor voice, string team, CardFigure record, CardFigure opponent, string previousTake)
	{
		//IL_0142: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_030e: Unknown result type (might be due to invalid IL or missing references)
		//IL_02df: Unknown result type (might be due to invalid IL or missing references)
		//IL_0210: Unknown result type (might be due to invalid IL or missing references)
		string text = Plugin.L($"{team}: {record.Label} in the stage. Last match: {opponent.Detail} against {opponent.Label}.", $"{team} завершила этап со счётом {record.Label}. Последняя серия — {opponent.Detail} против {opponent.Label}.");
		string text2 = Plugin.L("STAGE REVIEW", "РАЗБОР ЭТАПА");
		if (voice.Lens == "bracket")
		{
			return new ValueTuple<string, string, string>(team + " · " + record.Label, text + "\n\n" + Plugin.L("The stage record is set. Follow the tournament page for the next pairings.", "Баланс этапа уже финальный. Следующие пары ищите в сетке турнира."), Plugin.L("SWISS SCORE", "ИТОГ ШВЕЙЦАРКИ"));
		}
		if (voice.Lens == "calling" && record.Label == "0–3")
		{
			return new ValueTuple<string, string, string>(Plugin.L(team + " after three losses", team + " после трёх поражений"), text + "\n\n" + Plugin.L("I'd discuss the first decisions in rounds before looking for a scapegoat. Start with the openings you can actually repeat.", "Я бы сначала посмотрел, с чего команда начинала раунды. Если первые решения каждый раз ставят пятёрку в плохое положение, одним киком это не чинится."), text2);
		}
		if (voice.Lens == "close" && record.Label == "3–2")
		{
			return new ValueTuple<string, string, string>(Plugin.L(team + " survive the 2–2 lobby", team + " вытаскивает серию на 2–2"), text + "\n\n" + Plugin.L("One life left and they made it through. Give me that last series on replay before the playoffs.", "Последняя жизнь в сетке, а они всё-таки прошли. Вот эту серию я бы включил перед плей-офф ещё раз."), Plugin.L("LAST CHANCE", "ПОСЛЕДНИЙ ШАНС"));
		}
		if (voice.Lens == "historical")
		{
			return new ValueTuple<string, string, string>(Plugin.L($"How far can {team} go after {record.Label}?", $"Что говорит о {team} результат {record.Label}?"), text + "\n\n" + Plugin.L("The next opponent changes the test. A clean record is useful only with the strength of those opponents in view.", "Дальше будет другой тест. Даже чистый проход стоит оценивать по тому, с кем пришлось играть и какие карты соперники навязали."), text2);
		}
		return new ValueTuple<string, string, string>(Plugin.L(team + ": the route through Swiss", team + " · путь по швейцарке"), text + "\n\n" + previousTake, text2);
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
		string text = (staff.Name + " " + staff.Surname).Trim();
		if (text.Length <= 0)
		{
			return fallback;
		}
		return text;
	}

	private static bool IsAwper(PlayerMainRole role)
	{
		return (role & PlayerMainRole.AWPer) != 0;
	}

	private void CoverAnnualAwards()
	{
		DateTime currentDate = GlobalValues.CurrentDate;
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
		var topIds = instance._topIds;
		if (instance._frozenYear == num && topIds != null && Announced != (MethodInfo)null)
		{
			bool flag2 = default(bool);
			for (int num2 = Math.Min(20, topIds.Count); num2 >= 1; num2--)
			{
				if (!State.AwardsSeen.Contains($"top:{num}:{num2}"))
				{
					bool flag = false;
					try
					{
						object obj = ((MethodBase)Announced).Invoke((object)instance, new object[2] { num, num2 });
						int num3;
						if (obj is bool)
						{
							flag2 = (bool)obj;
							num3 = 1;
						}
						else
						{
							num3 = 0;
						}
						flag = (byte)((uint)num3 & (flag2 ? 1u : 0u)) != 0;
					}
					catch (System.Exception ex)
					{
						if (!_announcedWarned)
						{
							_announcedWarned = true;
							ManualLogSource logger = Plugin.Logger;
							bool isEnabled;
							BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(50, 1, out isEnabled);
							if (isEnabled)
							{
								bepInExWarningLogInterpolatedStringHandler.AppendLiteral("EM Community PlayerOfYearEngine.IsPlaceAnnounced: ");
								bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.GetBaseException().Message);
							}
							logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
						}
						break;
					}
					if (flag)
					{
						CoverTopPlace(num, num2, topIds[num2 - 1], _day, instance);
					}
				}
			}
		}
		System.Collections.Generic.IEnumerator<CareerAward> enumerator = Plugin.Core.PublishedAwards(num).GetEnumerator();
		try
		{
			while (((System.Collections.IEnumerator)enumerator).MoveNext())
			{
				CareerAward current = enumerator.Current;
				CoverRoleAward(current);
			}
		}
		finally
		{
			((System.IDisposable)enumerator)?.Dispose();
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
			string text = dataPlayer.Nick ?? id;
			DataTeam dataTeam = (string.IsNullOrEmpty(dataPlayer.TeamId) ? null : DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId));
			string text2 = $"HLTV TOP 20 · {year}";
			string title = ((place == 1) ? Plugin.L(text + " wins Player of the Year", text + " — игрок года по версии HLTV") : Plugin.L($"{text} takes #{place} in the HLTV Top 20", $"{text} занимает #{place} в топ‑20 HLTV"));
			string text3 = Plugin.L($"The career's {year} countdown has revealed #{place}: {text}.", $"В опубликованном рейтинге карьеры за {year} год место #{place} занял {text}.");
			List<CardFigure> obj = new List<CardFigure>();
			obj.Add(PlayerFigure(dataPlayer, $"#{place}"));
			List<CardFigure> val = obj;
			if (calendar != null && calendar._frozenScores != null && calendar._frozenScores.TryGetValue(id, out var value) && value != null && value.Maps > 0)
			{
				text3 += Plugin.L($"\n\nScored sample: {value.Maps} maps, {value.Kills}–{value.Deaths} K–D, {value.Trophies} titles and {value.TournamentMvps} tournament MVPs.", $"\n\nВ зачёте {value.Maps} карт, {value.Kills}–{value.Deaths} K–D, трофеев: {value.Trophies}, наград MVP турнира: {value.TournamentMvps}.");
				val.Add(new CardFigure(value.Maps.ToString(), Plugin.L("Maps", "Карт в зачёте")));
				val.Add(new CardFigure($"{value.Kills}–{value.Deaths}", "K–D"));
			}
			string key = $"awards:{year}:top:{place}";
			Add(new Article(key, day, Desk.Community, NewsSource.EMTV, title, text3, dataTeam?.Id == Club, 5, place == 1 || place == 2 || place == 3 || place == 5 || place == 10 || place == 20, "", "", Outgoing: false, Direct: false, dataTeam?.Id ?? "", new StoryCard(text2, text, $"#{place} · {year}", val.ToArray()), "", -1, "HLTV", "record"));
			string text5;
			if (place <= 10)
			{
				string text4 = ((place <= 6) ? (place switch
				{
					1 => "SPUNJ", 
					2 => "Pimp", 
					3 => "launders", 
					_ => "YNk", 
				}) : "Bleh");
				text5 = text4;
			}
			else
			{
				text5 = ((place > 15) ? "striker" : "RETAKE NEWS");
			}
			string text6 = text5;
			string body = ((place > 3) ? ((place > 10) ? Plugin.L(text + " is in the published twenty. The size of the credited match sample helps put this place in context. I'd compare that sample before treating two adjacent rankings as a head-to-head result.", text + " попал в двадцатку. Число зачётных карт помогает понять, откуда взялось это место. Соседние позиции полезнее сравнивать вместе с объёмом сыгранных карт.") : Plugin.L(text + " is inside the top ten. Look at which lineups and tournament stages contributed to the season, especially if the player's current team differs from the one he started with.", text + " вошёл в десятку. Интересно, в каких составах и на каких стадиях турниров он собирал этот сезон, особенно если сейчас играет уже в другом клубе.")) : ((place != 1) ? Plugin.L($"For #{place}, I'd compare the credited maps and tournament MVPs with the other podium players. A podium finish is about a year of events, and the three players can get there in different ways.", $"На месте #{place} я бы сравнил число зачётных карт и турнирных MVP с остальными игроками тройки. До подиума можно добраться разными путями за один и тот же сезон.") : Plugin.L(text + " has the top spot. The season to compare next year is the one in which he earned it: which events went into the rating and how much of the year the current starting five played together.", text + " забирает первое место. Для сравнения на следующий год важны турниры, на которых он это место заработал, и то, сколько времени нынешняя пятёрка провела вместе.")));
			PublishAwardReaction(key, day, text6, text2, text, dataTeam?.Id, val.ToArray(), Plugin.L($"{text6} on {text}'s #{place}", $"{text6} о месте #{place} для {text}"), body, place <= 3);
			if (place == 1)
			{
				PublishAwardReaction(key, day, "StRoGo", text2, text, dataTeam?.Id, val.ToArray(), Plugin.L(text + " tops the countdown: broadcast wrap", "Итог эфира: " + text + " возглавил топ‑20"), Plugin.L("The awards stream is over. The fun part now is going back to the winner's event by event results and picking the match you would actually show to someone who missed the year.", "Топ закрыт. Теперь интересно пересмотреть турнирные карточки победителя и выбрать одну серию, которую показал бы человеку, пропустившему весь сезон."), send: false);
			}
		}
	}

	private void CoverRoleAward(CareerAward award)
	{
		//IL_017c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0181: Unknown result type (might be due to invalid IL or missing references)
		//IL_0262: Unknown result type (might be due to invalid IL or missing references)
		//IL_0264: Unknown result type (might be due to invalid IL or missing references)
		//IL_026b: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a1: Unknown result type (might be due to invalid IL or missing references)
		//IL_01a6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c6: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cb: Unknown result type (might be due to invalid IL or missing references)
		//IL_01f5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_0217: Unknown result type (might be due to invalid IL or missing references)
		//IL_021c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0239: Unknown result type (might be due to invalid IL or missing references)
		//IL_023e: Unknown result type (might be due to invalid IL or missing references)
		//IL_025b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0260: Unknown result type (might be due to invalid IL or missing references)
		if (!State.AwardsSeen.Add($"role:{award.Year}:{award.Kind}"))
		{
			return;
		}
		string text = (award.Staff ? StaffDisplayName(DataBase<DataStaffs, DataStaff>.Get(award.Id)) : DataBase<DataPlayers, DataPlayer>.Get(award.Id)?.Nick);
		if (string.IsNullOrEmpty(text))
		{
			State.AwardsSeen.Remove($"role:{award.Year}:{award.Kind}");
			return;
		}
		_store.Changed();
		string kind = award.Kind;
		ValueTuple<string, string, string> val = ((kind == "Coach") ? new ValueTuple<string, string, string>(Plugin.L("Coach of the Year", "Тренер года"), "SPUNJ", Plugin.L("Team results give a starting point. Look at how often that staff got the same five into the last stages of events.", "Итоги команды дают точку отсчёта. Стоит посмотреть, как часто с этим штабом пятёрка добиралась до последних стадий турниров.")) : ((kind == "Igl") ? new ValueTuple<string, string, string>("IGL", "Zeus", Plugin.L("Calling becomes visible when the original plan breaks down. The matches I'd revisit are the close maps and the ones with a change in pace after the break.", "Работу IGL особенно видно, когда стартовый план ломается. Я бы пересмотрел близкие карты и те, где команда после перерыва резко меняла темп.")) : ((kind == "Awper") ? new ValueTuple<string, string, string>("AWPer", "deko", Plugin.L("For an AWPer I'd compare the rounds with a first buy and the ones where he has to make do until the economy picks up.", "У AWPer я бы сравнил раунды с первой полноценной закупкой и те, где приходится играть до восстановления экономики.")) : ((kind == "Rookie") ? new ValueTuple<string, string, string>(Plugin.L("Rookie of the Year", "Новичок года"), "Pimp", Plugin.L("The next question for a rookie is whether the same impact survives when opponents start preparing for him specifically.", "Следующий вопрос к новичку — сохранится ли такой вклад, когда соперники начнут готовиться именно к нему.")) : ((kind == "Opener") ? new ValueTuple<string, string, string>("Opener", "launders", Plugin.L("The opening pick matters more when the rest of the team can turn it into space before the defence resets.", "Первый фраг особенно ценен, когда пятёрка успевает забрать пространство до перестройки защиты.")) : ((!(kind == "Closer")) ? new ValueTuple<string, string, string>("Support", "Bleh", Plugin.L("Some of the key work here takes place a second before the duel. Rewatch the supporting flash and the path available for the trade.", "Часть работы видна за секунду до дуэли. Стоит пересмотреть флешку под партнёра и путь, по которому можно было выйти на размен.")) : new ValueTuple<string, string, string>("Closer", "m3wsu", Plugin.L("The best test is the late round: what he does with low time and how well the support utility gives him a playable duel.", "Самое интересное в концовках — как он играет при малом времени и какую дуэль ему оставляют гранаты партнёров."))))))));
		ValueTuple<string, string, string> val2 = val;
		string item = val2.Item1;
		string item2 = val2.Item2;
		string item3 = val2.Item3;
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
		DateTime startGameDate = GlobalValues.StartGameDate;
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
			ArchiveNote("singapore-eligibility", "s1mple", "07.10.2026", Plugin.L("The ruling that opened BC.Game's route to Singapore", "Как BC.Game открыла себе путь на мейджор в Сингапуре"), Plugin.L("Valve allowed the real BC.Game roster with s1mple, Magisk, asap, Senzu and mzinho to qualify through Asia after a regional-assignment question. The ruling changed where the team could qualify. Its results and selection in the current career follow the game's own tournament record.\n\nSource: HLTV, 7 October 2026.", "В реальной сцене Valve разрешила составу BC.Game с s1mple, Magisk, asap, Senzu и mzinho претендовать на приглашение через Азию. Клубу открыли путь через другой регион после вопроса о регионе, за который мог сыграть состав. В этой карьере участие и результаты проверяются по её собственному календарю.\n\nИсточник: HLTV, 7 октября 2026 года."));
		}
	}

	private void ArchiveNote(string key, string subject, string date, string title, string body)
	{
		//IL_0047: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		key = "archive:" + key;
		if (State.CalendarNotes.Add(key))
		{
			string key2 = Enumerable.FirstOrDefault<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)State.Players, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value?.Name != null && p.Value.Name.Equals(subject, (StringComparison)5))).Key;
			CardFigure[] figures = (string.IsNullOrEmpty(key2) ? System.Array.Empty<CardFigure>() : new CardFigure[1]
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
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		if (State.Day < 0 || !State.CoveredTeams.Contains(Club))
		{
			return;
		}
		var enumerator = observed.GetEnumerator();
		try
		{
			string text = default(string);
			PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
			PlayerSnapshot playerSnapshot3 = default(PlayerSnapshot);
			while (enumerator.MoveNext())
			{
				enumerator.Current.Deconstruct(out text, out playerSnapshot);
				string text2 = text;
				PlayerSnapshot playerSnapshot2 = playerSnapshot;
				if (playerSnapshot2.Retired || playerSnapshot2.Team != Club)
				{
					continue;
				}
				previous.TryGetValue(text2, out playerSnapshot3);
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
		}
		finally
		{
			((System.IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		PublishClubActions();
	}

	internal void PublishClubActions()
	{
		if (State.ClubActions.Count == 0)
		{
			return;
		}
		DealNote[] array = Enumerable.ToArray<DealNote>((System.Collections.Generic.IEnumerable<DealNote>)Enumerable.OrderBy<DealNote, int>((System.Collections.Generic.IEnumerable<DealNote>)State.ClubActions.Values, (Func<DealNote, int>)((DealNote d) => d.Day)));
		PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
		foreach (DealNote dealNote in array)
		{
			int num2 = ((dealNote.EffectiveDay > 0) ? Math.Max(dealNote.Day, dealNote.EffectiveDay) : dealNote.Day);
			if (_day - num2 > 3)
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
			int num3 = ((contract != null && contract.IsContract) ? Plugin.DayOf(contract.StartDate) : dealNote.Day);
			string key = $"club-deal:{player.Id}:{dataTeam.Id}:{num3}";
			if (!Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == key)))
			{
				bool flag = dealNote.Loan || !string.IsNullOrEmpty(player.Contract?.LoanParentTeamId);
				bool flag2 = dataTeam.Id == Club;
				string text = RoleName(player.MainRole);
				DataPlayer[] array2 = StartingFive(dataTeam);
				bool flag3 = Enumerable.Any<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id == player.Id));
				State.Players.TryGetValue(player.Id, out playerSnapshot);
				string title = ((flag2 && playerSnapshot?.LoanParent == dataTeam.Id && !flag) ? Plugin.L(player.Nick + " returns from loan to " + dataTeam.Name, player.Nick + " возвращается в " + dataTeam.Name + " из аренды") : (flag ? Plugin.L(dataTeam.Name + " register " + player.Nick + " on loan", dataTeam.Name + " оформляет аренду " + player.Nick) : Plugin.L(player.Nick + " is now registered with " + dataTeam.Name, player.Nick + " теперь в " + dataTeam.Name)));
				string text2 = (flag3 ? Plugin.L($"The new lineup already lists {player.Nick} as a starter. His registered role is {text}.", player.Nick + " уже в основе. Его роль в профиле — " + text + ".") : Plugin.L(player.Nick + " is on the squad list. The current lineup has yet to use him as a starter.", player.Nick + " перешёл в клуб. Место в стартовой пятёрке за ним пока не закреплено."));
				string text3 = (flag2 ? ReadIncoming(dataTeam, player, array2, flag3) : ((dataTeam2 == null) ? "" : RoleFit(player, dataTeam2, null)));
				int num4 = ((flag && player.Contract != null) ? Plugin.DayOf(player.Contract.EndDate) : (-1));
				string text4 = DisplayDate(num4);
				string text5 = ((flag && text4.Length > 0) ? Plugin.L("The active loan is scheduled to end on " + text4 + ".", "По действующему контракту аренда рассчитана до " + text4 + ".") : "");
				List<CardFigure> obj = new List<CardFigure>();
				obj.Add(PlayerFigure(player, text));
				obj.Add(ClubFigure(dataTeam, Plugin.L("Current club", "Текущий клуб")));
				List<CardFigure> val = obj;
				if (dataTeam2 != null)
				{
					val.Insert(1, ClubFigure(dataTeam2, Plugin.L("Previous club", "Предыдущий клуб")));
				}
				Add(new Article(key, _day, Desk.Club, NewsSource.EMTV, title, string.Join("\n\n", Enumerable.Where<string>((System.Collections.Generic.IEnumerable<string>)new string[3] { text2, text5, text3 }, (Func<string, bool>)((string s) => s.Length > 0))), MyClub: true, 6, PendingMail: true, "", "", Outgoing: false, Direct: true, dataTeam.Id, new StoryCard(flag ? Plugin.L("LOAN REGISTERED", "АРЕНДА ОФОРМЛЕНА") : Plugin.L("CLUB REGISTRATION", "ПОПОЛНЕНИЕ СОСТАВА"), player.Nick, (dataTeam2 == null) ? dataTeam.Name : (dataTeam2.Name + " → " + dataTeam.Name), val.ToArray()), "", -1, "HLTV", "record", "", null, new MarketDetails(player.Id, dataTeam2?.Id ?? "", dataTeam.Id, "registered", flag, 0, (num4 > 0) ? num4 : (-1), dealNote.Fee, "HLTV")));
				ManualLogSource logger = Plugin.Logger;
				bool isEnabled;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(44, 2, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("EM Community covered club registration (");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(flag ? "loan" : "contract");
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(", ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(flag2 ? "incoming" : "outgoing");
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(").");
				}
				logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
			State.ClubActions.Remove(dealNote.PlayerId);
			_store.Changed();
		}
	}

	private static string ReadIncoming(DataTeam team, DataPlayer player, DataPlayer[] five, bool starter)
	{
		DataPlayer dataPlayer = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)five, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id != player.Id && IsAwper(p.MainRole)));
		if (!starter && dataPlayer != null && IsAwper(player.MainRole))
		{
			return Plugin.L(dataPlayer.Nick + " currently starts with the AWP. The first official lineup with " + player.Nick + " will tell us how the club splits that role.", $"В нынешней основе с AWP играет {dataPlayer.Nick}. Первый официальный состав с {player.Nick} покажет, как клуб разделит эту роль.");
		}
		if (starter && five.Length > 1)
		{
			string text = string.Join(", ", Enumerable.Select<DataPlayer, string>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)five, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id != player.Id)), (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)));
			return Plugin.L("The players alongside him on the current team sheet: " + text + ".", "В основе вместе с ним играют " + text + ".");
		}
		if (five.Length >= 5)
		{
			return Plugin.L(team.Name + " already have a full five. The question for the first match is who keeps his place.", "У " + team.Name + " уже есть пятёрка. По первой серии станет видно, зайдёт ли новичок в состав и кто уступит место.");
		}
		return Plugin.L(team.Name + " have an open starting slot before the next series.", "У " + team.Name + " остаётся вакансия в основе перед следующей серией.");
	}

	private void CoverClubStaff(IReadOnlyDictionary<string, DataTeam> clubs)
	{
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		if (State.LastStaffReview >= 0 && _day - State.LastStaffReview < 4)
		{
			return;
		}
		State.LastStaffReview = _day;
		Dictionary<string, StaffSnapshot> val = new Dictionary<string, StaffSnapshot>();
		System.Collections.Generic.IEnumerator<KeyValuePair<string, DataTeam>> enumerator = ((System.Collections.Generic.IEnumerable<KeyValuePair<string, DataTeam>>)clubs).GetEnumerator();
		try
		{
			string text = default(string);
			DataTeam dataTeam = default(DataTeam);
			StaffSnapshot staffSnapshot4 = default(StaffSnapshot);
			while (((System.Collections.IEnumerator)enumerator).MoveNext())
			{
				enumerator.Current.Deconstruct(out text, out dataTeam);
				string text2 = text;
				DataTeam dataTeam2 = dataTeam;
				DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, text2);
				StaffSnapshot staffSnapshot = (val[text2] = ((byRoleAndTeam == null) ? new StaffSnapshot("", "") : new StaffSnapshot(byRoleAndTeam.Id, StaffDisplayName(byRoleAndTeam, Plugin.L("Coach", "Тренер")))));
				StaffSnapshot staffSnapshot3 = staffSnapshot;
				if (!State.Coaches.TryGetValue(text2, out staffSnapshot4) || staffSnapshot4.Id == staffSnapshot3.Id)
				{
					continue;
				}
				bool myClub = text2 == Club;
				string title = ((byRoleAndTeam == null) ? Plugin.L(dataTeam2.Name + " are between coaches", dataTeam2.Name + " осталась без тренера") : Plugin.L(staffSnapshot3.Nick + " takes the coaching role at " + dataTeam2.Name, staffSnapshot3.Nick + " возглавил тренерский штаб " + dataTeam2.Name));
				bool num = staffSnapshot4.Id.Length > 0;
				bool flag = byRoleAndTeam != null;
				string text3 = ((!num) ? Plugin.L(staffSnapshot3.Nick + " fills the vacant coaching role.", staffSnapshot3.Nick + " занял вакантную должность.") : ((!flag) ? Plugin.L(staffSnapshot4.Nick + " is no longer registered as coach. The role is currently vacant.", staffSnapshot4.Nick + " больше не указан тренером клуба. На момент публикации должность вакантна.") : Plugin.L(staffSnapshot3.Nick + " replaces " + staffSnapshot4.Nick + " in the club's coaching registration.", $"В {dataTeam2.Name} новым главным тренером стал {staffSnapshot3.Nick}. До него эту должность занимал {staffSnapshot4.Nick}.")));
				var recentSeriesResults = dataTeam2.RecentSeriesResults;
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
				StaffSnapshot staffSnapshot5 = ((byRoleAndTeam != null) ? staffSnapshot3 : staffSnapshot4);
				if (staffSnapshot5.Id.Length > 0)
				{
					val2.Add(new CardFigure(staffSnapshot5.Nick, Plugin.L("Coach", "Тренер"), staffSnapshot5.Id, "coach"));
				}
				val2.Add(ClubFigure(dataTeam2, Plugin.L("Current club", "Клуб")));
				if (num2 >= 3)
				{
					val2.Add(new CardFigure($"{num3}–{num2 - num3}", Plugin.L("Recent series", "Последние серии")));
					text3 += Plugin.L($"\n\nThe team went {num3}–{num2 - num3} in the last {num2} series. Those results were recorded around the appointment and are context for the transition.", $"\n\nРезультат за последние {num2} серий — {num3}–{num2 - num3}. Это контекст смены штаба. О работе нового тренера судить пока рано.");
				}
				text3 += Plugin.L("\n\nThe playing lineup in today's registration: " + Names(dataTeam2.MainSquad) + ". The next useful comparison is the first series under the new staff setup.", "\n\nУ перехода штаба есть точка отсчёта: сейчас за клуб выходят " + Names(dataTeam2.MainSquad) + ". В первой серии под новым тренером будет видно, изменится ли пятёрка.");
				Add(new Article($"coach:{text2}:{_day}", _day, Desk.Lineup, NewsSource.EMTV, title, text3, myClub, 4, PendingMail: false, "", "", Outgoing: false, Direct: false, text2, new StoryCard(Plugin.L("COACHING CHANGE", "ПЕРЕМЕНЫ В ШТАБЕ"), staffSnapshot5.Nick, dataTeam2.Name, val2.ToArray()), "", -1, "", "record"));
			}
		}
		finally
		{
			((System.IDisposable)enumerator)?.Dispose();
		}
		State.Coaches = val;
	}

	internal void ObserveClubReleases(RosterRelease release)
	{
		if (!(release.Club != Club) && release.Starters.Length >= 4)
		{
			DisbandWatch disbandWatch = default(DisbandWatch);
			if (!State.RosterWatches.TryGetValue(Club, out disbandWatch) || _day - disbandWatch.Day > 8)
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
	}

	private void ReportClosures(Dictionary<string, PlayerSnapshot> previous, Dictionary<string, PlayerSnapshot> observed)
	{
		ILookup<string, string> val = Enumerable.ToLookup<KeyValuePair<string, PlayerSnapshot>, string, string>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)previous, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main)), (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Team), (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Key), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
		string[] array = Enumerable.ToArray<string>(Enumerable.Distinct<string>(Enumerable.Concat<string>((System.Collections.Generic.IEnumerable<string>)State.CoveredTeams, (System.Collections.Generic.IEnumerable<string>)State.RosterWatches.Keys)));
		DisbandWatch disbandWatch = default(DisbandWatch);
		PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
		foreach (string id in array)
		{
			DataTeam dataTeam = DataBase<DataTeams, DataTeam>.Get(id);
			if (dataTeam == null)
			{
				continue;
			}
			bool flag = id == Club;
			if (State.RosterWatches.TryGetValue(id, out disbandWatch) && _day - disbandWatch.Day > 8)
			{
				State.RosterWatches.Remove(id);
				_store.Changed();
				disbandWatch = null;
			}
			if (disbandWatch == null)
			{
				string[] array2 = Enumerable.ToArray<string>(Enumerable.Take<string>(val[id], 5));
				if (array2.Length < (dataTeam.IsDisbanded ? 1 : 4))
				{
					continue;
				}
				int num2 = Enumerable.Count<string>((System.Collections.Generic.IEnumerable<string>)array2, (Func<string, bool>)((string player) => observed.TryGetValue(player, out playerSnapshot) && playerSnapshot.Team != id));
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
			ManualLogSource logger = Plugin.Logger;
			bool isEnabled;
			BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(74, 3, out isEnabled);
			if (isEnabled)
			{
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("EM Community covered a roster breakup (");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(array2.Length);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(" departures; inactive=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(isDisbanded);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral("; our club=");
				bepInExInfoLogInterpolatedStringHandler.AppendFormatted(ours);
				bepInExInfoLogInterpolatedStringHandler.AppendLiteral(").");
			}
			logger.LogInfo(bepInExInfoLogInterpolatedStringHandler);
		}
	}

	private bool IsMarketTopicLive(Article article)
	{
		if (article.Market == null)
		{
			return true;
		}
		DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(article.Market.Player);
		if (dataPlayer == null || dataPlayer.Retired)
		{
			return false;
		}
		if (!string.IsNullOrEmpty(article.Market.From))
		{
			return dataPlayer.TeamId == article.Market.From;
		}
		return true;
	}

	private void CommunityReplies()
	{
		//IL_0116: Unknown result type (might be due to invalid IL or missing references)
		//IL_011b: Unknown result type (might be due to invalid IL or missing references)
		//IL_140f: Unknown result type (might be due to invalid IL or missing references)
		//IL_1414: Unknown result type (might be due to invalid IL or missing references)
		//IL_0de9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0dee: Unknown result type (might be due to invalid IL or missing references)
		//IL_0df6: Unknown result type (might be due to invalid IL or missing references)
		//IL_0be5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bea: Unknown result type (might be due to invalid IL or missing references)
		//IL_0bf2: Unknown result type (might be due to invalid IL or missing references)
		if (Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("reaction:", (StringComparison)4) && _day - a.Day >= 0 && _day - a.Day < 3)))
		{
			return;
		}
		Article lastReaction = Enumerable.LastOrDefault<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("reaction:", (StringComparison)4)));
		IOrderedEnumerable<Article> val = Enumerable.ThenByDescending<Article, int>(Enumerable.ThenByDescending<Article, int>(Enumerable.ThenBy<Article, bool>(Enumerable.OrderByDescending<Article, bool>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)delegate(Article a)
		{
			int num5 = _day - a.Day;
			return num5 >= 1 && num5 <= 5 && (a.Key.StartsWith("market:", (StringComparison)4) || a.Key.StartsWith("market-update:", (StringComparison)4) || a.Key.StartsWith("market-close:", (StringComparison)4) || a.Key.StartsWith("winner:", (StringComparison)4) || a.Key.StartsWith("retired:", (StringComparison)4) || a.Key.StartsWith("club-deal:", (StringComparison)4) || a.Key.StartsWith("pause:", (StringComparison)4) || a.Key.StartsWith("rank:", (StringComparison)4) || a.Key.StartsWith("lineup:", (StringComparison)4) || a.Key.StartsWith("scout:", (StringComparison)4) || a.Key.StartsWith("match:", (StringComparison)4) || a.Key.StartsWith("swiss:", (StringComparison)4) || a.Key.StartsWith("form:", (StringComparison)4) || a.Key.StartsWith("coach:", (StringComparison)4) || (a.Key.StartsWith("awards:", (StringComparison)4) && a.Evidence == "record")) && !a.PendingMail;
		}), (Func<Article, bool>)((Article a) => a.Key.StartsWith("club-deal:", (StringComparison)4) || a.Key.StartsWith("pause:", (StringComparison)4))), (Func<Article, bool>)((Article a) => lastReaction != null && a.MyClub == lastReaction.MyClub)), (Func<Article, int>)((Article a) => a.Priority)), (Func<Article, int>)((Article a) => a.Day));
		HashSet<string> completed = new HashSet<string>((IEqualityComparer<string>)(object)StringComparer.Ordinal);
		var enumerator = State.Feed.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				Article current = enumerator.Current;
				if (current.Key.StartsWith("reaction:", (StringComparison)4) || current.Key.StartsWith("market-close:", (StringComparison)4))
				{
					int num = current.Key.IndexOf(':') + 1;
					completed.Add(current.Key.Substring(num));
				}
				else if (current.Key.StartsWith("stream:final:", (StringComparison)4))
				{
					completed.Add("winner:" + current.Key.Substring("stream:final:".Length));
				}
				int num2 = current.Key.IndexOf(":take:", (StringComparison)4);
				if (num2 > 0)
				{
					completed.Add(current.Key.Substring(0, num2));
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		HashSet<string> live = Enumerable.ToHashSet<string>(Enumerable.Select<MarketStory, string>((System.Collections.Generic.IEnumerable<MarketStory>)State.MarketStories, (Func<MarketStory, string>)((MarketStory s) => s.Key)), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
		Article[] array = Enumerable.ToArray<Article>(Enumerable.Take<Article>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)val, (Func<Article, bool>)((Article a) => !string.IsNullOrEmpty(a.ReportTeam) && !completed.Contains(a.Key) && ((!a.Key.StartsWith("market:", (StringComparison)4) && !a.Key.StartsWith("market-update:", (StringComparison)4)) || (live.Contains(TopicKey(a)) && IsMarketTopicLive(a))))), 8));
		bool driveOnly = !string.IsNullOrEmpty(lastReaction?.CommunityAngle);
		Article topic = null;
		DataTeam dataTeam = null;
		Article[] array2 = array;
		foreach (Article article in array2)
		{
			DataTeam dataTeam2 = DataBase<DataTeams, DataTeam>.Get(article.ReportTeam);
			if (dataTeam2 == null)
			{
				continue;
			}
			bool num4 = article.Key.StartsWith("market-close:", (StringComparison)4) || article.Key.StartsWith("form:", (StringComparison)4) || article.Key.StartsWith("coach:", (StringComparison)4) || article.Key.StartsWith("awards:", (StringComparison)4);
			bool flag = article.Key.StartsWith("club-deal:", (StringComparison)4) || article.Key.StartsWith("pause:", (StringComparison)4) || article.Key.StartsWith("retired:", (StringComparison)4) || article.Key.StartsWith("winner:", (StringComparison)4) || article.Key.StartsWith("scout:", (StringComparison)4);
			if (num4)
			{
				if (TryCommunityEdition(article, dataTeam2))
				{
					return;
				}
				continue;
			}
			if (flag)
			{
				if (!TryCommunityEdition(article, dataTeam2, driveOnly: true))
				{
					topic = article;
					dataTeam = dataTeam2;
					break;
				}
			}
			else if (!TryCommunityEdition(article, dataTeam2, driveOnly))
			{
				topic = article;
				dataTeam = dataTeam2;
				break;
			}
			return;
		}
		if (topic == null)
		{
			return;
		}
		string text = dataTeam.Name ?? topic.ReportTeam;
		string text2 = PickContributor(EditorialBeat.Roster, BylineFor(topic), "analyst").Name;
		string text3 = "analyst";
		List<CardFigure> obj = new List<CardFigure>();
		obj.Add(ClubFigure(dataTeam, Plugin.L("Club", "Клуб")));
		List<CardFigure> val2 = obj;
		string label = Plugin.L("TACTICAL NOTES", "РАЗБОР СОСТАВА");
		CardFigure[] array3 = topic.Card?.Figures;
		CardFigure cardFigure = ((array3 != null) ? Enumerable.FirstOrDefault<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array3, (Func<CardFigure, bool>)((CardFigure f) => f != null && f.Kind == "player" && !string.IsNullOrEmpty(f.Id))) : null);
		DataPlayer dataPlayer = ((cardFigure == null) ? null : DataBase<DataPlayers, DataPlayer>.Get(cardFigure.Id));
		string text4;
		Contributor contributor;
		CardFigure[] array6;
		string text14;
		string text15;
		string lens;
		string text7;
		char c;
		if (topic.Key.StartsWith("club-deal:", (StringComparison)4) && dataPlayer != null)
		{
			bool flag2 = IsAwper(dataPlayer.MainRole);
			DataPlayer obj2 = (flag2 ? SpotlightPlayer("deko") : null);
			text2 = obj2?.Id ?? (flag2 ? "deko" : "steel");
			text3 = ((obj2 != null) ? "player" : (flag2 ? "streamer" : "analyst"));
			label = Plugin.L("PLAYER BREAKDOWN", "РАЗБОР ПОДПИСАНИЯ");
			text4 = Plugin.L(dataPlayer.Nick + " at " + text + ": what to look for in the first match", dataPlayer.Nick + " в " + text + ": что будет видно уже в первом матче");
			DataPlayer[] array4 = StartingFive(dataTeam);
			string text5 = string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array4, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)));
			string text6 = (flag2 ? Plugin.L("The first clue is when they can afford the AWP and whether the rifle pair can protect the first buy. One hot map by the newcomer tells less than how they play the rounds before it.", "При первом выходе с AWP интереснее не счёт, а когда команда может дать ему винтовку и кто прикрывает первую закупку. Одна яркая карта не покажет, как пятёрка выстроила обычные раунды до неё.") : Plugin.L("Watch the first contact and the trade. If the same two players are consistently in those positions, the team already has an idea of how to use the signing.", "Посмотрите, с кем он идёт на первый контакт и кто играет на размене. Если одна и та же пара работает так несколько раундов подряд, значит у команды уже есть план, куда встроить новичка."));
			text7 = Plugin.L("The current five is " + text5 + ". " + RecentForm(dataTeam), "Текущая основа — " + text5 + ". " + RecentForm(dataTeam)) + "\n\n" + text6;
			val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
		}
		else if (topic.Key.StartsWith("pause:", (StringComparison)4))
		{
			text2 = "RETAKE NEWS";
			text3 = "media";
			label = Plugin.L("ROSTER BREAKDOWN", "ПОСЛЕ РОСПУСКА СОСТАВА");
			text4 = Plugin.L(text + ": where the former five can go", text + ": что дальше у бывшей пятёрки");
			CardFigure[] array5 = ((array3 != null) ? Enumerable.ToArray<CardFigure>(Enumerable.Where<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array3, (Func<CardFigure, bool>)((CardFigure f) => f != null && f.Kind == "player"))) : null) ?? System.Array.Empty<CardFigure>();
			string text8 = string.Join(", ", Enumerable.Where<string>(Enumerable.Select<CardFigure, string>((System.Collections.Generic.IEnumerable<CardFigure>)array5, (Func<CardFigure, string>)((CardFigure f) => f.Label ?? "")), (Func<string, bool>)((string s) => s.Length > 0)));
			text7 = Plugin.L("We are following the players from the old core: " + text8 + ". The free-agent list is useful here, but the next real update will be a player turning up in a new team's registration.", "Следим за игроками прежней основы: " + text8 + ". По списку свободных агентов видно, кто доступен сейчас. Новый повод вернуться к истории появится, когда кто-то из них присоединится к другому клубу.");
			val2.AddRange((System.Collections.Generic.IEnumerable<CardFigure>)array5);
		}
		else if (topic.Key.StartsWith("market:", (StringComparison)4) || topic.Key.StartsWith("market-update:", (StringComparison)4))
		{
			MarketStory marketStory = Enumerable.FirstOrDefault<MarketStory>((System.Collections.Generic.IEnumerable<MarketStory>)State.MarketStories, (Func<MarketStory, bool>)((MarketStory m) => m.Key == TopicKey(topic)));
			if (dataPlayer == null || dataPlayer.Retired || dataPlayer.TeamId != dataTeam.Id || marketStory == null)
			{
				return;
			}
			DataTeam dataTeam3 = (string.IsNullOrEmpty(marketStory.To) ? null : DataBase<DataTeams, DataTeam>.Get(marketStory.To));
			MarketDetails marketDetails = topic.Market ?? new MarketDetails(marketStory.Player, marketStory.From, marketStory.To, marketStory.Signal, marketStory.Loan, marketStory.Months, marketStory.EffectiveDay, 0, marketStory.Voice);
			(text4, text7, text2, text3, label) = MarketReaction(topic, marketStory, marketDetails, dataPlayer, dataTeam, dataTeam3);
			val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
			if (dataTeam3 != null)
			{
				val2.Add(ClubFigure(dataTeam3, marketDetails.Loan ? Plugin.L("Potential loan club", "Возможный арендатор") : Plugin.L("Club in talks", "Клуб в переговорах")));
			}
		}
		else
		{
			if (topic.Key.StartsWith("match:", (StringComparison)4) && dataPlayer != null)
			{
				contributor = PickContributor(EditorialBeat.Performance, BylineFor(topic));
				text2 = contributor.Name;
				array6 = ((array3 != null) ? Enumerable.ToArray<CardFigure>(Enumerable.Where<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array3, (Func<CardFigure, bool>)((CardFigure f) => f != null && string.IsNullOrEmpty(f.Id)))) : null) ?? System.Array.Empty<CardFigure>();
				text14 = string.Join(" · ", Enumerable.Where<string>(Enumerable.Select<CardFigure, string>((System.Collections.Generic.IEnumerable<CardFigure>)array6, (Func<CardFigure, string>)((CardFigure f) => f.Detail + " " + f.Label)), (Func<string, bool>)((string s) => s.Trim().Length > 0)));
				if (text14.Length == 0)
				{
					return;
				}
				text3 = contributor.Kind;
				lens = contributor.Lens;
				if (lens == null)
				{
					goto IL_0ba2;
				}
				switch (lens.Length)
				{
				case 6:
					break;
				case 5:
					goto IL_0a18;
				case 7:
					goto IL_0a33;
				case 4:
					goto IL_0a80;
				case 9:
					goto IL_0ac2;
				default:
					goto IL_0ba2;
				}
				c = lens[0];
				if (c != 'd')
				{
					if (c != 's' || !(lens == "sample"))
					{
						goto IL_0ba2;
					}
					text15 = Plugin.L("This is a single series. Put it next to the player's next performance before calling it a change in form.", "Пока это одна серия. Я бы сравнил её со следующим выступлением игрока, прежде чем говорить, что он вышел на новый уровень.");
				}
				else
				{
					if (!(lens == "damage"))
					{
						goto IL_0ba2;
					}
					text15 = Plugin.L("I'd start with damage per round. Compare the pressure across the series before drawing a conclusion from the kill totals.", "Я бы начал с урона за раунд. Сначала сравните вклад за всю серию, а потом уже смотрите, кто закончил с большим числом фрагов.");
				}
				goto IL_0bb3;
			}
			if (topic.Key.StartsWith("swiss:", (StringComparison)4) && array3 != null && array3.Length >= 3 && array3[1] != null && array3[2] != null)
			{
				Contributor contributor2 = PickContributor(EditorialBeat.Swiss, BylineFor(topic));
				text2 = contributor2.Name;
				text3 = contributor2.Kind;
				CardFigure cardFigure2 = array3[1];
				CardFigure cardFigure3 = array3[2];
				text15 = cardFigure2.Label;
				lens = ((text15 == "3–2") ? Plugin.L("At 2–2 one series decided the entire stage.", "На 2–2 весь этап решала одна серия.") : ((text15 == "3–0") ? Plugin.L("A clean run leaves preparation time before the next stage.", "Сухой проход оставляет время на подготовку к следующему этапу.") : ((!(text15 == "0–3")) ? Plugin.L("Compare the last opponent with the rest of the stage before judging the run.", "Последнюю серию стоит сравнить с остальными матчами этапа.") : Plugin.L("Three straight losses are a stage-wide problem.", "Три поражения подряд — это история всего этапа."))));
				string previousTake = lens;
				ValueTuple<string, string, string> val3 = SwissVoice(contributor2, text, cardFigure2, cardFigure3, previousTake);
				text4 = val3.Item1;
				text7 = val3.Item2;
				label = val3.Item3;
				val2.Add(cardFigure2);
				val2.Add(cardFigure3);
			}
			else if (topic.Key.StartsWith("scout:", (StringComparison)4) && dataPlayer != null)
			{
				label = Plugin.L("FROM THE COACH", "ЗАМЕТКА ТРЕНЕРА");
				DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, dataTeam.Id);
				string text16 = StaffDisplayName(byRoleAndTeam);
				if (byRoleAndTeam != null && text16.Length > 0)
				{
					text3 = "coach";
					text2 = byRoleAndTeam.Id;
					val2.Insert(0, new CardFigure(text16, Plugin.L("Coach", "Тренер"), byRoleAndTeam.Id, "coach"));
				}
				text4 = Plugin.L(dataPlayer.Nick + " and the available places in " + text, dataPlayer.Nick + " и места в пятёрке " + text);
				text7 = ScoutAngle(dataPlayer, dataTeam, null) + "\n\n" + Plugin.L("Today’s starters are " + Names(dataTeam.MainSquad) + ". Which role would you change?", "Сейчас играют " + Names(dataTeam.MainSquad) + ". Какую роль вы бы пересмотрели первой?");
				val2.Add(PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
			}
			else if (topic.Key.StartsWith("retired:", (StringComparison)4) && dataPlayer != null)
			{
				label = Plugin.L("CAREER RETROSPECTIVE", "ПОСЛЕ УХОДА ИГРОКА");
				text4 = Plugin.L("What " + text + " have left after " + dataPlayer.Nick, "Что осталось у " + text + " после ухода " + dataPlayer.Nick);
				text7 = Plugin.L("The squad sheet now lists " + Names(dataTeam.MainSquad) + ". The next entry to check is who takes over the retired player's responsibilities.", $"Сейчас за клуб играют {Names(dataTeam.MainSquad)}. Теперь стоит следить за тем, кто возьмёт на себя прежнюю роль {dataPlayer.Nick}.");
				val2.Insert(0, PlayerFigure(dataPlayer, Plugin.L("Career closed", "Завершил карьеру")));
			}
			else if (topic.Key.StartsWith("winner:", (StringComparison)4))
			{
				label = Plugin.L("AFTER THE FINAL", "ПОСЛЕ ФИНАЛА");
				text4 = Plugin.L(text + " after the trophy", text + " после трофея");
				text7 = Plugin.L("At the centre of this run is " + Names(dataTeam.MainSquad) + ". The next comparison is whether the same five can carry this result into their next event.", "В стартовой пятёрке сейчас " + Names(dataTeam.MainSquad) + ". Следующий турнир покажет, удастся ли этой же пятёрке удержать планку.");
				if (dataPlayer != null)
				{
					text7 += Plugin.L("\n\nThe game named " + dataPlayer.Nick + " MVP of the event.", "\n\nMVP турнира по данным игры — " + dataPlayer.Nick + ".");
					val2.Insert(0, PlayerFigure(dataPlayer, "MVP"));
				}
			}
			else if (topic.Key.StartsWith("rank:", (StringComparison)4))
			{
				label = Plugin.L("RANKING REVIEW", "РАЗБОР РЕЙТИНГА");
				if (array3 == null || array3.Length == 0)
				{
					return;
				}
				string text17 = string.Join(", ", Enumerable.Select<CardFigure, string>(Enumerable.Take<CardFigure>(Enumerable.Where<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array3, (Func<CardFigure, bool>)((CardFigure f) => f != null)), 3), (Func<CardFigure, string>)((CardFigure f) => f.Detail + " " + f.Label)));
				text4 = Plugin.L(text + " · why the ranking matters", text + " · что значит движение в рейтинге");
				text7 = Plugin.L(topic.Title + " in the latest snapshot. Next week we will see whether the change sticks. Current five: " + Names(dataTeam.MainSquad) + ".", topic.Title + " в последнем срезе. Теперь интересно, удержит ли клуб новую позицию через неделю. Сейчас за клуб выходят " + Names(dataTeam.MainSquad) + ".");
				text7 += Plugin.L("\n\nThe teams to compare at the top: " + text17 + ".", "\n\nДля сравнения, кто занял верхние места в том же срезе: " + text17 + ".");
			}
			else
			{
				if (dataPlayer == null)
				{
					return;
				}
				text2 = "RETAKE NEWS";
				text3 = "media";
				DataPlayer[] array7 = StartingFive(dataTeam);
				DataPlayer dataPlayer2 = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array7, (Func<DataPlayer, bool>)((DataPlayer p) => p.IsIGL));
				DataPlayer dataPlayer3 = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array7, (Func<DataPlayer, bool>)((DataPlayer p) => IsAwper(p.MainRole)));
				text4 = ((dataPlayer2 == null) ? Plugin.L(text + "'s rebuild still has an open question", "Что осталось открытым после замены в " + text) : Plugin.L(dataPlayer2.Nick + " keeps the calls in the updated " + text + " five", dataPlayer2.Nick + " ведёт коллы в обновлённой основе " + text));
				text7 = Plugin.L("The latest five is " + Names(dataTeam.MainSquad) + ".", "В основе сейчас играют " + Names(dataTeam.MainSquad) + ".") + "\n\n" + ((dataPlayer3 == null) ? Plugin.L("There is no designated AWPer in the five. We will check the first match after the change.", "Отдельный вопрос к первой игре после замены: в основе никто не указан как AWPer.") : Plugin.L("The lineup still has a designated AWP: " + dataPlayer3.Nick + ". The next series will show how the change works on the server.", "В пятёрке есть штатный AWPer — " + dataPlayer3.Nick + ". Ближайшая серия покажет, как состав распределит задачи на сервере."));
				val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
			}
		}
		goto IL_13c8;
		IL_0a33:
		c = lens[0];
		if (c != 'c')
		{
			if (c != 'r' || !(lens == "results"))
			{
				goto IL_0ba2;
			}
			text15 = Plugin.L("Put the individual line next to the maps. A close series and a blowout can produce very different team stories.", "Сопоставьте индивидуальную строку со счётом карт. Близкая серия и разгром оставляют совсем разные вопросы к команде.");
		}
		else
		{
			if (!(lens == "calling"))
			{
				goto IL_0ba2;
			}
			text15 = Plugin.L("For a captain the test is whether the five can repeat the same result on a different map.", "Для капитана проверка простая: сможет ли пятёрка повторить эту игру на другой карте.");
		}
		goto IL_0bb3;
		IL_0ac2:
		if (!(lens == "broadcast"))
		{
			goto IL_0ba2;
		}
		text15 = Plugin.L("I would look at the deciding map first and compare the result with the split after the opener.", "Разобрал бы сначала решающую карту и сравнил её с тем, как началась серия.");
		goto IL_0bb3;
		IL_13c8:
		if (text3 == "player" && text2.Equals("chopper", (StringComparison)5))
		{
			KeyValuePair<string, PlayerSnapshot> val4 = Enumerable.FirstOrDefault<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)State.Players, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value?.Name != null && p.Value.Name.Equals("chopper", (StringComparison)5)));
			if (val4.Key != null)
			{
				text2 = val4.Key;
			}
			else
			{
				text3 = "streamer";
			}
		}
		PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
		string byline = ((text3 == "coach") ? StaffDisplayName(DataBase<DataStaffs, DataStaff>.Get(text2), text2) : ((!(text3 == "player")) ? text2 : (State.Players.TryGetValue(text2, out playerSnapshot) ? playerSnapshot.Name : (DataBase<DataPlayers, DataPlayer>.Get(text2)?.Nick ?? text2))));
		string title = Enumerable.FirstOrDefault<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)val2, (Func<CardFigure, bool>)((CardFigure f) => f.Kind == "player"))?.Label ?? text;
		string text18 = topic.Title ?? "";
		string[] quoteParts = (text7 ?? "").Split(new string[1] { "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
		string fallbackQuote = (quoteParts.Length >= 2) ? quoteParts[quoteParts.Length - 1].Trim() : (text7 ?? "").Trim();
		Add(new Article("reaction:" + topic.Key, _day, Desk.Community, NewsSource.EMTV, text4, text7 + "\n\n" + Plugin.L("Related story: «" + text18 + "».", "К новости «" + text18 + "»."), topic.MyClub, 3, PendingMail: true, text3, text2, Outgoing: false, Direct: false, dataTeam.Id, new StoryCard(label, title, text4, val2.ToArray()), TopicKey(topic), -1, byline, "opinion", topic.TournamentId ?? "", null, null, "", null, null, fallbackQuote));
		return;
		IL_0a18:
		c = lens[0];
		if (c != 'r')
		{
			if (c != 's' || !(lens == "scene"))
			{
				goto IL_0ba2;
			}
			text15 = Plugin.L("The team score makes a good lead, but check which players actually converted their rounds.", "Счёт хорош для заголовка, но в таблице видно, у кого реально получались результативные раунды.");
		}
		else
		{
			if (!(lens == "roles"))
			{
				goto IL_0ba2;
			}
			text15 = Plugin.L("I would read the numbers beside the player's role. A rifler and a dedicated AWPer rarely get the same situations.", "Я бы смотрел на цифры рядом с ролью игрока. У Rifler и AWPer редко одинаковые задачи на карте.");
		}
		goto IL_0bb3;
		IL_0ba2:
		text15 = Plugin.L("The number on the scoreboard jumps out. If I watched one map back, I'd start with the closest one and ask which side actually finished the job.", "Цифры в глаза бросаются сразу. Если пересматривать одну карту, я бы взял самую близкую по счёту. Там интереснее всего, кто дожал концовку.");
		goto IL_0bb3;
		IL_0bb3:
		string defaultTake = text15;
		string verifiedStats = dataPlayer.Nick + " · " + text14 + ".";
		ValueTuple<string, string, string> val5 = SeriesVoice(contributor, topic, dataPlayer.Nick, verifiedStats, defaultTake);
		text4 = val5.Item1;
		text7 = val5.Item2;
		label = val5.Item3;
		if (TryCarry(topic.BoxScore, out var lead, out var share, out var gap))
		{
			val2.Insert(0, new CardFigure(lead.Name, $"{share}%", lead.Id));
			val2.Add(new CardFigure($"+{gap}", Plugin.L("Kills over next teammate", "Фрагов отрыва")));
		}
		else
		{
			val2.Insert(0, PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
			val2.AddRange(Enumerable.Take<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)array6, 2));
		}
		goto IL_13c8;
		IL_0a80:
		if (!(lens == "maps"))
		{
			goto IL_0ba2;
		}
		text15 = Plugin.L("The number that still matters for the team is the map score. Look at the recorded map split and ask where the performance actually converted into a win.", "Для команды по-прежнему важен счёт по картам. По разбивке серии видно, где личные цифры удалось превратить в победу, а где очков не хватило.");
		goto IL_0bb3;
	}

	private DataPlayer SceneCaptain(DataTeam team, DataTeam buyer)
	{
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0083: Unknown result type (might be due to invalid IL or missing references)
		KeyValuePair<string, PlayerSnapshot>[] array = Enumerable.ToArray<KeyValuePair<string, PlayerSnapshot>>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)State.Players, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value != null && p.Value.Captain && !string.Equals(p.Value.Name, "chopper", (StringComparison)5) && p.Value.Team != Club && p.Value.Team != team.Id && p.Value.Team != buyer?.Id && !p.Value.Retired && CoreRegion(p.Value.Team, team.Country))));
		if (array.Length == 0)
		{
			return null;
		}
		return DataBase<DataPlayers, DataPlayer>.Get(Enumerable.First<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)Enumerable.ThenBy<KeyValuePair<string, PlayerSnapshot>, string>(Enumerable.OrderBy<KeyValuePair<string, PlayerSnapshot>, int>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)array, (Func<KeyValuePair<string, PlayerSnapshot>, int>)((KeyValuePair<string, PlayerSnapshot> p) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.SenderId == p.Key && _day - a.Day < 30)))), (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Name ?? ""), (IComparer<string>)(object)StringComparer.OrdinalIgnoreCase)).Key);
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
		if (Enumerable.Contains<string>((System.Collections.Generic.IEnumerable<string>)array, text))
		{
			return Enumerable.Contains<string>((System.Collections.Generic.IEnumerable<string>)array, country);
		}
		return false;
	}

	private Contributor PickContributor(EditorialBeat beat, string exclude = null, string kind = null)
	{
		Dictionary<string, ValueTuple<int, int>> recent = Enumerable.ToDictionary<IGrouping<string, Article>, string, ValueTuple<int, int>>(Enumerable.GroupBy<Article, string>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => _day - a.Day >= 0 && _day - a.Day <= 45)), (Func<Article, string>)((Article a) => a.SenderId ?? "")), (Func<IGrouping<string, Article>, string>)((IGrouping<string, Article> g) => g.Key), (Func<IGrouping<string, Article>, ValueTuple<int, int>>)((IGrouping<string, Article> g) => new ValueTuple<int, int>(Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)g), Enumerable.Max<Article>((System.Collections.Generic.IEnumerable<Article>)g, (Func<Article, int>)((Article a) => a.Day)))));
		ValueTuple<int, int> val = default(ValueTuple<int, int>);
		Contributor contributor = Enumerable.FirstOrDefault<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Enumerable.ThenBy<Contributor, int>(Enumerable.OrderBy<Contributor, int>(Enumerable.Where<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)((Contributor c) => c.Name != exclude && (kind == null || c.Kind == kind) && Enumerable.Contains<EditorialBeat>((System.Collections.Generic.IEnumerable<EditorialBeat>)c.Beats, beat))), (Func<Contributor, int>)((Contributor c) => recent.TryGetValue(c.Name, out val) ? val.Item1 : 0)), (Func<Contributor, int>)((Contributor c) => (!recent.TryGetValue(c.Name, out val)) ? (-1) : val.Item2)));
		if (contributor != null)
		{
			return contributor;
		}
		return Enumerable.FirstOrDefault<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)((Contributor c) => (kind == null || c.Kind == kind) && Enumerable.Contains<EditorialBeat>((System.Collections.Generic.IEnumerable<EditorialBeat>)c.Beats, beat))) ?? Enumerable.FirstOrDefault<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)Contributors, (Func<Contributor, bool>)((Contributor c) => kind == null || c.Kind == kind)) ?? Contributors[0];
	}

	private static string RoleName(PlayerMainRole role)
	{
		bool flag = (role & PlayerMainRole.AWPer) != 0;
		bool flag2 = (role & PlayerMainRole.Rifler) != 0;
		if (flag && flag2)
		{
			return "AWPer / Rifler";
		}
		if (flag)
		{
			return "AWPer";
		}
		if (flag2)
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
		if (day <= 0 || day >= System.DateTime.MaxValue.Ticks / 864000000000L)
		{
			return "";
		}
		return new System.DateTime(day * 864000000000L).ToString("dd.MM.yyyy");
	}

	private static DataPlayer[] StartingFive(DataTeam club)
	{
		return Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>(Enumerable.Select<string, DataPlayer>((System.Collections.Generic.IEnumerable<string>)Ids(club?.MainSquad), (Func<string, DataPlayer>)DataBase<DataPlayers, DataPlayer>.Get), (Func<DataPlayer, bool>)((DataPlayer p) => p != null)));
	}

	private static string RoleFit(DataPlayer player, DataTeam origin, DataTeam buyer)
	{
		DataPlayer[] array = StartingFive(buyer ?? origin);
		DataPlayer[] array2 = Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id != player.Id)));
		DataPlayer dataPlayer = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer p) => p.IsIGL));
		DataPlayer dataPlayer2 = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer p) => IsAwper(p.MainRole)));
		if (buyer == null)
		{
			if (!Enumerable.Any<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id == player.Id)))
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
			return Plugin.L($"{dataPlayer.Nick} is the current IGL at {buyer.Name}. {player.Nick}'s history as a caller makes the first lineup worth checking: captaincy does not travel with the deal.", $"За коллы в {buyer.Name} сейчас отвечает {dataPlayer.Nick}. У {player.Nick} тоже есть опыт IGL. По первой пятёрке станет ясно, кто играет и кому доверили коллы.");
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
		string text = DisplayDate(market.EffectiveDay);
		if (text.Length > 0)
		{
			val.Add((market.Status == "registered") ? Plugin.L("Scheduled end: " + text + ".", "Дата окончания по контракту — " + text + ".") : Plugin.L("Effective date in the agreement: " + text + ".", "Дата начала по соглашению — " + text + "."));
		}
		if (market.Fee > 0)
		{
			val.Add(market.Loan ? Plugin.L($"Listed loan fee: {market.Fee:N0}.", $"Сумма за аренду по соглашению — {market.Fee:N0}.") : Plugin.L($"Listed transfer fee: {market.Fee:N0}.", $"Сумма трансфера по соглашению — {market.Fee:N0}."));
		}
		return string.Join(" ", (System.Collections.Generic.IEnumerable<string>)val);
	}

	private string MarketAnalysis(DataPlayer player, DataTeam origin, DataTeam buyer, DataTeam rival, string format, string voice, MarketDetails market, string facts)
	{
		string terms = ContractTerms(market);
		var list = buyer?.RecentSeriesResults;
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
		string text = ((num >= 3) ? Plugin.L($"{buyer.Name} are {num2}–{num - num2} in their last {num} series.", $"У {buyer.Name} баланс {num2}–{num - num2} за последние {num} серий.") : "");
		string text2 = RoleFit(player, origin, null);
		string otherSide = ((format == "loan-agreed" || format == "loan" || format == "loan-listed") ? Plugin.L("The parent contract stays with " + origin.Name + ". A permanent signing would take a new agreement.", "Основной контракт остаётся у " + origin.Name + ". Для полноценного трансфера клубам понадобится отдельная сделка.") : ((format == "race" && rival != null) ? RoleFit(player, origin, rival) : ((format == "listed") ? EditorialStatus(player, origin) : ((format == "agreed") ? text2 : ((buyer == null) ? "" : text)))));
		return MarketLedger(voice, facts, fit, terms, otherSide, text);
	}

	private void RunHistoricalMarket()
	{
		if (!Plugin.HistoricalMarket)
		{
			return;
		}
		DateTime startGameDate = GlobalValues.StartGameDate;
		DateTime currentDate = GlobalValues.CurrentDate;
		if (startGameDate.Year != 2026 || startGameDate.Month != 1 || startGameDate.Day != 1 || currentDate.Year != 2026)
		{
			return;
		}
		HistoricalMove[] faZeTimeline = FaZeTimeline;
		foreach (HistoricalMove historicalMove in faZeTimeline)
		{
			if (!State.ScenarioMoves.ContainsKey(historicalMove.Key))
			{
				int num = (int)(new System.DateTime(2026, historicalMove.Month, historicalMove.Day).Ticks / 864000000000L);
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

	private void TryHistoricalMove(HistoricalMove move, DateTime date)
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
		}
		else
		{
			if (dataTeam.IsDisbanded || dataTeam.IsAcademy)
			{
				return;
			}
			var fullSquad = dataTeam.FullSquad;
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
			bool isEnabled;
			try
			{
				if (!AiDealSettlement.TryPriceAiPurchaseOrLoan(dataTeam, dataPlayer, dataTeam2, out useLoan, out loanDuration, out fee, out var _) || useLoan != move.Loan || fee < 0 || fee > dataTeam.TransferBudget)
				{
					return;
				}
				AiDealSettlement.ApplyAIDeal(dataTeam, dataTeam2, dataPlayer, fee, useLoan, loanDuration);
			}
			catch (System.Exception ex)
			{
				ManualLogSource logger = Plugin.Logger;
				BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(35, 2, out isEnabled);
				if (isEnabled)
				{
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral("EM Community historical transfer ");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(move.Key);
					bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": ");
					bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.GetBaseException().Message);
				}
				logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
				return;
			}
			if (!(dataPlayer.TeamId != dataTeam.Id))
			{
				MarkCompleted(move);
				string nick = dataPlayer.Nick;
				string text = dataTeam2?.Name ?? Plugin.L("Free agency", "Свободные агенты");
				string title = (useLoan ? Plugin.L(dataTeam.Name + " brings in " + nick + " on loan", dataTeam.Name + " арендует " + nick) : Plugin.L(dataTeam.Name + " signs " + nick, dataTeam.Name + " подписывает " + nick));
				string text2 = Plugin.L($"{nick} is registered at {dataTeam.Name} in this career. Previous registration: {text}.", $"{nick} зарегистрирован в {dataTeam.Name} в этой карьере. Прежний клуб — {text}.");
				int num = ((useLoan && dataPlayer.Contract != null) ? Plugin.DayOf(dataPlayer.Contract.EndDate) : (-1));
				string text3 = DisplayDate(num);
				if (useLoan && text3.Length > 0)
				{
					text2 += Plugin.L($"\n\nThe current contract is a loan from {text}, due to end on {text3}.", $"\n\nДействующий контракт — аренда из {text}. По соглашению она заканчивается {text3}.");
				}
				List<CardFigure> obj = new List<CardFigure>();
				obj.Add(PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
				obj.Add(ClubFigure(dataTeam, Plugin.L("Current club", "Текущий клуб")));
				List<CardFigure> val = obj;
				if (dataTeam2 != null)
				{
					val.Insert(1, ClubFigure(dataTeam2, Plugin.L("Previous club", "Прежний клуб")));
				}
				Add(new Article("historical-move:" + move.Key, _day, Desk.Community, NewsSource.EMTV, title, text2, MyClub: false, 6, PendingMail: true, "", "", Outgoing: false, Direct: false, dataTeam.Id, new StoryCard(useLoan ? Plugin.L("LOAN REGISTERED", "АРЕНДА ОФОРМЛЕНА") : Plugin.L("TRANSFER REGISTERED", "ТРАНСФЕР ОФОРМЛЕН"), nick, text + " → " + dataTeam.Name, val.ToArray()), "", -1, "HLTV", "record", "", null, new MarketDetails(dataPlayer.Id, dataTeam2?.Id ?? "", dataTeam.Id, "registered", useLoan, useLoan ? loanDuration : 0, (num > 0) ? num : (-1), fee, "HLTV")));
				ManualLogSource logger2 = Plugin.Logger;
				BepInExInfoLogInterpolatedStringHandler bepInExInfoLogInterpolatedStringHandler = new BepInExInfoLogInterpolatedStringHandler(48, 1, out isEnabled);
				if (isEnabled)
				{
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral("EM Community native historical move confirmed: ");
					bepInExInfoLogInterpolatedStringHandler.AppendFormatted(move.Key);
					bepInExInfoLogInterpolatedStringHandler.AppendLiteral(".");
				}
				logger2.LogInfo(bepInExInfoLogInterpolatedStringHandler);
			}
		}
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
		var list = DataBase<DataTeams, DataTeam>.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataTeam>>();
		if (list != null)
		{
			for (int j = 0; j < list.Count; j++)
			{
				DataTeam dataTeam2 = list[j];
				if (MatchesClubName(dataTeam2, name))
				{
					return dataTeam2;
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
		if (!team.Name.Equals(name, (StringComparison)5) && !team.Name.StartsWith(name + " ", (StringComparison)5) && !team.Name.EndsWith(" " + name, (StringComparison)5))
		{
			return team.Name.Contains(" " + name + " ", (StringComparison)5);
		}
		return true;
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
		bool flag = candidate.TeamId == Club;
		bool flag2 = current.TeamId == Club;
		if (flag != flag2)
		{
			return flag;
		}
		if (candidate.WantsTransfer != current.WantsTransfer)
		{
			return candidate.WantsTransfer;
		}
		return false;
	}

	private void CoverMarket(IReadOnlyDictionary<string, DataTeam> teams, HashSet<string> tracked)
	{
		//IL_1297: Unknown result type (might be due to invalid IL or missing references)
		//IL_129c: Unknown result type (might be due to invalid IL or missing references)
		//IL_1777: Unknown result type (might be due to invalid IL or missing references)
		//IL_1779: Unknown result type (might be due to invalid IL or missing references)
		//IL_12f1: Unknown result type (might be due to invalid IL or missing references)
		//IL_12f6: Unknown result type (might be due to invalid IL or missing references)
		//IL_1401: Unknown result type (might be due to invalid IL or missing references)
		//IL_1406: Unknown result type (might be due to invalid IL or missing references)
		//IL_1473: Unknown result type (might be due to invalid IL or missing references)
		//IL_1478: Unknown result type (might be due to invalid IL or missing references)
		//IL_15fa: Unknown result type (might be due to invalid IL or missing references)
		//IL_15ff: Unknown result type (might be due to invalid IL or missing references)
		//IL_166c: Unknown result type (might be due to invalid IL or missing references)
		//IL_1671: Unknown result type (might be due to invalid IL or missing references)
		//IL_1770: Unknown result type (might be due to invalid IL or missing references)
		//IL_1775: Unknown result type (might be due to invalid IL or missing references)
		if (State.LastMarketPost == _day || (State.LastMarketPost >= 0 && _day - State.LastMarketPost < 2))
		{
			return;
		}
		List<MarketLead> val = ReadOffers(teams, tracked);
		ILookup<string, MarketLead> val2 = Enumerable.ToLookup<MarketLead, string>((System.Collections.Generic.IEnumerable<MarketLead>)val, (Func<MarketLead, string>)((MarketLead o) => o.Player.Id), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
		MarketStory[] array = Enumerable.ToArray<MarketStory>((System.Collections.Generic.IEnumerable<MarketStory>)Enumerable.OrderBy<MarketStory, int>((System.Collections.Generic.IEnumerable<MarketStory>)State.MarketStories, (Func<MarketStory, int>)((MarketStory s) => s.Opened)));
		DealNote dealNote = default(DealNote);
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
			string text = DisplayDate(story.Opened);
			string text2 = Plugin.L($"The initial report by {story.Voice} appeared {_day - story.Opened} days ago.", (text.Length > 0) ? $"Первым о сделке сообщил {story.Voice} ({text})." : ("Первым о сделке сообщил " + story.Voice + "."));
			string text3 = (flag ? ((dataTeam2.Id == story.To || story.To.Length == 0) ? Plugin.L(dataTeam.Name + " → " + dataTeam2.Name + ". The new registration is in the career database.", dataTeam.Name + " → " + dataTeam2.Name + ". Игрок уже в новом составе.") : Plugin.L($"The first lead was {TeamName(story.To)}. The signed player is now registered with {dataTeam2.Name}.", $"В первом сообщении фигурировала {TeamName(story.To)}. По факту игрок зарегистрирован за {dataTeam2.Name}.")) : (flag2 ? Plugin.L(dataTeam.Name + " and " + dataPlayer.Nick + " are now working under a new contract. The player is still in the club's registration.", dataTeam.Name + " сохранила " + dataPlayer.Nick + ". В карьере уже зарегистрирован новый контракт с прежним клубом.") : (dataPlayer.Retired ? Plugin.L("The player has retired.", "Игрок завершил карьеру.") : ((dataTeam2 == null) ? Plugin.L("Their current registration is free agency. No new club is confirmed.", "Сейчас у игрока статус свободного агента. Нового клуба пока нет.") : Plugin.L("The player remains with " + dataTeam.Name + ".", "Игрок по-прежнему числится в " + dataTeam.Name + ".")))));
			if (flag3)
			{
				text3 = Plugin.L($"{dataPlayer.Nick} can now play for {dataTeam2.Name} under the loan. {dataTeam.Name} retains the parent contract.", $"{dataPlayer.Nick} уже может играть за {dataTeam2.Name} на правах аренды. Основной контракт остаётся у {dataTeam.Name}.");
			}
			if (!flag2 && story.To.Length > 0 && !flag && !dataPlayer.Retired && Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == story.Key)))
			{
				text3 += Plugin.L(" The reported destination was " + TeamName(story.To) + ". There is no recorded signing with that club.", " В первом сообщении фигурировала " + TeamName(story.To) + ". Подписания с этим клубом в реестре нет.");
			}
			int num3 = ((flag3 && dataPlayer.Contract != null) ? Plugin.DayOf(dataPlayer.Contract.EndDate) : (-1));
			string text4 = DisplayDate(num3);
			if (flag)
			{
				if (flag3)
				{
					if (text4.Length > 0)
					{
						text3 = text3 + "\n\n" + Plugin.L("Scheduled end: " + text4 + ".", "По контракту аренда заканчивается " + text4 + ".");
					}
				}
				else
				{
					text3 = text3 + "\n\n" + Plugin.L($"The new active five for {dataTeam2.Name}: {Names(dataTeam2.MainSquad)}.", $"Текущая стартовая пятёрка {dataTeam2.Name}: {Names(dataTeam2.MainSquad)}.");
				}
			}
			else if (!dataPlayer.Retired && dataTeam2 != null)
			{
				text3 = text3 + "\n\n" + EditorialStatus(dataPlayer, dataTeam2);
			}
			int num4 = ((flag && State.Deals.TryGetValue(story.Player, out dealNote) && dealNote.To == dataTeam2.Id && dealNote.From == dataTeam.Id) ? dealNote.Fee : 0);
			if (num4 > 0)
			{
				text3 += Plugin.L($"\n\nFee recorded by the game: {num4:N0}.", $"\n\nВ протоколе сделки указана сумма {num4:N0}.");
			}
			List<CardFigure> obj = new List<CardFigure>();
			obj.Add(PlayerFigure(dataPlayer, RoleName(dataPlayer.MainRole)));
			obj.Add(ClubFigure(dataTeam, Plugin.L("Original club", "Исходный клуб")));
			List<CardFigure> val3 = obj;
			if (flag)
			{
				val3.Add(ClubFigure(dataTeam2, flag3 ? Plugin.L("Loan club", "Арендатор") : Plugin.L("Current club", "Текущий клуб")));
			}
			string text5 = (flag ? "registered" : (flag2 ? "renewed" : (dataPlayer.Retired ? "retired" : ((dataTeam2 == null) ? "free-agent" : "closed"))));
			Add(new Article("market-close:" + story.Key, _day, Desk.Community, (flag || flag2) ? NewsSource.EMTV : NewsSource.CS2News, title, text2 + "\n\n" + text3, dataTeam.Id == Club || dataTeam2?.Id == Club, 4, PendingMail: true, "", "", Outgoing: false, Direct: false, dataTeam2?.Id ?? dataTeam.Id, new StoryCard(label, dataPlayer.Nick, flag ? (dataTeam.Name + " → " + dataTeam2.Name) : dataTeam.Name, val3.ToArray()), story.Key, -1, (flag || flag2) ? "HLTV" : "CS2 News", (flag || flag2 || dataPlayer.Retired || dataTeam2 == null) ? "record" : "closed", "", null, new MarketDetails(dataPlayer.Id, dataTeam.Id, flag ? dataTeam2.Id : ((text5 == "closed") ? story.To : ""), text5, flag3 || (!flag && story.Loan), story.Months, (num3 > 0) ? num3 : (-1), num4, story.Voice)));
			State.MarketStories.Remove(story);
			State.LastMarketPost = _day;
			return;
		}
		if (State.LastMarketPost >= 0 && _day - State.LastMarketPost < 3)
		{
			return;
		}
		MarketLead[] array3 = Enumerable.FirstOrDefault<MarketLead[]>((System.Collections.Generic.IEnumerable<MarketLead[]>)Enumerable.ThenBy<MarketLead[], string>(Enumerable.ThenByDescending<MarketLead[], int>(Enumerable.ThenByDescending<MarketLead[], bool>(Enumerable.ThenByDescending<MarketLead[], bool>(Enumerable.OrderByDescending<MarketLead[], bool>(Enumerable.Select<IGrouping<string, MarketLead>, MarketLead[]>(Enumerable.Where<IGrouping<string, MarketLead>>(Enumerable.GroupBy<MarketLead, string>((System.Collections.Generic.IEnumerable<MarketLead>)val, (Func<MarketLead, string>)((MarketLead o) => o.Player.Id)), (Func<IGrouping<string, MarketLead>, bool>)([CompilerGenerated] (IGrouping<string, MarketLead> g) => CanOpen(g.Key))), (Func<IGrouping<string, MarketLead>, MarketLead[]>)LatestLeads), (Func<MarketLead[], bool>)([CompilerGenerated] (MarketLead[] g) => g[0].Player.TeamId == Club || Enumerable.Any<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)g, (Func<MarketLead, bool>)([CompilerGenerated] (MarketLead o) => o.Buyer.Id == Club)))), (Func<MarketLead[], bool>)((MarketLead[] g) => Enumerable.Any<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)g, (Func<MarketLead, bool>)((MarketLead o) => o.Stage == "agreed")))), (Func<MarketLead[], bool>)((MarketLead[] g) => g.Length > 1)), (Func<MarketLead[], int>)((MarketLead[] g) => g[0].Round)), (Func<MarketLead[], string>)((MarketLead[] g) => g[0].Player.Nick), (IComparer<string>)(object)StringComparer.OrdinalIgnoreCase)) ?? System.Array.Empty<MarketLead>();
		MarketLead marketLead = Enumerable.FirstOrDefault<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)array3);
		DataPlayer dataPlayer2 = marketLead?.Player;
		DataTeam dataTeam3 = marketLead?.Buyer;
		string text6 = marketLead?.Stage;
		if (dataPlayer2 == null)
		{
			var userIdsFromPriceList = DataOffers.GetUserIdsFromPriceList();
			int num5 = 0;
			while (userIdsFromPriceList != null && num5 < userIdsFromPriceList.Count)
			{
				string text7 = userIdsFromPriceList[num5];
				if (tracked.Contains(text7) && CanOpen(text7))
				{
					DataPlayer dataPlayer3 = DataBase<DataPlayers, DataPlayer>.Get(text7);
					if (dataPlayer3 != null && !dataPlayer3.Retired && !string.IsNullOrEmpty(dataPlayer3.TeamId) && teams.ContainsKey(dataPlayer3.TeamId) && IsBetterPricelistCandidate(dataPlayer2, dataPlayer3))
					{
						dataPlayer2 = dataPlayer3;
					}
				}
				num5++;
			}
			text6 = "listed";
		}
		DataTeam dataTeam4 = default(DataTeam);
		if (dataPlayer2 != null && teams.TryGetValue(dataPlayer2.TeamId, out dataTeam4))
		{
			DataTeam dataTeam5 = ((text6 != "agreed" && array3.Length > 1) ? array3[1].Buyer : null);
			bool flag4 = marketLead?.Loan ?? DataOffers.IsPricelistLoanListing(dataPlayer2.Id);
			int months = marketLead?.Months ?? 0;
			if (marketLead == null && flag4)
			{
				DataOffers.TryGetPricelistLoanDuration(dataPlayer2.Id, out months);
			}
			string text8 = ((!(text6 == "agreed")) ? ((text6 == "listed" && flag4) ? "loan-listed" : (flag4 ? "loan" : ((dataTeam5 != null) ? "race" : text6))) : (flag4 ? "loan-agreed" : "agreed"));
			string text9 = PickMarketVoice(text8, dataTeam4, dataTeam3);
			string text10 = $"market:{dataPlayer2.Id}:{_day}";
			string text11 = ((text8 == "loan-agreed") ? Plugin.L("LOAN AGREED", "АРЕНДА СОГЛАСОВАНА") : ((text8 == "loan-listed") ? Plugin.L("AVAILABLE ON LOAN", "ДОСТУПЕН В АРЕНДУ") : ((text8 == "agreed") ? Plugin.L("TRANSFER AGREED", "ТРАНСФЕР СОГЛАСОВАН") : ((text8 == "race") ? Plugin.L("Two suitors", "ДВА ПРЕТЕНДЕНТА") : ((text8 == "loan") ? Plugin.L("Loan watch", "ПЕРЕГОВОРЫ ОБ АРЕНДЕ") : ((!(text8 == "listed")) ? Plugin.L("Source report", "Инсайд") : Plugin.L("Transfer list", "На трансферном листе")))))));
			string label2 = text11;
			ValueTuple<string, string> val4 = ((text8 == "loan-agreed") ? new ValueTuple<string, string>(Plugin.L(dataTeam3.Name + " agree a loan for " + dataPlayer2.Nick, dataTeam3.Name + " договорилась об аренде " + dataPlayer2.Nick), Plugin.L(dataTeam4.Name + " and " + dataTeam3.Name + " have agreed a temporary move. The agreement is awaiting the start date.", $"{dataTeam4.Name} отдаёт {dataPlayer2.Nick} в аренду в {dataTeam3.Name}. Условия согласованы, игрок пока остаётся в {dataTeam4.Name}.")) : ((text8 == "loan-listed") ? new ValueTuple<string, string>(Plugin.L(dataTeam4.Name + " makes " + dataPlayer2.Nick + " available on loan", dataTeam4.Name + " готова отдать " + dataPlayer2.Nick + " в аренду"), Plugin.L("The club has listed the player for a temporary move. The market lists no active bidder.", "Клуб указал аренду в трансферном листе. Открытых переговоров с конкретной командой пока нет.")) : ((text8 == "race") ? new ValueTuple<string, string>(Plugin.L("Two clubs have moved for " + dataPlayer2.Nick, "Два клуба вышли на " + dataPlayer2.Nick), Plugin.L($"{dataTeam3.Name} and {dataTeam5.Name} both have active approaches to {dataTeam4.Name}. The player is still registered with {dataTeam4.Name}.", $"{dataTeam3.Name} и {dataTeam5.Name} параллельно ведут переговоры с {dataTeam4.Name}. Игрок пока остаётся в своём клубе.")) : ((text8 == "loan") ? new ValueTuple<string, string>(Plugin.L(dataTeam3.Name + " pursues a loan for " + dataPlayer2.Nick, dataTeam3.Name + " обсуждает аренду " + dataPlayer2.Nick), Plugin.L("The file lists a loan from " + dataTeam4.Name + ", which would leave the parent contract in place. No new registration yet.", "В сделке с " + dataTeam4.Name + " фигурирует аренда. Основной контракт останется у клуба, пока аренда действует.")) : ((text8 == "agreed") ? new ValueTuple<string, string>(Plugin.L($"{dataTeam4.Name} and {dataTeam3.Name} agree {dataPlayer2.Nick} deal", $"{dataTeam4.Name} и {dataTeam3.Name} договорились о переходе {dataPlayer2.Nick}"), Plugin.L($"The clubs have agreed the move. {dataPlayer2.Nick} will appear in the new roster once the registration is updated. For now the player still represents {dataTeam4.Name}.", $"Клубы согласовали сделку. Пока {dataPlayer2.Nick} остаётся в {dataTeam4.Name}. Игрок присоединится к {dataTeam3.Name}, когда сделка вступит в силу.")) : ((!(text8 == "listed")) ? new ValueTuple<string, string>(Plugin.L(dataTeam3.Name + " makes an approach for " + dataPlayer2.Nick, dataTeam3.Name + " вышла на " + dataPlayer2.Nick), Plugin.L($"{dataTeam4.Name} and {dataTeam3.Name} are in talks. The current roster still lists the player with {dataTeam4.Name}.", $"{dataTeam4.Name} и {dataTeam3.Name} ведут переговоры. Игрок пока остаётся в {dataTeam4.Name}.")) : new ValueTuple<string, string>(Plugin.L(dataPlayer2.Nick + " is on the market", dataPlayer2.Nick + " выставлен на трансфер"), Plugin.L(dataTeam4.Name + " listed " + dataPlayer2.Nick + ". There is no confirmed buyer in the current record.", dataTeam4.Name + " внесла " + dataPlayer2.Nick + " в трансферный список. В данных пока нет подтверждённого покупателя."))))))));
			ValueTuple<string, string> val5 = val4;
			string item = val5.Item1;
			string item2 = val5.Item2;
			List<CardFigure> obj2 = new List<CardFigure>();
			obj2.Add(PlayerFigure(dataPlayer2, RoleName(dataPlayer2.MainRole)));
			obj2.Add(ClubFigure(dataTeam4, Plugin.L("Current club", "Текущий клуб")));
			List<CardFigure> val6 = obj2;
			if (dataTeam3 != null)
			{
				val6.Add(ClubFigure(dataTeam3, (text6 == "agreed") ? Plugin.L("Deal agreed", "Сделка согласована") : Plugin.L("In talks", "В переговорах")));
			}
			if (dataTeam5 != null)
			{
				val6.Add(ClubFigure(dataTeam5, Plugin.L("Second suitor", "Второй клуб")));
			}
			MarketDetails market = new MarketDetails(dataPlayer2.Id, dataTeam4.Id, dataTeam3?.Id ?? "", text6, flag4, months, marketLead?.EffectiveDay ?? (-1), (text6 == "agreed") ? (marketLead?.Fee ?? 0) : 0, text9);
			string body = MarketAnalysis(dataPlayer2, dataTeam4, dataTeam3, dataTeam5, text8, text9, market, item2);
			item = MarketHeadline(text9, dataPlayer2.Nick, dataTeam4.Name, dataTeam3?.Name, text6, flag4, dataTeam5 != null, item);
			Add(new Article(text10, _day, Desk.Community, NewsSource.CS2News, item, body, dataTeam4.Id == Club || dataTeam3?.Id == Club, 4, PendingMail: true, "insider", text9, Outgoing: false, Direct: false, dataTeam4.Id, new StoryCard(label2, dataPlayer2.Nick, (dataTeam3 == null) ? dataTeam4.Name : (dataTeam4.Name + "   →   " + dataTeam3.Name), val6.ToArray()), text10, -1, text9, (text6 == "agreed") ? "agreement" : ((text6 == "listed") ? "listed" : "talks"), "", null, market));
			State.MarketStories.Add(new MarketStory(dataPlayer2.Id, dataTeam4.Id, dataTeam3?.Id ?? "", _day, text9, text10, text6, Enumerable.ToArray<string>(Enumerable.Select<MarketLead, string>((System.Collections.Generic.IEnumerable<MarketLead>)array3, (Func<MarketLead, string>)((MarketLead o) => o.Buyer.Id))), _day, marketLead?.Round ?? 0, flag4, months, marketLead?.EffectiveDay ?? (-1)));
			State.LastMarketPost = _day;
		}
	}

	private static MarketLead[] LatestLeads(System.Collections.Generic.IEnumerable<MarketLead> leads)
	{
		return Enumerable.ToArray<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)Enumerable.ThenBy<MarketLead, string>(Enumerable.ThenByDescending<MarketLead, int>(Enumerable.OrderByDescending<MarketLead, bool>(Enumerable.Select<IGrouping<string, MarketLead>, MarketLead>(Enumerable.GroupBy<MarketLead, string>(leads, (Func<MarketLead, string>)((MarketLead o) => o.Buyer.Id), (IEqualityComparer<string>)(object)StringComparer.Ordinal), (Func<IGrouping<string, MarketLead>, MarketLead>)((IGrouping<string, MarketLead> b) => Enumerable.First<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)Enumerable.ThenByDescending<MarketLead, int>(Enumerable.OrderByDescending<MarketLead, bool>((System.Collections.Generic.IEnumerable<MarketLead>)b, (Func<MarketLead, bool>)((MarketLead o) => o.Stage == "agreed")), (Func<MarketLead, int>)((MarketLead o) => o.Round))))), (Func<MarketLead, bool>)((MarketLead o) => o.Stage == "agreed")), (Func<MarketLead, int>)((MarketLead o) => o.Round)), (Func<MarketLead, string>)((MarketLead o) => o.Buyer.Id), (IComparer<string>)(object)StringComparer.Ordinal));
	}

	private bool PublishMarketUpdate(MarketStory story, DataPlayer player, DataTeam origin, MarketLead[] leads)
	{
		MarketLead marketLead = leads[0];
		if (_day - Math.Max(story.Opened, story.LastChange) < 3)
		{
			return false;
		}
		string[] previous = story.Suitors ?? ((story.To.Length == 0) ? System.Array.Empty<string>() : new string[1] { story.To });
		MarketLead marketLead2 = Enumerable.FirstOrDefault<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)leads, (Func<MarketLead, bool>)((MarketLead o) => !Enumerable.Contains<string>((System.Collections.Generic.IEnumerable<string>)previous, o.Buyer.Id, (IEqualityComparer<string>)(object)StringComparer.Ordinal)));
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
		string facts;
		string evidence;
		if (flag)
		{
			title = Plugin.L(buyer.Name + " reaches an agreement over " + player.Nick, buyer.Name + " согласовала сделку по " + player.Nick);
			facts = Plugin.L("The move has entered the agreed list. The existing registration still stands until the transfer takes effect.", "Сделка появилась в списке согласованных. До вступления сделки в силу игрок остаётся в прежнем клубе.");
			evidence = "agreement";
		}
		else if (flag2)
		{
			title = Plugin.L("The terms for " + player.Nick + " change", "У сделки по " + player.Nick + " изменился формат");
			facts = (marketLead.Loan ? Plugin.L(buyer.Name + "'s current proposal is now a loan.", "В текущем предложении " + buyer.Name + " фигурирует аренда.") : Plugin.L(buyer.Name + "'s current proposal is a permanent move.", "В текущем предложении " + buyer.Name + " фигурирует полноценный трансфер."));
			evidence = "talks";
		}
		else if (marketLead2 != null)
		{
			title = Plugin.L(buyer.Name + " joins the talks for " + player.Nick, buyer.Name + " подключилась к переговорам по " + player.Nick);
			facts = Plugin.L($"The first report came from {story.Voice}. The records now show interest from {buyer.Name}.", $"Первое сообщение вышло у {story.Voice}. Теперь в данных есть переговоры с {buyer.Name}.");
			evidence = "talks";
		}
		else
		{
			title = Plugin.L(buyer.Name + " returns to the table over " + player.Nick, buyer.Name + " продвинулась в переговорах по " + player.Nick);
			facts = Plugin.L($"The talks have progressed to round {marketLead.Round}. The offer is still open.", $"Переговоры дошли до {marketLead.Round}-го раунда. Окончательная запись о сделке пока отсутствует.");
			evidence = "talks";
		}
		if (marketLead3.Loan && marketLead3.Stage == "agreed" && (flag || flag2))
		{
			title = Plugin.L(buyer.Name + " agree " + player.Nick + "'s loan", buyer.Name + " согласовала аренду " + player.Nick);
			facts = Plugin.L($"The loan is agreed. {player.Nick} remains registered to {origin.Name} until it starts.", $"Стороны согласовали аренду. До её начала {player.Nick} остаётся в {origin.Name}.");
			evidence = "agreement";
		}
		if (marketLead3.Loan && marketLead3.Stage != "agreed" && flag2 && story.Loan)
		{
			title = Plugin.L("Proposed loan length changes for " + player.Nick, "Изменился срок возможной аренды " + player.Nick);
			facts = Plugin.L("The latest proposal from " + buyer.Name + " changes the loan term.", "В последнем предложении " + buyer.Name + " указан новый срок аренды.");
			evidence = "talks";
		}
		DataTeam dataTeam = Enumerable.FirstOrDefault<MarketLead>((System.Collections.Generic.IEnumerable<MarketLead>)leads, (Func<MarketLead, bool>)((MarketLead o) => o.Buyer.Id != buyer.Id))?.Buyer;
		MarketDetails market = new MarketDetails(player.Id, origin.Id, buyer.Id, marketLead3.Stage, marketLead3.Loan, marketLead3.Months, marketLead3.EffectiveDay, (marketLead3.Stage == "agreed") ? marketLead3.Fee : 0, story.Voice);
		string body = MarketAnalysis(player, origin, buyer, dataTeam, marketLead3.Loan ? ((marketLead3.Stage == "agreed") ? "loan-agreed" : "loan") : ((marketLead3.Stage == "agreed") ? "agreed" : "talks"), text, market, facts);
		List<CardFigure> obj = new List<CardFigure>();
		obj.Add(PlayerFigure(player, RoleName(player.MainRole)));
		obj.Add(ClubFigure(origin, Plugin.L("Current club", "Текущий клуб")));
		obj.Add(ClubFigure(buyer, flag ? Plugin.L("Agreed", "Согласовано") : Plugin.L("Negotiating", "В переговорах")));
		List<CardFigure> val = obj;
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
				Suitors = Enumerable.ToArray<string>(Enumerable.Select<MarketLead, string>((System.Collections.Generic.IEnumerable<MarketLead>)leads, (Func<MarketLead, string>)((MarketLead o) => o.Buyer.Id))),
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
		if (!Enumerable.Any<MarketStory>((System.Collections.Generic.IEnumerable<MarketStory>)State.MarketStories, (Func<MarketStory, bool>)((MarketStory s) => s.Player == id)))
		{
			return !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("market:" + id + ":", (StringComparison)4) && _day - a.Day < 30));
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
		string[] array = ((angle == "agreed") ? new string[3] { "NeL", "KRL", "Alejandro Gomis" } : ((!(angle == "loan") && !(angle == "loan-listed") && !(angle == "loan-agreed")) ? ((angle == "listed") ? new string[2] { "harumi", "OverDrive" } : ((!(angle == "race")) ? ((!flag) ? new string[3] { "Alejandro Gomis", "KRL", "NeL" } : new string[3] { "harumi", "OverDrive", "KRL" }) : ((!flag) ? new string[3] { "KRL", "Alejandro Gomis", "NeL" } : new string[3] { "OverDrive", "harumi", "KRL" }))) : new string[2] { "KRL", "NeL" }));
		string[] array2 = array;
		return Enumerable.FirstOrDefault<string>((System.Collections.Generic.IEnumerable<string>)array2, (Func<string, bool>)([CompilerGenerated] (string name) => !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.SenderId == name && a.SenderKind == "insider" && _day - a.Day >= 0 && _day - a.Day < 6)))) ?? array2[0];
	}

	private static List<MarketLead> ReadOffers(IReadOnlyDictionary<string, DataTeam> teams, HashSet<string> tracked)
	{
		List<MarketLead> found = new List<MarketLead>();
		Inspect(DataOffers.TransferOffers, "talks");
		Inspect(DataOffers.ContractOffers, "talks");
		Inspect(DataOffers.ContractTransfers, "agreed");
		return found;
		[CompilerGenerated]
		void Inspect(Il2CppSystem.Collections.Generic.List<ContractOffer> list, string status)
		{
			int num = 0;
			while (list != null && num < list.Count)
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
							found.Add(new MarketLead(dataPlayer, dataTeam, status, contractOffer.TypeContract == TypeContract.LOAN, contractOffer.RoundNumber, (contractOffer.TypeContract == TypeContract.LOAN) ? contractOffer.GetLoanDurationMonths() : 0, (status == "agreed") ? Plugin.DayOf(contractOffer.TransferDate) : (-1), contractOffer.TransferPrice));
						}
					}
				}
				num++;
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
		DataPlayer dataPlayer = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => p.IsIGL));
		DataPlayer dataPlayer2 = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => IsAwper(p.MainRole) && p.Id != player.Id));
		DataPlayer[] array2 = StartingFive(origin);
		bool num = Enumerable.Any<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id == player.Id));
		List<MarketTake> pool = new List<MarketTake>();
		if (buyer != null)
		{
			if (array.Length < 5)
			{
				Note("harumi", "insider", Plugin.L($"An open slot at {text} gives {nick} a clear route", "У " + text + " есть место в основе для " + nick), Plugin.L($"There are {array.Length} players in the current lineup. That means this move need not send someone to the bench. The more interesting call is which sites and positions the newcomer gets.", "Сейчас в основе " + RuPlayers(array.Length) + ". Клуб может вписать новичка без скамейки для кого-то из действующего состава. Интереснее, какие позиции и плэнты ему дадут."));
			}
			if (array.Length == 5)
			{
				Note("OverDrive", "insider", Plugin.L("Where is the fifth slot for " + nick + "?", "Чьё место освободится для " + nick + "?"), Plugin.L(text + " already have " + Names(buyer.MainSquad) + ". Swapping a name on a sheet is easy. The harder part is deciding who keeps their spots and who plays off the new arrival.", $"У {text} уже играют {Names(buyer.MainSquad)}. Объявить новичка — лёгкая часть. Сложнее решить, кому сохранять привычные позиции, а кому подстраиваться под новичка."));
			}
			if (dataPlayer2 != null && IsAwper(player.MainRole))
			{
				Note("Pimp", "analyst", Plugin.L("Two AWPs on the sheet at " + text, $"У {text} вопрос по AWP: {dataPlayer2.Nick} и {nick}"), Plugin.L("Right now the role belongs to " + dataPlayer2.Nick + ". The strongest signal will be who gets the first AWP buy on CT and whether the club keeps the other player in the five.", "Сейчас на AWP у них " + dataPlayer2.Nick + ". Посмотрел бы, кому отдадут первую закупленную AWP за CT и останется ли второй игрок в пятёрке."));
			}
			if (dataPlayer != null && player.IsIGL)
			{
				DataPlayer dataPlayer3 = SceneCaptain(origin, buyer);
				string voiceName = dataPlayer3?.Id ?? "steel";
				Note(voiceName, (dataPlayer3 == null) ? "analyst" : "player", Plugin.L(text + " would have two players used to calling", "В " + text + " могут оказаться два игрока с опытом IGL"), Plugin.L(dataPlayer.Nick + " makes the calls now. If " + nick + " plays alongside him, look at who sets the opening plan and who takes over when the round changes.", $"Сейчас коллит {dataPlayer.Nick}. Если {nick} выйдет с ним, я бы следил за двумя вещами: кто задаёт начало раунда и кто перехватывает коллы, когда всё пошло иначе."));
			}
			if (file.Loan)
			{
				Note("KRL", "insider", Plugin.L("The parent contract behind " + nick + "'s loan", "У кого останется контракт " + nick + " при аренде"), Plugin.L($"{text} get a temporary option. {name} retain the parent contract and can plan around the end of the term. {ContractTerms(file)}", $"{text} закрывает место на время. Основной контракт остаётся у {name}, и клуб сможет планировать состав к концу аренды. {ContractTerms(file)}"));
				Note("m3wsu", "streamer", Plugin.L("What I'd watch on " + nick + "'s loan debut", "Что смотреть в первом матче " + nick + ", если аренда состоится"), Plugin.L("I'd start with the maps both sides already know well: can the new five keep its setups and trades in a match, or does it need a new starting point?", "Я бы начал с привычных карт. Интересно, сохранит ли пятёрка свои сетапы и размены, когда приедет новый игрок, или работу придётся начинать с чистого листа."));
			}
			string[] suitors = thread.Suitors;
			if (suitors != null && suitors.Length > 1)
			{
				Note("NeL", "insider", Plugin.L("Several paths are open for " + nick, "У " + nick + " остаётся несколько вариантов"), Plugin.L("The accounts name " + string.Join(", ", Enumerable.Select<string, string>((System.Collections.Generic.IEnumerable<string>)suitors, (Func<string, string>)TeamName)) + ". Keep track of which club reaches an agreement and what kind of deal it proposes. Those are separate questions.", "В переговорах фигурируют " + string.Join(", ", Enumerable.Select<string, string>((System.Collections.Generic.IEnumerable<string>)suitors, (Func<string, string>)TeamName)) + ". Теперь важно, кто договорится первым и о чём именно. У разных клубов условия могут разойтись."));
			}
			if (file.Status == "agreed")
			{
				Note("RETAKE NEWS", "media", Plugin.L(nick + " and the lineup to check next", "Где сыграет " + nick + " после сделки"), Plugin.L($"The agreement is in the career file. Until the registration changes, {name} still list the player. The first {text} match sheet after the update will show whether he starts.", $"Клубы согласовали условия. {nick} пока остаётся в {name}. По первому матчу {text} после оформления будет видно, дали ли ему место в основе."));
			}
			Note("YNk", "analyst", Plugin.L($"Which duties can {nick} take over at {text}?", "Что " + nick + " может взять на себя в " + text), RoleFit(player, origin, buyer) + "\n\n" + Plugin.L("The role field is only a starting point. I'd use the first series to check the opening pairs and the sites he covers on CT.", "Роль в профиле даёт общую картину. По первой серии я бы посмотрел, в паре с кем он выходит на открытие и какой плэнт держит за CT."));
		}
		if (num && array2.Length == 5)
		{
			string text2 = string.Join(", ", Enumerable.Select<DataPlayer, string>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id != player.Id)), (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)));
			Note("harumi", "insider", Plugin.L(name + " has its own vacancy to plan for", $"При уходе {nick} у {name} откроется место в основе"), Plugin.L("The other four starters are " + text2 + ". If it goes ahead, their coach has to find a fifth and decide which positions need to change.", "Вместе с ним сейчас выходят " + text2 + ". Если сделка пройдёт, тренеру нужно будет найти пятого и решить, какие позиции перераспределить."));
		}
		if (!num)
		{
			Note("RETAKE NEWS", "media", Plugin.L(nick + "'s deal can leave " + name + "'s five intact", "Сделка по " + nick + " может пройти без замены в основе " + name), Plugin.L(nick + " is outside the starting lineup. The club can negotiate for him while its current starters prepare as usual. The question for his next club is whether the move offers actual server time.", nick + " сейчас вне основы. Клуб может вести переговоры, пока действующая пятёрка готовится в прежнем составе. Для игрока главное, предложат ли ему реальные матчи на новом месте."));
		}
		if (buyer == null)
		{
			string text3 = ((player.MainRole != PlayerMainRole.None) ? (" as " + RoleName(player.MainRole)) : "");
			string text4 = ((player.MainRole != PlayerMainRole.None) ? (" как " + RoleName(player.MainRole)) : "");
			Note("StRoGo", "streamer", Plugin.L("What an offer for " + nick + " would have to solve", "Что должен предложить клуб, если ему нужен " + nick), Plugin.L("The list shows availability. The first interesting proposal is one with an actual path to the server and a clear job" + text3 + ".", $"Трансферный лист объясняет, почему можно обратиться к клубу. Смотреть уже интересно на предложение, где у {nick} есть реальный путь на сервер и понятная задача{text4}."));
		}
		AddMarketPerspectives(player, origin, buyer, dataPlayer, dataPlayer2, array.Length, file, Note);
		if (pool.Count == 0)
		{
			Note("EM Community", "media", Plugin.L(nick + " and the next lineup", "За чем следить в составе " + name), RoleFit(player, origin, buyer));
		}
		return Enumerable.First<MarketTake>((System.Collections.Generic.IEnumerable<MarketTake>)Enumerable.ThenBy<MarketTake, int>(Enumerable.OrderBy<MarketTake, int>((System.Collections.Generic.IEnumerable<MarketTake>)pool, (Func<MarketTake, int>)((MarketTake take) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => (a.SenderId == take.Voice || a.Byline == take.Voice) && _day - a.Day < 30)))), (Func<MarketTake, int>)((MarketTake take) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Title == take.Title)))));
		void Note(string text5, string kind, string title, string body)
		{
			if ((text5 != topic.Byline && text5 != topic.SenderId) || text5 == "EM Community")
			{
				string rubric = ((kind == "player") ? Plugin.L("CAPTAIN'S BREAKDOWN", "РАЗБОР КАПИТАНА") : ((kind == "streamer") ? Plugin.L("FROM THE STREAM", "РАЗБОР В ЭФИРЕ") : ((kind == "media") ? Plugin.L("ROSTER WATCH", "РАСКЛАД ПО СОСТАВУ") : Plugin.L("MARKET BREAKDOWN", "РАЗБОР СДЕЛКИ"))));
				pool.Add(new MarketTake(title, body.Trim(), text5, kind, rubric));
			}
		}
	}

	internal static SeriesSnapshot CaptureSeries(DataMatch match, string winner, string loser)
	{
		//IL_0018: Unknown result type (might be due to invalid IL or missing references)
		//IL_001d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_002b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Unknown result type (might be due to invalid IL or missing references)
		if (match == null || string.IsNullOrEmpty(winner) || string.IsNullOrEmpty(loser))
		{
			return null;
		}
		ValueTuple<string[], List<SeriesLine>, string, bool, bool> val = ReadSeries(match, winner, loser);
		string[] item = val.Item1;
		List<SeriesLine> item2 = val.Item2;
		string item3 = val.Item3;
		bool item4 = val.Item4;
		bool item5 = val.Item5;
		return new SeriesSnapshot(item, item2, item3, item4, item5, match.MVPId);
	}

	internal void Match(MatchReport match)
	{
		if (string.IsNullOrEmpty(match.Id) || match.Day > _day || string.IsNullOrEmpty(match.Winner) || string.IsNullOrEmpty(match.Loser) || Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == "match:" + match.Id)))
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
		var participants = tournament.Participants;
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
		if ((stage & (TypeMatch.QUALIFICATION | TypeMatch.TRAINING)) != TypeMatch.None)
		{
			return;
		}
		bool flag5 = IsNotableUpset(num, num2, flag);
		bool flag6 = (num >= 1 && num <= 4 && num2 >= 1 && num2 <= 12) || (num2 >= 1 && num2 <= 4 && num >= 1 && num <= 12);
		if (!flag2 && !flag5 && !flag && !flag6 && !flag4 && !flag3)
		{
			return;
		}
		int num3 = Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.TournamentId == tournament.Id && a.Key.StartsWith("match:") && match.Day - a.Day >= 0 && match.Day - a.Day <= 1));
		if ((!flag3 && !flag && num3 >= ((!flag4) ? 1 : 2)) || (!flag3 && flag && !flag5 && Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.MyClub && a.TournamentId == tournament.Id && a.Key.StartsWith("match:") && a.Day == match.Day))))
		{
			return;
		}
		string text = TeamName(match.Winner);
		string text2 = TeamName(match.Loser);
		string text3 = StageName(match.Stage);
		string text4 = $"{match.MapsWon}:{match.MapsLost}";
		SeriesSnapshot seriesSnapshot = match.Details ?? CaptureSeries(ChunkedStorage<MatchStorage, DataMatch>.Get(match.Id), match.Winner, match.Loser);
		string[] array = seriesSnapshot?.Maps ?? System.Array.Empty<string>();
		List<SeriesLine> lines = seriesSnapshot?.Lines ?? new List<SeriesLine>();
		string text5 = seriesSnapshot?.TurningPoint;
		bool flag7 = seriesSnapshot?.ReverseSweep ?? false;
		bool flag8 = seriesSnapshot?.Sweep ?? false;
		bool flag9 = match.MapsLost > 0 && match.MapsWon - match.MapsLost == 1;
		if (flag5 || flag4 || flag3 || flag6 || flag9 || flag7 || flag8 || text5 != null || flag || (flag2 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.TournamentId == tournament.Id && a.Key.StartsWith("match:")))))
		{
			string mvpId = seriesSnapshot?.MvpId;
			SeriesLine seriesLine = (string.IsNullOrEmpty(mvpId) ? null : Enumerable.FirstOrDefault<SeriesLine>((System.Collections.Generic.IEnumerable<SeriesLine>)lines, (Func<SeriesLine, bool>)((SeriesLine line) => line.Player == mvpId)));
			SeriesLine seriesLine2 = Enumerable.FirstOrDefault<SeriesLine>((System.Collections.Generic.IEnumerable<SeriesLine>)lines);
			SeriesLine seriesLine3 = seriesLine ?? seriesLine2;
			DataPlayer dataPlayer = ((seriesLine3 == null) ? null : DataBase<DataPlayers, DataPlayer>.Get(seriesLine3.Player));
			string title = (flag5 ? Plugin.L($"{text} knocks off {text2} at {tournament.Name}", $"{text} обыгрывает фаворита {text2} на {tournament.Name}") : ((!flag7) ? (flag8 ? Plugin.L(text + " sweeps " + text2, text + " уверенно закрывает " + text2 + " 2:0") : ((dataPlayer != null) ? Plugin.L($"{text} vs {text2}: {dataPlayer.Nick} in focus", $"{text} — {text2}: в центре разбора {dataPlayer.Nick}") : Plugin.L($"{text} beat {text2} {text4} at {tournament.Name}", $"{text} обыгрывает {text2} {text4} на {tournament.Name}"))) : ((match.MapsWon >= 3) ? Plugin.L(text + " completes a reverse sweep from 0:2", text + " совершает камбэк с 0:2 и забирает серию") : Plugin.L(text + " turns the series around after losing map one", text + " отыгрывается после первой карты и забирает серию"))));
			string text6 = Plugin.L($"{tournament.Name} · {text3}\n\n{text} takes the series {text4} against {text2}.", $"{tournament.Name} · {text3}\n\n{text} закрывает серию против {text2} со счётом {text4}.");
			if (flag5)
			{
				text6 += Plugin.L($" Before the event the teams were #{num} and #{num2}.", $" Перед турниром команды занимали {num}-е и {num2}-е места.");
			}
			if (array.Length != 0)
			{
				text6 = string.Concat(new string[5]
				{
					text6,
					"\n\n",
					Plugin.L("Map by map", "Как шла серия"),
					"\n",
					string.Join("\n", array)
				});
			}
			if (text5 != null)
			{
				text6 = text6 + "\n\n" + text5;
			}
			if (flag7)
			{
				text6 += ((match.MapsWon >= 3) ? Plugin.L("\n\nThe winner dropped the first two maps and took the last three.", "\n\nПроиграв две первые карты, победитель забрал три следующие.") : Plugin.L("\n\nThe winner dropped the opener and took the last two maps.", "\n\nПосле поражения на первой карте победитель забрал две следующие."));
			}
			if (dataPlayer != null)
			{
				string text7 = ((seriesLine != null) ? Plugin.L("Game MVP", "MVP по версии игры") : Plugin.L("Player in focus", "Игрок в центре разбора"));
				text6 += Plugin.L($"\n\n{text7} — {dataPlayer.Nick}. {seriesLine3.Kills} kills, {seriesLine3.Deaths} deaths and {seriesLine3.Adr:F1} average damage per round.", $"\n\n{text7} — {dataPlayer.Nick}. За серию: {seriesLine3.Kills} убийств, {seriesLine3.Deaths} смертей и {seriesLine3.Adr:F1} среднего урона за раунд.");
			}
			if (seriesLine2?.Team == match.Loser)
			{
				text6 += Plugin.L("\n\nThe best kill differential came from the losing side. The full team comparison is in the match table.", "\n\nЛучшая разница убийств и смертей оказалась у игрока проигравшей команды. Сравнение обеих пятёрок — в таблице матча.");
			}
			SeriesBoxScore seriesBoxScore = ((lines.Count == 0) ? null : new SeriesBoxScore(text4, Pack(match.Winner, text), Pack(match.Loser, text2)));
			CardFigure[] figures = ((dataPlayer != null) ? new CardFigure[4]
			{
				PlayerFigure(dataPlayer, (seriesLine != null) ? "MVP" : Plugin.L("Player in focus", "Игрок в центре разбора")),
				new CardFigure($"{seriesLine3.Kills}–{seriesLine3.Deaths}", "K–D"),
				new CardFigure($"{seriesLine3.Adr:F1}", "ADR"),
				new CardFigure(text4, Plugin.L("Maps", "По картам"))
			} : new CardFigure[3]
			{
				new CardFigure(text, (num > 0) ? $"#{num}" : "", match.Winner, "team"),
				new CardFigure(text4, Plugin.L("Maps", "По картам")),
				new CardFigure(text2, (num2 > 0) ? $"#{num2}" : "", match.Loser, "team")
			});
			MatchEditorial matchEditorial = new MatchEditorial(array, flag4, flag3, !flag2, flag5, flag7, text5 != null, mvpId ?? "", num, num2);
			if (Add(new Article("match:" + match.Id, match.Day, Desk.Tournaments, NewsSource.EMTV, title, text6, flag, flag ? 4 : 3, PendingMail: false, "", "", Outgoing: false, Direct: false, seriesLine3?.Team ?? match.Winner, new StoryCard(flag5 ? Plugin.L("UPSET", "АПСЕТ") : Plugin.L("MATCH REPORT", "РАЗБОР МАТЧА"), dataPlayer?.Nick ?? tournament.Name, $"{text}  {text4}  {text2}", figures), "", match.Day + 1, "HLTV", "data", match.Tournament, seriesBoxScore, null, "", matchEditorial)) && flag2 && !flag3 && (flag4 || flag6 || flag9 || flag7))
			{
				CoverTierOneStream(tournament, match, array, text5, flag7, flag);
			}
			PublishChopperMatch(match, tournament, seriesBoxScore, array);
		}
		ScoreTeam Pack(string id, string name)
		{
			return new ScoreTeam(id, name, Enumerable.ToArray<ScorePlayer>(Enumerable.Select<SeriesLine, ScorePlayer>(Enumerable.Where<SeriesLine>((System.Collections.Generic.IEnumerable<SeriesLine>)lines, (Func<SeriesLine, bool>)((SeriesLine line) => line.Team == id)), (Func<SeriesLine, ScorePlayer>)((SeriesLine line) => new ScorePlayer(line.Player, DataBase<DataPlayers, DataPlayer>.Get(line.Player)?.Nick ?? line.Player, line.Kills, line.Deaths, line.Adr)))));
		}
	}

	internal static Article MatchPresentation(Article article)
	{
		//IL_007a: Unknown result type (might be due to invalid IL or missing references)
		if (article.BoxScore != null || !article.Key.StartsWith("match:", (StringComparison)4))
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
			List<SeriesLine> lines = ReadSeries(dataMatch, dataMatch.WinnerId, dataMatch.LosserId).Item2;
			if (lines.Count == 0)
			{
				return article with
				{
					TournamentId = dataMatch.TournamentId
				};
			}
			string result = $"{Math.Max(dataMatch.Team1Score, dataMatch.Team2Score)}:{Math.Min(dataMatch.Team1Score, dataMatch.Team2Score)}";
			return article with
			{
				TournamentId = dataMatch.TournamentId,
				BoxScore = new SeriesBoxScore(result, Side(dataMatch.WinnerId), Side(dataMatch.LosserId))
			};
			[CompilerGenerated]
			ScoreTeam Side(string id)
			{
				return new ScoreTeam(id, TeamName(id), Enumerable.ToArray<ScorePlayer>(Enumerable.Select<SeriesLine, ScorePlayer>(Enumerable.Where<SeriesLine>((System.Collections.Generic.IEnumerable<SeriesLine>)lines, (Func<SeriesLine, bool>)((SeriesLine line) => line.Team == id)), (Func<SeriesLine, ScorePlayer>)((SeriesLine line) => new ScorePlayer(line.Player, DataBase<DataPlayers, DataPlayer>.Get(line.Player)?.Nick ?? line.Player, line.Kills, line.Deaths, line.Adr)))));
			}
		}
		catch (System.Exception ex)
		{
			ManualLogSource logger = Plugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(30, 2, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("EM Community archived match ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(article.Key);
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral(": ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.Message);
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			return article;
		}
	}

	private static ValueTuple<string[], List<SeriesLine>, string, bool, bool> ReadSeries(DataMatch match, string winner, string loser)
	{
		//IL_036a: Unknown result type (might be due to invalid IL or missing references)
		//IL_0376: Unknown result type (might be due to invalid IL or missing references)
		//IL_0384: Unknown result type (might be due to invalid IL or missing references)
		//IL_0390: Unknown result type (might be due to invalid IL or missing references)
		//IL_03c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_03d3: Unknown result type (might be due to invalid IL or missing references)
		//IL_039e: Unknown result type (might be due to invalid IL or missing references)
		//IL_03aa: Unknown result type (might be due to invalid IL or missing references)
		//IL_03e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_03fb: Unknown result type (might be due to invalid IL or missing references)
		//IL_0407: Unknown result type (might be due to invalid IL or missing references)
		//IL_0415: Unknown result type (might be due to invalid IL or missing references)
		//IL_0421: Unknown result type (might be due to invalid IL or missing references)
		//IL_042f: Unknown result type (might be due to invalid IL or missing references)
		//IL_043b: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e2: Unknown result type (might be due to invalid IL or missing references)
		List<string> val = new List<string>(3);
		List<ValueTuple<int, int>> val2 = new List<ValueTuple<int, int>>(3);
		Dictionary<string, SeriesLine> val3 = new Dictionary<string, SeriesLine>((IEqualityComparer<string>)(object)StringComparer.Ordinal);
		string text = null;
		try
		{
			var list = match?.MapStats;
			int num = 0;
			SeriesLine seriesLine = default(SeriesLine);
			while (list != null && num < Math.Min(5, list.Count))
			{
				MapOverallRecord mapOverallRecord = list[num];
				if (mapOverallRecord != null)
				{
					int teamScore = mapOverallRecord.GetTeamScore(winner);
					int teamScore2 = mapOverallRecord.GetTeamScore(loser);
					if (teamScore + teamScore2 > 0)
					{
						string text2 = ((object)mapOverallRecord.Map/*cast due to .constrained prefix*/).ToString();
						string text3 = ((text2 == "Dust") ? "Dust2" : text2);
						val.Add($"{text3}   {teamScore}:{teamScore2}");
						val2.Add(new ValueTuple<int, int>(teamScore, teamScore2));
						int num2 = Math.Max(teamScore, teamScore2);
						int num3 = Math.Min(teamScore, teamScore2);
						if (num2 >= 16 && num3 >= 12)
						{
							string text4 = ((teamScore >= teamScore2) ? TeamName(winner) : TeamName(loser));
							text = Plugin.L($"{text3} went to overtime at {num2}:{num3}; {text4} took the map.", $"На {text3} понадобились овертаймы. Карту {num2}:{num3} забрала {text4}.");
						}
					}
					var playerStats = mapOverallRecord._playerStats;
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
									val3.TryGetValue(current.Key, out seriesLine);
									val3[current.Key] = new SeriesLine(current.Key, playerTeam, (seriesLine?.Kills ?? 0) + value.Kills, (seriesLine?.Deaths ?? 0) + value.Deaths, (seriesLine?.Damage ?? 0) + value.Damage, (seriesLine?.Rounds ?? 0) + value.RoundCount);
								}
							}
						}
					}
				}
				num++;
			}
		}
		catch (System.Exception ex)
		{
			ManualLogSource logger = Plugin.Logger;
			bool isEnabled;
			BepInExWarningLogInterpolatedStringHandler bepInExWarningLogInterpolatedStringHandler = new BepInExWarningLogInterpolatedStringHandler(28, 1, out isEnabled);
			if (isEnabled)
			{
				bepInExWarningLogInterpolatedStringHandler.AppendLiteral("EM Community series detail: ");
				bepInExWarningLogInterpolatedStringHandler.AppendFormatted(ex.Message);
			}
			logger.LogWarning(bepInExWarningLogInterpolatedStringHandler);
			val3.Clear();
		}
		bool num4 = val2.Count == 3 && val2[0].Item1 < val2[0].Item2 && val2[1].Item1 > val2[1].Item2 && val2[2].Item1 > val2[2].Item2;
		bool flag = val2.Count == 5 && val2[0].Item1 < val2[0].Item2 && val2[1].Item1 < val2[1].Item2 && val2[2].Item1 > val2[2].Item2 && val2[3].Item1 > val2[3].Item2 && val2[4].Item1 > val2[4].Item2;
		bool flag2 = num4 || flag;
		bool flag3 = val2.Count == 2 && Enumerable.All<ValueTuple<int, int>>((System.Collections.Generic.IEnumerable<ValueTuple<int, int>>)val2, (Func<ValueTuple<int, int>, bool>)((ValueTuple<int, int> map) => map.Item1 > map.Item2 && map.Item1 - map.Item2 >= 7));
		return new ValueTuple<string[], List<SeriesLine>, string, bool, bool>(val.ToArray(), Enumerable.ToList<SeriesLine>((System.Collections.Generic.IEnumerable<SeriesLine>)Enumerable.ThenByDescending<SeriesLine, float>(Enumerable.OrderByDescending<SeriesLine, int>((System.Collections.Generic.IEnumerable<SeriesLine>)val3.Values, (Func<SeriesLine, int>)((SeriesLine p) => p.Difference)), (Func<SeriesLine, float>)((SeriesLine p) => p.Adr))), text, flag2, flag3);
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
		if (evidence != null)
		{
			switch (evidence.Length)
			{
			case 6:
				switch (evidence[0])
				{
				case 'l':
					if (!(evidence == "listed"))
					{
						break;
					}
					return Plugin.L("Listed", "Выставлен на трансфер");
				case 'r':
					if (!(evidence == "record"))
					{
						break;
					}
					return Plugin.L("Confirmed in career", "Подтверждено в карьере");
				case 'c':
					if (!(evidence == "closed"))
					{
						break;
					}
					return Plugin.L("No move confirmed", "Переход не подтверждён");
				}
				break;
			case 9:
				switch (evidence[0])
				{
				case 'a':
					if (!(evidence == "agreement"))
					{
						break;
					}
					return Plugin.L("Agreed", "Сделка согласована");
				case 'b':
					if (!(evidence == "broadcast"))
					{
						break;
					}
					return Plugin.L("Career broadcast", "Эфир в карьере");
				}
				break;
			case 7:
				switch (evidence[0])
				{
				case 'a':
					if (!(evidence == "archive"))
					{
						break;
					}
					return Plugin.L("Scene archive", "Архив реальной сцены");
				case 'o':
					if (!(evidence == "opinion"))
					{
						break;
					}
					return Plugin.L("Opinion", "Мнение");
				}
				break;
			case 4:
				switch (evidence[0])
				{
				case 'd':
					if (!(evidence == "data"))
					{
						break;
					}
					return Plugin.L("Match data", "Данные игры");
				case 'm':
					if (!(evidence == "mail"))
					{
						break;
					}
					return Plugin.L("Correspondence", "Переписка");
				}
				break;
			case 5:
				if (!(evidence == "talks"))
				{
					break;
				}
				return Plugin.L("Negotiating", "Идут переговоры");
			}
		}
		return Plugin.L("Report", "Материал");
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
		return Enumerable.LastOrDefault<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Day == day && a.Title == title && a.Body == body && InArchive(a)));
	}

	private static bool InArchive(Article article)
	{
		if (!article.Outgoing && article.Desk != Desk.Digest)
		{
			return EvidenceFor(article) != "mail";
		}
		return false;
	}

	internal Article[] ReadTopic(string key)
	{
		return Enumerable.ToArray<Article>((System.Collections.Generic.IEnumerable<Article>)Enumerable.OrderBy<Article, int>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => InArchive(a) && a.DeliverAfter <= _day && TopicKey(a) == key)), (Func<Article, int>)((Article a) => a.Day)));
	}

	internal Article[] NewsroomTopics(int filter, string query)
	{
		return Enumerable.ToArray<Article>((System.Collections.Generic.IEnumerable<Article>)Enumerable.ThenByDescending<Article, int>(Enumerable.OrderByDescending<Article, int>(Enumerable.Select<IGrouping<string, Article>, Article>(Enumerable.Where<IGrouping<string, Article>>(Enumerable.GroupBy<Article, string>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => InArchive(a) && a.DeliverAfter <= _day)), (Func<Article, string>)TopicKey, (IEqualityComparer<string>)(object)StringComparer.Ordinal), (Func<IGrouping<string, Article>, bool>)delegate(IGrouping<string, Article> group)
		{
			if (filter == 1 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)group, (Func<Article, bool>)((Article a) => a.MyClub)))
			{
				return false;
			}
			if (filter == 2 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)group, (Func<Article, bool>)((Article a) => a.Desk == Desk.Tournaments || (a.TournamentId?.Length ?? 0) > 0)))
			{
				return false;
			}
			if (filter == 3 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)group, (Func<Article, bool>)((Article a) => a.Market != null || a.Desk == Desk.Lineup)))
			{
				return false;
			}
			if (filter == 4 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)group, (Func<Article, bool>)((Article a) => a.Key?.StartsWith("awards:", (StringComparison)4) ?? false)))
			{
				return false;
			}
			return string.IsNullOrWhiteSpace(query) || Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)group, (Func<Article, bool>)delegate(Article a)
			{
				string title = a.Title;
				if ((title == null || !title.Contains(query, (StringComparison)5)) && !BylineFor(a).Contains(query, (StringComparison)5))
				{
					StoryCard card = a.Card;
					bool? obj;
					if ((object)card == null)
					{
						obj = null;
					}
					else
					{
						CardFigure[] figures = card.Figures;
						obj = ((figures != null) ? new bool?(Enumerable.Any<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)figures, (Func<CardFigure, bool>)((CardFigure f) => f != null && (f.Label?.Contains(query, (StringComparison)5) ?? false)))) : ((bool?)null));
					}
					bool? flag = obj;
					return flag == true;
				}
				return true;
			});
		}), (Func<IGrouping<string, Article>, Article>)((IGrouping<string, Article> group) => Enumerable.Last<Article>((System.Collections.Generic.IEnumerable<Article>)group))), (Func<Article, int>)((Article a) => a.Day)), (Func<Article, int>)((Article a) => a.Priority)));
	}

	private void ClubProfile(DataTeam club)
	{
		DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, club.Id);
		DataPlayer dataPlayer = Enumerable.FirstOrDefault<DataPlayer>(Enumerable.Select<string, DataPlayer>((System.Collections.Generic.IEnumerable<string>)Ids(club.MainSquad), (Func<string, DataPlayer>)DataBase<DataPlayers, DataPlayer>.Get), (Func<DataPlayer, bool>)((DataPlayer player) => player?.IsIGL ?? false));
		if (byRoleAndTeam == null && dataPlayer == null)
		{
			State.ProfileIntroduced = true;
			return;
		}
		CardFigure cardFigure = ((byRoleAndTeam != null) ? new CardFigure(StaffDisplayName(byRoleAndTeam, Plugin.L("Coach", "Тренер")), Plugin.L("Coach", "Тренер"), byRoleAndTeam.Id, "coach") : PlayerFigure(dataPlayer, "IGL"));
		var recentSeriesResults = club.RecentSeriesResults;
		int num = Math.Min(5, recentSeriesResults?.Count ?? 0);
		int num2 = 0;
		for (int num3 = 0; num3 < num; num3++)
		{
			if (recentSeriesResults[recentSeriesResults.Count - 1 - num3])
			{
				num2++;
			}
		}
		List<CardFigure> obj = new List<CardFigure>();
		obj.Add(cardFigure);
		obj.Add(ClubFigure(club, Plugin.L("Club", "Клуб")));
		List<CardFigure> val = obj;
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
		//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b5: Unknown result type (might be due to invalid IL or missing references)
		//IL_00be: Unknown result type (might be due to invalid IL or missing references)
		//IL_00c3: Unknown result type (might be due to invalid IL or missing references)
		//IL_02ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f2: Unknown result type (might be due to invalid IL or missing references)
		//IL_02f9: Unknown result type (might be due to invalid IL or missing references)
		//IL_0300: Unknown result type (might be due to invalid IL or missing references)
		//IL_049f: Unknown result type (might be due to invalid IL or missing references)
		//IL_04a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_0827: Unknown result type (might be due to invalid IL or missing references)
		//IL_0829: Unknown result type (might be due to invalid IL or missing references)
		//IL_0831: Unknown result type (might be due to invalid IL or missing references)
		//IL_0839: Unknown result type (might be due to invalid IL or missing references)
		//IL_05b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_05be: Unknown result type (might be due to invalid IL or missing references)
		//IL_0716: Unknown result type (might be due to invalid IL or missing references)
		//IL_071b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0820: Unknown result type (might be due to invalid IL or missing references)
		//IL_0825: Unknown result type (might be due to invalid IL or missing references)
		//IL_018f: Unknown result type (might be due to invalid IL or missing references)
		//IL_01cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_0232: Unknown result type (might be due to invalid IL or missing references)
		//IL_0283: Unknown result type (might be due to invalid IL or missing references)
		if (State.LastScoutReview >= 0 && _day - State.LastScoutReview < 3)
		{
			return;
		}
		State.LastScoutReview = _day;
		if (Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)([CompilerGenerated] (Article a) => a.Key.StartsWith("scout:", (StringComparison)4) && _day - a.Day < 8)))
		{
			return;
		}
		HashSet<string> val = Enumerable.ToHashSet<string>(Enumerable.Select<Article, string>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)([CompilerGenerated] (Article a) => a.Key.StartsWith("scout:", (StringComparison)4) && _day - a.Day < 55)), (Func<Article, string>)delegate(Article a)
		{
			int num3 = a.Key.LastIndexOf(':');
			return (num3 <= 0) ? a.Key : a.Key.Substring(0, num3);
		}), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
		List<ValueTuple<DataPlayer, DataTeam, string, int, int>> val2 = new List<ValueTuple<DataPlayer, DataTeam, string, int, int>>();
		var enumerator = State.Players.GetEnumerator();
		try
		{
			string text = default(string);
			PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
			DataTeam dataTeam = default(DataTeam);
			PlayerSnapshot playerSnapshot3 = default(PlayerSnapshot);
			while (enumerator.MoveNext())
			{
				enumerator.Current.Deconstruct(out text, out playerSnapshot);
				string text2 = text;
				PlayerSnapshot playerSnapshot2 = playerSnapshot;
				if (playerSnapshot2.Retired || !teams.TryGetValue(playerSnapshot2.Team, out dataTeam) || val.Contains("scout:" + text2))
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
					val2.Add(new ValueTuple<DataPlayer, DataTeam, string, int, int>(dataPlayer, dataTeam, "loan", num, 112 - num));
					continue;
				}
				if (playerSnapshot2.Main && num >= 1 && num <= 30 && !DataOffers.HasAgreedPendingDeal(dataPlayer))
				{
					val2.Add(new ValueTuple<DataPlayer, DataTeam, string, int, int>(dataPlayer, dataTeam, "expiry", num, 94 - num));
					continue;
				}
				if (!playerSnapshot2.Main && dataPlayer.BenchedSinceDate.Ticks > 0 && playerSnapshot2.Age <= 24)
				{
					int num2 = _day - Plugin.DayOf(dataPlayer.BenchedSinceDate);
					if (num2 >= 35 && num2 <= 105)
					{
						val2.Add(new ValueTuple<DataPlayer, DataTeam, string, int, int>(dataPlayer, dataTeam, "bench", num2, 48));
						continue;
					}
				}
				if (playerSnapshot2.Main && previous.TryGetValue(text2, out playerSnapshot3) && !playerSnapshot3.Main && playerSnapshot3.Academy && playerSnapshot2.Age < 24)
				{
					val2.Add(new ValueTuple<DataPlayer, DataTeam, string, int, int>(dataPlayer, dataTeam, "academy", playerSnapshot2.Age, 110));
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		if (val2.Count == 0)
		{
			return;
		}
		ValueTuple<DataPlayer, DataTeam, string, int, int> val3 = Enumerable.First<ValueTuple<DataPlayer, DataTeam, string, int, int>>((System.Collections.Generic.IEnumerable<ValueTuple<DataPlayer, DataTeam, string, int, int>>)Enumerable.ThenBy<ValueTuple<DataPlayer, DataTeam, string, int, int>, string>(Enumerable.OrderByDescending<ValueTuple<DataPlayer, DataTeam, string, int, int>, int>((System.Collections.Generic.IEnumerable<ValueTuple<DataPlayer, DataTeam, string, int, int>>)val2, (Func<ValueTuple<DataPlayer, DataTeam, string, int, int>, int>)([CompilerGenerated] (ValueTuple<DataPlayer, DataTeam, string, int, int> c) => c.Item5 + ((c.Item2.Id == Club) ? 40 : 0))), (Func<ValueTuple<DataPlayer, DataTeam, string, int, int>, string>)((ValueTuple<DataPlayer, DataTeam, string, int, int> c) => c.Item1.Nick), (IComparer<string>)(object)StringComparer.OrdinalIgnoreCase));
		DataPlayer item = val3.Item1;
		DataTeam item2 = val3.Item2;
		string item3 = val3.Item3;
		int item4 = val3.Item4;
		string text3 = Enumerable.First<string>((System.Collections.Generic.IEnumerable<string>)Enumerable.OrderBy<string, int>((System.Collections.Generic.IEnumerable<string>)ScoutVoices, (Func<string, int>)([CompilerGenerated] (string name) => Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.SenderId == name && _day - a.Day < 35)))));
		ValueTuple<string, string, string, string> val4 = ((item3 == "loan") ? new ValueTuple<string, string, string, string>(Plugin.L("LOAN CLOCK", "СРОК АРЕНДЫ"), Plugin.L(item.Nick + " · approaching the loan deadline", item.Nick + " · когда заканчивается аренда"), Plugin.L($"{item.Nick} plays for {item2.Name}, on loan from {TeamName(item.Contract.LoanParentTeamId)}. The current deal has {item4} days left. Any extension still needs an agreement.", $"{item.Nick} играет за {item2.Name} на правах аренды из {TeamName(item.Contract.LoanParentTeamId)}. По действующей записи осталось {item4} дн. Продление потребует новой договорённости."), Plugin.L("Days left", "Дней до конца аренды")) : ((item3 == "expiry") ? new ValueTuple<string, string, string, string>(Plugin.L("CONTRACT WATCH", "КОНТРАКТ"), Plugin.L(item2.Name + " are approaching a deadline over " + item.Nick, item2.Name + " подходит к дедлайну по " + item.Nick), Plugin.L($"{item.Nick} is still in the active five. The current contract expires in {item4} days. Here is the squad today: {Names(item2.MainSquad)}.", $"{item.Nick} играет в основе, а его действующий контракт истекает через {item4} дн. Сейчас пятёрка выглядит так: {Names(item2.MainSquad)}."), Plugin.L("Days under contract", "Дней по контракту")) : ((!(item3 == "bench")) ? new ValueTuple<string, string, string, string>(Plugin.L("ACADEMY CALL-UP", "ИЗ АКАДЕМИИ"), Plugin.L(item.Nick + " gets a spot in the " + item2.Name + " five", item.Nick + " поднялся в основу " + item2.Name), Plugin.L($"The academy graduate enters the starting lineup at {item4}. Compare the new five: {Names(item2.MainSquad)}.", $"Игрок академии попал в стартовую пятёрку в {RuYears(item4)}. Вот как теперь выглядит основа: {Names(item2.MainSquad)}."), Plugin.L("Age", "Возраст")) : new ValueTuple<string, string, string, string>(Plugin.L("BENCH WATCH", "ВНЕ ОСНОВЫ"), Plugin.L("A month out of the five for " + item.Nick, item.Nick + " больше месяца вне основы"), Plugin.L($"The roster records {item4} days on the bench at {item2.Name}. At {item.Age}, the question is whether there will be a route back into this five: {Names(item2.MainSquad)}.", $"В {item2.Name} игрок вне основы уже {item4} дн. Ему {RuYears(item.Age)}. Ближайший вопрос по составу — появится ли для него место в пятёрке: {Names(item2.MainSquad)}."), Plugin.L("Days benched", "Дней в запасе")))));
		ValueTuple<string, string, string, string> val5 = val4;
		string item5 = val5.Item1;
		string item6 = val5.Item2;
		string item7 = val5.Item3;
		string item8 = val5.Item4;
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
		var list = DataBase<DataPlayers, DataPlayer>.List?.TryCast<Il2CppSystem.Collections.Generic.List<DataPlayer>>();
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
			int spotlightCursor = _spotlightCursor;
			AdvanceSpotlightIndex();
			if (_spotlightCursor == spotlightCursor)
			{
				break;
			}
		}
	}

	private Dictionary<string, string> Spotlight()
	{
		return _spotlight;
	}

	internal DataPlayer SpotlightPlayer(string name)
	{
		string id = default(string);
		if (!Spotlight().TryGetValue(name, out id))
		{
			return null;
		}
		return DataBase<DataPlayers, DataPlayer>.Get(id);
	}

	private void CoverSpotlight(int day)
	{
		DateTime startGameDate = GlobalValues.StartGameDate;
		int num = day - Plugin.DayOf(startGameDate);
		if (num < 1 || Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("spotlight:", (StringComparison)4) && day - a.Day < 5)))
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
					string text2 = string.Join(", ", Enumerable.Select<DataPlayer, string>(Enumerable.Where<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id != star.Id)), (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)));
					string text3 = (Enumerable.Any<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => p.Id == star.Id)) ? Plugin.L("He is in the five with " + text2 + ".", "Сейчас он в основе вместе с " + text2 + ".") : Plugin.L("The current " + dataTeam.Name + " five does not include him.", "В текущей основе " + dataTeam.Name + " его нет."));
					PublishSpotlight("major-watch", star, dataTeam, "Thorin", "analyst", Plugin.L("How much of " + dataTeam.Name + "'s Major run depends on s1mple?", "Что может дать s1mple команде " + dataTeam.Name + " к мейджору"), Plugin.L($"{star.Nick} is registered with {dataTeam.Name} in this career. {text3} {text}\n\nA Major is a different test from a string of qualifiers. I would watch what the four players do when the AWP cannot buy or open the round. That is where you see whether the team can keep the match under control.", $"{star.Nick} числится за {dataTeam.Name} в этой карьере. {text3} {text}\n\nНа мейджоре я бы смотрел, что делает остальная четвёрка, когда AWP не может закупиться или открыть раунд. По таким раундам виднее, может ли состав подстраховать своего самого сильного игрока."));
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
		if (dataTeam3 != null && !dataTeam3.IsDisbanded && dataTeam3.Name != null && dataTeam3.Name.Equals("WW", (StringComparison)5))
		{
			var recentSeriesResults = dataTeam3.RecentSeriesResults;
			if (recentSeriesResults != null && recentSeriesResults.Count >= 3)
			{
				PublishSpotlight("ww-stream", dataPlayer, dataTeam3, "deko", "streamer", Plugin.L("deko on what WW take from streamer mixes into official matches", "deko о WW: что из стримерских миксов работает в официалках"), Plugin.L("StRoGo and m3wsu are still together at WW. " + RecentForm(dataTeam3) + " In mixes and show matches they can test an idea cold. In an official series I would look for the plays they can call a second time after the opponent has seen them.", "StRoGo и m3wsu по-прежнему в WW. " + RecentForm(dataTeam3) + " В миксе или шоу-матче можно позвать короткий раунд на ходу. В официалке интереснее увидеть, повторят ли такой раунд, когда соперник уже знает идею и готов её встречать.\n\nПосле серии я бы сравнил два раунда с одной и той же позицией. Если второй заход работает с другой гранатой или другим игроком на размене, это уже похоже на полноценную заготовку."));
			}
		}
	}

	private void PreviewFaze(DataTeam faze)
	{
		DataPlayer[] array = StartingFive(faze);
		DataPlayer awper = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)array, (Func<DataPlayer, bool>)((DataPlayer p) => IsAwper(p.MainRole)));
		var recent = faze.RecentSeriesResults;
		bool flag = recent != null && recent.Count >= 4 && Enumerable.Count<int>(Enumerable.Range(recent.Count - 4, 4), (Func<int, bool>)((int i) => !recent[i])) >= 3;
		if (array.Length != 5 || flag)
		{
			DataPlayer dataPlayer = Enumerable.FirstOrDefault<DataPlayer>((System.Collections.Generic.IEnumerable<DataPlayer>)new DataPlayer[2]
			{
				SpotlightPlayer("s1mple"),
				SpotlightPlayer("EliGE")
			}, (Func<DataPlayer, bool>)((DataPlayer p) => p != null && !p.Retired && p.TeamId != faze.Id && (string.IsNullOrEmpty(p.TeamId) || DataOffers.IsInPriceList(p)) && (!IsAwper(p.MainRole) || awper == null)));
			if (dataPlayer != null)
			{
				string text = ((array.Length < 5) ? Plugin.L("The active five has a vacancy.", "В действующей пятёрке есть вакансия.") : Plugin.L("The club has lost at least three of its last four series.", "Клуб проиграл как минимум три из четырёх последних серий."));
				string text2 = (string.IsNullOrEmpty(dataPlayer.TeamId) ? Plugin.L(dataPlayer.Nick + " is currently a free agent.", dataPlayer.Nick + " сейчас свободный агент.") : Plugin.L(dataPlayer.Nick + " is available on the current transfer list.", dataPlayer.Nick + " доступен в действующем трансферном листе."));
				string text3 = ((dataPlayer.MainRole != PlayerMainRole.None) ? (" That makes " + RoleName(dataPlayer.MainRole) + " worth looking at.") : " That makes him worth looking at.");
				string text4 = ((dataPlayer.MainRole != PlayerMainRole.None) ? (" Для клуба, которому нужен " + RoleName(dataPlayer.MainRole) + ", это повод присмотреться.") : " Для клуба это повод присмотреться к кандидату.");
				PublishSpotlight("faze-options", dataPlayer, faze, "OverDrive", "insider", Plugin.L("The market gives " + faze.Name + " an option in " + dataPlayer.Nick, "Вариант для " + faze.Name + " на рынке — " + dataPlayer.Nick), Plugin.L($"{text} {text2}{text3} {RecentForm(faze)}\n\nThis is a roster scenario based on availability. Any real approach would come from the career's own negotiation system.", $"{text} {text2}{text4} {RecentForm(faze)}\n\nЭто разбор доступного варианта. О переговорах можно будет писать, когда предложение появится в самой карьере."));
			}
		}
	}

	private void PublishSpotlight(string key, DataPlayer player, DataTeam team, string voice, string kind, string title, string body)
	{
		if (State.CalendarNotes.Add(key))
		{
			string valueOrDefault = CollectionExtensions.GetValueOrDefault<string, string>((IReadOnlyDictionary<string, string>)(object)Spotlight(), voice, voice);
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
		var recentSeriesResults = team.RecentSeriesResults;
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
				goto IL_0273;
			}
			if (losses != 0)
			{
				if (losses != 2)
				{
					goto IL_0273;
				}
				text6 = Plugin.L(text + " takes a " + text5 + " spot in the decider", text + " проходит в " + text5 + " через решающий матч");
			}
			else
			{
				text6 = Plugin.L(text + " goes unbeaten into " + text5, text + " проходит в " + text5 + " с результатом 3–0");
			}
		}
		else
		{
			if (wins != 0)
			{
				if (wins == 2 && losses == 3)
				{
					text6 = Plugin.L(text + " misses " + text5 + " in the final round", text + " остаётся без " + text5 + " после решающего матча");
					goto IL_0294;
				}
			}
			else if (losses == 3)
			{
				text6 = Plugin.L(text + " goes out of " + dataTournament.Name + " without a series win", text + " вылетает с " + dataTournament.Name + " без побед в сериях");
				goto IL_0294;
			}
			text6 = Plugin.L(text + " is out of " + dataTournament.Name, text + " покидает " + dataTournament.Name);
		}
		goto IL_0294;
		IL_0273:
		text6 = Plugin.L(text + " reaches " + text5, text + " проходит в " + text5);
		goto IL_0294;
		IL_0294:
		string title = text6;
		string text7 = (result.Advanced ? Plugin.L($"{text} beat {text2} {text4} and finishes Stage {num} with a {text3} record. Their next stop is {text5}.", $"{text} обыграла {text2} со счётом {text4} по картам и завершила этап №{num} с результатом {text3} по сериям. Дальше — {text5}.") : Plugin.L($"{text} lost {text4} on maps to {text2}. A {text3} record ends their run in Stage {num}.", $"{text} проиграла {text2} со счётом {text4} по картам. При результате {text3} по сериям команда выбывает на этапе №{num}."));
		losses = result.Wins;
		wins = result.Losses;
		switch (losses)
		{
		case 3:
			if (wins != 0)
			{
				if (wins == 2)
				{
					text6 = Plugin.L("They entered the fifth series at 2–2. One series separated a ticket to the next stage from elimination.", "В пятый тур клуб вошёл со счётом 2–2. Эта серия напрямую решала, кто продолжит турнир.");
					break;
				}
				goto default;
			}
			text6 = Plugin.L("Three wins in three rounds secured the slot before the deciders.", "Три победы за три тура обеспечили проход ещё до решающих серий.");
			break;
		case 2:
			if (wins == 3)
			{
				text6 = Plugin.L("They were one series away from advancing. The deciding opponent took that spot instead.", "До прохода не хватило одной победы. Место в следующей стадии забрал соперник по решающей серии.");
				break;
			}
			goto default;
		case 0:
			if (wins == 3)
			{
				text6 = Plugin.L("The third defeat cut the run short before the final two Swiss rounds.", "Третье поражение закончило выступление до двух заключительных туров швейцарской стадии.");
				break;
			}
			goto default;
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
		bool result = _store.Open(slot);
		_ranking = null;
		_spotlight.Clear();
		_spotlightCursor = 0;
		_spotlightComplete = false;
		_rankingDay = -1;
		_baseline = true;
		_pendingMail = Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.PendingMail));
		Revision++;
		return result;
	}

	internal void FlushStoreOnly()
	{
		_store.Flush();
	}

	internal void SetDate(int day)
	{
		_day = day;
		PrepareChannels(day);
		int num = Plugin.DayOf(GlobalValues.StartGameDate);
		int worldSeed = GlobalValues.WorldSeed;
		if (num > 0)
		{
			if (State.StartDay > 0 && (State.StartDay != num || (State.WorldSeed != 0 && worldSeed != 0 && State.WorldSeed != worldSeed)))
			{
				_store.ResetState();
				State.ChannelsIntroduced = true;
				State.StartDay = num;
				State.WorldSeed = worldSeed;
				_ranking = null;
				_rankingDay = -1;
				_baseline = true;
				_pendingMail = false;
				Revision++;
				_store.Changed();
				return;
			}
			if (State.StartDay <= 0)
			{
				State.StartDay = num;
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
		System.Collections.Generic.IEnumerator<Article> enumerator = Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Day > day)).GetEnumerator();
		try
		{
			while (((System.Collections.IEnumerator)enumerator).MoveNext())
			{
				Article current = enumerator.Current;
				if (current.Key.StartsWith("awards:", (StringComparison)4) && current.Evidence == "record")
				{
					string[] array = current.Key.Split(':', (StringSplitOptions)0);
					if (array.Length == 4)
					{
						State.AwardsSeen.Remove((array[2] == "top") ? ("top:" + array[1] + ":" + array[3]) : ("role:" + array[1] + ":" + array[3]));
					}
				}
				else if (current.Key.StartsWith("archive:", (StringComparison)4) || current.Key.StartsWith("broadcast:", (StringComparison)4))
				{
					State.CalendarNotes.Remove(current.Key);
				}
				else if (current.Key.StartsWith("spotlight:", (StringComparison)4))
				{
					State.CalendarNotes.Remove(current.Key.Substring("spotlight:".Length));
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator)?.Dispose();
		}
		State.Feed.RemoveAll((Predicate<Article>)((Article a) => a.Day > day));
		State.ChannelReadKeys.IntersectWith(Enumerable.Select<Article, string>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, string>)((Article a) => a.Key)));
		State.RosterWatches.Clear();
		string[] array2 = Enumerable.ToArray<string>(Enumerable.Select<KeyValuePair<string, int>, string>(Enumerable.Where<KeyValuePair<string, int>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, int>>)State.ScenarioMoves, (Func<KeyValuePair<string, int>, bool>)((KeyValuePair<string, int> pair) => pair.Value > day)), (Func<KeyValuePair<string, int>, string>)((KeyValuePair<string, int> pair) => pair.Key)));
		foreach (string text in array2)
		{
			State.ScenarioMoves.Remove(text);
		}
		State.Players.Clear();
		State.Deals.Clear();
		State.ClubActions.Clear();
		State.MarketStories.RemoveAll((Predicate<MarketStory>)((MarketStory s) => s.Opened > day || s.LastChange > day));
		State.LastMarketPost = -1;
		State.LastScoutReview = -1;
		State.LastStaffReview = -1;
		State.Coaches.Clear();
		State.Day = -1;
		State.LastRanking = -1;
		int num3;
		if (State.StartDay > 0 && day > State.StartDay + 2)
		{
			num3 = ((State.Feed.Count < 250) ? 1 : 0);
			if (num3 == 0)
			{
				goto IL_04b8;
			}
		}
		else
		{
			num3 = 1;
		}
		if (!Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == "community:opening")))
		{
			State.CommunityIntroduced = false;
		}
		goto IL_04b8;
		IL_04b8:
		State.Ranks.Clear();
		_ranking = null;
		_rankingDay = -1;
		if (num3 != 0 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == "profile:opening")))
		{
			State.ProfileIntroduced = false;
		}
		State.CoveredTeams.Clear();
		_pendingMail = Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.PendingMail));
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
		//IL_0118: Unknown result type (might be due to invalid IL or missing references)
		//IL_011d: Unknown result type (might be due to invalid IL or missing references)
		//IL_01c5: Unknown result type (might be due to invalid IL or missing references)
		//IL_01ca: Unknown result type (might be due to invalid IL or missing references)
		//IL_04dc: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e1: Unknown result type (might be due to invalid IL or missing references)
		//IL_04e7: Unknown result type (might be due to invalid IL or missing references)
		//IL_04ec: Unknown result type (might be due to invalid IL or missing references)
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
		var ranking = _ranking;
		Dictionary<string, string> val = Spotlight();
		Dictionary<string, DataTeam> obj = new Dictionary<string, DataTeam>();
		string club = Club;
		obj[club] = dataTeam;
		Dictionary<string, DataTeam> val2 = obj;
		int num = 0;
		while (ranking != null && num < Math.Min(30, ranking.Count))
		{
			DataTeam dataTeam2 = ranking[num];
			if (dataTeam2 != null && !dataTeam2.IsDisbanded && !dataTeam2.IsAcademy)
			{
				val2[dataTeam2.Id] = dataTeam2;
			}
			num++;
		}
		var enumerator = val.Values.GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				DataPlayer dataPlayer = DataBase<DataPlayers, DataPlayer>.Get(enumerator.Current);
				if (dataPlayer != null && !string.IsNullOrEmpty(dataPlayer.TeamId) && !val2.ContainsKey(dataPlayer.TeamId))
				{
					DataTeam dataTeam3 = DataBase<DataTeams, DataTeam>.Get(dataPlayer.TeamId);
					if (dataTeam3 != null && !dataTeam3.IsDisbanded && !dataTeam3.IsAcademy)
					{
						val2[dataTeam3.Id] = dataTeam3;
					}
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		HashSet<string> val3 = new HashSet<string>();
		HashSet<string> val4 = Plugin.Core.Watchlist();
		val4.UnionWith((System.Collections.Generic.IEnumerable<string>)val.Values);
		var enumerator2 = val2.Values.GetEnumerator();
		try
		{
			while (enumerator2.MoveNext())
			{
				DataTeam current = enumerator2.Current;
				val4.UnionWith((System.Collections.Generic.IEnumerable<string>)Ids(current.FullSquad));
				val3.UnionWith((System.Collections.Generic.IEnumerable<string>)Ids(current.MainSquad));
			}
		}
		finally
		{
			((System.IDisposable)enumerator2/*cast due to .constrained prefix*/).Dispose();
		}
		val4.UnionWith((System.Collections.Generic.IEnumerable<string>)Ids(dataTeam.GetAcademyTeam()?.FullSquad));
		Dictionary<string, PlayerSnapshot> players = State.Players;
		Dictionary<string, PlayerSnapshot> val5 = new Dictionary<string, PlayerSnapshot>(val4.Count);
		Dictionary<string, PlayerSnapshot> val6 = new Dictionary<string, PlayerSnapshot>();
		System.Collections.Generic.IEnumerator<string> enumerator3 = Enumerable.Distinct<string>(Enumerable.Concat<string>((System.Collections.Generic.IEnumerable<string>)val4, (System.Collections.Generic.IEnumerable<string>)players.Keys)).GetEnumerator();
		PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
		try
		{
			while (((System.Collections.IEnumerator)enumerator3).MoveNext())
			{
				string current2 = enumerator3.Current;
				DataPlayer dataPlayer2 = DataBase<DataPlayers, DataPlayer>.Get(current2);
				if (dataPlayer2 != null)
				{
					string text = dataPlayer2.TeamId ?? "";
					DataTeam dataTeam4 = ((text.Length == 0) ? null : (CollectionExtensions.GetValueOrDefault<string, DataTeam>((IReadOnlyDictionary<string, DataTeam>)(object)val2, text) ?? DataBase<DataTeams, DataTeam>.Get(text)));
					playerSnapshot = (val6[current2] = new PlayerSnapshot(dataPlayer2.Nick ?? current2, text, dataTeam4?.Name ?? "", dataPlayer2.Age, dataPlayer2.Retired, dataTeam4?.IsAcademy ?? false, dataPlayer2.IsIGL && val3.Contains(current2), val3.Contains(current2), dataPlayer2.RetirementStaffPlan, dataPlayer2.WantsTransfer, dataPlayer2.Contract?.LoanParentTeamId ?? "", RoleName(dataPlayer2.MainRole)));
					PlayerSnapshot playerSnapshot3 = playerSnapshot;
					if (val4.Contains(current2))
					{
						val5[current2] = playerSnapshot3;
					}
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator3)?.Dispose();
		}
		if (State.CoveredTeams.Count > 0 && State.Day < day)
		{
			ReportClosures(players, val6);
			ReadUserRosterChanges(players, val6);
			ILookup<string, KeyValuePair<string, PlayerSnapshot>> val7 = Enumerable.ToLookup<KeyValuePair<string, PlayerSnapshot>, string>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)players, (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Team), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
			ILookup<string, KeyValuePair<string, PlayerSnapshot>> val8 = Enumerable.ToLookup<KeyValuePair<string, PlayerSnapshot>, string>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)val6, (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Team), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
			HashSet<string> val9 = Enumerable.ToHashSet<string>((System.Collections.Generic.IEnumerable<string>)State.CoveredTeams, (IEqualityComparer<string>)(object)StringComparer.Ordinal);
			System.Collections.Generic.IEnumerator<DataTeam> enumerator4 = ((System.Collections.Generic.IEnumerable<DataTeam>)Enumerable.OrderByDescending<DataTeam, bool>((System.Collections.Generic.IEnumerable<DataTeam>)val2.Values, (Func<DataTeam, bool>)((DataTeam t) => t.Id == Club))).GetEnumerator();
			try
			{
				while (((System.Collections.IEnumerator)enumerator4).MoveNext())
				{
					DataTeam current3 = enumerator4.Current;
					if (val9.Contains(current3.Id))
					{
						Lineup(current3, val6, val7[current3.Id], val8[current3.Id]);
					}
				}
			}
			finally
			{
				((System.IDisposable)enumerator4)?.Dispose();
			}
			var enumerator5 = val6.GetEnumerator();
			try
			{
				PlayerSnapshot playerSnapshot5 = default(PlayerSnapshot);
				while (enumerator5.MoveNext())
				{
					enumerator5.Current.Deconstruct(out club, out playerSnapshot);
					string text2 = club;
					PlayerSnapshot playerSnapshot4 = playerSnapshot;
					if (playerSnapshot4.Retired && State.Players.TryGetValue(text2, out playerSnapshot5) && !playerSnapshot5.Retired)
					{
						Retirement(text2, playerSnapshot5, playerSnapshot4);
					}
				}
			}
			finally
			{
				((System.IDisposable)enumerator5/*cast due to .constrained prefix*/).Dispose();
			}
		}
		string[] array = Enumerable.ToArray<string>(Enumerable.Select<KeyValuePair<string, DealNote>, string>(Enumerable.Where<KeyValuePair<string, DealNote>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, DealNote>>)State.Deals, (Func<KeyValuePair<string, DealNote>, bool>)((KeyValuePair<string, DealNote> p) => day - p.Value.Day > 3)), (Func<KeyValuePair<string, DealNote>, string>)((KeyValuePair<string, DealNote> p) => p.Key)));
		foreach (string text3 in array)
		{
			State.Deals.Remove(text3);
		}
		State.CoveredTeams = Enumerable.ToList<string>((System.Collections.Generic.IEnumerable<string>)val2.Keys);
		State.Players = val5;
		if (ranking != null && ranking.Count > 0)
		{
			Rankings(ranking);
		}
		if (!State.CommunityIntroduced)
		{
			DataPlayer[] array2 = Enumerable.ToArray<DataPlayer>(Enumerable.Where<DataPlayer>(Enumerable.Select<string, DataPlayer>((System.Collections.Generic.IEnumerable<string>)Ids(dataTeam.MainSquad), (Func<string, DataPlayer>)DataBase<DataPlayers, DataPlayer>.Get), (Func<DataPlayer, bool>)((DataPlayer p) => p != null)));
			string text4 = string.Join(", ", Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, string>)((DataPlayer p) => p.Nick)));
			string text5 = string.Join(", ", Enumerable.Where<string>(Enumerable.Select<string, string>(Enumerable.Except<string>((System.Collections.Generic.IEnumerable<string>)Ids(dataTeam.FullSquad), Enumerable.Select<DataPlayer, string>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, string>)((DataPlayer p) => p.Id))), (Func<string, string>)((string id) => DataBase<DataPlayers, DataPlayer>.Get(id)?.Nick)), (Func<string, bool>)((string nick) => !string.IsNullOrEmpty(nick))));
			string text6 = ((ranking == null || ranking.Count <= 0) ? null : ranking[0]?.Name);
			string text7 = Plugin.L($"The team sheet for {ClubName} lists {text4}.", $"В основе {ClubName}: {text4}.");
			if (text5.Length > 0)
			{
				text7 += Plugin.L(" The bench lists " + text5 + ".", " В резерве " + text5 + ".");
			}
			if (!string.IsNullOrEmpty(text6))
			{
				text7 += Plugin.L("\n\n" + text6 + " lead the current world ranking.", "\n\nВ текущем мировом рейтинге лидирует " + text6 + ".");
			}
			Add(new Article("community:opening", day, Desk.Community, NewsSource.CS2News, Plugin.L("The " + ClubName + " team sheet", ClubName + " · первая пятёрка"), text7, MyClub: true, 4, PendingMail: true, "", "", Outgoing: false, Direct: false, dataTeam.Id, new StoryCard(Plugin.L("EM Community  /  TEAM SHEET", "EM Community  /  СТАРТОВАЯ ПЯТЁРКА"), dataTeam.Name, Plugin.L("Current starters", "Кто выходит в основе"), Enumerable.ToArray<CardFigure>(Enumerable.Select<DataPlayer, CardFigure>((System.Collections.Generic.IEnumerable<DataPlayer>)array2, (Func<DataPlayer, CardFigure>)((DataPlayer p) => PlayerFigure(p, p.IsIGL ? "IGL" : RoleName(p.MainRole))))))));
			State.CommunityIntroduced = true;
		}
		if (!State.ProfileIntroduced && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == "community:opening" && a.Day == day)))
		{
			ClubProfile(dataTeam);
		}
		CoverClubStaff((IReadOnlyDictionary<string, DataTeam>)(object)val2);
		int lastMarketPost = State.LastMarketPost;
		CoverMarket((IReadOnlyDictionary<string, DataTeam>)(object)val2, val4);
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
		int num = 0;
		while (list != null && num < list.Count)
		{
			if (!string.IsNullOrEmpty(list[num]))
			{
				val.Add(list[num]);
			}
			num++;
		}
		return val;
	}

	private static string Names(Il2CppSystem.Collections.Generic.List<string> list)
	{
		return string.Join(", ", Enumerable.Where<string>(Enumerable.Select<string, string>((System.Collections.Generic.IEnumerable<string>)Ids(list), (Func<string, string>)((string id) => DataBase<DataPlayers, DataPlayer>.Get(id)?.Nick)), (Func<string, bool>)((string n) => !string.IsNullOrEmpty(n))));
	}

	private void Lineup(DataTeam team, Dictionary<string, PlayerSnapshot> observed, System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>> previousRoster, System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>> currentRoster)
	{
		//IL_00d6: Unknown result type (might be due to invalid IL or missing references)
		//IL_00db: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e4: Unknown result type (might be due to invalid IL or missing references)
		//IL_00e9: Unknown result type (might be due to invalid IL or missing references)
		//IL_06b9: Unknown result type (might be due to invalid IL or missing references)
		//IL_06be: Unknown result type (might be due to invalid IL or missing references)
		//IL_06c7: Unknown result type (might be due to invalid IL or missing references)
		//IL_06cc: Unknown result type (might be due to invalid IL or missing references)
		//IL_1003: Unknown result type (might be due to invalid IL or missing references)
		//IL_1008: Unknown result type (might be due to invalid IL or missing references)
		//IL_12ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_1360: Unknown result type (might be due to invalid IL or missing references)
		//IL_1365: Unknown result type (might be due to invalid IL or missing references)
		string id = team.Id;
		Dictionary<string, PlayerSnapshot> old = Enumerable.ToDictionary<KeyValuePair<string, PlayerSnapshot>, string, PlayerSnapshot>(previousRoster, (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Key), (Func<KeyValuePair<string, PlayerSnapshot>, PlayerSnapshot>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value));
		Dictionary<string, PlayerSnapshot> now = Enumerable.ToDictionary<KeyValuePair<string, PlayerSnapshot>, string, PlayerSnapshot>(currentRoster, (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Key), (Func<KeyValuePair<string, PlayerSnapshot>, PlayerSnapshot>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value));
		if (old.Count == 0 || now.Count == 0)
		{
			return;
		}
		List<string> val = new List<string>();
		List<string> val2 = new List<string>();
		var enumerator = now.GetEnumerator();
		string text = default(string);
		PlayerSnapshot playerSnapshot = default(PlayerSnapshot);
		try
		{
			PlayerSnapshot playerSnapshot3 = default(PlayerSnapshot);
			DealNote dealNote = default(DealNote);
			while (enumerator.MoveNext())
			{
				enumerator.Current.Deconstruct(out text, out playerSnapshot);
				string text2 = text;
				PlayerSnapshot playerSnapshot2 = playerSnapshot;
				old.TryGetValue(text2, out playerSnapshot3);
				if (playerSnapshot3 != null && !playerSnapshot3.WantsMove && playerSnapshot2.WantsMove)
				{
					string text3 = (playerSnapshot2.Main ? Plugin.L("first team", "основа") : Plugin.L("bench", "скамейка"));
					string body = Plugin.L($"{playerSnapshot2.Name} has asked {team.Name} for a move. The player is still registered with the club.\n\nRoster file\nAge: {playerSnapshot2.Age}\nCurrent status: {text3}\n\nThe request opens the story. A destination or deal has yet to be confirmed.", $"{playerSnapshot2.Name} запросил переход из {team.Name}. Игрок всё ещё остаётся в клубе.\n\nДосье игрока\nВозраст: {playerSnapshot2.Age}\nМесто в составе: {text3}\n\nЗапрос подан. Куда может перейти игрок и на каких условиях, пока неизвестно.");
					Add(new Article($"request:{text2}:{_day}", _day, Desk.Lineup, NewsSource.CS2News, Plugin.L(playerSnapshot2.Name + " asks to leave " + team.Name, playerSnapshot2.Name + " запросил трансфер из " + team.Name), body, id == Club, 3, PendingMail: false, "", "", Outgoing: false, Direct: false, id, new StoryCard(Plugin.L("MARKET WATCH", "ТРАНСФЕРНЫЙ РЫНОК"), playerSnapshot2.Name, team.Name, new CardFigure[2]
					{
						new CardFigure(playerSnapshot2.Name, text3, text2),
						ClubFigure(team, Plugin.L("Current club", "Текущий клуб"))
					})));
				}
				string text4;
				if (playerSnapshot3 == null)
				{
					PlayerSnapshot valueOrDefault = CollectionExtensions.GetValueOrDefault<string, PlayerSnapshot>((IReadOnlyDictionary<string, PlayerSnapshot>)(object)State.Players, text2);
					text4 = ((valueOrDefault?.LoanParent == team.Id && string.IsNullOrEmpty(playerSnapshot2.LoanParent)) ? Plugin.L("returns from a loan at " + valueOrDefault.Club, "вернулся из аренды в " + valueOrDefault.Club) : ((!string.IsNullOrEmpty(playerSnapshot2.LoanParent)) ? Plugin.L("joins on loan from " + TeamName(playerSnapshot2.LoanParent), "переходит в аренду из " + TeamName(playerSnapshot2.LoanParent)) : ((valueOrDefault != null && valueOrDefault.Club.Length > 0) ? Plugin.L("joins from " + valueOrDefault.Club, "приходит из " + valueOrDefault.Club) : (playerSnapshot2.Main ? Plugin.L("joins the starting five", "входит в основу") : Plugin.L("joins the bench", "пополняет запас")))));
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
				if (!old.ContainsKey(text2) && State.Deals.TryGetValue(text2, out dealNote) && dealNote.To == id && _day - dealNote.Day <= 3)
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
		}
		finally
		{
			((System.IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		enumerator = old.GetEnumerator();
		try
		{
			PlayerSnapshot playerSnapshot5 = default(PlayerSnapshot);
			while (enumerator.MoveNext())
			{
				enumerator.Current.Deconstruct(out text, out playerSnapshot);
				string text6 = text;
				PlayerSnapshot playerSnapshot4 = playerSnapshot;
				if (!now.ContainsKey(text6) && observed.TryGetValue(text6, out playerSnapshot5) && !playerSnapshot5.Retired)
				{
					string text7 = ((playerSnapshot5.LoanParent == id && playerSnapshot5.Club.Length > 0) ? Plugin.L("goes on loan to " + playerSnapshot5.Club, "уходит в аренду в " + playerSnapshot5.Club) : ((playerSnapshot4.LoanParent.Length > 0 && playerSnapshot4.LoanParent == playerSnapshot5.Team) ? Plugin.L("returns to " + playerSnapshot5.Club + " from loan", "возвращается из аренды в " + playerSnapshot5.Club) : ((playerSnapshot5.Club.Length > 0) ? Plugin.L("joins " + playerSnapshot5.Club, "уходит в " + playerSnapshot5.Club) : Plugin.L("enters free agency", "выходит на рынок свободных агентов"))));
					val.Add(playerSnapshot4.Name + " " + text7 + ".");
					val2.Add(playerSnapshot4.Name + " " + text7);
				}
			}
		}
		finally
		{
			((System.IDisposable)enumerator/*cast due to .constrained prefix*/).Dispose();
		}
		if (val.Count == 0)
		{
			return;
		}
		string text8 = string.Join(", ", Enumerable.Select<PlayerSnapshot, string>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)now.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Main)), (Func<PlayerSnapshot, string>)((PlayerSnapshot p) => p.Name)));
		PlayerSnapshot playerSnapshot9 = default(PlayerSnapshot);
		KeyValuePair<string, PlayerSnapshot>[] array = Enumerable.ToArray<KeyValuePair<string, PlayerSnapshot>>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main && (!old.TryGetValue(p.Key, out playerSnapshot9) || !playerSnapshot9.Main))));
		KeyValuePair<string, PlayerSnapshot>[] array2 = Enumerable.ToArray<KeyValuePair<string, PlayerSnapshot>>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)old, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main && (!now.TryGetValue(p.Key, out playerSnapshot9) || !playerSnapshot9.Main))));
		bool flag = array.Length != 0 || array2.Length != 0;
		string[] array3 = Enumerable.ToArray<string>(Enumerable.Select<KeyValuePair<string, PlayerSnapshot>, string>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main && old.TryGetValue(p.Key, out playerSnapshot9) && playerSnapshot9.Main)), (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Name)));
		string title = ((array.Length == 1 && array2.Length == 1) ? Plugin.L($"{array[0].Value.Name} replaces {array2[0].Value.Name} in {team.Name}'s five", $"{array[0].Value.Name} занимает место {array2[0].Value.Name} в основе {team.Name}") : ((val.Count == 1) ? (team.Name + " · " + val2[0]) : ((array.Length != 0) ? Plugin.L(team.Name + " brings " + string.Join(", ", Enumerable.Select<KeyValuePair<string, PlayerSnapshot>, string>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)array, (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Name))) + " into the five", team.Name + " вводит в основу " + string.Join(", ", Enumerable.Select<KeyValuePair<string, PlayerSnapshot>, string>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)array, (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Name)))) : Plugin.L(team.Name + " adjusts its roster", team.Name + " меняет состав"))));
		List<string> obj = new List<string>();
		obj.Add(string.Join("\n", (System.Collections.Generic.IEnumerable<string>)val));
		List<string> val3 = obj;
		PlayerSnapshot playerSnapshot6 = Enumerable.FirstOrDefault<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)now.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Main && p.Captain));
		PlayerSnapshot playerSnapshot7 = Enumerable.FirstOrDefault<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)old.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Main && p.Captain));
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
			val3.Add((value.Role == value2.Role) ? Plugin.L("Both profiles list " + value.Role + ". The squad keeps the same role on the sheet, with its first match showing how the positions change.", "В обоих профилях указано " + value.Role + ". Роль в составе сохранилась, а кто заберёт конкретные позиции, покажет первый матч.") : Plugin.L($"{value2.Name} was listed as {value2.Role}; {value.Name} is listed as {value.Role}. That changes the role balance before the next match.", $"У {value2.Name} в профиле стояло {value2.Role}, у {value.Name} — {value.Role}. Баланс ролей в составе изменился перед следующим матчем."));
		}
		if (array3.Length != 0 && flag)
		{
			val3.Add(Plugin.L("The core that stays together: " + string.Join(", ", array3) + ".", "Из прежней основы вместе остаются " + string.Join(", ", array3) + "."));
		}
		if (text8.Length > 0)
		{
			val3.Add(Plugin.L("Current starters: " + text8 + ".", "Текущая основа: " + text8 + "."));
		}
		string text9 = string.Join(", ", Enumerable.Select<PlayerSnapshot, string>(Enumerable.Where<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)now.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => !p.Main)), (Func<PlayerSnapshot, string>)((PlayerSnapshot p) => p.Name)));
		if (text9.Length > 0)
		{
			val3.Add(Plugin.L("Reserve: " + text9 + ".", "Запас: " + text9 + "."));
		}
		string subtitle = ((array.Length == 1 && array2.Length == 1) ? (array2[0].Value.Name + "  →  " + array[0].Value.Name) : (flag ? Plugin.L("New starting lineup", "Новая стартовая пятёрка") : Plugin.L("Current roster", "Текущий состав")));
		KeyValuePair<string, PlayerSnapshot> val4 = Enumerable.FirstOrDefault<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => !p.Value.Main && !old.ContainsKey(p.Key)));
		bool flag2 = !flag && val.Count == 1 && val4.Value != null;
		string name = team.Name;
		string label = Plugin.L("ROSTER CHANGE", "ПЕРЕСТАНОВКА В СОСТАВЕ");
		CardFigure[] figures;
		if (flag2)
		{
			name = val4.Value.Name;
			subtitle = team.Name + " · " + Plugin.L("Reserve", "Запас");
			label = Plugin.L("ROSTER ADDITION", "ПОПОЛНЕНИЕ СОСТАВА");
			figures = new CardFigure[2]
			{
				new CardFigure(name, Plugin.L("Reserve", "Запас"), val4.Key),
				ClubFigure(team, Plugin.L("Club", "Клуб"))
			};
		}
		else
		{
			figures = Enumerable.ToArray<CardFigure>(Enumerable.Select<KeyValuePair<string, PlayerSnapshot>, CardFigure>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)Enumerable.OrderByDescending<KeyValuePair<string, PlayerSnapshot>, bool>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main)), (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => !old.TryGetValue(p.Key, out playerSnapshot9) || !playerSnapshot9.Main)), (Func<KeyValuePair<string, PlayerSnapshot>, CardFigure>)((KeyValuePair<string, PlayerSnapshot> p) => new CardFigure(p.Value.Name, p.Value.Captain ? "IGL" : p.Value.Role, p.Key))));
		}
		PlayerSnapshot playerSnapshot8 = Enumerable.FirstOrDefault<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)now.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => p.Main && (p.Role?.Contains("AWPer", (StringComparison)4) ?? false)));
		RosterEditorial rosterEditorial = new RosterEditorial(array.Length, array2.Length, array3.Length, Enumerable.Count<PlayerSnapshot>((System.Collections.Generic.IEnumerable<PlayerSnapshot>)now.Values, (Func<PlayerSnapshot, bool>)((PlayerSnapshot p) => !p.Main)), playerSnapshot6?.Name ?? "", playerSnapshot8?.Name ?? "", flag2 && array3.Length == 5, playerSnapshot6 != null && playerSnapshot7?.Name != playerSnapshot6.Name);
		Add(new Article($"lineup:{id}:{_day}", _day, Desk.Lineup, NewsSource.CS2News, title, string.Join("\n\n", (System.Collections.Generic.IEnumerable<string>)val3), id == Club, (id == Club) ? 5 : 3, PendingMail: false, "", "", Outgoing: false, Direct: false, id, new StoryCard(label, name, subtitle, figures), "", -1, "", "record", "", null, null, "", null, rosterEditorial));
		PublishChopperLineup(team, Enumerable.FirstOrDefault<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main && p.Value.Captain)), text8, flag);
		if (id != Club && val.Count >= 2 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("dispatch:") && _day - a.Day < 14)))
		{
			KeyValuePair<string, PlayerSnapshot> val5 = Enumerable.FirstOrDefault<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Captain));
			if (val5.Value != null && !string.Equals(val5.Value.Name, "chopper", (StringComparison)5))
			{
				string[] array4 = Enumerable.ToArray<string>(Enumerable.Select<KeyValuePair<string, PlayerSnapshot>, string>(Enumerable.Where<KeyValuePair<string, PlayerSnapshot>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, PlayerSnapshot>>)now, (Func<KeyValuePair<string, PlayerSnapshot>, bool>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Main && old.TryGetValue(p.Key, out playerSnapshot9) && playerSnapshot9.Main)), (Func<KeyValuePair<string, PlayerSnapshot>, string>)((KeyValuePair<string, PlayerSnapshot> p) => p.Value.Name)));
				string text10 = Plugin.L("Here is our five for the next practice: " + text8 + ".", "На ближайшую тренировку у нас такая пятёрка: " + text8 + ".");
				if (array4.Length != 0)
				{
					text10 += Plugin.L("\n\nFrom the old starters we kept " + string.Join(", ", array4) + ".", "\n\nИз прежней основы вместе продолжают " + string.Join(", ", array4) + ".");
				}
				Add(new Article($"dispatch:{id}:{_day}", _day, Desk.Club, NewsSource.EMTV, Plugin.L(val5.Value.Name + " on the new " + team.Name + " lineup", val5.Value.Name + " — о новой пятёрке " + team.Name), text10, MyClub: false, 0, PendingMail: true, "captain", val5.Key, Outgoing: false, Direct: false, id, Thread: $"lineup:{id}:{_day}", Card: new StoryCard(Plugin.L("CAPTAIN'S TAKE", "СЛОВО КАПИТАНУ"), val5.Value.Name, team.Name, new CardFigure[1]
				{
					new CardFigure(val5.Value.Name, "IGL", val5.Key)
				})));
			}
		}
		if (id == Club && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key.StartsWith("notebook:") && _day - a.Day < 7)))
		{
			DataStaff byRoleAndTeam = DataStaffs.GetByRoleAndTeam(StaffRole.Coach, id);
			if (byRoleAndTeam != null)
			{
				string text11 = StaffDisplayName(byRoleAndTeam, Plugin.L("Coach", "Тренер"));
				Add(new Article($"notebook:{id}:{_day}", _day, Desk.Club, NewsSource.CS2News, Plugin.L("Training notes after the reshuffle", "После перестановки · записка тренера"), Plugin.L($"I have updated the team sheet.\n\n{string.Join("\n", (System.Collections.Generic.IEnumerable<string>)val)}\n\nThe next practice is planned around {text8}.", $"Обновил состав на тренировку.\n\n{string.Join("\n", (System.Collections.Generic.IEnumerable<string>)val)}\n\nБлижайшую тренировку планирую с пятёркой {text8}."), MyClub: true, 0, PendingMail: true, "coach", byRoleAndTeam.Id, Outgoing: false, Direct: false, id, Thread: $"lineup:{id}:{_day}", Card: new StoryCard(Plugin.L("TEAM NOTEBOOK", "ЗАПИСКА ТРЕНЕРА"), text11, team.Name, new CardFigure[1]
				{
					new CardFigure(text11, Plugin.L("Coach", "Тренер"), byRoleAndTeam.Id, "coach")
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
		//IL_007f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_0539: Unknown result type (might be due to invalid IL or missing references)
		//IL_053e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0568: Unknown result type (might be due to invalid IL or missing references)
		//IL_05a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_05bf: Unknown result type (might be due to invalid IL or missing references)
		//IL_0571: Unknown result type (might be due to invalid IL or missing references)
		//IL_0587: Unknown result type (might be due to invalid IL or missing references)
		//IL_05ef: Unknown result type (might be due to invalid IL or missing references)
		//IL_060e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0685: Unknown result type (might be due to invalid IL or missing references)
		//IL_06a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_04da: Unknown result type (might be due to invalid IL or missing references)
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
		KeyValuePair<string, int> val2 = Enumerable.FirstOrDefault<KeyValuePair<string, int>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, int>>)Enumerable.OrderByDescending<KeyValuePair<string, int>, int>(Enumerable.Where<KeyValuePair<string, int>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, int>>)val, (Func<KeyValuePair<string, int>, bool>)([CompilerGenerated] (KeyValuePair<string, int> p) => State.Ranks.ContainsKey(p.Key))), (Func<KeyValuePair<string, int>, int>)([CompilerGenerated] (KeyValuePair<string, int> p) => Math.Abs(State.Ranks[p.Key] - p.Value))));
		if (val2.Key != null && Math.Abs(State.Ranks[val2.Key] - val2.Value) >= 3)
		{
			string text = string.Join("\n", Enumerable.Select<KeyValuePair<string, int>, string>(Enumerable.Take<KeyValuePair<string, int>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, int>>)val, 5), (Func<KeyValuePair<string, int>, string>)((KeyValuePair<string, int> p) => $"{p.Value}. {TeamName(p.Key)}")));
			int num = State.Ranks[val2.Key];
			Add(new Article($"rank:{_day}", _day, Desk.Tournaments, NewsSource.EMTV, $"{TeamName(val2.Key)} · #{num} → #{val2.Value}", Plugin.L($"World ranking · seven-day review\n\n{TeamName(val2.Key)} moved from #{num} to #{val2.Value}.\n\nTop five\n{text}", $"Мировой рейтинг · обзор изменений\n\n{TeamName(val2.Key)} переместилась с {num}-й строчки на {val2.Value}-ю.\n\nПервая пятёрка\n{text}"), val2.Key == Club, 3, PendingMail: false, "", "", Outgoing: false, Direct: false, val2.Key, new StoryCard(Plugin.L("WORLD RANKING", "МИРОВОЙ РЕЙТИНГ"), TeamName(val2.Key), $"#{num}  →  #{val2.Value}", Enumerable.ToArray<CardFigure>(Enumerable.Select<KeyValuePair<string, int>, CardFigure>(Enumerable.Take<KeyValuePair<string, int>>((System.Collections.Generic.IEnumerable<KeyValuePair<string, int>>)val, 5), (Func<KeyValuePair<string, int>, CardFigure>)((KeyValuePair<string, int> p) => new CardFigure(TeamName(p.Key), $"#{p.Value}", p.Key, "team")))))));
		}
		if (State.LastRanking >= 0)
		{
			List<ValueTuple<DataTeam, bool, string>> val3 = new List<ValueTuple<DataTeam, bool, string>>();
			for (int num2 = 0; num2 < Math.Min(15, table.Count); num2++)
			{
				DataTeam dataTeam2 = table[num2];
				var recent = dataTeam2?.RecentSeriesResults;
				if (recent == null || recent.Count < 5)
				{
					continue;
				}
				bool last = recent[recent.Count - 1];
				if (!Enumerable.All<int>(Enumerable.Range(recent.Count - 5, 5), (Func<int, bool>)((int k) => recent[k] == last)))
				{
					continue;
				}
				string prefix = $"form:{dataTeam2.Id}:{last}:";
				string streakDetail = (last ? "5–0" : "0–5");
				if (!Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => _day >= a.Day && _day - a.Day < 60 && (a.Key.StartsWith(prefix, (StringComparison)4) || (a.Key.StartsWith("form:", (StringComparison)4) && a.Card?.Figures != null && Enumerable.Any<CardFigure>((System.Collections.Generic.IEnumerable<CardFigure>)a.Card.Figures, (Func<CardFigure, bool>)((CardFigure f) => f != null && f.Kind == "team" && f.Id == dataTeam2.Id && f.Detail == streakDetail)))))))
				{
					val3.Add(new ValueTuple<DataTeam, bool, string>(dataTeam2, last, Names(dataTeam2.MainSquad)));
					if (val3.Count == 3)
					{
						break;
					}
				}
			}
			if (val3.Count > 0 && !Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)([CompilerGenerated] (Article a) => a.Key.StartsWith("form:", (StringComparison)4) && _day - a.Day < 14)))
			{
				ValueTuple<DataTeam, bool, string> val4 = val3[0];
				System.Collections.Generic.IEnumerable<string> enumerable = Enumerable.Select<ValueTuple<DataTeam, bool, string>, string>((System.Collections.Generic.IEnumerable<ValueTuple<DataTeam, bool, string>>)val3, (Func<ValueTuple<DataTeam, bool, string>, string>)((ValueTuple<DataTeam, bool, string> r) => $"{r.Item1.Name}  ·  {(r.Item2 ? "5–0" : "0–5")}\n{r.Item3}"));
				string title = (val4.Item2 ? Plugin.L(val4.Item1.Name + " strings together five wins", "Пять побед подряд у " + val4.Item1.Name) : Plugin.L(val4.Item1.Name + " goes five series without a win", val4.Item1.Name + " проиграла пять серий подряд"));
				Add(new Article($"form:{val4.Item1.Id}:{val4.Item2}:{_day}", _day, Desk.Tournaments, NewsSource.CS2News, title, Plugin.L("Form watch · last five series\n\n", "Серии недели · последние пять матчей\n\n") + string.Join("\n\n", enumerable), Enumerable.Any<ValueTuple<DataTeam, bool, string>>((System.Collections.Generic.IEnumerable<ValueTuple<DataTeam, bool, string>>)val3, (Func<ValueTuple<DataTeam, bool, string>, bool>)([CompilerGenerated] (ValueTuple<DataTeam, bool, string> r) => r.Item1.Id == Club)), 3, PendingMail: false, "", "", Outgoing: false, Direct: false, val4.Item1.Id, new StoryCard(Plugin.L("SERIES STREAKS", "СЕРИИ НЕДЕЛИ"), val4.Item1.Name, Plugin.L("Last five series", "Последние пять серий"), Enumerable.ToArray<CardFigure>(Enumerable.Select<ValueTuple<DataTeam, bool, string>, CardFigure>((System.Collections.Generic.IEnumerable<ValueTuple<DataTeam, bool, string>>)val3, (Func<ValueTuple<DataTeam, bool, string>, CardFigure>)((ValueTuple<DataTeam, bool, string> r) => ClubFigure(r.Item1, r.Item2 ? "5–0" : "0–5")))))));
			}
		}
		State.Ranks = val;
		State.LastRanking = _day;
	}

	internal static bool IsPlayoff(TypeMatch stage)
	{
		return (stage & (TypeMatch.QUARTER | TypeMatch.SEMI_FINAL | TypeMatch.UB_QUARTER | TypeMatch.UB_SEMI_FINAL | TypeMatch.UB_FINAL | TypeMatch.LB_QUARTER | TypeMatch.LB_SEMI_FINAL | TypeMatch.LB_FINAL)) != 0;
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
		if ((stage & (TypeMatch.FINAL | TypeMatch.UB_GRAND_FINAL)) != TypeMatch.None)
		{
			return Plugin.L("Grand final", "Гранд-финал");
		}
		if ((stage & TypeMatch.UB_FINAL) != TypeMatch.None)
		{
			return Plugin.L("Upper bracket final", "Финал верхней сетки");
		}
		if ((stage & TypeMatch.LB_FINAL) != TypeMatch.None)
		{
			return Plugin.L("Lower bracket final", "Финал нижней сетки");
		}
		if ((stage & TypeMatch.SEMI_FINAL) != TypeMatch.None)
		{
			return Plugin.L("Semifinal", "Полуфинал");
		}
		if ((stage & TypeMatch.UB_SEMI_FINAL) != TypeMatch.None)
		{
			return Plugin.L("Upper bracket semifinal", "Полуфинал верхней сетки");
		}
		if ((stage & TypeMatch.LB_SEMI_FINAL) != TypeMatch.None)
		{
			return Plugin.L("Lower bracket semifinal", "Полуфинал нижней сетки");
		}
		if ((stage & TypeMatch.QUARTER) != TypeMatch.None)
		{
			return Plugin.L("Quarterfinal", "Четвертьфинал");
		}
		if ((stage & TypeMatch.UB_QUARTER) != TypeMatch.None)
		{
			return Plugin.L("Upper bracket quarterfinal", "Четвертьфинал верхней сетки");
		}
		if ((stage & TypeMatch.LB_QUARTER) != TypeMatch.None)
		{
			return Plugin.L("Lower bracket quarterfinal", "Четвертьфинал нижней сетки");
		}
		if ((stage & TypeMatch.LB_ROUND_1) != TypeMatch.None)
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
		string text3 = ((dataTournament.Tier == TournamentType.Major) ? "Major" : ((object)dataTournament.Tier/*cast due to .constrained prefix*/).ToString());
		string text4 = Plugin.L($"{name} · {text3}\n\n{text} finishes first, with {text2} taking second place in the final standings.", $"{name} · {text3}\n\n{text} занимает первое место в итоговой таблице. {text2} завершает турнир на втором месте.");
		var finalList = dataTournament.FinalList;
		List<string> val = new List<string>();
		int num = 0;
		while (finalList != null && num < finalList.Count)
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
			num++;
		}
		if (val.Count > 0)
		{
			text4 = text4 + "\n\n" + string.Join("\n", (System.Collections.Generic.IEnumerable<string>)Enumerable.OrderBy<string, string>((System.Collections.Generic.IEnumerable<string>)val, (Func<string, string>)((string line) => line)));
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
		Add(new Article("winner:" + id, day, Desk.Tournaments, NewsSource.Draft5, title, text4, flag, 4, PendingMail: false, "", "", Outgoing: false, Direct: false, winner, new StoryCard(Plugin.L("TOURNAMENT FINAL", "ИТОГИ ТУРНИРА"), name, text3, (dataPlayer == null) ? new CardFigure[2]
		{
			new CardFigure(text, "#1", winner, "team"),
			new CardFigure(text2, "#2", runnerUp, "team")
		} : new CardFigure[3]
		{
			new CardFigure(text, "#1", winner, "team"),
			PlayerFigure(dataPlayer, "MVP"),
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
		if (Enumerable.Any<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Key == article.Key)))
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
			int num = Enumerable.Count<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => a.Day == article.Day && !a.MyClub && (a.Desk == Desk.Lineup || a.Desk == Desk.Tournaments) && a.Direct));
			bool flag = article.MyClub || article.Evidence == "broadcast" || num < 2;
			article = article with
			{
				Direct = flag,
				PendingMail = flag
			};
		}
		State.Feed.Add(article);
		_pendingMail |= article.PendingMail;
		if (State.Feed.Count > 300)
		{
			HashSet<string> protectedTopics = Enumerable.ToHashSet<string>(Enumerable.Select<MarketStory, string>((System.Collections.Generic.IEnumerable<MarketStory>)State.MarketStories, (Func<MarketStory, string>)((MarketStory s) => s.Key)), (IEqualityComparer<string>)(object)StringComparer.Ordinal);
			Article article2 = Enumerable.MinBy<Article, int>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => !a.PendingMail && !protectedTopics.Contains(TopicKey(a)))), (Func<Article, int>)((Article a) => a.Day)) ?? Enumerable.MinBy<Article, int>(Enumerable.Where<Article>((System.Collections.Generic.IEnumerable<Article>)State.Feed, (Func<Article, bool>)((Article a) => !a.PendingMail)), (Func<Article, int>)((Article a) => a.Day));
			if (article2 != null)
			{
				State.Feed.Remove(article2);
				State.ChannelReadKeys.Remove(article2.Key);
			}
		}
		Revision++;
		_store.Changed();
		return true;
	}

	internal void Flush()
	{
		if (_pendingMail)
		{
			bool pendingMail = false;
			for (int i = 0; i < State.Feed.Count; i++)
			{
				Article article = State.Feed[i];
				if (article.PendingMail)
				{
					if (article.DeliverAfter > _day)
					{
						pendingMail = true;
						continue;
					}
					State.Feed[i] = article with
					{
						PendingMail = false
					};
					_store.Changed();
				}
			}
			_pendingMail = pendingMail;
		}
		_store.Flush();
	}

	static WireEngine()
	{
		Announced = typeof(PlayerOfYearEngine).GetMethod("IsPlaceAnnounced", (BindingFlags)52);
		Contributor[] obj = new Contributor[10]
		{
			new Contributor("Freya", "analyst", "desk", EditorialBeat.Swiss, EditorialBeat.Competition),
			null,
			null,
			null,
			null,
			null,
			null,
			null,
			null,
			null
		};
		obj[1] = new Contributor("BanKs", "analyst", "interview", EditorialBeat.Roster, EditorialBeat.Agreement, EditorialBeat.Loan);
		obj[2] = new Contributor("Machine", "analyst", "decider", EditorialBeat.Performance, EditorialBeat.Swiss);
		obj[3] = new Contributor("Scrawny", "analyst", "scoreline", EditorialBeat.Performance, EditorialBeat.Competition);
		obj[4] = new Contributor("Hawka", "analyst", "veto", EditorialBeat.Performance, EditorialBeat.Swiss);
		obj[5] = new Contributor("steel", "analyst", "calling", EditorialBeat.Roster, EditorialBeat.Performance);
		obj[6] = new Contributor("voo", "creator", "practice", EditorialBeat.Development, EditorialBeat.Performance);
		obj[7] = new Contributor("n0thing", "creator", "trade", EditorialBeat.Development, EditorialBeat.Roster);
		obj[8] = new Contributor("Shadowkek", "streamer", "prediction", EditorialBeat.Swiss, EditorialBeat.Performance);
		obj[9] = new Contributor("Mokrivskyi", "streamer", "watch", EditorialBeat.Swiss, EditorialBeat.Roster);
		CommunityGuests = obj;
		Contributor[] array2 = new Contributor[26];
		array2[0] = new Contributor("KRL", "insider", "register", EditorialBeat.Negotiation, EditorialBeat.Competition, EditorialBeat.Agreement, EditorialBeat.Loan);
		array2[1] = new Contributor("Alejandro Gomis", "insider", "timeline", EditorialBeat.Competition, EditorialBeat.Negotiation);
		array2[2] = new Contributor("harumi", "insider", "bench", EditorialBeat.Listing, EditorialBeat.Negotiation, EditorialBeat.Roster);
		array2[3] = new Contributor("OverDrive", "insider", "roles", EditorialBeat.Competition, EditorialBeat.Negotiation, EditorialBeat.Roster, EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[4] = new Contributor("NeL", "insider", "timeline", EditorialBeat.Agreement, EditorialBeat.Competition, EditorialBeat.Loan);
		array2[5] = new Contributor("DRAFT5", "insider", "region", EditorialBeat.Negotiation, EditorialBeat.Competition, EditorialBeat.Loan);
		array2[6] = new Contributor("RETAKE NEWS", "media", "results", EditorialBeat.Roster, EditorialBeat.Listing, EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[7] = new Contributor("Bleh", "analyst", "maps", EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[8] = new Contributor("launders", "analyst", "damage", EditorialBeat.Performance, EditorialBeat.Development);
		array2[9] = new Contributor("SPUNJ", "analyst", "maps", EditorialBeat.Performance, EditorialBeat.Roster);
		array2[10] = new Contributor("Pimp", "analyst", "sample", EditorialBeat.Performance, EditorialBeat.Roster, EditorialBeat.Swiss);
		array2[11] = new Contributor("Mauisnake", "analyst", "roles", EditorialBeat.Performance, EditorialBeat.Roster);
		array2[12] = new Contributor("YNk", "analyst", "roles", EditorialBeat.Roster, EditorialBeat.Development);
		array2[13] = new Contributor("kassad", "analyst", "bench", EditorialBeat.Roster, EditorialBeat.Development);
		array2[14] = new Contributor("striker", "analyst", "sample", EditorialBeat.Performance, EditorialBeat.Development);
		array2[15] = new Contributor("StRoGo", "streamer", "close", EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[16] = new Contributor("m3wsu", "streamer", "broadcast", EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[17] = new Contributor("SHOKE", "streamer", "scene", EditorialBeat.Swiss, EditorialBeat.Roster, EditorialBeat.Performance);
		array2[18] = new Contributor("deko", "streamer", "maps", EditorialBeat.Performance);
		array2[19] = new Contributor("fl0m", "streamer", "maps", EditorialBeat.Performance);
		array2[20] = new Contributor("ohnePixel", "streamer", "close", EditorialBeat.Performance);
		array2[21] = new Contributor("Zeus", "analyst", "calling", EditorialBeat.Roster, EditorialBeat.Swiss);
		array2[22] = new Contributor("Marsel", "analyst", "fit", EditorialBeat.Roster, EditorialBeat.Development);
		array2[23] = new Contributor("Thorin", "analyst", "historical", EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[24] = new Contributor("Evelone", "streamer", "close", EditorialBeat.Performance, EditorialBeat.Swiss);
		array2[25] = new Contributor("CS3NEWS", "media", "bracket", EditorialBeat.Swiss, EditorialBeat.Competition);
		Contributors = Enumerable.ToArray<Contributor>(Enumerable.Concat<Contributor>((System.Collections.Generic.IEnumerable<Contributor>)array2, (System.Collections.Generic.IEnumerable<Contributor>)CommunityGuests));
		FaZeTimeline = new HistoricalMove[4]
		{
			new HistoricalMove("elige-faze", "EliGE", "FaZe", 1, 10, Loan: false),
			new HistoricalMove("s1mple-faze", "s1mple", "FaZe", 5, 5, Loan: true),
			new HistoricalMove("s1mple-bcgame", "s1mple", "BC.Game", 7, 28, Loan: false),
			new HistoricalMove("elige-liquid", "EliGE", "Liquid", 9, 26, Loan: false, "FaZe")
		};
		ScoutVoices = new string[5] { "RETAKE NEWS", "OverDrive", "harumi", "YNk", "Marsel" };
		HashSet<string> obj2 = new HashSet<string>((IEqualityComparer<string>)(object)StringComparer.OrdinalIgnoreCase);
		obj2.Add("s1mple");
		obj2.Add("EliGE");
		obj2.Add("chopper");
		obj2.Add("deko");
		obj2.Add("StRoGo");
		obj2.Add("m3wsu");
		obj2.Add("dupreeh");
		obj2.Add("device");
		obj2.Add("gla1ve");
		SpotlightNames = obj2;
	}
}
