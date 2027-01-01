using System.Text.Json.Nodes;
using EFT;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>
/// For add-ons: effects the game doesn't have, done by another plugin's code. List the effect's ID under "codeEffects" in the
/// season file, call Register from your plugin's Load, and use Of to find out whether a character has it.
/// </summary>
public static class CustomEffects
{
    private static readonly Dictionary<string, Action<Player, JsonObject>?> Registered = [];
    private static readonly List<(string Modifier, string Effect)> Missing = [];
    private static Dictionary<string, List<JsonObject>>? _byModifier;

    /// <param name="effectId">The effectId used in the season file.</param>
    /// <param name="onRaidStart">Optional. Runs at the start of each raid if your character has the effect, once for each modifier with it.</param>
    public static void Register(string effectId, Action<Player, JsonObject>? onRaidStart = null) => Registered[effectId] = onRaidStart;

    /// <summary>The settings of every effect with this ID that the character has, as written in the season file. Empty if it has none.</summary>
    public static IEnumerable<JsonObject> Of(Profile? profile, string effectId) => Of(profile?.Perks, effectId);

    internal static IEnumerable<JsonObject> Of(PerkManager? perks, string effectId) => Active(perks).Where(e => (string?)e["effectId"] == effectId);

    /// <summary>Whether a modifier has the effect, also if the character doesn't have the modifier.</summary>
    internal static bool Has(string modifierId, string effectId) =>
        Load().TryGetValue(modifierId, out var effects) && effects.Any(e => (string?)e["effectId"] == effectId);

    internal static void WarnAboutMissing()
    {
        Load();
        foreach (var (modifier, effect) in Missing)
            Plugin.Log.LogWarning($"\"{modifier}\" won't fully work: the add-on that does \"{effect}\" isn't installed.");
        Missing.Clear();
    }

    internal static void RaidStarted(Player? player)
    {
        if (player is null) return;
        WarnAboutMissing();
        foreach (var effect in Active(player.Profile?.Perks))
        {
            var id = (string)effect["effectId"]!;
            if (Registered.GetValueOrDefault(id) is not { } start) continue;
            try
            {
                start(player, effect);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"The add-on for \"{id}\" failed: {e}");
            }
        }
    }

    /// <summary>All of a character's effects that are done by code.</summary>
    private static List<JsonObject> Active(PerkManager? perks)
    {
        var active = new List<JsonObject>();
        if (perks is null || Load().Count == 0) return active;
        foreach (var perk in perks._activeCommonPerks) AddEffectsOf(perk.Id.ToString());
        foreach (var perk in perks._activePersonalPerks) AddEffectsOf(perk.Id.ToString());
        return active;

        void AddEffectsOf(string modifierId)
        {
            if (Load().TryGetValue(modifierId, out var effects)) active.AddRange(effects);
        }
    }

    /// <summary>Asks the server half once which modifiers have such effects, and notes those that nobody does.</summary>
    private static Dictionary<string, List<JsonObject>> Load()
    {
        if (_byModifier is not null) return _byModifier;
        _byModifier = [];
        var doneByServer = ServerInfo.Ids("server");
        foreach (var (id, modifier) in ServerInfo.Get()["modifiers"]?.AsObject() ?? [])
        {
            var effects = modifier!["effects"]!.AsArray().Select(e => e!.AsObject()).ToList();
            _byModifier[id] = effects;
            foreach (var effect in effects)
            {
                var effectId = (string)effect["effectId"]!;
                if (!Registered.ContainsKey(effectId) && !doneByServer.Contains(effectId)) Missing.Add(((string)modifier["name"]!, effectId));
            }
        }
        return _byModifier;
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
