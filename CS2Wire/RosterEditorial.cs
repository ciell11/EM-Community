namespace CS2Wire;

internal sealed record RosterEditorial(
	int Added,
	int Removed,
	int Core,
	int Bench,
	string Captain,
	string Sniper,
	bool ReserveOnly,
	bool ChangedCaller);
