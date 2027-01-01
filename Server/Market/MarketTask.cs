using System.Text.Json.Nodes;

namespace SeasonalCharacter.Server;

/// <summary>The task to hand in fuel, as the game knows it, and what it says.</summary>
internal static class MarketTask
{
    // The same each time, because characters keep them.
    public static string IdOf(string modifier) => SeasonChoice.MakeId($"{modifier}/market");
    public static string ConditionOf(string modifier, string item) => SeasonChoice.MakeId($"{modifier}/market/{item}");

    public static JsonObject Make(string modifier, JsonObject effect)
    {
        var id = IdOf(modifier);
        var liters = effect["liters"]!.GetValue<double>();
        var conditions = effect["items"]!.AsObject().Select((item, index) =>
            (JsonNode)Condition(ConditionOf(modifier, item.Key), index, item.Key, (int)Math.Ceiling(liters / item.Value!.GetValue<double>())));
        return GameTask.Make(id, effect["traderId"]!.GetValue<string>(), "Completion", "any", "/files/quest/icon/5a27c50f86f7740b3d65e16a.jpg",
            new JsonArray([.. conditions]), []);
    }

    /// <summary>Hand over full tanks of one kind, as many as it takes with only that kind.</summary>
    private static JsonObject Condition(string id, int index, string item, int count) => GameTask.Condition(id, index, "HandoverItem", new()
    {
        ["target"] = new JsonArray(item),
        ["value"] = count,
        ["minDurability"] = 100,
        ["maxDurability"] = 100,
        ["dogtagLevel"] = 0,
        ["onlyFoundInRaid"] = false,
        ["isEncoded"] = false,
        ["includeEquipment"] = true,
    });

    /// <param name="game">The game's own texts, for the names of the items.</param>
    public static Dictionary<string, string> Texts(string modifier, JsonObject effect, Words words, IReadOnlyDictionary<string, string> game)
    {
        var id = IdOf(modifier);
        var items = effect["items"]!.AsObject();
        var liters = effect["liters"]!.GetValue<double>();
        var days = effect["days"]!.GetValue<double>();
        string Name(string item) => game.GetValueOrDefault($"{item} Name", item);

        var kinds = string.Join(", ", items.Select(i => words.Say("{0}: {1} liters", Name(i.Key), i.Value!.GetValue<double>())));
        var wait = days == 1 ? words.Say("a day") : words.Say("{0} days", days);
        var texts = new Dictionary<string, string>
        {
            [$"{id} name"] = "Reshaping the Market",
            [$"{id} description"] = string.Join("\n\n",
                words.Say("Nobody trades on the Flea Market right now. The trucks that supplied it are ours, and they're standing still. "
                    + "Bring me {0} liters of fuel and they'll drive again.", liters),
                words.Say("{0}. Only full tanks count, and you can mix them.", kinds),
                words.Say("You're not the only one collecting. If you'd rather wait, the others will have enough {0} after you came here.", wait)),
            [$"{id} startedMessageText"] = words.Say("{0} liters, in full tanks. I'll tell the drivers to get ready.", liters),
            [$"{id} successMessageText"] =
                words.Say("That makes {0} liters. The trucks are on the road, and the Flea Market is open to you.", liters),
        };
        // The rest have to be there too, but this task has nothing to say in them.
        foreach (var text in GameTask.Texts) texts.TryAdd($"{id} {text}", "");
        foreach (var (item, each) in items)
        {
            texts[ConditionOf(modifier, item)] =
                words.Say("Hand over the item: {0} (100% resource, {1} liters each)", Name(item), each!.GetValue<double>());
        }
        return texts;
    }
}
