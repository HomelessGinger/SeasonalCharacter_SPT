namespace SeasonalCharacter;

/// <summary>What happens to the picked modifiers when the player adds a season to an existing character, or takes one off.</summary>
/// <param name="had">The modifiers the character has.</param>
/// <param name="hadSeasons">The seasons the character has.</param>
/// <param name="picked">The modifiers it gets if this is saved. This changes them.</param>
internal sealed class SeasonSwitch(HashSet<string> had, HashSet<string> hadSeasons, HashSet<string> picked)
{
    private static HashSet<string> Seasons => Choice.Now.Seasons;

    /// <summary>
    /// The season's common modifiers are on, like for a new character. What's already picked stays, also if the new season has other
    /// values for it.
    /// </summary>
    public void Add(string season)
    {
        KeepVersions();
        var others = Seasons.ToHashSet();
        Seasons.Add(season);
        if (hadSeasons.Contains(season)) TakeBack(season);
        foreach (var id in SeasonList.Common.Where(id => SeasonList.Of(id) == season))
        {
            var versions = VersionsOf(id).ToList();
            if (picked.Overlaps(versions) || ServerInfo.AtStartOnly.Contains(id)) continue;
            // Another season has it too, and the player switched it off there: just now, or the character doesn't have it.
            var isOff = IsIn(versions, others) || (IsIn(versions, hadSeasons) && !had.Overlaps(versions));
            if (!isOff || Choice.Now.Requires(id)) Pick(id);
        }
        Links.Clean(picked);
    }

    /// <summary>The season's modifiers go, or change to the version of a season that stays.</summary>
    /// <returns>A modifier that can't be removed, which means the season stays. Null if it's gone.</returns>
    public string? Remove(string season)
    {
        var permanent = had.FirstOrDefault(id => SeasonList.Of(id) == season && ServerInfo.Permanent.Contains(id));
        if (permanent is not null) return permanent;
        KeepVersions();
        Seasons.Remove(season);
        foreach (var id in picked.Where(id => SeasonList.Of(id) == season).ToList())
        {
            picked.Remove(id);
            var other = Choice.Now.Current(id);
            if (other != id && (had.Contains(other) || !ServerInfo.AtStartOnly.Contains(other))) Pick(other);
        }
        Links.Clean(picked);
        return null;
    }

    /// <summary>The player changed their mind, so the character's own modifiers of this season are back.</summary>
    private void TakeBack(string season)
    {
        foreach (var id in had.Where(id => SeasonList.Of(id) == season).ToList())
        {
            picked.ExceptWith(VersionsOf(id));
            Pick(id);
        }
    }

    /// <summary>With another set of seasons another version would count, unless the player has picked one.</summary>
    private void KeepVersions()
    {
        foreach (var id in picked) Choice.Now.Pick(id);
    }

    private void Pick(string id)
    {
        Choice.Now.Pick(id);
        picked.Add(id);
    }

    private static bool IsIn(List<string> versions, HashSet<string> seasons) =>
        versions.Any(id => SeasonList.Of(id) is { } season && seasons.Contains(season));

    private static IEnumerable<string> VersionsOf(string id) => SeasonList.Versions(id)?.Select(v => v.Id) ?? [id];
}
