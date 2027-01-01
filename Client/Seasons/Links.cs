namespace SeasonalCharacter;

/// <summary>Common modifiers that can't be on without another one, so a click on one can change others too.</summary>
internal static class Links
{
    /// <summary>
    /// The modifier and those that change along with it. When it goes on, that's the one it needs, and those that need it, which the
    /// player can still switch off. When it goes off, only those that need it.
    /// </summary>
    public static IEnumerable<string> With(string id, bool on)
    {
        var changed = new List<string> { id };
        if (on)
        {
            for (var needed = NeededBy(id); needed is not null && !changed.Contains(needed); needed = NeededBy(needed)) changed.Add(needed);
        }
        var next = new Queue<string>([id]);
        while (next.TryDequeue(out var current))
        {
            foreach (var other in ThatNeed(current).Where(other => !changed.Contains(other)))
            {
                changed.Add(other);
                next.Enqueue(other);
            }
        }
        return changed;
    }

    public static string? NeededBy(string id) => SeasonList.Needs.TryGetValue(id, out var needed) ? Choice.Now.Current(needed) : null;

    /// <summary>The ones to choose from that need this one, in any season's version.</summary>
    public static IEnumerable<string> ThatNeed(string id) => SeasonList.Needs
        .Where(link => Choice.Now.Shows(link.Key) && Choice.Place(link.Value) == Choice.Place(id))
        .Select(link => link.Key);

    /// <summary>Takes out those without the one they need.</summary>
    public static void Clean(HashSet<string> picked)
    {
        var places = picked.Select(Choice.Place).ToHashSet();
        var alone = picked.Where(id => SeasonList.Needs.TryGetValue(id, out var needed) && !places.Contains(Choice.Place(needed))).ToList();
        if (alone.Count == 0) return;
        picked.ExceptWith(alone);
        Clean(picked);
    }
}
