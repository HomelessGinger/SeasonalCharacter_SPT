using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace SeasonalCharacter.Server;

/// <summary>Objectives the game counts in a raid: places to see, kills, ways out. Several conditions in one all have to be true at once.</summary>
internal static class Counters
{
    private static readonly string[] BlackDivision =
        [.. Enum.GetNames<WildSpawnType>().Where(name => name.Contains("BlackDiv", StringComparison.OrdinalIgnoreCase))];

    /// <summary>What "kill" can be: who the game counts, and which bots. Without bots, all of them count.</summary>
    private static readonly Dictionary<string, (string Target, string[] Roles)> Targets = new()
    {
        ["any"] = ("Any", []),
        ["pmc"] = ("AnyPmc", []),
        ["scav"] = ("Savage", []),
        ["blackDivision"] = ("Savage", BlackDivision),
        ["anyButBlackDivision"] = ("Any", [.. Enum.GetNames<WildSpawnType>().Except(BlackDivision)]),
    };

    /// <param name="oneRaid">All of it has to happen in one raid. A transit doesn't end a raid.</param>
    public static JsonObject Make(string id, string type, int count, bool oneRaid, params JsonObject?[] conditions)
    {
        var parts = conditions.OfType<JsonObject>().ToArray();
        foreach (var part in parts)
        {
            part["id"] = SeasonChoice.MakeId($"{id}/{part["conditionType"]}");
            part["dynamicLocale"] = false;
        }
        return new JsonObject
        {
            ["type"] = type,
            ["value"] = count,
            ["oneSessionOnly"] = oneRaid,
            ["isResetOnConditionFailed"] = false,
            ["isNecessary"] = false,
            ["doNotResetIfCounterCompleted"] = false,
            ["isNotGroupProgress"] = false,
            ["completeInSeconds"] = 0,
            ["counter"] = new JsonObject { ["id"] = SeasonChoice.MakeId($"{id}/counter"), ["conditions"] = new JsonArray([.. parts]) },
        };
    }

    public static JsonObject Visit(string zone) => new() { ["conditionType"] = "VisitPlace", ["target"] = zone, ["value"] = 1 };
    public static JsonObject Flare(string zone) => new() { ["conditionType"] = "LaunchFlare", ["target"] = zone };
    public static JsonObject Exit(string name) => new() { ["conditionType"] = "ExitName", ["exitName"] = name };
    public static JsonObject Result(params string[] results) => new() { ["conditionType"] = "ExitStatus", ["status"] = List(results) };

    /// <summary>On one of these maps. Null if any map will do.</summary>
    public static JsonObject? On(string[] maps) => maps.Length == 0 ? null : new() { ["conditionType"] = "Location", ["target"] = List(maps) };

    /// <summary>With one of these items on. Null if it doesn't matter.</summary>
    public static JsonObject? Wearing(string[] items) => items.Length == 0 ? null : new()
    {
        ["conditionType"] = "Equipment",
        ["equipmentInclusive"] = new JsonArray([.. items.Select(item => List(item))]),
        ["equipmentExclusive"] = new JsonArray(),
        ["IncludeNotEquippedItems"] = false,
    };

    /// <param name="hours">From and to on the raid's clock. Null if the time doesn't matter.</param>
    public static JsonObject Kill(string who, int[]? hours)
    {
        if (!Targets.TryGetValue(who, out var target))
            throw new SeasonMistake($"\"kill\" can be {string.Join(", ", Targets.Keys.Select(key => $"\"{key}\""))}, but not \"{who}\".");
        if (hours is not (null or { Length: 2 })) throw new SeasonMistake("\"hours\" takes two numbers, like [20, 8].");
        return new JsonObject
        {
            ["conditionType"] = "Kills",
            ["target"] = target.Target,
            ["savageRole"] = List(target.Roles),
            ["compareMethod"] = ">=",
            ["value"] = 1,
            ["daytime"] = new JsonObject { ["from"] = hours?[0] ?? 0, ["to"] = hours?[1] ?? 0 },
            ["distance"] = new JsonObject { ["value"] = 0, ["compareMethod"] = ">=" },
            ["weapon"] = new JsonArray(),
            ["weaponCaliber"] = new JsonArray(),
            ["weaponModsInclusive"] = new JsonArray(),
            ["weaponModsExclusive"] = new JsonArray(),
            ["enemyEquipmentInclusive"] = new JsonArray(),
            ["enemyEquipmentExclusive"] = new JsonArray(),
            ["enemyHealthEffects"] = new JsonArray(),
            ["enemyHealthBuffs"] = new JsonArray(),
            ["bodyPart"] = new JsonArray(),
            ["resetOnSessionEnd"] = false,
        };
    }

    private static JsonArray List(params string[] texts) => new([.. texts.Select(text => (JsonNode)text)]);
}
