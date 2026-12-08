namespace CS2Wire;

internal sealed record Contributor(string Name, string Kind, string Lens, params EditorialBeat[] Beats);
