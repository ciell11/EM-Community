using System;
using System.Collections.Generic;

namespace CS2Wire;

internal sealed class WireState
{
	public int Day { get; set; } = -1;

	public int StartDay { get; set; } = -1;

	public int WorldSeed { get; set; }

	public Dictionary<string, DealNote> Deals { get; set; } = new Dictionary<string, DealNote>();

	public Dictionary<string, DealNote> ClubActions { get; set; } = new Dictionary<string, DealNote>();

	public int LastStaffReview { get; set; } = -1;

	public Dictionary<string, StaffSnapshot> Coaches { get; set; } = new Dictionary<string, StaffSnapshot>();

	public int LastScoutReview { get; set; } = -1;

	public int LastMarketPost { get; set; } = -1;

	public List<MarketStory> MarketStories { get; set; } = new List<MarketStory>();

	public bool CommunityIntroduced { get; set; }

	public bool ProfileIntroduced { get; set; }

	public HashSet<string> CalendarNotes { get; set; } = new HashSet<string>();

	public Dictionary<string, int> ScenarioMoves { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

	public HashSet<string> AwardsSeen { get; set; } = new HashSet<string>(StringComparer.Ordinal);

	public Dictionary<string, DisbandWatch> RosterWatches { get; set; } = new Dictionary<string, DisbandWatch>(StringComparer.Ordinal);

	public int LastRanking { get; set; } = -1;

	public List<string> CoveredTeams { get; set; } = new List<string>();

	public Dictionary<string, int> Ranks { get; set; } = new Dictionary<string, int>();

	public List<Article> Feed { get; set; } = new List<Article>();

	public bool ChannelsIntroduced { get; set; }

	public HashSet<string> ChannelReadKeys { get; set; } = new HashSet<string>(StringComparer.Ordinal);

	public Dictionary<string, PlayerSnapshot> Players { get; set; } = new Dictionary<string, PlayerSnapshot>();

	internal void Normalize()
	{
		Deals ??= new Dictionary<string, DealNote>();
		ClubActions ??= new Dictionary<string, DealNote>();
		Coaches ??= new Dictionary<string, StaffSnapshot>();
		MarketStories ??= new List<MarketStory>();
		CalendarNotes ??= new HashSet<string>();
		ScenarioMoves ??= new Dictionary<string, int>(StringComparer.Ordinal);
		AwardsSeen ??= new HashSet<string>(StringComparer.Ordinal);
		RosterWatches ??= new Dictionary<string, DisbandWatch>(StringComparer.Ordinal);
		CoveredTeams ??= new List<string>();
		Ranks ??= new Dictionary<string, int>();
		Feed ??= new List<Article>();
		ChannelReadKeys ??= new HashSet<string>(StringComparer.Ordinal);
		Players ??= new Dictionary<string, PlayerSnapshot>();

		MarketStories.RemoveAll(s => s == null || string.IsNullOrEmpty(s.Player) || string.IsNullOrEmpty(s.From));
		for (int i = 0; i < MarketStories.Count; i++)
		{
			MarketStory s = MarketStories[i];
			if (s.To == null || s.Voice == null || s.Key == null || s.Signal == null)
			{
				MarketStories[i] = s with
				{
					To = s.To ?? "",
					Voice = s.Voice ?? "",
					Key = s.Key ?? "",
					Signal = s.Signal ?? ""
				};
			}
		}
		StripNullValues(Deals);
		StripNullValues(ClubActions);
		StripNullValues(Coaches);
		StripNullValues(RosterWatches);
		StripNullValues(Players);
		CoveredTeams.RemoveAll(string.IsNullOrEmpty);
		Feed.RemoveAll(a => a == null || string.IsNullOrEmpty(a.Key));

		for (int i = 0; i < Feed.Count; i++)
		{
			Article a = Feed[i];
			StoryCard card = a.Card;
			if (card != null && (card.Label == null || card.Title == null || card.Subtitle == null || card.Figures == null))
			{
				card = card with
				{
					Label = card.Label ?? "",
					Title = card.Title ?? "",
					Subtitle = card.Subtitle ?? "",
					Figures = card.Figures ?? Array.Empty<CardFigure>()
				};
			}
			SeriesBoxScore boxScore = a.BoxScore;
			if (boxScore != null && boxScore.Result == null)
			{
				boxScore = boxScore with { Result = "" };
			}
			MatchEditorial matchEditorial = a.MatchEditorial;
			if (matchEditorial != null && (matchEditorial.Maps == null || matchEditorial.Mvp == null))
			{
				matchEditorial = matchEditorial with
				{
					Maps = matchEditorial.Maps ?? Array.Empty<string>(),
					Mvp = matchEditorial.Mvp ?? ""
				};
			}
			RosterEditorial rosterEditorial = a.RosterEditorial;
			if (rosterEditorial != null && (rosterEditorial.Captain == null || rosterEditorial.Sniper == null))
			{
				rosterEditorial = rosterEditorial with
				{
					Captain = rosterEditorial.Captain ?? "",
					Sniper = rosterEditorial.Sniper ?? ""
				};
			}
			if (a.Title == null || a.Body == null || a.SenderKind == null || a.SenderId == null || a.ReportTeam == null || a.Thread == null || a.Byline == null || a.Evidence == null || a.TournamentId == null || a.CommunityAngle == null || a.EditorialQuote == null || !ReferenceEquals(card, a.Card) || !ReferenceEquals(boxScore, a.BoxScore) || !ReferenceEquals(matchEditorial, a.MatchEditorial) || !ReferenceEquals(rosterEditorial, a.RosterEditorial))
			{
				Feed[i] = a with
				{
					Title = a.Title ?? "",
					Body = a.Body ?? "",
					SenderKind = a.SenderKind ?? "",
					SenderId = a.SenderId ?? "",
					ReportTeam = a.ReportTeam ?? "",
					Card = card,
					Thread = a.Thread ?? "",
					Byline = a.Byline ?? "",
					Evidence = a.Evidence ?? "",
					TournamentId = a.TournamentId ?? "",
					BoxScore = boxScore,
					CommunityAngle = a.CommunityAngle ?? "",
					MatchEditorial = matchEditorial,
					RosterEditorial = rosterEditorial,
					EditorialQuote = a.EditorialQuote ?? ""
				};
			}
		}
	}

	private static void StripNullValues<T>(Dictionary<string, T> dict) where T : class
	{
		List<string> bad = null;
		foreach (var kv in dict)
		{
			if (kv.Value == null)
			{
				bad ??= new List<string>();
				bad.Add(kv.Key);
			}
		}
		if (bad != null)
		{
			foreach (string key in bad)
			{
				dict.Remove(key);
			}
		}
	}
}
