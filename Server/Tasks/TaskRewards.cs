using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>What a task gives: experience, items, crafts, and the trader offers it opens.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class TaskRewards(TemplateTable templates, HideoutTable hideout, TradersTable traders, TradeOffers offers, JsonUtil json)
{
    /// <summary>These hand out their items in the raid. The other traders send them by mail.</summary>
    private static readonly HashSet<string> InRaid = [Traders.LIGHTHOUSEKEEPER.ToString(), Traders.BTR.ToString()];

    /// <param name="part">Which list of the entry it is. The IDs come from it, so that they're the same each time.</param>
    public List<Reward> Make(string id, string part, JsonNode? source, string trader)
    {
        var rewards = new List<Reward>();
        foreach (var (what, node) in source as JsonObject ?? [])
        {
            var amount = node!.GetValue<int>();
            if (amount < 1) throw new SeasonMistake($"a number in \"{part}\" isn't above 0.");
            var reward = what == "experience" ? new Reward { Type = RewardType.Experience, Value = amount } : Items(what, amount, byMail: !InRaid.Contains(trader));
            rewards.Add(Finish(reward, $"{id}/{part}/{what}", rewards.Count));
        }
        return rewards;
    }

    /// <summary>Shows the offers a task opens. SPT does nothing with these, so TaskOffers does the rest.</summary>
    public IEnumerable<Reward> Offers(string id, JsonNode? source)
    {
        foreach (var (index, node) in (source as JsonArray ?? []).Index())
        {
            var offer = node as JsonObject ?? throw new SeasonMistake("one of \"unlocks\" isn't a { } block.");
            var trader = offer["traderId"]?.GetValue<string>();
            if (!traders.HasTrader(trader)) throw new SeasonMistake($"there's no trader with the ID \"{trader}\".");
            var item = Known(offer["item"]?.GetValue<string>());
            yield return Unlock(RewardType.AssortmentUnlock, offers.Usual(item), $"{id}/unlocks/{trader}/{item}", index, trader!, offer["level"]?.GetValue<int>() ?? 1);
        }
    }

    /// <summary>Opens crafts of the game that wait for a task.</summary>
    public IEnumerable<Reward> Crafts(string id, JsonNode? source)
    {
        foreach (var (index, recipeId) in ObjectiveMaker.Texts(source).Index())
        {
            var recipe = hideout.Production.Recipes.FirstOrDefault(r => r.Id.ToString() == recipeId)
                ?? throw new SeasonMistake($"there's no craft with the ID \"{recipeId}\".");
            var task = recipe.Requirements.FirstOrDefault(r => r.Type == "QuestComplete")
                ?? throw new SeasonMistake($"the craft \"{recipeId}\" doesn't wait for a task.");
            // SPT finds the craft by this.
            task.QuestId = new MongoId(id);
            var level = recipe.Requirements.FirstOrDefault(r => r.Type == "Area")?.RequiredLevel ?? 1;
            yield return Unlock(RewardType.ProductionScheme, offers.Usual(recipe.EndProduct), $"{id}/crafts/{recipeId}", index, (int)recipe.AreaType, level);
        }
    }

    /// <param name="place">The trader's ID or the number of the hideout area.</param>
    private Reward Unlock(RewardType type, List<Item> goods, string seed, int index, JsonNode place, int level)
    {
        var reward = json.Deserialize<Reward>(new JsonObject { ["traderId"] = place, ["loyaltyLevel"] = level }.ToJsonString())!;
        reward.Type = type;
        reward.Items = goods.ReplaceIDs().ToList();
        reward.Target = reward.Items[0].Id.ToString();
        return Finish(reward, seed, index);
    }

    private static Reward Finish(Reward reward, string seed, int index)
    {
        reward.Id = new MongoId(SeasonChoice.MakeId(seed));
        reward.Index = index;
        reward.Unknown = false;
        reward.IsHidden = false;
        reward.IsImportant = false;
        reward.AvailableInGameEditions = [];
        return reward;
    }

    private MongoId Known(string? item) =>
        templates.HasItem(item) ? new MongoId(item) : throw new SeasonMistake($"there's no item with the ID \"{item}\".");

    private Reward Items(string item, int amount, bool byMail)
    {
        var template = Known(item);
        // Money comes as one amount, and everything else one by one.
        var isMoney = Money.GetMoneyTpls().Contains(template);
        var items = new List<Item>();
        var root = new MongoId();
        for (var i = 0; i < (isMoney ? 1 : amount); i++)
        {
            var one = offers.Usual(template).ReplaceIDs().ToList();
            root = one[0].Id;
            one[0].Upd ??= new Upd();
            one[0].Upd!.StackObjectsCount = isMoney ? amount : 1;
            one[0].Upd!.SpawnedInSession = true;
            items.AddRange(one);
        }
        return new Reward
        {
            Type = RewardType.Item,
            Value = amount,
            Target = root.ToString(),
            Items = items,
            FindInRaid = true,
            IsEncoded = false,
            IsDeliverByMail = byMail,
        };
    }
}
