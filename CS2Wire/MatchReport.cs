using System.Collections.Generic;

namespace CS2Wire;

internal sealed record MatchReport(
	string Id,
	int Day,
	string Tournament,
	TypeMatch Stage,
	string Winner,
	string Loser,
	int MapsWon,
	int MapsLost,
	SeriesSnapshot Details = null);

internal sealed record SeriesSnapshot(
	string[] Maps,
	List<SeriesLine> Lines,
	string TurningPoint,
	bool ReverseSweep,
	bool Sweep,
	string MvpId);

internal sealed record SeriesLine(string Player, string Team, int Kills, int Deaths, int Damage, int Rounds)
{
	internal int Difference => Kills - Deaths;

	internal float Adr => (Rounds <= 0) ? 0f : ((float)Damage / (float)Rounds);
}
