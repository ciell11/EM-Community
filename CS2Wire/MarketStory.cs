namespace CS2Wire;

internal sealed record MarketStory(
	string Player,
	string From,
	string To,
	int Opened,
	string Voice,
	string Key,
	string Signal,
	string[] Suitors = null,
	int LastChange = -1,
	int Round = 0,
	bool Loan = false,
	int Months = 0,
	int EffectiveDay = -1);
