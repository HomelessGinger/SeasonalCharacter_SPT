using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Commerce;

namespace SeasonalCharacter.Server;

/// <summary>
/// trader_insurance: a trader who doesn't insure anything does so for characters with the modifier, for his own kind of money.
/// He's also there when another modifier switches insurance off. The client half shows him then, and the right money.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Insurance(SeasonData data, TradersTable traders, InsuranceConfig config, HandbookHelper handbook)
{
    public const string Id = "trader_insurance";
    private const string Off = "insurance_disabled";

    /// <summary>What a trader without insurance has no words for, by SPT's name for the occasion.</summary>
    private static readonly Dictionary<string, string> Letters = new()
    {
        ["insuranceStart"] = "Your insured gear from {location} is being looked for. You'll hear from me.",
        ["insuranceFound"] = "Here is the gear you insured and lost on {date} at {time}. Collect it before the storage time runs out.",
        ["insuranceFailed"] = "None of the gear you insured could be found on {location}.",
        ["insuranceFailedLabs"] = "Nobody comes back from {location} with insured gear. It's gone.",
        ["insuranceFailedLabyrinth"] = "Nobody comes back from {location} with insured gear. It's gone.",
        ["insuranceExpired"] = "The storage time of your insured gear is over.",
        ["insuranceComplete"] = "The insurance from {date} at {time} is settled.",
    };

    /// <summary>For the locale: the letters above by the ID the mail names.</summary>
    public IEnumerable<KeyValuePair<string, string>> Texts(Words words) => Letters.Select(l => KeyValuePair.Create(TextId(l.Key), words.Say(l.Value)));

    private static string TextId(string occasion) => $"seasonalCharacter {occasion}";

    /// <summary>What's wrong with the effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (effect["traderId"]?.GetValue<string>() is not { } id) return $"effect \"{Id}\" needs \"traderId\".";
        if (!traders.HasTrader(id)) return $"there's no trader with the ID \"{id}\".";
        if (effect["currency"]?.GetValue<string>() is not { } currency || !Cash.Is(currency))
        {
            return $"effect \"{Id}\" needs a \"currency\": the item ID of roubles, dollars or euros.";
        }
        if (effect["percent"] is not JsonArray { Count: > 0 } percent || percent.Any(p => p?.GetValue<double>() is not (> 0 and <= 1000)))
        {
            return $"effect \"{Id}\" needs \"percent\", a list with one number above 0 for each loyalty level.";
        }
        if (effect["storageHours"] is { } hours && hours.GetValue<double>() is not (>= 1 and <= 8760))
        {
            return $"effect \"{Id}\" has \"storageHours\" outside 1 to 8760.";
        }
        if (effect["excluded"] is { } excluded && !IsListOfIds(excluded)) return $"\"excluded\" of \"{Id}\" should be a list of item IDs.";
        if (effect["returnChance"] is { } chance && chance.GetValue<double>() is not (>= 0 and <= 100))
        {
            return $"effect \"{Id}\" has a \"returnChance\" outside 0 to 100.";
        }
        return null;
    }

    private static bool IsListOfIds(JsonNode node) =>
        node is JsonArray list && list.All(x => x?.GetValue<string>() is { } id && MongoId.IsValidMongoId(id));

    /// <summary>What SPT needs to know about these traders. It asks for it without saying for whom, but nobody else can insure there.</summary>
    public void Prepare()
    {
        foreach (var effect in data.CodeEffects.Values.SelectMany(e => e).Where(e => e["effectId"]?.GetValue<string>() == Id))
        {
            var id = new MongoId(effect["traderId"]!.GetValue<string>());
            if (traders.GetTrader(id) is not { Base.Insurance.Availability: false } trader) continue;
            SetTerms(trader.Base, effect);
            config.ReturnChancePercent[id] = effect["returnChance"]?.GetValue<double>() ?? config.ReturnChancePercent.GetValueOrDefault(id, 85);
            AddWords(trader);
        }
    }

    private static void SetTerms(TraderBase trader, JsonObject effect)
    {
        // The last number counts for all higher loyalty levels.
        var percent = effect["percent"]!.AsArray();
        for (var i = 0; i < (trader.LoyaltyLevels?.Count ?? 0); i++)
        {
            trader.LoyaltyLevels![i].InsurancePriceCoefficient = percent[Math.Min(i, percent.Count - 1)]!.GetValue<double>();
        }

        var insurance = trader.Insurance!;
        if (effect["storageHours"] is { } hours) insurance.MaxStorageTime = hours.GetValue<double>();
        insurance.MinPayment = 0;
        foreach (var item in effect["excluded"] as JsonArray ?? [])
        {
            var category = new MongoId(item!.GetValue<string>());
            if (!insurance.ExcludedCategory.Contains(category)) insurance.ExcludedCategory.Add(category);
        }
    }

    /// <summary>Without words for it, SPT forgets what was insured.</summary>
    private static void AddWords(Trader trader)
    {
        var dialogue = trader.Dialogue;
        if (dialogue is null)
        {
            // Peacekeeper has none at all, and SPT only lets them be set while it loads the trader.
            dialogue = [];
            typeof(Trader).GetProperty(nameof(Trader.Dialogue))!.SetValue(trader, dialogue);
        }
        foreach (var occasion in Letters.Keys)
        {
            if (dialogue.GetValueOrDefault(occasion) is not { Count: > 0 }) dialogue[occasion] = [TextId(occasion)];
        }
    }

    /// <summary>The effect that makes this trader insure for the character, if there is one.</summary>
    public JsonObject? Of(PmcData? pmc, MongoId trader) =>
        data.CodeEffectsOf(pmc, Id).FirstOrDefault(e => e["traderId"]!.GetValue<string>() == trader.ToString());

    /// <summary>A copy of the trader if he insures for this character, or if he's one who doesn't because of another modifier.</summary>
    public TraderBase Fit(PmcData? pmc, TraderBase trader)
    {
        if (trader.Insurance is not { } insurance || !data.CodeEffectsOf(pmc, Id).Any()) return trader;
        var insures = Of(pmc, trader.Id) is not null || (insurance.Availability && !data.Effects(pmc, Off).Any());
        return insures == insurance.Availability ? trader : trader with { Insurance = insurance with { Availability = insures } };
    }

    /// <summary>The price in the trader's money. Whole ones, and never for free.</summary>
    public double Price(JsonObject effect, double roubles)
    {
        if (roubles <= 0) return roubles;
        var currency = new MongoId(effect["currency"]!.GetValue<string>());
        return Math.Max(1, Math.Round(handbook.FromRoubles(roubles, currency)));
    }
}

/// <summary>SPT takes roubles for every insurance. The prices are in the trader's money by now.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class InsurancePaymentPatch : AbstractPatch
{
    private static Insurance _insurance = null!;
    public InsurancePaymentPatch(Insurance insurance) => _insurance = insurance;

    protected override MethodBase GetTargetMethod() => typeof(PaymentService).GetMethod(nameof(PaymentService.PayMoney))!;

    [PatchPrefix]
    public static void Prefix(PmcData pmcData, ProcessBuyTradeRequestData request)
    {
        if (request.Action != "SptInsure" || _insurance.Of(pmcData, request.TransactionId) is not { } effect) return;
        foreach (var part in request.SchemeItems ?? []) part.Id = new MongoId(effect["currency"]!.GetValue<string>());
    }
}
