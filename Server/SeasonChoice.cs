using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Seasons;

namespace SeasonalCharacter.Server;

/// <summary>A season players can choose. A file is one if it says "isSeason", and what's in other files is there in every season.</summary>
/// <param name="Id">Made from the name, so that characters can note it.</param>
/// <param name="Number">Null for seasons that aren't the game's own.</param>
/// <param name="Tag">Short name for the cards.</param>
/// <param name="GameLogo">The game has this season's logo.</param>
/// <param name="Logo">Where the game gets the logo otherwise. Without one it writes the name.</param>
public sealed record Season(string Id, int? Number, string Name, string Tag, bool GameLogo, string? Logo, string? Description);

/// <summary>
/// Which modifiers belong to which season. A modifier can be in several seasons with other values. Each season then has its own
/// version with its own ID, and a character can have one of them.
/// </summary>
public sealed class SeasonChoice
{
    private const string Note = "seasonalCharacterSeasons";

    /// <summary>Sent along with the picks when a character is made without a season.</summary>
    public static readonly string None = MakeId("season:none");

    /// <summary>The game's own by number, then the others by name.</summary>
    public List<Season> All { get; } = [];

    /// <summary>By modifier ID. The ones that aren't here are in every season.</summary>
    public Dictionary<string, string> SeasonOf { get; } = [];

    /// <summary>By modifier ID: all versions of it, oldest season first. Only for modifiers with more than one.</summary>
    public Dictionary<string, List<string>> Versions { get; } = [];

    /// <summary>By modifier ID: the same text for modifiers that do the same for the same points.</summary>
    public Dictionary<string, string> Values { get; } = [];

    /// <summary>Files that aren't a season, with how many modifiers of their own they have.</summary>
    public List<(string Name, int Count)> AddOns { get; } = [];

    /// <summary>Characters with modifiers from before seasons could be chosen have the first one.</summary>
    public string First { get; set; } = IdOf("Kord Breach");

    public static string IdOf(string season) => MakeId($"season:{season}");

    /// <summary>An ID like the game's own that's always the same for the same text.</summary>
    public static string MakeId(string from)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(from.ToLowerInvariant()));
        return Convert.ToHexStringLower(hash)[..24];
    }

    /// <summary>The seasons a character has.</summary>
    public List<string> Of(SptProfile? profile)
    {
        if (profile?.SptData?.ExtensionData?.TryGetValue(Note, out var note) != true)
        {
            return profile?.CharacterData?.PmcData?.SeasonalPerks is { Count: > 0 } ? [First] : [];
        }
        return [.. (note?.ToString() ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>
    /// The seasons a character has after the player changed them. One whose file isn't there at the moment stays, for when it's back.
    /// </summary>
    public List<string> Change(List<string> current, List<string>? requested)
    {
        if (requested is null) return current;
        var missing = current.Where(id => All.All(s => s.Id != id));
        return [.. missing, .. All.Select(s => s.Id).Where(requested.Contains)];
    }

    public static void Save(SptProfile profile, IEnumerable<string> seasons)
    {
        if (profile.SptData?.ExtensionData is { } notes) notes[Note] = string.Join(',', seasons);
    }

    public bool IsIn(string? season, ICollection<string> chosen) => season is null || chosen.Contains(season);
    public bool IsIn(SeasonalPerk perk, ICollection<string> chosen) => IsIn(SeasonOf.GetValueOrDefault(perk.Id.ToString()), chosen);

    /// <summary>Takes the seasons out of what the game sent. A game without that page sends none, and gets the first season.</summary>
    public List<string> TakeFrom(List<string> requested)
    {
        var none = requested.Remove(None);
        var chosen = All.Where(s => requested.Remove(s.Id)).Select(s => s.Id).ToList();
        return chosen.Count > 0 || none ? chosen : [First];
    }

    /// <summary>One version of each. The newest counts, unless they're all the same.</summary>
    public List<SeasonalPerk> OneOfEach(List<SeasonalPerk> perks) => [.. perks.Where(perk => IsTheOne(perk.Id.ToString(), perks))];

    private bool IsTheOne(string id, List<SeasonalPerk> perks)
    {
        if (!Versions.TryGetValue(id, out var versions)) return true;
        var present = versions.Where(version => perks.Any(p => p.Id.ToString() == version)).ToList();
        var areEqual = present.Select(version => Values.GetValueOrDefault(version)).Distinct().Count() == 1;
        return id == (areEqual ? present[0] : present[^1]);
    }

    /// <summary>Whether they're the same modifier, maybe from two seasons.</summary>
    public bool Same(SeasonalPerk a, SeasonalPerk b) =>
        a.Id == b.Id || Versions.GetValueOrDefault(a.Id.ToString())?.Contains(b.Id.ToString()) == true;

    /// <summary>Two versions of the same modifier among these, if there are any.</summary>
    public (string, string)? Twice(IEnumerable<SeasonalPerk> perks)
    {
        var ids = perks.Select(p => p.Id.ToString()).ToHashSet();
        foreach (var id in ids)
        {
            var other = Versions.GetValueOrDefault(id)?.FirstOrDefault(version => version != id && ids.Contains(version));
            if (other is not null) return (id, other);
        }
        return null;
    }

    /// <summary>For the game.</summary>
    public void Describe(JsonObject info, SeasonData data)
    {
        info["noSeason"] = None;
        info["seasons"] = new JsonArray([.. All.Select(DescribeSeason)]);
        info["commonIds"] = new JsonArray([.. data.Common.Select(p => (JsonNode)p.Id.ToString())]);
        info["required"] = new JsonArray([.. data.Required.Select(id => (JsonNode)id)]);
        info["needs"] = new JsonObject(data.Needs.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
        info["seasonOf"] = new JsonObject(SeasonOf.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
        info["versions"] = new JsonArray([.. Versions.Values.Distinct().Select(DescribeVersions)]);
        info["addOns"] = new JsonArray([.. AddOns.Select(a => new JsonObject { ["name"] = a.Name, ["count"] = a.Count })]);

        JsonNode DescribeSeason(Season season) => new JsonObject
        {
            ["id"] = season.Id,
            ["number"] = season.Number,
            ["name"] = season.Name,
            ["tag"] = season.Tag,
            ["gameLogo"] = season.GameLogo,
            ["logo"] = season.Logo,
            ["description"] = season.Description,
            ["common"] = CountOf(data.Common, season.Id),
            ["personal"] = CountOf(data.Personal, season.Id),
        };
        int CountOf(List<SeasonalPerk> perks, string season) => perks.Count(p => SeasonOf.GetValueOrDefault(p.Id.ToString()) == season);
        JsonNode DescribeVersions(List<string> versions) =>
            new JsonArray([.. versions.Select(id => new JsonObject { ["id"] = id, ["value"] = Values.GetValueOrDefault(id) })]);
    }
}
