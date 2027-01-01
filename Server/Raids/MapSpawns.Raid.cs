using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace SeasonalCharacter.Server;

public sealed partial class MapSpawns
{
    /// <summary>
    /// Whether the last raid each player started has other spawns than the map data. The game only sees those through the client
    /// half, which asks for this.
    /// </summary>
    private readonly ConcurrentDictionary<MongoId, bool> _changed = [];

    /// <summary>The map of that raid. Bots are made one by one later, and SPT doesn't say which map they're for.</summary>
    private readonly ConcurrentDictionary<MongoId, string> _map = [];

    /// <summary>
    /// The player who started the raid on a Fika headless host. The host's own character is made by Fika and has no modifiers, so
    /// the raid gets this player's.
    /// </summary>
    private readonly ConcurrentDictionary<MongoId, MongoId> _startedBy = [];

    public void StartedBy(MongoId headlessHost, MongoId player) => _startedBy[headlessHost] = player;

    /// <summary>The character whose modifiers decide which bots are in the raid and what they carry.</summary>
    public PmcData? CharacterFor(MongoId sessionId) => saves.FindPmc(_startedBy.GetValueOrDefault(sessionId, sessionId));

    public bool Changed(MongoId sessionId) => _changed.GetValueOrDefault(sessionId);

    public bool IsOn(MongoId sessionId, string map) => _map.TryGetValue(sessionId, out var id) && Map(map)?.Id == id;

    /// <summary>Fits a raid's own copy of the map to the character.</summary>
    public void Prepare(MongoId sessionId, LocationBase raid)
    {
        _changed[sessionId] = false;
        _map[sessionId] = raid.Id;
        if (raid.BossLocationSpawn is null || !saves.ProfileExists(sessionId)) return;
        var pmc = CharacterFor(sessionId);
        var modifiers = (pmc?.SeasonalPerks ?? []).Select(p => p.ToString()).Where(data.CodeEffects.ContainsKey).ToHashSet();

        var changed = RemoveUnwanted(raid, modifiers);
        changed |= JoinBosses(raid);
        changed |= SetChances(raid, modifiers);
        foreach (var bot in raid.BossLocationSpawn.Where(IsOurs).Select(s => s.BossName!).Distinct()) changed |= AddHostility(raid, bot);
        foreach (var swap in data.CodeEffectsOf(pmc, Swap)) changed |= SwapBots(raid, swap);
        _changed[sessionId] = changed;
    }

    /// <summary>Takes out the squads of modifiers the character doesn't have.</summary>
    private bool RemoveUnwanted(LocationBase raid, HashSet<string> modifiers)
    {
        // If another mod brings the same bot to this map, it's in charge of it.
        var othersBots = raid.BossLocationSpawn
            .Where(s => !IsOurs(s) && s.BossName is not null && !_native.Contains((raid.Id, s.BossName)))
            .Select(s => s.BossName!)
            .ToHashSet();
        bool IsUnwanted(BossLocationSpawn spawn) =>
            IsOurs(spawn) && (!modifiers.Contains(spawn.SptId![Mark.Length..]) || othersBots.Contains(spawn.BossName!));

        return raid.BossLocationSpawn.RemoveAll(IsUnwanted) > 0;
    }

    /// <summary>A boss is one person. If a modifier adds one who's already on the map, he's more likely to be there, but not twice.</summary>
    private static bool JoinBosses(LocationBase raid)
    {
        var changed = false;
        foreach (var extra in raid.BossLocationSpawn.Where(s => IsOurs(s) && s.BossName!.StartsWith("boss")).ToList())
        {
            var usual = raid.BossLocationSpawn.FirstOrDefault(s => s != extra && IsNormal(s, extra.BossName!));
            if (usual is null) continue;
            usual.BossChance = 100 - (100 - (usual.BossChance ?? 0)) * (100 - (extra.BossChance ?? 0)) / 100;
            raid.BossLocationSpawn.Remove(extra);
            changed = true;
        }
        return changed;
    }

