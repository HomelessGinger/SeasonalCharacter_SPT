using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>
/// flea_market_event: the flea market only has the traders' offers until the character hands in enough fuel, or until enough real
/// days have passed, as if other players had done it. Then it's open under its own rules. In the season everyone does it together.
/// The client half shows it closed and has the rules for the player's own offers.
/// This is how far each character is. MarketOffers has what it sees then, and MarketRules what it can do.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Market(SeasonData data, SaveServer saves, TemplateTable templates, TradersTable traders, MarketItems items,
    MailSendService mail, TimeUtil time, JsonUtil json, ModTexts texts, ISptLogger<Market> logger)
{
    public const string Id = "flea_market_event";

    /// <summary>
    /// The game's effect for a flea market with only the traders' offers. The game gets this one for ours, and the client half
    /// switches it off once it's open.
    /// </summary>
    public const string Closed = "flea_market_npc_only";

    /// <summary>On the character, for each modifier: when its time started, or that it's open.</summary>
    public const string Key = "seasonalCharacterMarket:";

    // How it can stand for a character. The client half knows these words too. "blocked" is by another modifier.
    private const string Waiting = "waiting";
    private const string Opened = "open";
    private const string Blocked = "blocked";

    /// <param name="Ends">When the days are over, or 0 if it's noted already that it's open.</param>
    private sealed record Progress(string Modifier, JsonObject Effect, string State, long Ends);

    private readonly Dictionary<string, string> _modifierOfTask = [];

    /// <summary>For each modifier with a task: the effect that has its settings.</summary>
    private readonly Dictionary<string, JsonObject> _tasks = [];

    /// <summary>What the tasks say, for the locale.</summary>
    /// <param name="game">The game's texts in the same language, for the names of the items.</param>
    public IEnumerable<KeyValuePair<string, string>> Texts(Words words, IReadOnlyDictionary<string, string> game) =>
        _tasks.SelectMany(task => MarketTask.Texts(task.Key, task.Value, words, game)).ToList();

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect) => MarketSettings.Problem(effect, templates, traders);

    /// <summary>Makes the task for each modifier with the effect. SPT only knows it while this mod is there.</summary>
    public void Prepare()
    {
        foreach (var (modifier, effects) in data.CodeEffects)
        {
            var ours = effects.Where(e => e["effectId"]?.GetValue<string>() == Id).ToList();
            if (ours.FirstOrDefault()?["allowedItems"] is JsonArray allowed) items.Allow(modifier, allowed);
            if (ours.FirstOrDefault(e => e["items"] is not null) is { } effect) AddTask(modifier, effect);
        }
    }

    private void AddTask(string modifier, JsonObject effect)
    {
        if (json.Deserialize<Quest>(MarketTask.Make(modifier, effect).ToJsonString()) is not { } task) return;
        templates.Quests[task.Id] = task;
        _modifierOfTask[MarketTask.IdOf(modifier)] = modifier;
        _tasks[modifier] = effect;
    }

    /// <summary>SPT makes its first offers before this mod is loaded, so the ones with items it wouldn't sell are made afterwards.</summary>
    public void AddOffers() => items.AddOffers();

    /// <summary>The character's modifier with this effect, and the effect's settings.</summary>
    public (string Modifier, JsonObject Effect)? EffectOf(PmcData? pmc)
    {
        foreach (var modifier in (pmc?.SeasonalPerks ?? []).Select(p => p.ToString()))
        {
            var effect = data.CodeEffects.GetValueOrDefault(modifier)?.FirstOrDefault(e => e["effectId"]?.GetValue<string>() == Id);
            if (effect is not null) return (modifier, effect);
        }
        return null;
    }

    /// <summary>The rules of a flea market that's open for the character, or null.</summary>
    public JsonObject? OpenRules(PmcData? pmc)
    {
        if (pmc?.SessionId is not { } sessionId) return null;
        return ProgressOf(FindProfile(sessionId)) is { State: Opened } progress ? progress.Effect : null;
    }

    private SptProfile? FindProfile(MongoId sessionId) => saves.ProfileExists(sessionId) ? saves.GetProfile(sessionId) : null;

    /// <summary>How it stands for a character, or null if it has nothing to do with this.</summary>
    private Progress? ProgressOf(SptProfile? profile)
    {
        if (profile?.CharacterData?.PmcData is not { Info: not null } pmc) return null;
        if (profile.SptData?.ExtensionData is not { } notes) return null;
        if (EffectOf(pmc) is not var (modifier, effect)) return null;

        var note = notes.TryGetValue(Key + modifier, out var value) ? value?.ToString() : null;
        var blocked = IsBlocked(pmc);
        if (note == Opened) return new Progress(modifier, effect, blocked ? Blocked : Opened, 0);

        var now = time.GetTimeStamp();
        // Without a note the modifier got the effect later. A start in the future means that the computer's clock was ahead.
        if (!long.TryParse(note, out var start) || start > now)
        {
            start = now;
            notes[Key + modifier] = now;
        }
        var ends = start + (long)(effect["days"]!.GetValue<double>() * 24 * 3600);
        var state = ends <= now ? Opened : Waiting;
        return new Progress(modifier, effect, blocked ? Blocked : state, ends);
    }

    /// <summary>Whether another modifier of the character closes the flea market too.</summary>
    private bool IsBlocked(PmcData pmc)
    {
        var owned = pmc.SeasonalPerks!.Select(p => p.ToString()).ToHashSet();
        return data.All.Any(p =>
            owned.Contains(p.Id.ToString()) && !data.Has(p.Id.ToString(), Id) && p.Effects?.Any(e => e.EffectId == Closed) == true);
    }

    /// <summary>How many liters the character handed in.</summary>
    private static double Liters(PmcData pmc, string modifier, JsonObject effect)
    {
        var total = 0.0;
        foreach (var (item, liters) in effect["items"] as JsonObject ?? [])
        {
            var counter = pmc.TaskConditionCounters?.GetValueOrDefault(new MongoId(MarketTask.ConditionOf(modifier, item)));
            total += (counter?.Value ?? 0) * liters!.GetValue<double>();
        }
        return total;
    }

    public static void Start(SptProfile profile, string modifier, long now)
    {
        if (profile.CharacterData?.PmcData is { } pmc) Forget(pmc, MarketTask.IdOf(modifier));
        if (profile.SptData?.ExtensionData is { } notes) notes[Key + modifier] = now;
    }

    /// <summary>The modifier is gone, and its task with it.</summary>
    public void Stop(SptProfile profile, PmcData pmc, string modifier)
    {
        if (profile.SptData?.ExtensionData?.Remove(Key + modifier) == true) Forget(pmc, MarketTask.IdOf(modifier));
    }

    private static void Forget(PmcData pmc, string task)
    {
        pmc.Quests?.RemoveAll(q => q.QId.ToString() == task);
        var counters = (pmc.TaskConditionCounters ?? []).Where(c => c.Value.SourceId?.ToString() == task).Select(c => c.Key).ToList();
        foreach (var counter in counters) pmc.TaskConditionCounters!.Remove(counter);
    }

    /// <summary>Tells the client half how it stands.</summary>
    public void Describe(MongoId sessionId, JsonObject info)
    {
        Check(sessionId);
        if (FindProfile(sessionId) is not { } profile || ProgressOf(profile) is not { } progress) return;
        var (modifier, effect, state, ends) = progress;
        var market = new JsonObject
        {
            ["modifier"] = modifier,
            ["task"] = MarketTask.IdOf(modifier),
            ["state"] = state,
            ["ends"] = ends,
            ["left"] = ends - time.GetTimeStamp(),
            ["liters"] = Liters(profile.CharacterData!.PmcData!, modifier, effect),
            ["needed"] = effect["items"] is null ? 0 : effect["liters"]!.GetValue<double>(),
        };
        info["market"] = market;
        if (state != Opened) return;
        market["allowed"] = Ids(items.AllowedBy(modifier));
        if (MarketItems.LiftsLevels(effect)) market["never"] = Ids(items.Unsellable);
    }

    private static JsonArray Ids(IEnumerable<MongoId> items) => new([.. items.Select(i => (JsonNode)i.ToString())]);

    /// <summary>Notes that the days are over, once, and says so in a letter.</summary>
    public void Check(MongoId sessionId)
    {
        if (FindProfile(sessionId) is not { } profile || profile.ProfileInfo?.IsWiped == true) return;
        if (ProgressOf(profile) is not { Ends: > 0 } progress) return;
        var pmc = profile.CharacterData!.PmcData!;
        var taskId = MarketTask.IdOf(progress.Modifier);
        // The game sends its own copy of the tasks after a raid. If the modifier was removed and taken again before that, it brings
        // back the finished task.
        if (pmc.Quests?.Any(q => q.QId.ToString() == taskId && q.Status == QuestStatusEnum.Success) == true) Forget(pmc, taskId);
        if (progress.State != Opened) return;

        profile.SptData!.ExtensionData![Key + progress.Modifier] = Opened;
        var task = pmc.Quests?.FirstOrDefault(q => q.QId.ToString() == taskId);
        if (task is { Status: QuestStatusEnum.Started or QuestStatusEnum.AvailableForFinish })
        {
            task.Status = QuestStatusEnum.Success;
            task.StatusTimers ??= [];
            task.StatusTimers[QuestStatusEnum.Success] = time.GetTimeStamp();
        }
        SendOpened(sessionId, progress.Effect["traderId"]?.GetValue<string>());
        logger.Info($"[Seasonal Character] the flea market is open for {pmc.Info!.Nickname}");
    }

    private void SendOpened(MongoId sessionId, string? trader)
    {
        var words = texts.For(sessionId);
        if (trader is null)
        {
            mail.SendSystemMessageToPlayer(sessionId, words.Say("The Flea Market is open to you."), null);
            return;
        }
        var text = words.Say("The others have brought enough fuel. The trucks are on the road, and the Flea Market is open to you.");
        mail.SendDirectNpcMessageToPlayer(sessionId, trader, MessageType.NpcTraderMessage, text, null);
    }

    /// <summary>
    /// After a hand-in: opens the flea market if that's enough, and says whether it was. The game only knows how many of each item
    /// its task asks for.
    /// </summary>
    public bool OpenIfEnough(MongoId sessionId, PmcData pmc, string task)
    {
        if (!_modifierOfTask.TryGetValue(task, out var modifier) || FindProfile(sessionId) is not { } profile) return false;
        if (EffectOf(pmc) is not { } own || own.Modifier != modifier) return false;
        if (Liters(pmc, modifier, own.Effect) < own.Effect["liters"]!.GetValue<double>()) return false;
        profile.SptData!.ExtensionData![Key + modifier] = Opened;
        return true;
    }

    /// <summary>Whether to show a task to a character. Everything but ours is none of our business.</summary>
    public bool Shows(MongoId sessionId, Quest task)
    {
        if (!_modifierOfTask.TryGetValue(task.Id.ToString(), out var modifier)) return true;
        var profile = saves.GetProfile(sessionId);
        if (ProgressOf(profile) is not { } progress || progress.Modifier != modifier) return false;
        if (progress.State == Waiting) return true;
        // One that was started stays in the list of finished tasks.
        return profile.CharacterData!.PmcData!.Quests?.Any(q =>
            q.QId == task.Id && q.Status is not (QuestStatusEnum.Locked or QuestStatusEnum.AvailableForStart)) == true;
    }
}
