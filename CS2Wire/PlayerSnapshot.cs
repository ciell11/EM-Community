namespace CS2Wire;

internal sealed record PlayerSnapshot(
	string Name,
	string Team,
	string Club,
	int Age,
	bool Retired,
	bool Academy,
	bool Captain,
	bool Main,
	RetirementStaffOutcome Retirement,
	bool WantsMove = false,
	string LoanParent = "",
	string Role = "");
