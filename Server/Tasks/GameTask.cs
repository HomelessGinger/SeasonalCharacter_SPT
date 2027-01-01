using System.Text.Json.Nodes;

namespace SeasonalCharacter.Server;

/// <summary>A task the way the game wants it, with everything that's the same in all of this mod's tasks.</summary>
internal static class GameTask
{
    /// <summary>The texts every task has to have, even if they're empty.</summary>
    public static readonly string[] Texts =
    [
        "name", "description", "startedMessageText", "successMessageText", "note", "failMessageText",
        "acceptPlayerMessage", "declinePlayerMessage", "completePlayerMessage", "changeQuestMessageText",
    ];

    /// <summary>The words the season files use for some of them.</summary>
    private static readonly Dictionary<string, string> Words = new()
    {
        ["startMessage"] = "startedMessageText",
        ["finishMessage"] = "successMessageText",
        ["failMessage"] = "failMessageText",
    };

    /// <summary>The game's key for a line of a text file, like "ID startMessage".</summary>
    public static string TextKeyOf(string line) =>
        line.Split(' ', 2) is [var id, var part] && Words.TryGetValue(part, out var text) ? $"{id} {text}" : line;

    /// <summary>The texts an entry of a season file has, by the game's keys.</summary>
    public static Dictionary<string, string> TextsOf(string id, JsonObject source)
    {
        var texts = Texts.ToDictionary(part => $"{id} {part}", _ => "");
        texts[$"{id} name"] = source["name"]?.GetValue<string>() ?? throw new SeasonMistake("it has no \"name\".");
        foreach (var word in Words.Keys.Append("description")) texts[TextKeyOf($"{id} {word}")] = source[word]?.GetValue<string>() ?? "";
        foreach (var objective in TaskMaker.ObjectivesOf(source))
        {
            texts[TaskMaker.IdOf(objective, "an objective")] =
                objective["text"]?.GetValue<string>() ?? throw new SeasonMistake("an objective has no \"text\".");
        }
        return texts;
    }

    public static JsonObject Make(string id, string trader, string type, string location, string image, JsonArray finish, JsonArray start)
    {
        var task = new JsonObject
        {
            ["_id"] = id,
            ["templateId"] = id,
            ["traderId"] = trader,
            ["type"] = type,
            ["location"] = location,
            ["image"] = image,
            ["icon"] = "",
            ["side"] = "Pmc",
            ["status"] = 0,
            ["conditions"] = new JsonObject
            {
                ["AvailableForFinish"] = finish,
                ["AvailableForStart"] = start,
                ["Fail"] = new JsonArray(),
                ["AutoStart"] = new JsonArray(),
            },
            ["rewards"] = new JsonObject { ["Started"] = new JsonArray(), ["Success"] = new JsonArray(), ["Fail"] = new JsonArray() },
            // The game can't show a finished task without this one.
            ["rewardsInfo"] = new JsonArray(),
            ["inBufferZoneOnly"] = false,
            ["notDisplayedQuest"] = false,
            ["tierAccessory"] = 1,
            ["canShowNotificationsInGame"] = true,
            ["isStoryQuest"] = false,
            ["isKey"] = false,
            ["restartable"] = false,
            ["instantComplete"] = false,
            ["secretQuest"] = false,
            ["acceptanceAndFinishingSource"] = "eft",
            ["progressSource"] = "eft",
            ["gameModes"] = new JsonArray(),
            ["rankingModes"] = new JsonArray(),
            ["arenaLocations"] = new JsonArray(),
        };
        foreach (var text in Texts) task[text] = $"{id} {text}";
        return task;
    }

    /// <param name="settings">What this kind of condition needs besides the usual.</param>
    /// <param name="parent">The objective it's an optional part of.</param>
    public static JsonObject Condition(string id, int index, string type, JsonObject settings, string parent = "")
    {
        var condition = Shared(index, parent);
        condition["id"] = id;
        condition["conditionType"] = type;
        condition["props"] = Shared(index, parent);
        foreach (var (key, value) in settings) condition[key] = value?.DeepClone();
        return condition;
    }

    private static JsonObject Shared(int index, string parent) => new()
    {
        ["index"] = index,
        ["parentId"] = parent,
        ["dynamicLocale"] = false,
        ["globalQuestCounterId"] = "",
        ["visibilityConditions"] = new JsonArray(),
    };
}
