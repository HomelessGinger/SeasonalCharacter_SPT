using System.Text.Json.Nodes;

namespace SeasonalCharacter;

/// <param name="Common">How many common modifiers it has.</param>
/// <param name="Personal">How many personal modifiers it has.</param>
internal sealed record Season(
    string Id, int? Number, string Name, string Tag, bool GameLogo, string? Logo, string? Description, int Common, int Personal);

/// <summary>The seasons the server half found in its files. With an older server half there are none, and everything is shown.</summary>
internal static class SeasonList
{
    private static List<Season>? _all;
    private static List<string>? _common;
    private static HashSet<string>? _required;
    private static Dictionary<string, string>? _needs;
    private static Dictionary<string, string>? _seasonOf;
    private static Dictionary<string, List<(string, string)>>? _versions;

    public static List<Season> All => _all ??= [.. ListOf("seasons").Select(s => Read(s!))];

    public static List<(string Name, int Count)> AddOns => [.. ListOf("addOns").Select(a => ((string)a!["name"]!, (int)a["count"]!))];

    /// <summary>The ID that stands for "no season". Null with an older server half.</summary>
    public static string? None => (string?)ServerInfo.Get()["noSeason"];

    /// <summary>The IDs of all common modifiers.</summary>
    public static List<string> Common => _common ??= [.. ListOf("commonIds").Select(x => (string)x!)];

    /// <summary>Common modifiers that can't be switched off.</summary>
    public static HashSet<string> Required => _required ??= [.. ListOf("required").Select(x => (string)x!)];

    /// <summary>By ID of a common modifier: the one it can't be on without.</summary>
    public static Dictionary<string, string> Needs => _needs ??= MapOf("needs");

    /// <summary>The season a modifier is from. Null for one from an add-on.</summary>
    public static string? Of(string id)
    {
        _seasonOf ??= MapOf("seasonOf");
        return _seasonOf.GetValueOrDefault(id);
    }

    /// <summary>
    /// A modifier in every season that has it, oldest first. The value is the same if they do the same for the same points.
    /// </summary>
    public static List<(string Id, string Value)>? Versions(string id)
    {
        if (_versions is null)
        {
            _versions = [];
            foreach (var group in ListOf("versions"))
            {
                var versions = group!.AsArray().Select(v => ((string)v!["id"]!, (string?)v["value"] ?? "")).ToList();
                foreach (var (version, _) in versions) _versions[version] = versions;
            }
        }
        return _versions.GetValueOrDefault(id);
    }

    private static Dictionary<string, string> MapOf(string key) =>
        (ServerInfo.Get()[key]?.AsObject() ?? []).ToDictionary(x => x.Key, x => (string)x.Value!);

    private static JsonArray ListOf(string key) => ServerInfo.Get()[key]?.AsArray() ?? [];

    private static Season Read(JsonNode season) => new(
        Id: (string)season["id"]!,
        Number: (int?)season["number"],
        Name: (string)season["name"]!,
        Tag: (string)season["tag"]!,
        GameLogo: (bool)season["gameLogo"]!,
        Logo: (string?)season["logo"],
        Description: (string?)season["description"],
        Common: (int)season["common"]!,
        Personal: (int)season["personal"]!);
}
