using System.Text.Json.Nodes;
using SPTushonka.Common.Http;

namespace SeasonalCharacter;

/// <summary>How a modifier's deadline stands.</summary>
internal sealed record Deadline(string State, DateTime Ends, TimeSpan Left);

/// <summary>How the flea market stands for a character whose modifier opens it later.</summary>
/// <param name="Allowed">Items the open market takes although they're banned.</param>
/// <param name="Never">Items it doesn't take although it has no levels.</param>
internal sealed record MarketState(string Modifier, string Task, string State, DateTime Ends, TimeSpan Left, double Liters, double Needed,
    List<string> Allowed, List<string> Never);

/// <summary>What the server half knows about the modifiers and the game doesn't. Asked for once, the first time it's needed.</summary>
internal static class ServerInfo
{
    private static JsonObject? _reply;
    private static HashSet<string>? _permanent;
    private static HashSet<string>? _atStartOnly;

    public static bool CanEdit => Plugin.AllowEditing.Value && Get().ContainsKey("permanent");

    /// <summary>Modifiers that can't be removed once a character has them.</summary>
    public static HashSet<string> Permanent => _permanent ??= Ids("permanent");

    /// <summary>Modifiers that only a new character can get.</summary>
    public static HashSet<string> AtStartOnly => _atStartOnly ??= Ids("atStartOnly");

    /// <summary>How the character's deadlines stand, by modifier ID. As of the last time the character was asked for.</summary>
    public static Dictionary<string, Deadline> Deadlines { get; private set; } = [];

    /// <summary>Null if the character has no such modifier. As of the last time the character was asked for.</summary>
    public static MarketState? Market { get; private set; }

    /// <summary>The seasons of the character that's playing. They're asked for each time, since a new character can have others.</summary>
    public static List<string> CharacterSeasons()
    {
        try
        {
            return [.. AskForCharacter()["seasons"]!.AsArray().Select(id => (string)id!)];
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The server half didn't say which seasons this character has: {e.Message}");
            return [.. SeasonList.All.Select(s => s.Id)];
        }
    }

    /// <summary>Asks the server half again how Deadlines and Market stand.</summary>
    public static void UpdateCharacter() => CharacterSeasons();

    /// <summary>What to tell the player if a missed deadline is why there's no character.</summary>
    public static string? Wiped()
    {
        try
        {
            return (string?)AskForCharacter()["wiped"];
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The server half didn't say whether the character was wiped: {e.Message}");
            return null;
        }
    }

    public static JsonObject Get()
    {
        if (_reply is not null) return _reply;
        try
        {
            _reply = JsonNode.Parse(RequestHandler.GetJson("/seasonalcharacter/info"))!.AsObject();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The server half of the mod didn't answer, so editing and add-on effects are off. Are both halves the same version? {e.Message}");
            _reply = [];
        }
        return _reply;
    }

    /// <summary>A list of IDs in the reply, empty if it isn't there.</summary>
    public static HashSet<string> Ids(string key) => [.. (Get()[key]?.AsArray() ?? []).Select(id => (string)id!)];

    /// <summary>Also updates Deadlines and Market.</summary>
    private static JsonObject AskForCharacter()
    {
        Deadlines = [];
        Market = null;
        var character = JsonNode.Parse(RequestHandler.GetJson("/seasonalcharacter/character"))!.AsObject();
        Deadlines = (character["deadlines"]?.AsObject() ?? []).ToDictionary(entry => entry.Key, entry => ReadDeadline(entry.Value!));
        if (character["market"] is { } market) Market = ReadMarket(market);
        return character;
    }

    private static Deadline ReadDeadline(JsonNode deadline) =>
        new((string)deadline["state"]!, LocalTime(deadline["ends"]), Seconds(deadline["left"]));

    private static MarketState ReadMarket(JsonNode market) => new(
        (string)market["modifier"]!,
        (string)market["task"]!,
        (string)market["state"]!,
        LocalTime(market["ends"]),
        Seconds(market["left"]),
        (double)market["liters"]!,
        (double)market["needed"]!,
        OptionalIds(market["allowed"]),
        OptionalIds(market["never"]));

    private static DateTime LocalTime(JsonNode? unixSeconds) => DateTimeOffset.FromUnixTimeSeconds((long)unixSeconds!).LocalDateTime;

    private static TimeSpan Seconds(JsonNode? seconds) => TimeSpan.FromSeconds((long)seconds!);

    private static List<string> OptionalIds(JsonNode? list) => (list as JsonArray)?.Select(id => (string)id!).ToList() ?? [];
}
