using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Seasons;

namespace SeasonalCharacter.Server;

/// <summary>Finds the modifiers that are in several seasons, and the ones that can't be combined or need each other.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonLinks(SeasonData data, SeasonFolder folder, SeasonTexts texts, ISptLogger<SeasonFiles> logger)
{
    /// <summary>What a modifier says about others, for when all files are read.</summary>
    /// <param name="Given">The game's ID for it, which the modifier itself doesn't have if an older season does.</param>
    /// <param name="Season">Whose file it's from.</param>
    public sealed record Link(string Given, string? SameAs, List<string> Conflicts, string? Needs, string Season);

    private readonly Dictionary<string, Link> _links = [];

    public void Add(string modifierId, Link link) => _links[modifierId] = link;

    /// <summary>Connects versions and conflicts, once all files are read.</summary>
    public void Connect(IReadOnlyDictionary<string, string> english)
    {
        SortSeasons();
        ConnectNeeds();
        foreach (var list in new[] { data.Common, data.Personal })
        {
            foreach (var versions in GroupVersions(list).Where(g => g.Count > 1)) JoinVersions(versions, english);
        }
        foreach (var (id, link) in _links)
        {
            if (id != link.Given) texts.UseGameTexts(id, link.Given, english);
        }
        foreach (var perk in data.Personal.ToList()) ExcludeConflicts(perk);
    }

    private void SortSeasons()
    {
        var seasons = data.Seasons.All;
        // Without its file, the first season is only there as long as SPT's own data is.
        if (seasons.All(s => s.Id != folder.FirstSeason) && data.All.Any(p => SeasonOf(p) == folder.FirstSeason))
            seasons.Add(new(folder.FirstSeason, 1, "Kord Breach", "S1", true, null, null));

        var sorted = seasons.OrderBy(s => s.Number ?? int.MaxValue).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        seasons.Clear();
        seasons.AddRange(sorted);
    }

    /// <summary>Puts the versions of each modifier together, oldest season first. A season has at most one version.</summary>
    private List<List<SeasonalPerk>> GroupVersions(List<SeasonalPerk> perks)
    {
        var groups = new List<List<SeasonalPerk>>();
        var oldestFirst = perks.Where(p => SeasonOf(p) is not null).OrderBy(p => data.Seasons.All.FindIndex(s => s.Id == SeasonOf(p)));
        foreach (var perk in oldestFirst)
        {
            var group = groups.FirstOrDefault(g =>
                g.All(other => SeasonOf(other) != SeasonOf(perk)) && g.Any(other => AreVersions(other, perk)));
            if (group is null) groups.Add([perk]);
            else group.Add(perk);
        }
        return groups;
    }

    private bool AreVersions(SeasonalPerk older, SeasonalPerk newer)
    {
        if (GivenId(older) == GivenId(newer)) return true;
        if (IsCalled(older, SameAs(newer) ?? data.NameOf(newer))) return true;
        return SameAs(older) is { } name && IsCalled(newer, name);
    }

    private void JoinVersions(List<SeasonalPerk> perks, IReadOnlyDictionary<string, string> english)
    {
        var versions = perks.Select(IdOf).ToList();
        foreach (var perk in perks)
        {
            data.Seasons.Versions[IdOf(perk)] = versions;
            if (perk.ImageUrl == data.FallbackImage)
                perk.ImageUrl = perks.FirstOrDefault(p => p.ImageUrl != data.FallbackImage)?.ImageUrl ?? perk.ImageUrl;
            texts.ShareWithVersion(IdOf(perk), versions[0], english);
        }
    }

    private void ExcludeConflicts(SeasonalPerk perk)
    {
        foreach (var version in VersionsOf(perk))
        {
            if (version != perk) Exclude(perk, version);
        }
        if (!_links.TryGetValue(IdOf(perk), out var link)) return;

        foreach (var name in link.Conflicts)
        {
            var conflicting = data.Personal.Where(p => p != perk && IsCalled(p, name)).ToList();
            if (conflicting.Count == 0 && !IsKnown(name))
                logger.Warning($"[Seasonal Character] {link.Season}: \"{data.NameOf(perk)}\" conflicts with \"{name}\", which doesn't exist");

            foreach (var version in VersionsOf(perk))
            {
                foreach (var other in conflicting.SelectMany(VersionsOf).Distinct())
                {
                    if (version == other) continue;
                    // Within a season its own rules count. Between seasons, a conflict in one of them is enough.
                    if (version != perk && SeasonOf(other) is { } season && season == SeasonOf(version)) continue;
                    Exclude(version, other);
                    Exclude(other, version);
                }
            }
        }
    }

    /// <summary>One without the modifier it needs is left out, and so are the ones that need that one.</summary>
    private void ConnectNeeds()
    {
        data.Needs.Clear();
        while (data.Common.FirstOrDefault(IsAlone) is { } alone)
        {
            data.Common.Remove(alone);
            var link = _links[IdOf(alone)];
            logger.Info($"[Seasonal Character] {link.Season}: \"{data.NameOf(alone)}\" is off, because it needs \"{link.Needs}\". To use it without that, delete its \"needs\"");
        }
    }

    private bool IsAlone(SeasonalPerk perk)
    {
        if (_links.GetValueOrDefault(IdOf(perk)) is not { Needs: { } name }) return false;
        var found = data.Common.Where(p => p != perk && IsCalled(p, name)).ToList();
        var needed = found.FirstOrDefault(p => SeasonOf(p) == SeasonOf(perk)) ?? found.FirstOrDefault();
        if (needed is null) return true;
        data.Needs[IdOf(perk)] = IdOf(needed);
        return false;
    }

    private static void Exclude(SeasonalPerk perk, SeasonalPerk other)
    {
        perk.MutuallyExclusiveSeasonalPerkIds ??= [];
        if (!perk.MutuallyExclusiveSeasonalPerkIds.Contains(other.Id)) perk.MutuallyExclusiveSeasonalPerkIds.Add(other.Id);
    }

    private static string IdOf(SeasonalPerk perk) => perk.Id.ToString();
    private string GivenId(SeasonalPerk perk) => _links.GetValueOrDefault(IdOf(perk))?.Given ?? IdOf(perk);
    private string? SameAs(SeasonalPerk perk) => _links.GetValueOrDefault(IdOf(perk))?.SameAs;
    private string? SeasonOf(SeasonalPerk perk) => data.Seasons.SeasonOf.GetValueOrDefault(IdOf(perk));

    /// <summary>All versions of a personal modifier, with itself.</summary>
    private List<SeasonalPerk> VersionsOf(SeasonalPerk perk) =>
        data.Seasons.Versions.TryGetValue(IdOf(perk), out var versions)
            ? data.Personal.Where(p => versions.Contains(IdOf(p))).ToList()
            : [perk];

    /// <summary>Files can name a modifier by its ID, the game's ID or its name.</summary>
    private bool IsCalled(SeasonalPerk perk, string name) =>
        IdOf(perk) == name || GivenId(perk) == name || data.NameOf(perk).Equals(name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Also true for modifiers that are switched off.</summary>
    private bool IsKnown(string name) => data.Names.Any(n => n.Key == name || n.Value.Equals(name, StringComparison.OrdinalIgnoreCase));
}
