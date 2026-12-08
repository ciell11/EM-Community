namespace CS2Wire;

internal sealed record MarketDetails(
	string Player,
	string From,
	string To,
	string Status,
	bool Loan,
	int Months = 0,
	int EffectiveDay = -1,
	int Fee = 0,
	string Source = "");
