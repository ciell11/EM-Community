namespace CS2Wire;

internal sealed record MatchEditorial(
	string[] Maps,
	bool Playoff,
	bool Final,
	bool Major,
	bool Upset,
	bool ReverseSweep,
	bool Overtime,
	string Mvp,
	int WinnerRank,
	int LoserRank);
