using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Ragfair;

namespace SeasonalCharacter.Server;

// Prices.cs has patches for two of the same methods. SPT applies them in the order the files are compiled in, so these come first.

/// <summary>What the character sees on the flea market.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketOffersPatch : AbstractPatch
{
    private static MarketOffers _offers = null!;
    private static MarketRules _rules = null!;
    private static RagfairHelper _helper = null!;
    public MarketOffersPatch(MarketOffers offers, MarketRules rules, RagfairHelper helper) => (_offers, _rules, _helper) = (offers, rules, helper);

    protected override MethodBase GetTargetMethod() =>
        typeof(RagfairController).GetMethod("GetOffersForSearchType", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    // A filter by money has to look at what the offers cost here, so SPT doesn't get to use it.
    [PatchPrefix]
    public static void Prefix(SearchRequestData searchRequest, ref PmcData pmcProfile, out int? __state)
    {
        pmcProfile = _rules.ForSearch(pmcProfile);
        __state = searchRequest.Currency;
        if (_offers.HasCurrencies(pmcProfile)) searchRequest.Currency = 0;
    }

    [PatchPostfix]
    public static void Postfix(SearchRequestData searchRequest, PmcData pmcProfile, int? __state, ref List<RagfairOffer> __result)
    {
        searchRequest.Currency = __state;
        __result = _offers.Fit(pmcProfile, __result);
        if (__state is not > 0 || !_offers.HasCurrencies(pmcProfile)) return;
        var money = _helper.GetCurrencyTag(__state.Value) switch
        {
            "RUB" => Cash.Roubles,
            "USD" => Cash.Dollars,
            "EUR" => Cash.Euros,
            _ => "",
        };
        __result.RemoveAll(offer => !MarketOffers.IsForMoney(offer, money));
    }
}

/// <summary>One offer, looked up by its number.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketOfferPatch : AbstractPatch
{
    private static MarketOffers _offers = null!;
    private static SaveServer _saves = null!;
    public MarketOfferPatch(MarketOffers offers, SaveServer saves) => (_offers, _saves) = (offers, saves);

    protected override MethodBase GetTargetMethod() => typeof(RagfairController).GetMethod(nameof(RagfairController.GetOfferByInternalId))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ref RagfairOffer? __result)
    {
        if (__result is not null) __result = _offers.Fit(_saves.FindPmc(sessionId), [__result]).FirstOrDefault();
    }
}

/// <summary>SPT makes offers with the items that only some characters can see.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketItemsPatch : AbstractPatch
{
    private static MarketItems _items = null!;
    public MarketItemsPatch(MarketItems items) => _items = items;

    protected override MethodBase GetTargetMethod() => typeof(RagfairServerHelper).GetMethod(nameof(RagfairServerHelper.IsItemValidRagfairItem))!;

    [PatchPostfix]
    public static void Postfix(KeyValuePair<bool, TemplateItem?> itemDetails, ref bool __result)
    {
        if (!__result && itemDetails is { Key: true, Value: { } item } && _items.IsExtra(item.Id)) __result = true;
    }
}

/// <summary>SPT counts the offers of each category without saying who it's for.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketCountForPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() =>
        typeof(RagfairController).GetMethod("GetSpecificCategories", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPrefix]
    public static void Prefix(PmcData pmcProfile) => MarketVisitor.Now = pmcProfile;
}

[Injectable(InjectionType.Singleton)]
public sealed class MarketCountPatch : AbstractPatch
{
    private static MarketOffers _offers = null!;
    public MarketCountPatch(MarketOffers offers) => _offers = offers;

    protected override MethodBase GetTargetMethod() =>
        typeof(RagfairCategoriesService).GetMethod(nameof(RagfairCategoriesService.GetCategoriesFromOffers))!;

    [PatchPrefix]
    public static void Prefix(ref IEnumerable<RagfairOffer> offers) => offers = _offers.WithoutHidden(MarketVisitor.Now, offers);
}
