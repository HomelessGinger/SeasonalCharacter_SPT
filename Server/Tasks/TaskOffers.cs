using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace SeasonalCharacter.Server;

/// <summary>An offer a trader has only for characters who finished a task.</summary>
/// <param name="Added">What to sell for how much, if the trader doesn't have the offer anyway.</param>
public sealed record TaskOffer(MongoId Trader, MongoId Item, List<TradeOffer> Added)
{
    /// <summary>Reads "unlocks". TaskRewards has checked the traders and items by then.</summary>
    public static List<TaskOffer> Read(JsonNode? source, TradeOffers offers)
    {
        var read = new List<TaskOffer>();
        foreach (var offer in (source as JsonArray ?? []).OfType<JsonObject>())
        {
            var trader = offer["traderId"]!.GetValue<string>();
            var added = offer["cost"] is null
                ? []
                : offers.Build(new JsonObject { ["traderId"] = trader, ["offers"] = new JsonArray(offer.DeepClone()) });
            read.Add(new TaskOffer(new MongoId(trader), new MongoId(offer["item"]!.GetValue<string>()), added));
        }
        return read;
    }
}

/// <summary>Opens the trader offers that wait for a season's task. Only for characters who have the task, since others couldn't finish it.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class TaskOffers(SeasonTasks tasks)
{
    /// <summary>Takes out what the trader sells already, but the character has no right to yet.</summary>
    public void Lock(MongoId sessionId, PmcData pmc, MongoId trader, TraderAssort assort)
    {
        foreach (var task in tasks.All)
        {
            if (IsDone(task, pmc) || !task.Offers.Any(o => o.Trader == trader) || !tasks.IsFor(task, sessionId)) continue;
            var locked = task.Offers.Where(o => o.Trader == trader).Select(o => o.Item).ToHashSet();
            var found = assort.Items.Where(item => item.ParentId?.ToString() == "hideout" && locked.Contains(item.Template)).Select(item => item.Id).ToList();
            foreach (var offer in found) assort.RemoveItemFromAssort(offer);
        }
    }

    /// <summary>Offers the trader has only because of a task.</summary>
    public IEnumerable<TradeOffer> Opened(PmcData? pmc, MongoId trader) => pmc is null
        ? []
        : tasks.All.Where(task => task.Offers.Count > 0 && IsDone(task, pmc)).SelectMany(task => task.Offers).Where(o => o.Trader == trader).SelectMany(o => o.Added);

    private static bool IsDone(SeasonTask task, PmcData pmc) =>
        pmc.Quests?.Any(q => q.QId == task.Quest.Id && q.Status == QuestStatusEnum.Success) == true;
}
