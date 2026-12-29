using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SPTarkov.DI.Annotations;

namespace SeasonalCharacter.Server;

/// <summary>Gives the modifiers in the season files their IDs.</summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class ModifierIds(SeasonData data, SeasonFolder folder)
{
    private Dictionary<string, string>? _oldestSeasons;

    /// <summary>By modifier ID: the oldest season that has it. Made when it's first needed, from SPT's own data and all files.</summary>
    private Dictionary<string, string> OldestSeasons => _oldestSeasons ??= FindOldestSeasons();

    [GeneratedRegex("^[0-9a-f]{24}$")] private static partial Regex GameId();

    public static bool IsGameId(string id) => GameId().IsMatch(id);

    public string IdOf(JsonObject modifier, SeasonFile file)
    {
        var given = modifier["id"]?.GetValue<string>();
        if (given is not null && IsGameId(given)) return IdOf(given, file);
        var name = given ?? modifier["name"]?.GetValue<string>() ?? throw new SeasonMistake("it needs an \"id\" or a \"name\"");
        return SeasonChoice.MakeId($"{file.Season}/{name}");
    }

    /// <summary>For a line of "text", which names a modifier by the game's ID.</summary>
    public string TextKeyOf(string key, SeasonFile file) =>
        key.Split(' ', 2) is [var id, var part] && IsGameId(id) ? $"{IdOf(id, file)} {part}" : key;

    /// <summary>Two seasons can have the same modifier. It keeps its ID in the older one, where characters may have it already.</summary>
    private string IdOf(string gameId, SeasonFile file)
    {
        if (!file.IsSeason) return gameId;
        var isOldest = OldestSeasons.GetValueOrDefault(gameId, file.SeasonId) == file.SeasonId;
        return isOldest ? gameId : SeasonChoice.MakeId($"{file.Season}/{gameId}");
    }

    private Dictionary<string, string> FindOldestSeasons()
    {
        var seasons = new Dictionary<string, string>();
        foreach (var perk in data.All) seasons[perk.Id.ToString()] = folder.FirstSeason;
        foreach (var file in folder.Files.Where(f => f.IsSeason))
        {
            foreach (var modifier in file.Modifiers.OfType<JsonObject>())
            {
                if (modifier["id"] is JsonValue value && value.TryGetValue<string>(out var id)) seasons.TryAdd(id, file.SeasonId);
            }
        }
        return seasons;
    }
}
