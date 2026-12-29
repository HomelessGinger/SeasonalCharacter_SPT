using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>Checks what a season file says for flea_market_event.</summary>
internal static class MarketSettings
{
    private const string Id = Market.Id;

    /// <summary>What's wrong with an effect in a season file, or null. A setting of the wrong type throws, which counts as a problem too.</summary>
    public static string? Problem(JsonObject effect, TemplateTable templates, TradersTable traders)
    {
        if (effect["days"]?.GetValue<double>() is not (>= 0 and <= 3650)) return $"effect \"{Id}\" needs \"days\" from 0 to 3650.";
        if (effect["items"] is { } items && TaskProblem(effect, items, templates, traders) is { } problem) return problem;
        if (effect["currencies"] is { } currencies && !IsCurrencies(currencies))
            return $"\"currencies\" of \"{Id}\" should be a list with the item IDs of roubles, dollars or euros.";
        if (effect["minLevel"] is { } level && level.GetValue<int>() is not (>= 1 and <= 100))
            return $"effect \"{Id}\" has a \"minLevel\" outside 1 to 100.";
        if (effect["feePercent"] is { } fee && fee.GetValue<double>() is not (>= 0 and <= 100))
            return $"effect \"{Id}\" has a \"feePercent\" outside 0 to 100.";
        if (effect["offers"] is { } offers && !(offers is JsonArray { Count: > 0 } steps && steps.All(IsOfferStep)))
            return $"each line in \"offers\" of \"{Id}\" needs \"from\", \"to\" and \"count\".";
        // Only for its type.
        _ = effect["itemLevels"]?.GetValue<bool>();
        return effect["allowedItems"] is { } allowed ? AllowedProblem(allowed, templates) : null;
    }

    private static string? TaskProblem(JsonObject effect, JsonNode given, TemplateTable templates, TradersTable traders)
    {
        if (given is not JsonObject { Count: > 0 } items) return $"\"items\" of \"{Id}\" should be a list of item IDs, each with its liters.";
        if (effect["liters"]?.GetValue<double>() is not (> 0 and <= 100000)) return $"effect \"{Id}\" needs \"liters\" above 0.";
        if (!traders.HasTrader(effect["traderId"]?.GetValue<string>()))
            return $"effect \"{Id}\" needs the \"traderId\" of a trader to hand the items to.";
        foreach (var (item, liters) in items)
        {
            if (!templates.HasItem(item)) return $"there's no item with the ID \"{item}\".";
            if (liters?.GetValue<double>() is not (> 0 and <= 100000)) return $"the item \"{item}\" of \"{Id}\" needs a number above 0.";
        }
        return null;
    }

    private static string? AllowedProblem(JsonNode allowed, TemplateTable templates)
    {
        if (allowed is not JsonArray items) return $"\"allowedItems\" of \"{Id}\" should be a list of item IDs.";
        foreach (var item in items.Select(i => i?.GetValue<string>()))
        {
            if (!templates.HasItem(item)) return $"there's no item with the ID \"{item}\".";
        }
        return null;
    }

    private static bool IsCurrencies(JsonNode node) =>
        node is JsonArray { Count: > 0 } currencies && currencies.All(c => c?.GetValue<string>() is { } currency && Cash.Is(currency));

    /// <summary>How many offers a character can have with a flea market rating from "from" to "to".</summary>
    private static bool IsOfferStep(JsonNode? node)
    {
        if (node is not JsonObject step) return false;
        if (step["from"]?.GetValue<double>() is not { } from) return false;
        if (step["to"]?.GetValue<double>() is not { } to || to <= from) return false;
        if (step["count"]?.GetValue<int>() is not (>= 0 and <= 1000)) return false;
        return step["countForSpecialEditions"] is not { } special || special.GetValue<int>() is >= 0 and <= 1000;
    }
}
