using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Repair;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>
/// trader_repair_disabled and trader_insurance: the game asks for the traders when it starts, and only shows those in its repair and
/// insurance windows that do it.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class TraderServicesPatch : AbstractPatch
{
    private static SeasonData _data = null!;
    private static Prices _prices = null!;
    private static Insurance _insurance = null!;

    public TraderServicesPatch(SeasonData data, Prices prices, Insurance insurance)
    {
        _data = data;
        _prices = prices;
        _insurance = insurance;
    }

    protected override MethodBase GetTargetMethod() => typeof(TraderHelper).GetMethod(nameof(TraderHelper.GetAllTraders))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ref List<TraderBase> __result)
    {
        var pmc = _prices.Character(sessionId);
        var noRepairs = _data.CodeEffectsOf(pmc, MoreEffects.NoRepairs).Any();
        __result = [.. __result.Select(trader => _insurance.Fit(pmc, noRepairs ? WithoutRepairs(trader) : trader))];
    }

    /// <summary>A copy, since the original is what every character is sent.</summary>
    private static TraderBase WithoutRepairs(TraderBase trader) =>
        trader.Repair is { } repair ? trader with { Repair = repair with { Availability = false } } : trader;
}

/// <summary>trader_repair_disabled, for a modifier the character got after the game had asked.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class NoRepairsPatch : AbstractPatch
{
    private static SeasonData _data = null!;
    private static EventOutputHolder _outputs = null!;
    private static HttpResponseUtil _http = null!;
    private static ModTexts _texts = null!;

    public NoRepairsPatch(SeasonData data, EventOutputHolder outputs, HttpResponseUtil http, ModTexts texts)
    {
        _texts = texts;
        _data = data;
        _outputs = outputs;
        _http = http;
    }

    protected override MethodBase GetTargetMethod() => typeof(RepairController).GetMethod(nameof(RepairController.TraderRepair))!;

    [PatchPrefix]
    public static bool Prefix(MongoId sessionID, PmcData pmcData, ref ItemEventRouterResponse __result)
    {
        if (!_data.CodeEffectsOf(pmcData, MoreEffects.NoRepairs).Any()) return true;
        var why = _texts.For(sessionID).Say("Traders don't repair anything for this character.");
        __result = _http.AppendErrorToOutput(_outputs.GetOutput(sessionID), why, BackendErrorCodes.UnknownTradingError);
        return false;
    }
}

/// <summary>
/// What a trader takes for a repair. The game only multiplies what the trader adds to an item's own repair price, and shows that
/// sum.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class RepairPricePatch : AbstractPatch
{
    private static Prices _prices = null!;
    private static TraderHelper _traders = null!;

    public RepairPricePatch(Prices prices, TraderHelper traders)
    {
        _prices = prices;
        _traders = traders;
    }

    protected override MethodBase GetTargetMethod() => typeof(RepairService).GetMethod(nameof(RepairService.RepairItemByTrader))!;

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, MongoId traderId, RepairDetails __result)
    {
        var multiplier = _prices.For(pmcData, traderId, "repair");
        if (multiplier == 1 || __result.RepairCost is not { } cost) return;
        if (_traders.GetLoyaltyLevel(traderId, pmcData).RepairPriceCoefficient is not (var percent and > 0)) return;
        var surcharge = percent / 100.0;
        __result.RepairCost = Math.Round(cost / (1 + surcharge) * (1 + surcharge * multiplier));
    }
}

/// <summary>What a trader takes to insure something. The game asks the server for these prices.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class InsurancePricePatch : AbstractPatch
{
    private static Prices _prices = null!;
    private static Insurance _insurance = null!;

    public InsurancePricePatch(Prices prices, Insurance insurance)
    {
        _prices = prices;
        _insurance = insurance;
    }

    protected override MethodBase GetTargetMethod() =>
        typeof(InsuranceService).GetMethod(nameof(InsuranceService.GetRoublePriceToInsureItemWithTrader))!;

    [PatchPostfix]
    public static void Postfix(PmcData? pmcData, MongoId traderId, ref double __result)
    {
        var multiplier = _prices.For(pmcData, traderId, "insurance");
        if (multiplier != 1) __result = Math.Round(__result * multiplier);
        if (_insurance.Of(pmcData, traderId) is { } effect) __result = _insurance.Price(effect, __result);
    }
}
