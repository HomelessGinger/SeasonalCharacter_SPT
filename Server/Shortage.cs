using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Common.Models.Logging;

namespace SeasonalCharacter.Server;

/// <summary>
/// trader_shortage: offers a trader doesn't have for characters with the modifier. SPT makes a copy of the trader's offers for
/// each request, so nobody else notices, and offers changed by other mods stay as they are unless they're on the list.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Shortage(SeasonData data, TradersTable traders, TemplateTable templates, SaveServer saves)
{
    public const string Id = "trader_shortage";
    private const string Fence = "579dc571d53a0658a154fbec";

    private static readonly HashSet<string> Money = ["5449016a4bdc2d6f028b456f", "5696686a4bdc2da3298b456a", "569668774bdc2da2298b4568"];

    private sealed record Rule(string Item, bool? Barter, int? Level, bool? Plates);

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (effect["traderId"]?.GetValue<string>() is not { } trader) return $"effect \"{Id}\" needs \"traderId\".";
        if (!MongoId.IsValidMongoId(trader) || traders.GetTrader(new MongoId(trader)) is null) return $"there's no trader with the ID \"{trader}\".";
        if (trader == Fence) return $"\"{Id}\" doesn't work on Fence, whose offers are the same for everyone.";
        if (effect["offers"] is not JsonArray offers) return $"effect \"{Id}\" needs \"offers\".";
        foreach (var node in offers)
        {
            if (node is not JsonObject offer || offer["item"]?.GetValue<string>() is not { } item) return $"every offer of \"{Id}\" needs an \"item\".";
            if (!MongoId.IsValidMongoId(item) || !templates.Items.ContainsKey(new MongoId(item))) return $"there's no item with the ID \"{item}\".";
            if (offer["pay"]?.GetValue<string>() is not (null or "cash" or "barter")) return $"\"pay\" is either \"cash\" or \"barter\", not \"{offer["pay"]}\".";
            _ = Read(offer);
        }
        return null;
    }

    private static Rule Read(JsonObject offer) => new(offer["item"]!.GetValue<string>(), offer["pay"]?.GetValue<string>() is { } pay ? pay == "barter" : null,
        offer["level"]?.GetValue<int>(), offer["plates"]?.GetValue<bool>());

    public void Apply(MongoId sessionId, MongoId traderId, TraderAssort? assort)
    {
        if (assort?.Items is null || !saves.ProfileExists(sessionId)) return;
        var rules = data.CodeEffectsOf(saves.GetProfile(sessionId).CharacterData?.PmcData, Id).Where(e => e["traderId"]!.GetValue<string>() == traderId.ToString())
            .SelectMany(e => e["offers"]!.AsArray()).Select(o => Read(o!.AsObject())).ToLookup(r => r.Item);
        if (rules.Count == 0) return;

        var plated = assort.Items.Where(i => i.SlotId?.EndsWith("_plate", StringComparison.OrdinalIgnoreCase) == true).Select(i => i.ParentId?.ToString()).ToHashSet();
        foreach (var offer in assort.Items.Where(i => i.ParentId?.ToString() == "hideout" && rules.Contains(i.Template.ToString())).ToList())
        {
            var barter = assort.BarterScheme?.GetValueOrDefault(offer.Id)?.FirstOrDefault()?.Any(cost => !Money.Contains(cost.Template.ToString())) == true;
            int? level = assort.LoyalLevelItems?.TryGetValue(offer.Id, out var needed) == true ? needed : null;
            if (rules[offer.Template.ToString()].Any(r => (r.Barter ?? barter) == barter && (r.Level is null || r.Level == level) && (r.Plates ?? plated.Contains(offer.Id.ToString())) == plated.Contains(offer.Id.ToString())))
                assort.RemoveItemFromAssort(offer.Id);
        }
    }
}

/// <summary>The one place a player's offers come from: the trader's screen, the flea market and buying.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class OffersPatch : AbstractPatch
{
    private static Shortage _shortage = null!;
    private static Trades _trades = null!;
    private static Prices _prices = null!;
    private static ISptLogger<OffersPatch> _logger = null!;
    public OffersPatch(Shortage shortage, Trades trades, Prices prices, ISptLogger<OffersPatch> logger) => (_shortage, _trades, _prices, _logger) = (shortage, trades, prices, logger);

    protected override MethodBase GetTargetMethod() => typeof(TraderAssortHelper).GetMethod(nameof(TraderAssortHelper.GetAssort))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, MongoId traderId, bool showLockedAssorts, TraderAssort __result)
    {
        // In this order, because a season's own trades may be for the armor that's missing otherwise, and cost more too.
        try { _shortage.Apply(sessionId, traderId, __result); _trades.Apply(sessionId, traderId, __result, showLockedAssorts); _prices.Apply(sessionId, traderId, __result); }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't fit a trader's offers to the character: {e}"); }
    }
}
