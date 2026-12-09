namespace CS2Wire;

internal sealed record CommunityCue(string Id, string English, string Russian, string StRoGo, string Evelone)
{
	internal bool HasWatchParty => !string.IsNullOrEmpty(StRoGo) && !string.IsNullOrEmpty(Evelone);
}
