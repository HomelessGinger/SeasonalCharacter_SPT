using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>Makes the game's task out of an entry under "tasks" in a season file.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class TaskMaker(TradersTable traders, ObjectiveMaker objectiveMaker, TaskRewards rewards, JsonUtil json)
{
    /// <summary>The words "startTasks" takes for how far another task has to be.</summary>
    private static readonly Dictionary<string, QuestStatusEnum[]> Stages = new()
    {
        ["started"] = [QuestStatusEnum.Started, QuestStatusEnum.AvailableForFinish, QuestStatusEnum.Success],
        ["running"] = [QuestStatusEnum.Started, QuestStatusEnum.AvailableForFinish],
        ["finished"] = [QuestStatusEnum.Success],
        ["ended"] = [QuestStatusEnum.Success, QuestStatusEnum.Fail],
    };

    /// <exception cref="SeasonMistake">Something's missing or wrong in the entry.</exception>
    public Quest Make(string id, JsonObject source)
    {
        var trader = source["traderId"]?.GetValue<string>();
        if (!traders.HasTrader(trader)) throw new SeasonMistake($"there's no trader with the ID \"{trader}\".");

        var finish = ObjectivesOf(source).Select((objective, index) => (JsonNode)objectiveMaker.Make(objective, index)).ToArray();
        var task = GameTask.Make(id, trader!, source["type"]?.GetValue<string>() ?? "Completion", source["location"]?.GetValue<string>() ?? "any",
            source["image"]?.GetValue<string>() ?? "/files/quest/icon/default.jpg", new JsonArray(finish), Start(id, source));
        foreach (var other in ObjectiveMaker.Texts(source["failsWith"]))
        {
            task["conditions"]!["Fail"]!.AsArray().Add((JsonNode)GameTask.Condition(
                SeasonChoice.MakeId($"{id}/fail/{other}"), 0, "Quest", ObjectiveMaker.OtherTask(other, QuestStatusEnum.Success)));
        }
        foreach (var setting in new[] { "dialogueId", "inBufferZoneOnly", "instantComplete" })
        {
            if (source[setting] is { } value) task[setting] = value.DeepClone();
        }

        var made = json.Deserialize<Quest>(task.ToJsonString()) ?? throw new SeasonMistake("the game can't read it.");
        made.Rewards!["Success"] = [.. rewards.Make(id, "rewards", source["rewards"], trader!), .. rewards.Offers(id, source["unlocks"])];
        made.Rewards["Started"] = [.. rewards.Make(id, "given", source["given"], trader!), .. rewards.Crafts(id, source["crafts"])];
        return made;
    }

    public static List<JsonObject> ObjectivesOf(JsonObject source) => source["objectives"] is JsonArray { Count: > 0 } objectives
        ? [.. objectives.Select(node => node as JsonObject ?? throw new SeasonMistake("an objective isn't a { } block."))]
        : throw new SeasonMistake("it needs \"objectives\".");

    public static string IdOf(JsonObject block, string what)
    {
        var id = block["id"]?.GetValue<string>();
        return id is not null && MongoId.IsValidMongoId(id) ? id : throw new SeasonMistake($"\"{id}\" isn't an ID for {what}. It takes 24 characters from 0 to 9 and a to f.");
    }

    /// <summary>What it takes before the trader offers the task.</summary>
    private JsonArray Start(string id, JsonObject source)
    {
        var conditions = new JsonArray();
        foreach (var (trader, standing) in source["startReputation"] as JsonObject ?? [])
        {
            if (!traders.HasTrader(trader)) throw new SeasonMistake($"there's no trader with the ID \"{trader}\".");
            Add("TraderStanding", trader, new() { ["target"] = trader, ["value"] = standing!.GetValue<double>(), ["compareMethod"] = ">=" });
        }
        foreach (var (task, word) in source["startTasks"] as JsonObject ?? [])
        {
            if (!Stages.TryGetValue(word!.GetValue<string>(), out var stages))
                throw new SeasonMistake($"\"startTasks\" takes {string.Join(", ", Stages.Keys.Select(key => $"\"{key}\""))}.");
            var other = ObjectiveMaker.OtherTask(task, stages);
            other["availableAfter"] = (source["waitMinutes"]?.GetValue<int>() ?? 0) * 60;
            Add("Quest", task, other);
        }
        return conditions;

        void Add(string type, string target, JsonObject settings) =>
            conditions.Add((JsonNode)GameTask.Condition(SeasonChoice.MakeId($"{id}/start/{target}"), conditions.Count, type, settings));
    }
}
