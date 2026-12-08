namespace CS2Wire;

internal sealed record StageResult(
	string Tournament,
	StageType Stage,
	int Day,
	string Team,
	string Opponent,
	int Wins,
	int Losses,
	bool Advanced,
	int MapsWon,
	int MapsLost);
