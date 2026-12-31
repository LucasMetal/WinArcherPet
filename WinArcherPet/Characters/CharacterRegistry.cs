namespace WinArcherPet.Characters;

public sealed record CharacterDescriptor(string Id, string DisplayName);

public static class CharacterRegistry
{
    private sealed record CharacterEntry(string Id, string DisplayName, Func<ICharacterVisual> Factory);

    private static readonly List<CharacterEntry> Entries =
    [
        new("indian_archer", "Little Archer", () => new IndianArcherVisual())
    ];

    public static IReadOnlyList<CharacterDescriptor> GetAll() =>
        Entries.Select(e => new CharacterDescriptor(e.Id, e.DisplayName)).ToList();

    public static ICharacterVisual Create(string id)
    {
        var entry = Entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? Entries[0];
        return entry.Factory();
    }
}
