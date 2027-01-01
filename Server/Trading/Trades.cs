using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>
/// trader_offers: offers a trader only has for characters with the modifier. They're added to the copy of the offers SPT makes for
/// each request, so they aren't in the trader's own list, and other characters and mods don't see them.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Trades(SeasonData data, TradersTable traders, TradeOffers maker, TaskOffers tasks, SaveServer saves, TraderHelper helper,
    TimeUtil time, ICloner cloner)
{
    public const string Id = "trader_offers";

    /// <summary>By effect, since the same one is asked for with every look at a trader.</summary>
    private readonly ConcurrentDictionary<JsonObject, List<TradeOffer>> _built = new(ReferenceEqualityComparer.Instance);

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (TraderEffects.Problem(Id, effect, traders) is { } problem) return problem;
        try
        {
            _ = maker.Build(effect);
            return null;
        }
        catch (TradeOffers.Mistake e)
        {
            return e.Message;
        }
    }

    private IEnumerable<TradeOffer> OffersFor(PmcData? pmc, MongoId traderId) =>
        data.TraderEffectsOf(pmc, Id, traderId).SelectMany(effect => _built.GetOrAdd(effect, maker.Build)).Concat(tasks.Opened(pmc, traderId));

    /// <param name="locked">Whether the offers of higher loyalty levels are wanted too.</param>
    public void Apply(MongoId sessionId, MongoId traderId, TraderAssort? assort, bool locked)
    {
        if (assort?.Items is null || assort.BarterScheme is null || assort.LoyalLevelItems is null) return;
        if (saves.FindPmc(sessionId) is not { } pmc) return;
        tasks.Lock(sessionId, pmc, traderId, assort);
        var level = pmc.TradersInfo?.GetValueOrDefault(traderId)?.LoyaltyLevel ?? 1;
        foreach (var offer in OffersFor(pmc, traderId))
        {
            if (!locked && offer.Level > level) continue;
            var root = offer.Items[0].Id;
            if (assort.LoyalLevelItems.ContainsKey(root)) continue;

            var goods = cloner.Clone(offer.Items)!;
            if (offer.Limit is { } limit)
            {
                goods[0].Upd!.BuyRestrictionMax = limit;
                goods[0].Upd!.BuyRestrictionCurrent = Bought(sessionId, traderId, root);
            }
            assort.Items.AddRange(goods);
            assort.BarterScheme[root] = [cloner.Clone(offer.Cost)!];
            assort.LoyalLevelItems[root] = offer.Level;
        }
    }

    /// <summary>How many the character bought since the trader's last restock. SPT forgets them with every restock.</summary>
    private int Bought(MongoId sessionId, MongoId traderId, MongoId offer) =>
        (int)(saves.GetProfile(sessionId).TraderPurchases?.GetValueOrDefault(traderId)?.GetValueOrDefault(offer)?.PurchaseCount ?? 0);

    /// <returns>How many the character may buy, or null if it's one of the trader's own offers or one without a limit.</returns>
    public int? Limit(PmcData pmc, MongoId traderId, MongoId offer)
    {
        if (OffersFor(pmc, traderId).FirstOrDefault(o => o.Items[0].Id == offer)?.Limit is not { } limit) return null;
        return (int)helper.GetAccountTypeAdjustedTraderPurchaseLimit(limit, pmc.Info?.GameVersion ?? "");
    }

    public bool Allows(MongoId sessionId, MongoId traderId, MongoId offer, int count, int limit) =>
        Bought(sessionId, traderId, offer) + count <= limit;

    /// <summary>Counts what the character bought, the way SPT does it for the trader's own offers.</summary>
    public void Note(MongoId sessionId, MongoId traderId, MongoId offer, int count)
    {
        var byTrader = saves.GetProfile(sessionId).TraderPurchases ??= [];
        if (byTrader.GetValueOrDefault(traderId) is not { } purchases) byTrader[traderId] = purchases = [];
        purchases[offer] = new TraderPurchaseData
        {
            PurchaseCount = (purchases.GetValueOrDefault(offer)?.PurchaseCount ?? 0) + count,
            PurchaseTimestamp = time.GetTimeStamp(),
        };
    }
}

/// <summary>The "limit" of an offer. SPT checks and counts what's bought only for the offers in the trader's own list.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class BuyLimitPatch : AbstractPatch
{
    private static Trades _trades = null!;
    private static HttpResponseUtil _http = null!;
    private static ModTexts _texts = null!;
    public BuyLimitPatch(Trades trades, HttpResponseUtil http, ModTexts texts) => (_trades, _http, _texts) = (trades, http, texts);

    protected override MethodBase GetTargetMethod() => typeof(TradeHelper).GetMethod(nameof(TradeHelper.BuyItem))!;

    /// <param name="__state">Whether what's bought has to be counted.</param>
    [PatchPrefix]
    public static bool Prefix(PmcData pmcData, ProcessBuyTradeRequestData buyRequestData, MongoId sessionId, ItemEventRouterResponse output,
        out bool __state)
    {
        __state = false;
        var (trader, offer) = (buyRequestData.TransactionId, buyRequestData.ItemId);
        if (_trades.Limit(pmcData, trader, offer) is not { } limit) return true;
        if (_trades.Allows(sessionId, trader, offer, buyRequestData.Count ?? 0, limit))
        {
            __state = true;
            return true;
        }
        var why = _texts.For(sessionId).Say("You can only buy {0} of these until the trader restocks.", limit);
        _http.AppendErrorToOutput(output, why, BackendErrorCodes.UnknownTradingError);
        return false;
    }

    [PatchPostfix]
    public static void Postfix(ProcessBuyTradeRequestData buyRequestData, MongoId sessionId, ItemEventRouterResponse output, bool __state)
    {
        if (!__state || output.Warnings is { Count: > 0 }) return;
        _trades.Note(sessionId, buyRequestData.TransactionId, buyRequestData.ItemId, buyRequestData.Count ?? 0);
    }
}
