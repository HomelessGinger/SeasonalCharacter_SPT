using System.Text.Json.Nodes;
using SPTushonka.Common.Http;

namespace SeasonalCharacter;

/// <summary>What the server half knows about the modifiers and the game doesn't. Asked for once, the first time it's needed.</summary>
internal static class ServerInfo
{
    private static JsonObject? _reply;

    public static bool CanEdit => Plugin.AllowEditing.Value && Get().ContainsKey("permanent");

    /// <summary>Modifiers that can't be removed once a character has them.</summary>
    public static HashSet<string> Permanent => _permanent ??= [.. (Get()["permanent"]?.AsArray() ?? []).Select(x => (string)x!)];
    private static HashSet<string>? _permanent;

    public static JsonObject Get()
    {
        if (_reply is not null) return _reply;
        try { _reply = JsonNode.Parse(RequestHandler.GetJson("/seasonalcharacter/info"))!.AsObject(); }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The server half of the mod didn't answer, so editing and add-on effects are off. Are both halves the same version? {e.Message}");
            _reply = [];
        }
        return _reply;
    }
}
