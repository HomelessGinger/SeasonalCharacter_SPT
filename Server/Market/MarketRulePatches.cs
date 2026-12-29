using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>Putting something up for sale.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketSellPatch : AbstractPatch
{
    private static MarketRules _rules = null!;
    private static EventOutputHolder _outputs = null!;
    private static HttpResponseUtil _http = null!;
    public MarketSellPatch(MarketRules rules, EventOutputHolder outputs, HttpResponseUtil http) =>
        (_rules, _outputs, _http) = (rules, outputs, http);

    protected override MethodBase GetTargetMethod() => typeof(RagfairController).GetMethod(nameof(RagfairController.AddPlayerOffer))!;

    [PatchPrefix]
    public static bool Prefix(PmcData pmcData, AddOfferRequestData offerRequest, MongoId sessionID, ref ItemEventRouterResponse __result)
    {
        MarketVisitor.Now = pmcData;
        if (_rules.Refuses(pmcData, offerRequest) is not { } why) return true;
        __result = _http.AppendErrorToOutput(_outputs.GetOutput(sessionID), why, BackendErrorCodes.RagfairUnavailable);
        return false;
    }
}

/// <summary>Buying something.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketBuyPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() => typeof(TradeController).GetMethod(nameof(TradeController.ConfirmRagfairTrading))!;

    [PatchPrefix]
    public static void Prefix(PmcData pmcData) => MarketVisitor.Now = pmcData;
}

/// <summary>Looking for the parts of a weapon build.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketBuildPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod() =>
        typeof(RagfairOfferHelper).GetMethod("IsLockedByLevel", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPrefix]
    public static void Prefix(PmcData pmcData) => MarketVisitor.Now = pmcData;
}

/// <summary>The level it takes to buy or sell something.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketLockPatch : AbstractPatch
{
    private static MarketRules _rules = null!;
    public MarketLockPatch(MarketRules rules) => _rules = rules;

    protected override MethodBase GetTargetMethod() => typeof(RagfairLevelService).GetMethod(nameof(RagfairLevelService.IsLocked))!;

    // Some items ask for a level of their own, which is above the usual one.
    [PatchPostfix]
    public static void Postfix(int playerLevel, ref int requiredLevel, ref bool __result)
    {
        var visitor = MarketVisitor.Now;
        var usual = (int)_rules.UsualLevel;
        if (__result && requiredLevel != usual && !_rules.KeepsLevel(visitor, requiredLevel))
        {
            // That leaves the usual level.
            __result = playerLevel < usual;
            requiredLevel = __result ? usual : 0;
        }
        if (_rules.Level(visitor) is not { } level) return;
        if (__result && requiredLevel == usual && playerLevel >= level)
        {
            __result = false;
            requiredLevel = 0;
        }
        else if (!__result && playerLevel < level)
        {
            __result = true;
            requiredLevel = level;
        }
    }
}

/// <summary>
/// The fee for putting something up for sale. The game shows it with the modifier's percentage, and SPT works it out again with the usual one.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketFeePatch : AbstractPatch
{
    private static readonly Lock OneAtATime = new();
    private static MarketRules _rules = null!;
    private static GlobalTable _globals = null!;
    public MarketFeePatch(MarketRules rules, GlobalTable globals) => (_rules, _globals) = (rules, globals);

    protected override MethodBase GetTargetMethod() => typeof(RagfairTaxService).GetMethod(nameof(RagfairTaxService.CalculateTax))!;

    // SPT rounds at the end, so changing the result would be a rouble off. Everyone waits here, so nobody else gets this percentage.
    [PatchPrefix]
    public static void Prefix(PmcData pmcData, out (double Item, double Requirement)? __state)
    {
        OneAtATime.Enter();
        __state = null;
        if (_rules.Fee(pmcData) is not { } fee) return;
        var settings = _globals.Configuration.RagFair;
        __state = (settings.CommunityItemTax, settings.CommunityRequirementTax);
        settings.CommunityItemTax = fee;
        settings.CommunityRequirementTax = fee;
    }

    [PatchFinalizer]
    public static void Finalizer((double Item, double Requirement)? __state)
    {
        if (__state is { } usual)
        {
            var settings = _globals.Configuration.RagFair;
            settings.CommunityItemTax = usual.Item;
            settings.CommunityRequirementTax = usual.Requirement;
        }
        if (OneAtATime.IsHeldByCurrentThread) OneAtATime.Exit();
    }
}

/// <summary>SPT only sells the offers of characters that have the usual level.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketSalesPatch : AbstractPatch
{
    private static MarketRules _rules = null!;
    private static RagfairOfferHelper _offers = null!;
    public MarketSalesPatch(MarketRules rules, RagfairOfferHelper offers) => (_rules, _offers) = (rules, offers);

    protected override MethodBase GetTargetMethod() => typeof(RagfairController).GetMethod(nameof(RagfairController.Update))!;

    [PatchPostfix]
    public static void Postfix()
    {
        foreach (var sessionId in _rules.Overlooked()) _offers.ProcessOffersOnProfile(sessionId);
    }
}
