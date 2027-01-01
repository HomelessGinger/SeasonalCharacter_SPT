using UnityEngine;

namespace SeasonalCharacter;

/// <summary>Seasons, and for each modifier that differs between them the version to use.</summary>
internal sealed class Choice(IEnumerable<string> seasons)
{
    /// <summary>For the screen that's open.</summary>
    public static Choice Now = new([]);

    /// <summary>Whether that's character creation. Otherwise what's chosen isn't for a new character.</summary>
    public static bool Creating;

    public readonly HashSet<string> Seasons = [.. seasons];

    /// <summary>The version the player picked, by the ID of the modifier's oldest version.</summary>
    private readonly Dictionary<string, string> _picked = [];

    public List<Season> Chosen => [.. SeasonList.All.Where(s => Seasons.Contains(s.Id))];

    /// <summary>Whether the logo the game has on its screens is right: it's that of one season, so only when that's the only one.</summary>
    public bool FitsGameLogo => Chosen is [{ GameLogo: true }];

    /// <summary>Whether the modifier is from one of the seasons, or from an add-on.</summary>
    public bool Has(string id) => SeasonList.Of(id) is not { } season || Seasons.Contains(season);

    /// <summary>
    /// What there is to choose from. Seasons with the same values count as one, for which the picked version stands if it's one
    /// of them.
    /// </summary>
    public List<(string Id, string Tag)> Options(string id)
    {
        if (SeasonList.Versions(id) is not { } versions) return [];
        var picked = _picked.GetValueOrDefault(versions[0].Id);
        var options = new List<(string Id, string Tag)>();
        foreach (var sameValue in versions.Where(v => Has(v.Id)).GroupBy(v => v.Value))
        {
            var optionId = sameValue.Any(v => v.Id == picked) ? picked! : sameValue.First().Id;
            options.Add((optionId, string.Join(" + ", sameValue.Select(v => TagOf(v.Id)))));
        }
        return options;
    }

    private static string TagOf(string id) => SeasonList.All.FirstOrDefault(s => s.Id == SeasonList.Of(id))?.Tag ?? "";

    /// <summary>The version that counts: the newest season's until the player picks one.</summary>
    public string Current(string id)
    {
        if (SeasonList.Versions(id) is not { } versions) return id;
        var options = Options(id);
        if (options.Count == 0) return id;
        if (_picked.TryGetValue(versions[0].Id, out var picked) && options.Any(o => o.Id == picked)) return picked;
        var newest = versions.Last(v => Has(v.Id)).Value;
        return versions.First(v => Has(v.Id) && v.Value == newest).Id;
    }

    public void Pick(string id)
    {
        if (SeasonList.Versions(id) is { } versions) _picked[versions[0].Id] = id;
    }

    public bool Shows(string id) => Has(id) && Current(id) == id;

    /// <summary>
    /// Whether it has to stay on. If one of the chosen seasons says so, that counts for the other seasons' versions of it too.
    /// </summary>
    public bool Requires(string id)
    {
        if (SeasonList.Required.Contains(id)) return true;
        return SeasonList.Versions(id) is { } versions && versions.Any(v => Has(v.Id) && SeasonList.Required.Contains(v.Id));
    }

    /// <summary>Where a modifier is from, if there's a need to say so.</summary>
    public string? Tag(string id)
    {
        if (SeasonList.All.Count == 0) return null;
        if (SeasonList.Of(id) is null) return Words.Say("Add-on");
        if (Seasons.Count < 2) return null;
        return Options(id).FirstOrDefault(o => o.Id == id).Tag ?? TagOf(id);
    }

    /// <summary>Keeps a modifier in its place when another version of it is picked.</summary>
    public static string Place(string id) => SeasonList.Versions(id)?[0].Id ?? id;

    /// <summary>Moves cards into the order of the list, with a modifier's versions in the same spot.</summary>
    public static void Sort(List<string> order, Dictionary<string, Transform> cards)
    {
        foreach (var id in order.Where(cards.ContainsKey).OrderBy(Position)) cards[id].SetAsLastSibling();

        int Position(string id)
        {
            var shared = order.IndexOf(Place(id));
            return shared >= 0 ? shared : order.IndexOf(id);
        }
    }
}
