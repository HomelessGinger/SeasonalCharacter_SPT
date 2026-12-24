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

    /// <summary>Characters from before seasons could be chosen have the first one.</summary>
    public string First { get; set; } = IdOf("Kord Breach");

    public static string IdOf(string season) => MakeId($"season:{season}");
    public static string MakeId(string from) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(from.ToLowerInvariant())))[..24];

    public List<string> Of(SptProfile? profile) => profile?.SptData?.ExtensionData?.TryGetValue(Note, out var note) == true
        ? [.. (note?.ToString() ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)] : [First];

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
    public List<SeasonalPerk> OneOfEach(List<SeasonalPerk> perks) => [.. perks.Where(p =>
    {
        if (!Versions.TryGetValue(p.Id.ToString(), out var versions)) return true;
        var there = versions.Where(v => perks.Any(x => x.Id.ToString() == v)).ToList();
        return p.Id.ToString() == (there.Select(v => Values.GetValueOrDefault(v)).Distinct().Count() == 1 ? there[0] : there[^1]);
    })];

    /// <summary>Whether they're the same modifier, maybe from two seasons.</summary>
    public bool Same(SeasonalPerk a, SeasonalPerk b) => a.Id == b.Id || Versions.GetValueOrDefault(a.Id.ToString())?.Contains(b.Id.ToString()) == true;

    public (string, string)? Twice(IEnumerable<SeasonalPerk> perks)
    {
        var ids = perks.Select(p => p.Id.ToString()).ToHashSet();
        foreach (var id in ids) if (Versions.GetValueOrDefault(id)?.FirstOrDefault(v => v != id && ids.Contains(v)) is { } other) return (id, other);
        return null;
    }

    /// <summary>For the game.</summary>
    public void Describe(JsonObject info, SeasonData data)
    {
        int Count(List<SeasonalPerk> perks, string season) => perks.Count(p => SeasonOf.GetValueOrDefault(p.Id.ToString()) == season);
        info["noSeason"] = None;
        info["seasons"] = new JsonArray([.. All.Select(s => (JsonNode)new JsonObject
        {
            ["id"] = s.Id, ["number"] = s.Number, ["name"] = s.Name, ["tag"] = s.Tag, ["gameLogo"] = s.GameLogo, ["logo"] = s.Logo, ["description"] = s.Description,
            ["common"] = Count(data.Common, s.Id), ["personal"] = Count(data.Personal, s.Id),
        })]);
        info["commonIds"] = new JsonArray([.. data.Common.Select(p => (JsonNode)p.Id.ToString())]);
        info["required"] = new JsonArray([.. data.Required.Select(x => (JsonNode)x)]);
        info["seasonOf"] = new JsonObject(SeasonOf.Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
        info["versions"] = new JsonArray([.. Versions.Values.Distinct().Select(v => (JsonNode)new JsonArray([.. v.Select(id => (JsonNode)new JsonObject { ["id"] = id, ["value"] = Values.GetValueOrDefault(id) })]))]);
        info["addOns"] = new JsonArray([.. AddOns.Select(a => (JsonNode)new JsonObject { ["name"] = a.Name, ["count"] = a.Count })]);
    }
}
