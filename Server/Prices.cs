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

/// <summary>
/// trader_prices_by_trader_multiplicator, for buying. The game only mentions it on the trader's card and expects prices that already include it.
/// Only money counts: what a trader wants in a trade stays the same.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Prices(SeasonData data, SaveServer saves)
{
    private const string Roubles = "5449016a4bdc2d6f028b456f";
    private static readonly HashSet<string> Money = [Roubles, "5696686a4bdc2da3298b456a", "569668774bdc2da2298b4568"];

    private double For(PmcData? pmc, MongoId trader) => data.Effects(pmc, "trader_prices_by_trader_multiplicator")
        .Where(e => "buy".Equals(e.TradeAction, StringComparison.OrdinalIgnoreCase) && e.TraderIds?.Contains(trader) == true).Aggregate(1.0, (a, e) => a * (double)(e.Multiplicator ?? 1));

    // Roubles are always whole in the traders' offers, the others have cents.
    private static double? Changed(MongoId money, double? price, double by) =>
        price is { } p && Money.Contains(money.ToString()) ? money.ToString() == Roubles ? Math.Max(1, Math.Round(p * by)) : Math.Max(0.01, Math.Round(p * by, 2)) : price;

    /// <summary>The offers have to be the character's own copy, which SPT makes for each request.</summary>
    public void Apply(MongoId sessionId, MongoId traderId, TraderAssort? assort)
    {
        if (assort?.BarterScheme is null || !saves.ProfileExists(sessionId) || For(saves.GetProfile(sessionId).CharacterData?.PmcData, traderId) is var by && by == 1) return;
        foreach (var cost in assort.BarterScheme.Values.SelectMany(ways => ways).SelectMany(way => way)) cost.Count = Changed(cost.Template, cost.Count, by);
    }

    /// <summary>The flea market's list is shared by everyone, so an offer that changes is replaced with a copy.</summary>
    public RagfairOffer Fit(PmcData? pmc, RagfairOffer offer)
    {
        if (!offer.IsTraderOffer() || offer.Requirements is null || For(pmc, offer.User.Id) is var by && by == 1 || !offer.Requirements.Any(r => Money.Contains(r.TemplateId.ToString()))) return offer;
        return offer with
        {
            Requirements = offer.Requirements.Select(r => r with { Count = Changed(r.TemplateId, r.Count, by) }).ToList(),
            // In roubles, to sort by.
            RequirementsCost = offer.RequirementsCost is { } each ? Math.Round(each * by) : null,
            SummaryCost = offer.SummaryCost is { } all ? Math.Round(all * by) : null,
        };
    }

    public PmcData? Character(MongoId sessionId) => saves.ProfileExists(sessionId) ? saves.GetProfile(sessionId).CharacterData?.PmcData : null;
}

/// <summary>Traders' offers on the flea market, before they're sorted and split into pages.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class FleaPricesPatch : AbstractPatch
{
    private static Prices _prices = null!;
    private static ISptLogger<FleaPricesPatch> _logger = null!;
    public FleaPricesPatch(Prices prices, ISptLogger<FleaPricesPatch> logger) => (_prices, _logger) = (prices, logger);

    protected override MethodBase GetTargetMethod() => typeof(RagfairController).GetMethod("GetOffersForSearchType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPostfix]
    public static void Postfix(PmcData pmcProfile, ref List<RagfairOffer> __result)
    {
        try { __result = [.. __result.Select(offer => _prices.Fit(pmcProfile, offer))]; }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't fit the flea market's prices to the character: {e}"); }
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
        try { if (__result is not null) __result = _prices.Fit(_prices.Character(sessionId), __result); }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't fit an offer's price to the character: {e}"); }
    }
}
