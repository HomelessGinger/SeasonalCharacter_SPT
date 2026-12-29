using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>What trader_offers and trader_shortage have in common: both are for one trader, and have a list of "offers".</summary>
internal static class TraderEffects
{
    private const string Fence = "579dc571d53a0658a154fbec";

    /// <summary>What's wrong with an effect's trader or its list, or null. What's in the list is up to the effect.</summary>
    public static string? Problem(string id, JsonObject effect, TradersTable traders)
    {
        if (effect["traderId"]?.GetValue<string>() is not { } trader) return $"effect \"{id}\" needs \"traderId\".";
        if (!traders.HasTrader(trader)) return $"there's no trader with the ID \"{trader}\".";
        if (trader == Fence) return $"\"{id}\" doesn't work on Fence, whose offers are the same for everyone.";
        if (effect["offers"] is not JsonArray) return $"effect \"{id}\" needs \"offers\".";
        return null;
    }

    /// <summary>The effects of this kind that the character has for a trader.</summary>
    public static IEnumerable<JsonObject> TraderEffectsOf(this SeasonData data, PmcData? pmc, string id, MongoId traderId) =>
        data.CodeEffectsOf(pmc, id).Where(e => e["traderId"]!.GetValue<string>() == traderId.ToString());
}
