using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.InRaid;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>
/// The effects that change who is on a map: extra_spawns adds a squad, set_spawns sets the exact chance of one, and swap_spawns
/// turns one kind of bot into another.
/// Other spawn mods come first. Extra squads are ordinary spawns in the map data, added before other mods load so that those can
/// see and change them, and only taken out of a raid again if the character doesn't have the modifier. Swapping keeps every
/// chance, place and time that's there. Only set_spawns counts over what other mods put in the map data, or it wouldn't be exact.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class MapSpawns(SeasonData data, LocationTable locations, BotTable bots, BotConfig config, TemplateTable templates, SaveServer saves, ICloner cloner, ISptLogger<MapSpawns> logger)
{
    public const string Extra = "extra_spawns", Set = "set_spawns", Swap = "swap_spawns";
    private const string Mark = "seasonalcharacter:", SeasonBot = "pmcbotblackdivseason";

    /// <summary>Bots that were on a map before this mod added more of them.</summary>
    private readonly HashSet<(string Map, string Bot)> _native = [];

    /// <summary>What's wrong with an effect's settings, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        var id = effect["effectId"]!.GetValue<string>();
        foreach (var key in id == Swap ? new[] { "from", "to" } : ["bot"])
            if (effect[key]?.GetValue<string>() is not { } bot) return $"effect \"{id}\" needs \"{key}\".";
            else if (!Enum.TryParse<WildSpawnType>(bot, out _) || bots.Types.GetValueOrDefault(bot.ToLowerInvariant()) is null) return $"there's no bot called \"{bot}\". Capitals matter.";
        var maps = id == Swap ? (effect["maps"] as JsonArray)?.Select(m => m!.GetValue<string>()).ToList() : (effect["maps"] as JsonObject)?.Select(m => m.Key).ToList();
        if (id == Set && effect["maps"] is null && effect["otherMaps"] is not null) maps = [];
        if (maps is null) return $"effect \"{id}\" needs \"maps\".";
        if (maps.FirstOrDefault(m => Map(m) is null) is { } unknown) return $"there's no map called \"{unknown}\".";
        if (id != Swap) foreach (var (_, chance) in effect["maps"] as JsonObject ?? []) if (chance?.GetValue<double>() is not (>= 0 and <= 100)) return $"effect \"{id}\" needs a chance from 0 to 100 for each map.";
        if (id == Set && effect["otherMaps"] is { } rest && rest.GetValue<double>() is not (>= 0 and <= 100)) return $"effect \"{id}\" needs a chance from 0 to 100 for \"otherMaps\".";
        return null;
    }

    private LocationBase? Map(string name) => locations.GetLocation(name)?.Base;

    public void AddToMaps(IEnumerable<(string Modifier, JsonObject Effect)> effects)
    {
        foreach (var (modifier, effect) in effects)
        {
            if (Problem(effect) is not null) continue; // reported when the season files are loaded
            foreach (var (name, chance) in effect["maps"]!.AsObject())
            {
                var map = Map(name)!;
                var bot = BotOn(map, effect);
                if (map.BossLocationSpawn.Any(s => s.BossName == bot && s.SptId?.StartsWith(Mark) != true)) _native.Add((map.Id, bot));
                map.BossLocationSpawn.Add(NewSpawn(modifier, bot, chance!.GetValue<double>(), effect));
            }
        }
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

    /// <summary>
    /// The game puts the season's Black Division in zones that only the season's maps have. Elsewhere they'd never show up, so the
    /// usual ones go there.
    /// </summary>
    private static string BotOn(LocationBase map, JsonObject effect) =>
        effect["bot"]!.GetValue<string>() is var bot && bot == "pmcBotBlackDivSeason" && HostilityOf(map, bot) is null ? "pmcBotBlackDiv" : bot;

    private static bool Ours(BossLocationSpawn s) => s.SptId?.StartsWith(Mark) == true;

    /// <summary>Whether this is one of the bot's normal spawns, and not one that belongs to an event in the raid, like the bosses on Terminal.</summary>
    private static bool Normal(BossLocationSpawn s, string bot) => s.BossName == bot && s.TriggerName != "botEvent" && (s.SpawnMode?.Any() != true || s.SpawnMode.Contains("pve"));

    /// <summary>A boss is one person. If a modifier adds one who's already on the map, he's more likely to be there, but not twice.</summary>
    private static bool JoinBosses(LocationBase raid)
    {
        var changed = false;
        foreach (var extra in raid.BossLocationSpawn.Where(s => Ours(s) && s.BossName!.StartsWith("boss")).ToList())
        {
            if (raid.BossLocationSpawn.FirstOrDefault(s => s != extra && Normal(s, extra.BossName!)) is not { } there) continue;
            there.BossChance = 100 - (100 - (there.BossChance ?? 0)) * (100 - (extra.BossChance ?? 0)) / 100;
            raid.BossLocationSpawn.Remove(extra);
            changed = true;
        }
        return changed;
    }

    /// <summary>Gives the bots in set_spawns exactly the chance it says, whatever the map or another modifier has.</summary>
    private bool SetChances(LocationBase raid, IReadOnlyCollection<string> modifiers)
    {
        var (sets, changed) = (modifiers.SelectMany(m => data.CodeEffects[m].Where(e => e["effectId"]!.GetValue<string>() == Set).Select(e => (Modifier: m, Effect: e))), false);
        foreach (var same in sets.GroupBy(s => BotOn(raid, s.Effect)))
        {
            // A modifier that names this map counts over one that only means it with "otherMaps".
            var named = same.LastOrDefault(s => ChanceOn(raid, s.Effect) is not null);
            var chance = named.Effect is null ? same.Select(s => s.Effect["otherMaps"]?.GetValue<double>()).LastOrDefault(c => c is not null) : ChanceOn(raid, named.Effect);
            var there = raid.BossLocationSpawn.Where(s => Normal(s, same.Key)).ToList();
            if (chance is null || there.Count == 0 && (chance == 0 || named.Effect is null)) continue;
            foreach (var spawn in there) spawn.BossChance = chance;
            if (chance == 0) raid.BossLocationSpawn.RemoveAll(there.Contains);
            else if (there.Count == 0) raid.BossLocationSpawn.Add(UsualSpawn(named.Modifier, same.Key, chance.Value, named.Effect!));
            changed = true;
        }
        return changed;
    }

    private double? ChanceOn(LocationBase raid, JsonObject effect) => (effect["maps"] as JsonObject)?.FirstOrDefault(m => Map(m.Key)?.Id == raid.Id).Value?.GetValue<double>();

    /// <summary>A spawn on a map the bot isn't on normally. Bosses bring the guards they have elsewhere.</summary>
    private BossLocationSpawn UsualSpawn(string modifier, string bot, double chance, JsonObject effect)
    {
        var spawn = NewSpawn(modifier, bot, chance, effect);
        if (effect["escorts"] is null && locations.GetDictionary().Values.SelectMany(l => l?.Base?.BossLocationSpawn ?? []).FirstOrDefault(s => Normal(s, bot) && !Ours(s)) is { } usual)
            (spawn.BossDifficulty, spawn.BossEscortType, spawn.BossEscortAmount, spawn.BossEscortDifficulty, spawn.Supports) = (usual.BossDifficulty, usual.BossEscortType, usual.BossEscortAmount, usual.BossEscortDifficulty, cloner.Clone(usual.Supports) ?? []);
        return spawn;
    }

    /// <summary>Tasks that ask for the bot that's swapped out also count its replacement. Otherwise they couldn't be done.</summary>
    public void FixTasks()
    {
        foreach (var swap in data.CodeEffects.Values.SelectMany(e => e).Where(e => e["effectId"]!.GetValue<string>() == Swap))
        {
            var (from, to) = (swap["from"]!.GetValue<string>(), swap["to"]!.GetValue<string>());
            foreach (var roles in templates.Quests.Values.SelectMany(q => q.Conditions?.AvailableForFinish ?? []).SelectMany(c => c.Counter?.Conditions ?? []).Select(c => c.SavageRole))
                if (roles?.Contains(from) == true && !roles.Contains(to)) roles.Add(to);
        }
    }

    /// <summary>Whether the last raid each player started has other spawns than the map data. The game only sees those through the client half, which asks for this.</summary>
    private readonly ConcurrentDictionary<MongoId, bool> _changed = [];
    public bool Changed(MongoId sessionId) => _changed.GetValueOrDefault(sessionId);

    /// <summary>The map of that raid. Bots are made one by one later, and SPT doesn't say which map they're for.</summary>
    private readonly ConcurrentDictionary<MongoId, string> _map = [];
    public bool IsOn(MongoId sessionId, string map) => _map.TryGetValue(sessionId, out var id) && Map(map)?.Id == id;

    /// <summary>Fits a raid's own copy of the map to the character.</summary>
    public void Prepare(MongoId sessionId, LocationBase raid)
    {
        (_changed[sessionId], _map[sessionId]) = (false, raid.Id);
        if (raid.BossLocationSpawn is null || !saves.ProfileExists(sessionId)) return;
        var pmc = saves.GetProfile(sessionId).CharacterData?.PmcData;
        var mine = (pmc?.SeasonalPerks ?? []).Select(p => p.ToString()).Where(data.CodeEffects.ContainsKey).ToHashSet();

        // If another mod brings the same bot to this map, it's in charge of it.
        var others = raid.BossLocationSpawn.Where(s => !Ours(s) && s.BossName is not null && !_native.Contains((raid.Id, s.BossName))).Select(s => s.BossName!).ToHashSet();
        var changed = raid.BossLocationSpawn.RemoveAll(s => Ours(s) && (!mine.Contains(s.SptId![Mark.Length..]) || others.Contains(s.BossName!))) > 0;
        changed |= JoinBosses(raid) | SetChances(raid, mine);
        foreach (var bot in raid.BossLocationSpawn.Where(Ours).Select(s => s.BossName!).Distinct().ToList()) changed |= AddHostility(raid, bot);

        foreach (var swap in data.CodeEffectsOf(pmc, Swap))
        {
            if (!swap["maps"]!.AsArray().Any(m => Map(m!.GetValue<string>())?.Id == raid.Id)) continue;
            var (from, to) = (swap["from"]!.GetValue<string>(), swap["to"]!.GetValue<string>());
            foreach (var spawn in raid.BossLocationSpawn)
            {
                if (spawn.BossName == from) { spawn.BossName = to; changed = true; }
                if (spawn.BossEscortType == from) { spawn.BossEscortType = to; changed = true; }
                foreach (var support in spawn.Supports ?? []) if (support.BossEscortType == from) { support.BossEscortType = to; changed = true; }
            }
            changed |= AddHostility(raid, to);
        }
        _changed[sessionId] = changed;
    }

    private static AdditionalHostilitySettings? HostilityOf(LocationBase? map, string bot) => map?.BotLocationModifier?.AdditionalHostilitySettings?.FirstOrDefault(h => h.BotRole == bot);

    /// <summary>Who a bot attacks is set per map. A map that doesn't have it for this bot gets it from one that does.</summary>
    private bool AddHostility(LocationBase raid, string bot)
    {
        if (raid.BotLocationModifier is not { } modifier || HostilityOf(raid, bot) is not null) return false;
        if (locations.GetDictionary().Values.Select(l => HostilityOf(l?.Base, bot)).FirstOrDefault(h => h is not null) is not { } known) return false;
        modifier.AdditionalHostilitySettings = [.. modifier.AdditionalHostilitySettings ?? [], cloner.Clone(known)!];
        return true;
    }

    /// <summary>
    /// The game knows the season's Black Division, but SPT has no data for them. Their gear is in SPT under two other Black Division
    /// types; which parts, their health and what they carry comes from tarkov.dev's data of the season.
    /// </summary>
    public void AddSeasonBot()
    {
        const string Base = "pmcbotblackdiv";
        if (bots.Types.GetValueOrDefault(SeasonBot) is not null) return; // SPT or another mod has them
        if (cloner.Clone(bots.Types.GetValueOrDefault(Base)) is not { } bot) { logger.Warning("[Seasonal Character] this version of SPT has no Black Division bots"); return; }

        var look = cloner.Clone(bots.Types.GetValueOrDefault("blackdivision")?.DifficultyVariants?.GetValueOrDefault("hard"));
        var packs = cloner.Clone(bot.DifficultyVariants?.GetValueOrDefault("easy"));
        if (look?.BotInventory?.Equipment is { } gear && packs?.BotInventory?.Equipment.GetValueOrDefault(EquipmentSlots.Backpack) is { Count: > 0 } backpacks)
        {
            foreach (var slot in new[] { EquipmentSlots.Headwear, EquipmentSlots.Earpiece, EquipmentSlots.FirstPrimaryWeapon, EquipmentSlots.Holster })
                if (gear[slot].Where(i => SeasonGear.Contains(i.Key.ToString())).ToDictionary() is { Count: > 0 } worn) gear[slot] = worn;
            gear[EquipmentSlots.Backpack] = backpacks;
            look.BotInventory.Items.Backpack = packs.BotInventory.Items.Backpack;
            look.BotInventory.Items.Backpack[new MongoId(Keys)] = 1; // everyone carries these (see below), so a second one should be rare
            look.BotGeneration.Items.BackpackLoot = packs.BotGeneration.Items.BackpackLoot;
            look.BotChances.EquipmentChances["Backpack"] = 100;
            (bot.BotInventory, bot.BotGeneration, bot.BotChances, bot.BotAppearance, bot.FirstNames) = (look.BotInventory, look.BotGeneration, look.BotChances, look.BotAppearance, look.FirstNames);
        }
        bot.DifficultyVariants = null;
        foreach (var body in bot.BotHealth.BodyParts)
        {
            static MinMax<double> Is(double health) => new(health, health);
            (body.Head, body.Chest, body.Stomach) = (Is(60), Is(150), Is(120));
            (body.LeftArm, body.RightArm, body.LeftLeg, body.RightLeg) = (Is(100), Is(100), Is(110), Is(110));
        }
        bots.Types[SeasonBot] = bot;

        if (config.Durability.BotDurabilities.TryGetValue(Base, out var durability)) config.Durability.BotDurabilities.TryAdd(SeasonBot, durability);
        if (config.ItemSpawnLimits.TryGetValue(Base, out var limits)) config.ItemSpawnLimits.TryAdd(SeasonBot, limits);
        var carried = new Dictionary<MongoId, double>(config.GuaranteedLoot.GetValueOrDefault(Base) ?? []) { [new MongoId(Dogtag)] = 100, [new MongoId(Keys)] = 100 };
        config.GuaranteedLoot.TryAdd(SeasonBot, carried);
    }

    private const string Dogtag = "6a461aed7391ab085a093760", Keys = "6a5f9cfcc409750b6e065592";

    private static readonly HashSet<string> SeasonGear =
    [
        "5ea17ca01412a1425304d1c0", "66b5f65ca7f72d197e70bcd6", // helmets: Bastion, Bastion with armor plate
        "5aa2ba71e5b5b000137b758f", "628e4e576d783146b124c64d", "66b5f693acff495a294927e3", "5645bcc04bdc2d363b8b4572", // headsets: Sordin, ComTac IV, V and II
        "661ceb1b9311543c7104149b", "5447a9cd4bdc2dbd208b4567", "6165ac306ef05c2ce828ef74", "5bb2475ed4351e00853264e3", "6a15ae2ae5267ba21c07f98f", // M60E6, M4A1, Mk 17, both HK 416A5
        "6193a720f8ee7e52e42109ed", "5d3eb3b0a4b93615055e84d2", "56d59856d2720bd8418b456a", // USP .45, Five-seveN, P226R
    ];
}

