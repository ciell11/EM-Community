namespace CS2Wire;

internal sealed record DealNote(string PlayerId, string From, string To, int Fee, bool Loan, int Day, int EffectiveDay = -1);
