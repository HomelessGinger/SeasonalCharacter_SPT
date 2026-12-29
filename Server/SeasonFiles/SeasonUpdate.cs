namespace SeasonalCharacter.Server;

/// <summary>
/// Brings a season file up to date and keeps what the player changed in it. It compares three versions: the player's, the one
/// theirs was made from, and the new one. What the player changed, added or deleted stays that way, and the rest comes from the
/// new version, with its comments.
/// </summary>
public static class SeasonUpdate
{
    /// <param name="Kept">What the player changed.</param>
    /// <param name="Both">What the player and the new version both changed. The player's counts.</param>
    public sealed record Result(string Text, List<string> Kept, List<string> Both);

    /// <param name="mine">The player's file.</param>
    /// <param name="bases">Versions the player's file could be made from, newest first. The closest one counts. With none, everything in it counts as the player's.</param>
    /// <param name="fresh">The new version.</param>
    public static Result Merge(string mine, IReadOnlyCollection<string> bases, string fresh)
    {
        var players = new JsonText(mine);
        var current = new JsonText(fresh);
        var origin = bases.Select(text => new JsonText(text)).MinBy(candidate => new SeasonMerger(players, candidate, candidate).Changes);
        var merger = new SeasonMerger(players, origin, current);
        var merged = merger.Text();
        _ = new JsonText(merged); // throws if it can't be read any more
        return new(merged, [.. merger.Kept.Distinct()], [.. merger.Both.Distinct()]);
    }
}