/// <summary>Runs before other mods change the game's data, so that they find the season's bots and spawns in it.</summary>
[Injectable(TypePriority = OnLoadOrder.Preload - 1)]
public sealed class EarlySpawns(SeasonFiles files, MapSpawns spawns, ISptLogger<EarlySpawns> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            spawns.AddSeasonBot();
            spawns.AddToMaps(files.Early(MapSpawns.Extra));
        }
        catch (Exception e) { logger.Error($"[Seasonal Character] couldn't add its bots to the maps: {e}"); }
        return Task.CompletedTask;
    }
}

[Injectable(InjectionType.Singleton)]
public sealed class RaidSpawnsPatch : AbstractPatch
{
    private static MapSpawns _spawns = null!;
    private static ISptLogger<RaidSpawnsPatch> _logger = null!;
    public RaidSpawnsPatch(MapSpawns spawns, ISptLogger<RaidSpawnsPatch> logger) => (_spawns, _logger) = (spawns, logger);

    protected override MethodBase GetTargetMethod() => typeof(LocationLifecycleService).GetMethod(nameof(LocationLifecycleService.GenerateLocationAndLoot))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, LocationBase __result)
    {
        try { _spawns.Prepare(sessionId, __result); }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't fit the map's spawns to the character: {e}"); }
    }
}
