using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>A task of a season file, and what only this mod has to know about it.</summary>
/// <param name="Season">Null if its file isn't a season, so that everyone gets it.</param>
/// <param name="Switches">The modifiers that open it, of which a character needs one. Without any, all characters of the season get it.</param>
/// <param name="StartItem">Starts it when a character gets out of a raid with this item.</param>
/// <param name="StartsItself">Starts without the trader, once its "startTasks" are done.</param>
/// <param name="OneRaid">The objectives that all have to be done in the same raid.</param>
/// <param name="Exits">By objective: the exits of which any will do.</param>
/// <param name="Offers">The trader offers it opens.</param>
public sealed record SeasonTask(Quest Quest, string? Season, HashSet<string> Switches, MongoId? StartItem, bool StartsItself, HashSet<string> OneRaid,
    Dictionary<string, string[]> Exits, List<TaskOffer> Offers);

/// <summary>
/// The tasks under "tasks" in the season files. Only characters of the season get them, and if the file has a modifier with the
/// effect season_tasks, only those who have that. The maps, items and dialogues they need are
/// in the game already, some of them by the IDs of the original tasks, so those have to stay.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonTasks(SeasonData data, TaskMaker maker, TradeOffers offers, SeasonTexts texts, TemplateTable templates, QuestConfig config,
    SaveServer saves)
{
    public const string Switch = "season_tasks";

    private readonly Dictionary<MongoId, SeasonTask> _tasks = [];

    public IReadOnlyCollection<SeasonTask> All => _tasks.Values;
    public SeasonTask? Find(MongoId id) => _tasks.GetValueOrDefault(id);

    /// <exception cref="SeasonMistake">The task doesn't work. Nothing of it was added then.</exception>
    /// <param name="switches">IDs of the file's modifiers with the effect season_tasks, also of ones that are switched off in it.</param>
    public void Add(JsonObject source, string? season, HashSet<string> switches)
    {
        var id = new MongoId(TaskMaker.IdOf(source, "a task"));
        var earlier = Find(id);
        // A later version of SPT may have the task itself, and then that one counts.
        if (earlier is null && templates.Quests.ContainsKey(id)) return;
        if (source["enabled"]?.GetValue<bool>() == false)
        {
            Remove(id);
            return;
        }

        if (switches.Count == 0 && earlier is not null) switches = earlier.Switches;
        var task = Read(id.ToString(), source, season ?? earlier?.Season, switches);
        var words = GameTask.TextsOf(id.ToString(), source);
        var description = DialogueLine(source["descriptionLine"]?.GetValue<string>());
        var finishMessage = DialogueLine(source["finishLine"]?.GetValue<string>());
        Remove(id);
        templates.Quests[id] = task.Quest;
        _tasks[id] = task;
        // SPT doesn't show these until they're started.
        if (task.StartItem is not null || task.StartsItself) config.WithheldQuests.Add(id);
        foreach (var (key, text) in words) texts.Set(key, text);
        texts.Set($"{id} description", description);
        texts.Set(GameTask.TextKeyOf($"{id} finishMessage"), finishMessage);
    }

    /// <summary>A line of the game's dialogues, by language.</summary>
    private Dictionary<string, string> DialogueLine(string? line)
    {
        if (line is null) return [];
        var id = new MongoId(line);
        var dialogue = templates.Dialogue.Elements.FirstOrDefault(d => d.LocalizationDictionary.Values.Any(lines => lines.ContainsKey(id)))
            ?? throw new SeasonMistake($"no dialogue has a line with the ID \"{line}\".");
        var english = dialogue.LocalizationDictionary.GetValueOrDefault("en")?.GetValueOrDefault(id);
        // Languages without a translation have a copy of the English line, which would hide the one from the season's own texts.
        return dialogue.LocalizationDictionary
            .Where(language => language.Value.TryGetValue(id, out var text) && (language.Key == "en" || text != english))
            .ToDictionary(language => language.Key, language => language.Value[id]);
    }

    private SeasonTask Read(string id, JsonObject source, string? season, HashSet<string> switches)
    {
        var quest = maker.Make(id, source);
        var objectives = TaskMaker.ObjectivesOf(source);
        var startItem = source["startsWithItem"]?.GetValue<string>();
        if (startItem is not null && !templates.HasItem(startItem)) throw new SeasonMistake($"there's no item with the ID \"{startItem}\".");
        var startsItself = source["startsItself"]?.GetValue<bool>() == true;
        if (startsItself && source["startTasks"] is null) throw new SeasonMistake("\"startsItself\" needs \"startTasks\".");
        return new SeasonTask(
            quest,
            season,
            switches,
            startItem is null ? default(MongoId?) : new MongoId(startItem),
            startsItself,
            [.. objectives.Where(ObjectiveMaker.IsOneRaid).Select(IdOf)],
            objectives.Where(o => o["extract"] is JsonArray { Count: > 1 }).ToDictionary(IdOf, o => ObjectiveMaker.Texts(o["extract"])),
            TaskOffer.Read(source["unlocks"], offers));

        static string IdOf(JsonObject objective) => TaskMaker.IdOf(objective, "an objective");
    }

    private void Remove(MongoId id)
    {
        if (!_tasks.Remove(id)) return;
        templates.Quests.Remove(id);
        config.WithheldQuests.Remove(id);
    }

    /// <summary>Whether the character can get it. One that's switched off waits, and goes on when it's switched on again.</summary>
    public bool IsFor(SeasonTask task, MongoId sessionId)
    {
        var profile = saves.GetProfile(sessionId);
        if (!data.Seasons.IsIn(task.Season, data.Seasons.Of(profile))) return false;
        if (task.Switches.Count == 0) return true;
        // A character keeps modifiers that were switched off in the season file later, but they don't do anything.
        var modifiers = profile.CharacterData?.PmcData?.SeasonalPerks ?? [];
        return modifiers.Select(id => id.ToString()).Any(id => task.Switches.Contains(id) && data.Find(id) is not null);
    }

    /// <summary>Whether to show a task to a character. Everything but ours is none of our business.</summary>
    public bool Shows(MongoId sessionId, Quest quest)
    {
        if (Find(quest.Id) is not { } task || IsFor(task, sessionId)) return true;
        // One that was started stays in the character's list, so that it can still be finished.
        return saves.FindPmc(sessionId)?.Quests?.Any(q =>
            q.QId == quest.Id && q.Status is not (QuestStatusEnum.Locked or QuestStatusEnum.AvailableForStart)) == true;
    }
}
