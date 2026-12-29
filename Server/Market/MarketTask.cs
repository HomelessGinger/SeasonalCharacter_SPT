using System.Text.Json.Nodes;

namespace SeasonalCharacter.Server;

/// <summary>The task to hand in fuel, as the game knows it, and what it says.</summary>
internal static class MarketTask
{
    /// <summary>Texts every task has to have, but this one has nothing to say there.</summary>
    private static readonly string[] EmptyTexts =
        ["note", "failMessageText", "acceptPlayerMessage", "declinePlayerMessage", "completePlayerMessage", "changeQuestMessageText"];

    private static readonly string[] AllTexts = ["name", "description", "startedMessageText", "successMessageText", .. EmptyTexts];

    // The same each time, because characters keep them.
    public static string IdOf(string modifier) => SeasonChoice.MakeId($"{modifier}/market");
    public static string ConditionOf(string modifier, string item) => SeasonChoice.MakeId($"{modifier}/market/{item}");

    public static JsonObject Make(string modifier, JsonObject effect)
    {
        var id = IdOf(modifier);
        var liters = effect["liters"]!.GetValue<double>();
        var conditions = effect["items"]!.AsObject().Select((item, index) =>
            (JsonNode)Condition(ConditionOf(modifier, item.Key), index, item.Key, (int)Math.Ceiling(liters / item.Value!.GetValue<double>())));
        var task = new JsonObject
        {
            ["_id"] = id,
            ["templateId"] = id,
            ["traderId"] = effect["traderId"]!.GetValue<string>(),
            ["type"] = "Completion",
            ["location"] = "any",
            ["image"] = "/files/quest/icon/5a27c50f86f7740b3d65e16a.jpg",
            ["icon"] = "",
            ["side"] = "Pmc",
            ["status"] = 0,
            ["conditions"] = new JsonObject
            {
                ["AvailableForFinish"] = new JsonArray([.. conditions]),
                ["AvailableForStart"] = new JsonArray(),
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
        foreach (var text in AllTexts) task[text] = $"{id} {text}";
        return task;
    }

    /// <summary>Hand over full tanks of one kind, as many as it takes with only that kind.</summary>
    private static JsonObject Condition(string id, int index, string item, int count) => new()
    {
        ["id"] = id,
        ["index"] = index,
        ["conditionType"] = "HandoverItem",
        ["target"] = new JsonArray(item),
        ["value"] = count,
        ["minDurability"] = 100,
        ["maxDurability"] = 100,
        ["dogtagLevel"] = 0,
        ["onlyFoundInRaid"] = false,
        ["isEncoded"] = false,
        ["includeEquipment"] = true,
        ["dynamicLocale"] = false,
        ["globalQuestCounterId"] = "",
        ["parentId"] = "",
        ["visibilityConditions"] = new JsonArray(),
        ["props"] = new JsonObject
        {
            ["index"] = index,
            ["dynamicLocale"] = false,
            ["visibilityConditions"] = new JsonArray(),
            ["globalQuestCounterId"] = "",
            ["parentId"] = "",
        },
    };

    /// <param name="english">The game's own texts, for the names of the items.</param>
    public static void AddTexts(Dictionary<string, string> texts, string modifier, JsonObject effect, IReadOnlyDictionary<string, string> english)
    {
        var id = IdOf(modifier);
        var items = effect["items"]!.AsObject();
        var liters = effect["liters"]!.GetValue<double>();
        var days = effect["days"]!.GetValue<double>();
        string Name(string item) => english.GetValueOrDefault($"{item} Name", item);

        var kinds = string.Join(", ", items.Select(i => $"{Name(i.Key)}: {i.Value} liters"));
        var wait = days == 1 ? "a day" : $"{days} days";
        texts[$"{id} name"] = "Reshaping the Market";
        texts[$"{id} description"] = "Nobody trades on the Flea Market right now. The trucks that supplied it are ours, and they're standing still. "
            + $"Bring me {liters} liters of fuel and they'll drive again.\n\n"
            + $"{kinds}. Only full tanks count, and you can mix them.\n\n"
            + $"You're not the only one collecting. If you'd rather wait, the others will have enough {wait} after you came here.";
        texts[$"{id} startedMessageText"] = $"{liters} liters, in full tanks. I'll tell the drivers to get ready.";
        texts[$"{id} successMessageText"] = $"That makes {liters} liters. The trucks are on the road, and the Flea Market is open to you.";
        foreach (var text in EmptyTexts) texts[$"{id} {text}"] = "";
        foreach (var (item, each) in items)
            texts[ConditionOf(modifier, item)] = $"Hand over the item: {Name(item)} (100% resource, {each} liters each)";
    }
}
