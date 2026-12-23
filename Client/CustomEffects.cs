using System.Text.Json.Nodes;
using EFT;
using HarmonyLib;
using SPTushonka.Common.Http;

namespace SeasonalCharacter;

/// <summary>
/// For add-ons: effects the game doesn't have, done by another plugin's code. List the effect's ID under "codeEffects" in the
/// season file, call Register from your plugin's Load, and use Of to find out whether a character has it.
/// </summary>
public static class CustomEffects
{
    private static readonly Dictionary<string, Action<Player, JsonObject>?> Registered = [];
    private static Dictionary<string, List<JsonObject>>? _byModifier;
    private static readonly List<(string Modifier, string Effect)> Missing = [];

    /// <param name="effectId">The effectId used in the season file.</param>
    /// <param name="onRaidStart">Optional. Runs at the start of each raid if your character has the effect, once for each modifier with it.</param>
    public static void Register(string effectId, Action<Player, JsonObject>? onRaidStart = null) => Registered[effectId] = onRaidStart;

    /// <summary>The settings of every effect with this ID that the character has, as written in the season file. Empty if it has none.</summary>
    public static IEnumerable<JsonObject> Of(Profile? profile, string effectId) => Active(profile).Where(e => (string?)e["effectId"] == effectId);

    private static List<JsonObject> Active(Profile? profile)
    {
        var found = new List<JsonObject>();
        if (profile?.Perks is not { } perks || Load().Count == 0) return found;
        foreach (var p in perks._activeCommonPerks) Add(p.Id.ToString());
        foreach (var p in perks._activePersonalPerks) Add(p.Id.ToString());
        return found;

        void Add(string id) { if (Load().TryGetValue(id, out var effects)) found.AddRange(effects); }
    }

    private static Dictionary<string, List<JsonObject>> Load()
    {
        if (_byModifier is not null) return _byModifier;
        _byModifier = [];
        try
        {
            var reply = JsonNode.Parse(RequestHandler.GetJson("/seasonalcharacter/effects"))!;
            var server = reply["server"]!.AsArray().Select(x => (string)x!).ToHashSet();
            foreach (var (id, modifier) in reply["modifiers"]!.AsObject())
            {
                _byModifier[id] = modifier!["effects"]!.AsArray().Select(e => e!.AsObject()).ToList();
                foreach (var effect in _byModifier[id].Select(e => (string)e["effectId"]!).Where(e => !Registered.ContainsKey(e) && !server.Contains(e)))
                    Missing.Add(((string)modifier["name"]!, effect));
            }
        }
        catch (Exception e) { Plugin.Log.LogError($"The list of add-on effects couldn't be read, so they're off. Are both halves of the mod the same version? {e.Message}"); }
        return _byModifier;
    }

    internal static void WarnAboutMissing()
    {
        Load();
        foreach (var (modifier, effect) in Missing) Plugin.Log.LogWarning($"\"{modifier}\" won't fully work: the add-on that does \"{effect}\" isn't installed.");
        Missing.Clear();
    }

    internal static void RaidStarted(Player? player)
    {
        if (player is null) return;
        WarnAboutMissing();
        foreach (var effect in Active(player.Profile))
        {
            var id = (string)effect["effectId"]!;
            if (Registered.GetValueOrDefault(id) is not { } start) continue;
            try { start(player, effect); }
            catch (Exception e) { Plugin.Log.LogError($"The add-on for \"{id}\" failed: {e}"); }
        }
    }
}

[HarmonyPatch(typeof(GameWorld), nameof(GameWorld.OnGameStarted))]
internal static class RaidStartPatch
{
    private static void Postfix(GameWorld __instance)
    {
        if (__instance.TryCast<HideoutGameWorld>() is null) CustomEffects.RaidStarted(__instance.MainPlayer);
    }
}
