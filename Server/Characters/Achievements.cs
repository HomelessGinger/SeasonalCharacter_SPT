using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Callbacks;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Servers.Ws;
using SPTarkov.Server.Core.Services.InRaid;

namespace SeasonalCharacter.Server;

/// <summary>
/// Gives a season's achievements. The game has them, but only the official server knew when someone had earned one, so the season
/// file says that under "achievements".
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Achievements(SeasonData data, TemplateTable templates, SaveServer saves, RewardHelper rewards, LobbySocketChannel channel,
    ISptLogger<Achievements> logger)
{
    /// <summary>When an achievement is earned.</summary>
    /// <param name="Uncounted">Modifiers that don't count for the two limits, by ID or name.</param>
    /// <param name="Needed">Modifiers the character has to have, by ID or name.</param>
    /// <param name="Tasks">Tasks of which one has to be finished. The character needs no modifiers for these.</param>
    private sealed record Rule(MongoId Id, string? Season, string Name, int Level, int? MostPositive, int? LeastNegative,
        List<string> Uncounted, List<string> Needed, List<string> Tasks);

    private static readonly FieldInfo? Sockets = typeof(LobbySocketChannel).GetField("_sessionSockets", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly Dictionary<string, Rule> _rules = [];
    private readonly SemaphoreSlim _checking = new(1);

    // The game only takes the news once it's at the main menu, and reads the character again after each raid. Giving an achievement
    // in between would work too, but without the game's message about it.
    private readonly ConcurrentDictionary<MongoId, bool> _atMenu = [];

    /// <summary>What's wrong with an entry of the season file, or null if it was added.</summary>
    /// <param name="season">Only characters of this season can earn it. Null if the file isn't a season, which may be changing one that is.</param>
    public string? Add(JsonObject source, string? season)
    {
        var id = source["id"]?.GetValue<string>();
        if (id is null || !MongoId.IsValidMongoId(id) || templates.Achievements.All(a => a.Id.ToString() != id))
        {
            return $"there's no achievement with the ID \"{id}\"";
        }
        season ??= _rules.GetValueOrDefault(id)?.Season;
        if (source["enabled"]?.GetValue<bool>() == false)
        {
            _rules.Remove(id);
            return null;
        }
        _rules[id] = new Rule(
            new MongoId(id),
            season,
            source["name"]?.GetValue<string>() ?? id,
            source["level"]?.GetValue<int>() ?? 1,
            source["positiveAtMost"]?.GetValue<int>(),
            source["negativeAtLeast"]?.GetValue<int>(),
            Names("notCounting"),
            Names("modifiers"),
            Names("tasks"));
        return null;

        List<string> Names(string key) => [.. (source[key] as JsonArray ?? []).Select(x => x!.GetValue<string>())];
    }

    public void RaidEnds(MongoId sessionId) => _atMenu.TryRemove(sessionId, out _);

    public async Task MenuOpens(MongoId sessionId)
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        _atMenu[sessionId] = true;
        await Check(sessionId);
    }

    /// <summary>For levels gained outside raids, by handing in tasks.</summary>
    public async Task CheckAll()
    {
        foreach (var id in _atMenu.Keys) await Check(id);
    }

    /// <summary>Gives a character the achievements it has earned by now.</summary>
    public async Task Check(MongoId sessionId)
    {
        if (_rules.Count == 0 || !saves.ProfileExists(sessionId)) return;
        await _checking.WaitAsync();
        try
        {
            await GiveEarned(sessionId);
        }
        catch (Exception e)
        {
            logger.Error($"[Seasonal Character] couldn't check the season's achievements: {e}");
        }
        finally
        {
            _checking.Release();
        }
    }

    private async Task GiveEarned(MongoId sessionId)
    {
        var profile = saves.GetProfile(sessionId);
        var pmc = profile.CharacterData?.PmcData;
        if (pmc is not { Info.Level: { } level, Achievements: { } earned }) return;

        var modifiers = (pmc.SeasonalPerks ?? []).Select(p => p.ToString()).ToHashSet();
        var finished = (pmc.Quests ?? []).Where(q => q.Status == QuestStatusEnum.Success).Select(q => q.QId.ToString()).ToHashSet();
        var seasons = data.Seasons.Of(profile);
        var newlyEarned = _rules.Values
            .Where(r => !earned.ContainsKey(r.Id) && level >= r.Level && data.Seasons.IsIn(r.Season, seasons) && IsEarned(r))
            .ToList();
        // A character without modifiers may be one from before the season.
        bool IsEarned(Rule rule) => rule.Tasks.Count > 0 ? rule.Tasks.Any(finished.Contains) : modifiers.Count > 0 && Fits(rule, modifiers);

        foreach (var rule in newlyEarned)
        {
            rewards.AddAchievementToProfile(profile, rule.Id);
            await saves.SaveProfileAsync(sessionId);
            logger.Success($"[Seasonal Character] {pmc.Info.Nickname} earned the achievement \"{rule.Name}\"");
            await Tell(sessionId, rule.Id);
        }
    }

    /// <summary>Whether a character with these modifiers can earn it.</summary>
    private bool Fits(Rule rule, HashSet<string> modifiers)
    {
        // A modifier that's good for the player costs points, one that's bad gives some.
        var counted = data.Personal.Where(p => modifiers.Contains(p.Id.ToString()) && !rule.Uncounted.Any(n => IsCalled(p, n))).ToList();
        if (rule.MostPositive is { } most && counted.Count(p => p.Points < 0) > most) return false;
        if (rule.LeastNegative is { } least && counted.Count(p => p.Points > 0) < least) return false;

        var all = data.All.Where(p => modifiers.Contains(p.Id.ToString()));
        return rule.Needed.All(n => all.Any(p => IsCalled(p, n)));
    }

    private bool IsCalled(SeasonalPerk perk, string idOrName) =>
        perk.Id.ToString() == idOrName || data.NameOf(perk).Equals(idOrName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Tells the running game, which then shows its own message and marks the achievement as earned. If it isn't running, it finds
    /// the achievement in the profile. SPT's usual way to send this can't be used: the packet has to name the kind of message, and
    /// SPT's list of kinds doesn't have this one.
    /// </summary>
    private async Task Tell(MongoId sessionId, MongoId achievement)
    {
        const string kind = "AchievementUnlocked";
        try
        {
            if (Sockets?.GetValue(channel) is not ConcurrentDictionary<MongoId, WebSocket> open) return;
            if (!open.TryGetValue(sessionId, out var socket) || socket.State != WebSocketState.Open) return;
            var eventId = new MongoId().ToString();
            var message = new JsonObject { ["type"] = kind, ["eventId"] = eventId, ["achievementId"] = achievement.ToString() };
            await channel.SendFrameAsync(socket, WsWireMessageType.Notification, eventId, kind, $"[{message.ToJsonString()}]", CancellationToken.None);
        }
        catch (Exception e)
        {
            logger.Warning($"[Seasonal Character] the game wasn't told about an achievement, so it shows up after the next restart: {e.Message}");
        }
    }
}

[Injectable(InjectionType.Singleton)]
public sealed class RaidEndPatch : AbstractPatch
{
    private static Achievements _achievements = null!;
    public RaidEndPatch(Achievements achievements) => _achievements = achievements;

    protected override MethodBase GetTargetMethod() => typeof(LocationLifecycleService).GetMethod(nameof(LocationLifecycleService.EndLocalRaidAsync))!;

    [PatchPrefix]
    public static void Prefix(MongoId sessionId) => _achievements.RaidEnds(sessionId);
}

/// <summary>
/// The game asks for the player's group each time it gets to the main menu: when it starts, and once the screens after a raid
/// are closed.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class MenuPatch : AbstractPatch
{
    private static Achievements _achievements = null!;
    public MenuPatch(Achievements achievements) => _achievements = achievements;

    protected override MethodBase GetTargetMethod() => typeof(MatchCallbacks).GetMethod(nameof(MatchCallbacks.GroupCurrent))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionID) => _ = _achievements.MenuOpens(sessionID);
}
