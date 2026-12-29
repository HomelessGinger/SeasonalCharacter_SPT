using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>
/// The effects that change who is on a map: extra_spawns adds a squad, set_spawns sets the exact chance of one, and swap_spawns
/// turns one kind of bot into another.
/// Other spawn mods come first. Extra squads are ordinary spawns in the map data, added before other mods load so that those can
/// see and change them, and only taken out of a raid again if the character doesn't have the modifier. Swapping keeps every
/// chance, place and time that's there. Only set_spawns counts over what other mods put in the map data, or it wouldn't be exact.
/// This file has the settings and what's done once, when the server starts. MapSpawns.Raid.cs has what's done for each raid.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class MapSpawns(SeasonData data, LocationTable locations, BotTable bots, TemplateTable templates, SaveServer saves,
    ICloner cloner)
{
    public const string Extra = "extra_spawns", Set = "set_spawns", Swap = "swap_spawns";

    /// <summary>In front of the modifier's ID, in a spawn that this mod added.</summary>
    private const string Mark = "seasonalcharacter:";

    /// <summary>Bots that were on a map before this mod added more of them.</summary>
    private readonly HashSet<(string Map, string Bot)> _native = [];

    private LocationBase? Map(string name) => locations.GetLocation(name)?.Base;

    /// <summary>What's wrong with an effect's settings, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        var id = effect["effectId"]!.GetValue<string>();
        string[] botKeys = id == Swap ? ["from", "to"] : ["bot"];
        foreach (var key in botKeys)
        {
            if (effect[key]?.GetValue<string>() is not { } bot) return $"effect \"{id}\" needs \"{key}\".";
            var exists = Enum.TryParse<WildSpawnType>(bot, out _) && bots.Types.GetValueOrDefault(bot.ToLowerInvariant()) is not null;
            if (!exists) return $"there's no bot called \"{bot}\". Capitals matter.";
        }

        var onlyOtherMaps = id == Set && effect["maps"] is null && effect["otherMaps"] is not null;
        var maps = onlyOtherMaps ? [] : MapsOf(id, effect);
        if (maps is null) return $"effect \"{id}\" needs \"maps\".";
        if (maps.FirstOrDefault(m => Map(m) is null) is { } unknown) return $"there's no map called \"{unknown}\".";
        return id == Swap ? null : SquadProblem(id, effect);
    }

    /// <summary>swap_spawns has a list of maps, the others have a chance for each map. Null if it's something else.</summary>
    private static List<string>? MapsOf(string id, JsonObject effect) => id == Swap
        ? (effect["maps"] as JsonArray)?.Select(m => m!.GetValue<string>()).ToList()
        : (effect["maps"] as JsonObject)?.Select(m => m.Key).ToList();

    private static string? SquadProblem(string id, JsonObject effect)
    {
        foreach (var (_, chance) in effect["maps"] as JsonObject ?? [])
        {
            if (chance?.GetValue<double>() is not (>= 0 and <= 100)) return $"effect \"{id}\" needs a chance from 0 to 100 for each map.";
        }
        if (effect["time"] is { } time && !Holds<double>(time)) return $"effect \"{id}\" needs a number of seconds for \"time\".";
        if (effect["zones"] is { } zones && !Holds<string>(zones))
        {
            return $"effect \"{id}\" needs text for \"zones\", with commas between them.";
        }
        if (id == Set && effect["otherMaps"] is { } otherMaps && otherMaps.GetValue<double>() is not (>= 0 and <= 100))
        {
            return $"effect \"{id}\" needs a chance from 0 to 100 for \"otherMaps\".";
        }
        return null;
    }

    private static bool Holds<T>(JsonNode node) => node is JsonValue value && value.TryGetValue<T>(out _);

    /// <summary>extra_spawns: puts the squads of all modifiers in the map data.</summary>
    public void AddToMaps(IEnumerable<(string Modifier, JsonObject Effect)> effects)
    {
        foreach (var (modifier, effect) in effects.Where(e => IsUsable(e.Effect)))
        {
            foreach (var (name, chance) in effect["maps"]!.AsObject())
            {
                var map = Map(name)!;
                var bot = BotOn(map, effect);
                if (map.BossLocationSpawn.Any(s => s.BossName == bot && !IsOurs(s))) _native.Add((map.Id, bot));
                map.BossLocationSpawn.Add(NewSpawn(modifier, bot, chance!.GetValue<double>(), effect));
            }
        }
    }

    /// <summary>What's wrong with the others is reported when the season files are loaded.</summary>
    private bool IsUsable(JsonObject effect)
    {
        try
        {
            return Problem(effect) is null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Tasks that ask for the bot that's swapped out also count its replacement. Otherwise they couldn't be done.</summary>
    public void FixTasks()
    {
        foreach (var swap in data.CodeEffects.Values.SelectMany(e => e).Where(e => e["effectId"]!.GetValue<string>() == Swap))
        {
            var from = swap["from"]!.GetValue<string>();
            var to = swap["to"]!.GetValue<string>();
            var wantedRoles = templates.Quests.Values
                .SelectMany(q => q.Conditions?.AvailableForFinish ?? [])
                .SelectMany(c => c.Counter?.Conditions ?? [])
                .Select(c => c.SavageRole);
            foreach (var roles in wantedRoles)
            {
                if (roles?.Contains(from) == true && !roles.Contains(to)) roles.Add(to);
            }
        }
    }

    private static bool IsOurs(BossLocationSpawn spawn) => spawn.SptId?.StartsWith(Mark) == true;

    /// <summary>
    /// Whether this is one of the bot's normal spawns, and not one that belongs to an event in the raid, like the bosses on
    /// Terminal.
    /// </summary>
    private static bool IsNormal(BossLocationSpawn spawn, string bot) =>
        spawn.BossName == bot && spawn.TriggerName != "botEvent" && (spawn.SpawnMode?.Any() != true || spawn.SpawnMode.Contains("pve"));

    /// <summary>
    /// The game puts the season's Black Division in zones that only the season's maps have. Elsewhere they'd never show up, so the
    /// usual ones go there.
    /// </summary>
    private static string BotOn(LocationBase map, JsonObject effect)
    {
        var bot = effect["bot"]!.GetValue<string>();
        return bot == "pmcBotBlackDivSeason" && HostilityOf(map, bot) is null ? "pmcBotBlackDiv" : bot;
    }

    private static BossLocationSpawn NewSpawn(string modifier, string bot, double chance, JsonObject effect) => new()
    {
        SptId = Mark + modifier,
        BossName = bot, BossChance = chance, BossDifficulty = "normal",
        BossEscortType = bot, BossEscortAmount = effect["escorts"]?.ToString() ?? "0", BossEscortDifficulty = "normal",
        BossZone = effect["zones"]?.GetValue<string>() ?? "", Time = effect["time"]?.GetValue<double>() ?? -1,
        IsBossPlayer = false, IsRandomTimeSpawn = false, ForceSpawn = false, IgnoreMaxBots = true, Delay = 0,
        DependKarma = false, DependKarmaPVE = false, ShowOnTarkovMap = false, ShowOnTarkovMapPvE = false,
        TriggerId = "", TriggerName = "", Supports = [], SpawnMode = ["regular", "pve", "pvp-season"],
    };

    private static AdditionalHostilitySettings? HostilityOf(LocationBase? map, string bot) =>
        map?.BotLocationModifier?.AdditionalHostilitySettings?.FirstOrDefault(h => h.BotRole == bot);
}