    /// <summary>Gives the bots in set_spawns exactly the chance it says, whatever the map or another modifier has.</summary>
    private bool SetChances(LocationBase raid, IEnumerable<string> modifiers)
    {
        var changed = false;
        var effects = modifiers
            .SelectMany(m => data.CodeEffects[m].Select(e => (Modifier: m, Effect: e)))
            .Where(e => e.Effect["effectId"]!.GetValue<string>() == Set);
        foreach (var sameBot in effects.GroupBy(e => BotOn(raid, e.Effect)))
        {
            // A modifier that names this map counts over one that only means it with "otherMaps".
            var named = sameBot.LastOrDefault(e => ChanceOn(raid, e.Effect) is not null);
            var chance = named.Effect is null
                ? sameBot.Select(e => e.Effect["otherMaps"]?.GetValue<double>()).LastOrDefault(c => c is not null)
                : ChanceOn(raid, named.Effect);
            if (chance is null) continue;

            var spawns = raid.BossLocationSpawn.Where(s => IsNormal(s, sameBot.Key)).ToList();
            if (spawns.Count == 0)
            {
                // "otherMaps" doesn't bring a bot to maps it isn't on.
                if (chance == 0 || named.Effect is null) continue;
                raid.BossLocationSpawn.Add(UsualSpawn(named.Modifier, sameBot.Key, chance.Value, named.Effect));
            }
            else if (chance == 0)
            {
                raid.BossLocationSpawn.RemoveAll(spawns.Contains);
            }
            else
            {
                foreach (var spawn in spawns) spawn.BossChance = chance;
            }
            changed = true;
        }
        return changed;
    }

    private double? ChanceOn(LocationBase raid, JsonObject effect) =>
        (effect["maps"] as JsonObject)?.FirstOrDefault(m => Map(m.Key)?.Id == raid.Id).Value?.GetValue<double>();

    private bool SwapBots(LocationBase raid, JsonObject swap)
    {
        if (!swap["maps"]!.AsArray().Any(m => Map(m!.GetValue<string>())?.Id == raid.Id)) return false;
        var from = swap["from"]!.GetValue<string>();
        var to = swap["to"]!.GetValue<string>();
        var changed = false;
        foreach (var spawn in raid.BossLocationSpawn)
        {
            if (spawn.BossName == from)
            {
                spawn.BossName = to;
                changed = true;
            }
            if (spawn.BossEscortType == from)
            {
                spawn.BossEscortType = to;
                changed = true;
            }
            foreach (var support in (spawn.Supports ?? []).Where(s => s.BossEscortType == from))
            {
                support.BossEscortType = to;
                changed = true;
            }
        }
        return AddHostility(raid, to) || changed;
    }

    /// <summary>A spawn on a map the bot isn't on normally. Bosses bring the guards they have elsewhere.</summary>
    private BossLocationSpawn UsualSpawn(string modifier, string bot, double chance, JsonObject effect)
    {
        var spawn = NewSpawn(modifier, bot, chance, effect);
        if (effect["escorts"] is not null) return spawn;
        var usual = locations.GetDictionary().Values
            .SelectMany(l => l?.Base?.BossLocationSpawn ?? [])
            .FirstOrDefault(s => IsNormal(s, bot) && !IsOurs(s));
        if (usual is null) return spawn;

        spawn.BossDifficulty = usual.BossDifficulty;
        spawn.BossEscortType = usual.BossEscortType;
        spawn.BossEscortAmount = usual.BossEscortAmount;
        spawn.BossEscortDifficulty = usual.BossEscortDifficulty;
        spawn.Supports = cloner.Clone(usual.Supports) ?? [];
        return spawn;
    }

    /// <summary>Who a bot attacks is set per map. A map that doesn't have it for this bot gets it from one that does.</summary>
    private bool AddHostility(LocationBase raid, string bot)
    {
        if (raid.BotLocationModifier is not { } modifier || HostilityOf(raid, bot) is not null) return false;
        var known = locations.GetDictionary().Values.Select(l => HostilityOf(l?.Base, bot)).FirstOrDefault(h => h is not null);
        if (known is null) return false;
        modifier.AdditionalHostilitySettings = [.. modifier.AdditionalHostilitySettings ?? [], cloner.Clone(known)!];
        return true;
    }
}
