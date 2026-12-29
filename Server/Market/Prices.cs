using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

// The patches here have to stay in a file that's compiled after MarketOfferPatches.cs, which says why.

/// <summary>
/// trader_prices_by_trader_multiplicator. For buying, the game only mentions it on the trader's card and expects prices that already include it.
/// That only counts for money. trader_barter_extra is the same for trades: a few more of each item. The patches for a trader's services use it too.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Prices(SeasonData data, SaveServer saves)
{
    /// <summary>What a trader's prices are multiplied by for the character.</summary>
    /// <param name="action">"buy", or one of the trader's services.</param>
    public double For(PmcData? pmc, MongoId trader, string action = "buy") => data.Effects(pmc, "trader_prices_by_trader_multiplicator")
        .Where(e => action.Equals(e.TradeAction, StringComparison.OrdinalIgnoreCase) && e.TraderIds?.Contains(trader) == true)
        .Aggregate(1.0, (product, e) => product * (double)(e.Multiplicator ?? 1));

    /// <summary>How many more of each item a trader wants in a trade.</summary>
    private int Extra(PmcData? pmc, MongoId trader) => data.CodeEffectsOf(pmc, MoreEffects.Barter)
        .Where(e => e["traderIds"]!.AsArray().Any(id => id!.GetValue<string>() == trader.ToString()))
        .Sum(e => e["count"]!.GetValue<int>());

    private static double? Changed(MongoId item, double? count, double multiplier, int extra)
    {
        if (count is not { } price || !Cash.Is(item)) return count + extra;
        // Roubles are always whole in the traders' offers, the others have cents.
        return item.ToString() == Cash.Roubles
            ? Math.Max(1, Math.Round(price * multiplier))
            : Math.Max(0.01, Math.Round(price * multiplier, 2));
    }

    /// <summary>The offers have to be the character's own copy, which SPT makes for each request.</summary>
    public void Apply(MongoId sessionId, MongoId traderId, TraderAssort? assort)
    {
        if (assort?.BarterScheme is null || Character(sessionId) is not { } pmc) return;
        var multiplier = For(pmc, traderId);
        var extra = Extra(pmc, traderId);
        if (multiplier == 1 && extra == 0) return;

        BarterScheme Fitted(BarterScheme cost) => cost with { Count = Changed(cost.Template, cost.Count, multiplier, extra) };
        // New prices and not the old ones changed: those of claimed battle pass offers are SPT's own, for everyone.
        foreach (var (offer, waysToPay) in assort.BarterScheme.ToList())
            assort.BarterScheme[offer] = [.. waysToPay.Select(costs => costs.Select(Fitted).ToList())];
    }

    /// <summary>The flea market's list is shared by everyone, so an offer that changes is replaced with a copy.</summary>
    public RagfairOffer Fit(PmcData? pmc, RagfairOffer offer)
    {
        if (!offer.IsTraderOffer() || offer.Requirements is null) return offer;
        var multiplier = For(pmc, offer.User.Id);
        var extra = Extra(pmc, offer.User.Id);
        if (multiplier == 1 && extra == 0) return offer;

        // What an item for a trade is worth stays an estimate.
        var worth = offer.Requirements.Any(r => Cash.Is(r.TemplateId)) ? multiplier : 1;
        return offer with
        {
            Requirements = offer.Requirements.Select(r => r with { Count = Changed(r.TemplateId, r.Count, multiplier, extra) }).ToList(),
            // In roubles, to sort by.
            RequirementsCost = offer.RequirementsCost is { } perItem ? Math.Round(perItem * worth) : null,
            SummaryCost = offer.SummaryCost is { } total ? Math.Round(total * worth) : null,
        };
    }

    public PmcData? Character(MongoId sessionId) => saves.FindPmc(sessionId);
}

/// <summary>Traders' offers on the flea market, before they're sorted and split into pages.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class FleaPricesPatch : AbstractPatch
{
    private static Prices _prices = null!;
    private static ISptLogger<FleaPricesPatch> _logger = null!;
    public FleaPricesPatch(Prices prices, ISptLogger<FleaPricesPatch> logger) => (_prices, _logger) = (prices, logger);

    protected override MethodBase GetTargetMethod() =>
        typeof(RagfairController).GetMethod("GetOffersForSearchType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPostfix]
    public static void Postfix(PmcData pmcProfile, Dictionary<MongoId, TraderAssort> traderAssorts, ref List<RagfairOffer> __result)
    {
        try { __result = [.. __result.Where(offer => IsAvailable(traderAssorts, offer)).Select(offer => _prices.Fit(pmcProfile, offer))]; }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't fit the flea market's prices to the character: {e}"); }
    }

    /// <summary>Whether a trader has this offer for the character. SPT doesn't ask that in every kind of search.</summary>
    private static bool IsAvailable(Dictionary<MongoId, TraderAssort> assorts, RagfairOffer offer)
    {
        if (!offer.IsTraderOffer() || !assorts.TryGetValue(offer.User.Id, out var assort)) return true;
        return assort.LoyalLevelItems?.ContainsKey(offer.Root) != false;
    }
}

/// <summary>One offer, looked up by its number.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class FleaOfferPricePatch : AbstractPatch
{
    private static Prices _prices = null!;
    private static ISptLogger<FleaOfferPricePatch> _logger = null!;
    public FleaOfferPricePatch(Prices prices, ISptLogger<FleaOfferPricePatch> logger) => (_prices, _logger) = (prices, logger);

    protected override MethodBase GetTargetMethod() => typeof(RagfairController).GetMethod(nameof(RagfairController.GetOfferByInternalId))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ref RagfairOffer? __result)
    {
        if (__result is null) return;
        try { __result = _prices.Fit(_prices.Character(sessionId), __result); }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't fit an offer's price to the character: {e}"); }
    }
}
