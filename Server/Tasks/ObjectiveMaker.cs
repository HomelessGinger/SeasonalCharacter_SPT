using System.Text.Json;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>Makes the game's objectives out of the ones in a season file.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class ObjectiveMaker(TemplateTable templates, LocationTable locations)
{
    /// <summary>How long it takes to plant something if the file doesn't say, like at most of the game's own cameras.</summary>
    private const double PlantSeconds = 10;

    /// <summary>Stands for the dogtags of all PMCs, of which there are dozens. Black Division's aren't among them.</summary>
    private const string PmcDogtags = "pmcDogtags";

    private const string Kinds = "\"visit\", \"find\", \"handOver\", \"plant\", \"destroy\", \"kill\", \"transit\", \"extract\", \"flare\", \"read\", \"variable\" and \"finishTask\"";

    /// <exception cref="SeasonMistake">Something's missing or wrong in it.</exception>
    public JsonObject Make(JsonObject source, int index)
    {
        var id = TaskMaker.IdOf(source, "an objective");
        var (type, settings) = Kind(id, source);
        settings["visibilityConditions"] = new JsonArray([.. Texts(source["after"]).Select(other => new JsonObject
        {
            ["id"] = SeasonChoice.MakeId($"{id}/after/{other}"),
            ["target"] = other,
            ["conditionType"] = "CompleteCondition",
        })]);
        return GameTask.Condition(id, index, type, settings, source["optionalFor"]?.GetValue<string>() ?? "");
    }

    public static bool IsOneRaid(JsonObject source) => source["oneRaid"]?.GetValue<bool>() == true;

    /// <summary>One text, or a list of them.</summary>
    public static string[] Texts(JsonNode? node) => node switch
    {
        null => [],
        JsonArray list => [.. list.Select(text => text!.GetValue<string>())],
        _ => [node.GetValue<string>()],
    };

    public static JsonObject OtherTask(string task, params QuestStatusEnum[] statuses) => new()
    {
        ["target"] = task,
        ["status"] = new JsonArray([.. statuses.Select(status => (JsonNode)(int)status)]),
        ["availableAfter"] = 0,
        ["dispersion"] = 0,
        ["isFinisher"] = false,
    };

    private (string Type, JsonObject Settings) Kind(string id, JsonObject source)
    {
        var count = source["count"]?.GetValue<int>() ?? 1;
        if (count < 1) throw new SeasonMistake("a \"count\" isn't above 0.");

        if (Text("visit") is { } zone) return Counter("Exploration", Counters.Visit(zone));
        if (source["kill"] is not null) return Counter("Elimination", Kill(source), Counters.On(Maps(source)), Counters.Wearing(Items(source["wearing"])));
        if (Text("transit") is { } way) return Counter("Completion", Counters.Result("Transit"), Counters.Exit(way));
        if (Texts(source["extract"]) is { Length: > 0 } exits)
        {
            // The game can only check for one exit. With more, TaskProgress looks at which one it was.
            return Counter("Completion", Counters.Result("Survived", "Runner"), exits.Length == 1 ? Counters.Exit(exits[0]) : null, Counters.On(Maps(source)));
        }
        if (Text("flare") is { } sky) return Counter("Completion", Counters.Flare(sky));

        if (source["find"] is not null) return ("FindItem", Item("find", new() { ["countInRaid"] = false, ["includeEquipment"] = true }));
        if (source["handOver"] is not null) return ("HandoverItem", Item("handOver", new() { ["includeEquipment"] = true }));
        if (source["plant"] is not null)
        {
            var place = Text("zone") ?? throw new SeasonMistake("an objective to plant something has no \"zone\".");
            var seconds = source["seconds"]?.GetValue<double>() ?? PlantSeconds;
            return ("LeaveItemAtLocation", Item("plant", new() { ["zoneIds"] = new JsonArray(place), ["plantTime"] = seconds }));
        }
        if (Text("destroy") is { } target) return ("SearchAndDestroy", new() { ["target"] = new JsonArray(target) });
        if (Text("read") is { } note) return ("CompletableItem", new() { ["target"] = Known(note), ["value"] = 1 });
        if (Text("variable") is { } variable) return ("GlobalVariableValue", new() { ["target"] = variable, ["compareMethod"] = ">=", ["value"] = 1, ["showCounter"] = false });
        if (Text("finishTask") is { } task) return ("Quest", OtherTask(task, QuestStatusEnum.Success));
        throw new SeasonMistake($"an objective needs one of {Kinds}.");

        string? Text(string key) => source[key]?.GetValue<string>();

        (string, JsonObject) Counter(string type, params JsonObject?[] conditions) =>
            ("CounterCreator", Counters.Make(id, type, count, IsOneRaid(source), conditions));

        JsonObject Item(string key, JsonObject settings)
        {
            settings["target"] = new JsonArray([.. Items(source[key]).Select(item => (JsonNode)item)]);
            settings["value"] = count;
            settings["onlyFoundInRaid"] = source["foundInRaid"]?.GetValue<bool>() ?? false;
            settings["dogtagLevel"] = 0;
            settings["minDurability"] = 0;
            settings["maxDurability"] = 100;
            settings["isEncoded"] = false;
            return settings;
        }
    }

    private static JsonObject Kill(JsonObject source) =>
        Counters.Kill(source["kill"]!.GetValue<string>(), source["hours"]?.AsArray().Select(hour => hour!.GetValue<int>()).ToArray());

    /// <summary>The names the way the game writes them, which is with other capitals than its folders.</summary>
    private string[] Maps(JsonObject source) =>
        [.. Texts(source["map"]).Select(name => locations.GetLocation(name.ToLowerInvariant())?.Base?.Id ?? throw new SeasonMistake($"there's no map called \"{name}\"."))];

    /// <summary>One item, or a list of which any will do.</summary>
    private string[] Items(JsonNode? node) => node is JsonValue value && value.GetValueKind() == JsonValueKind.String && value.GetValue<string>() == PmcDogtags
        ? [.. templates.Items.Values.Where(item => item.Properties?.DogTagQualities == true).Select(item => item.Id.ToString())]
        : [.. Texts(node).Select(Known)];

    private string Known(string item) =>
        templates.HasItem(item) ? new MongoId(item).ToString() : throw new SeasonMistake($"there's no item with the ID \"{item}\".");
}
