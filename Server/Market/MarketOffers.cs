using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Ragfair;

namespace SeasonalCharacter.Server;

/// <summary>What a character sees of the flea market's offers, with flea_market_event or without.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketOffers(Market market, MarketItems items, HandbookHelper handbook)
{
    private static bool IsFromOthers(PmcData? pmc, RagfairOffer offer) => !offer.IsTraderOffer() && offer.User?.Id != pmc?.Id;

    /// <summary>
    /// What a character sees of the offers: other players' only once it's open, and in the money this flea market takes. The list is
    /// shared by everyone, so an offer that changes is replaced with a copy.
    /// </summary>
    public List<RagfairOffer> Fit(PmcData? pmc, List<RagfairOffer> offers)
    {
        if (market.EffectOf(pmc) is null) return items.HasExtra ? [.. WithoutHidden(pmc, offers)] : offers;
        if (market.OpenRules(pmc) is not { } rules) return offers.Where(o => !IsFromOthers(pmc, o)).ToList();

        var visible = WithoutHidden(pmc, offers).ToList();
        if (rules["currencies"] is not JsonArray currencies) return visible;
        var taken = currencies.Select(c => c!.GetValue<string>()).ToList();
        return visible.Select(o => IsFromOthers(pmc, o) ? InTakenMoney(o, taken) : o).ToList();
    }

    /// <summary>The offers without those of items a character shouldn't see. Also for the numbers next to the categories.</summary>
    public IEnumerable<RagfairOffer> WithoutHidden(PmcData? pmc, IEnumerable<RagfairOffer> offers)
    {
        var isHidden = HiddenFrom(pmc);
        return offers.Where(o => !IsFromOthers(pmc, o) || o.Items?.FirstOrDefault() is not { } item || !isHidden(item.Template));
    }

    /// <summary>Whether a character shouldn't see other players' offers of an item. For most items and characters that's quickly answered.</summary>
    private Func<MongoId, bool> HiddenFrom(PmcData? pmc)
    {
        if (market.EffectOf(pmc) is not var (modifier, effect) || market.OpenRules(pmc) is null) return items.IsExtra;
        var allowed = items.AllowedBy(modifier);
        var unsellable = MarketItems.LiftsLevels(effect) ? items.Unsellable : null;
        return item => unsellable?.Contains(item) == true || (items.IsExtra(item) && !allowed.Contains(item));
    }

    private RagfairOffer InTakenMoney(RagfairOffer offer, List<string> taken)
    {
        bool IsRefused(OfferRequirement requirement) => Cash.Is(requirement.TemplateId) && !taken.Contains(requirement.TemplateId.ToString());
        if (offer.Requirements?.Any(IsRefused) != true) return offer;

        // The way SPT makes offers that aren't in roubles.
        var currency = new MongoId(taken[0]);
        double Convert(OfferRequirement requirement) =>
            handbook.FromRoubles(handbook.InRoubles(requirement.Count ?? 0, requirement.TemplateId), currency);
        var requirements = offer.Requirements
            .Select(r => IsRefused(r) ? r with { TemplateId = currency, Count = Convert(r) } : r)
            .ToList();
        if (requirements is not [{ Count: { } count }]) return offer with { Requirements = requirements };

        var worth = handbook.InRoubles(count, currency);
        var perItem = offer.SellInOnePiece == true && offer.Quantity > 0 ? Math.Round(worth / offer.Quantity) : worth;
        return offer with { Requirements = requirements, SummaryCost = worth, RequirementsCost = perItem };
    }

    /// <summary>Whether an offer is for this money. Trades count as well.</summary>
    public static bool IsForMoney(RagfairOffer offer, string money)
    {
        var wanted = offer.Requirements?.FirstOrDefault()?.TemplateId.ToString();
        return wanted is null || !Cash.Is(wanted) || wanted == money;
    }

    /// <summary>Whether the character's flea market only takes some kinds of money.</summary>
    public bool HasCurrencies(PmcData? pmc) => market.EffectOf(pmc)?.Effect["currencies"] is not null;
}
