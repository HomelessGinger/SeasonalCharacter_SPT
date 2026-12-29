using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>
/// trader_shortage: offers a trader doesn't have for characters with the modifier. SPT makes a copy of the trader's offers for
/// each request, so nobody else notices, and offers changed by other mods stay as they are unless they're on the list.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Shortage(SeasonData data, TradersTable traders, TemplateTable templates, SaveServer saves)
{
    public const string Id = "trader_shortage";

    /// <summary>Which offers of an item are missing. Null means that it doesn't matter.</summary>
    private sealed record Rule(string Item, bool? Barter, int? Level, bool? Plates)
    {
        public bool Matches(bool barter, int? level, bool plates) =>
            (Barter is null || Barter == barter) && (Level is null || Level == level) && (Plates is null || Plates == plates);
    }

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (TraderEffects.Problem(Id, effect, traders) is { } problem) return problem;
        foreach (var node in effect["offers"]!.AsArray())
        {
            if (node is not JsonObject offer || offer["item"]?.GetValue<string>() is not { } item)
                return $"every offer of \"{Id}\" needs an \"item\".";
            if (!templates.HasItem(item)) return $"there's no item with the ID \"{item}\".";
            if (offer["pay"]?.GetValue<string>() is not (null or "cash" or "barter"))
                return $"\"pay\" is either \"cash\" or \"barter\", not \"{offer["pay"]}\".";
            // Throws if a setting has the wrong type, which counts as a problem too.
            _ = Read(offer);
        }
        return null;
    }

    private static Rule Read(JsonObject offer)
    {
        var pay = offer["pay"]?.GetValue<string>();
        return new Rule(
            Item: offer["item"]!.GetValue<string>(),
            Barter: pay is null ? null : pay == "barter",
            Level: offer["level"]?.GetValue<int>(),
            Plates: offer["plates"]?.GetValue<bool>());
    }

    public void Apply(MongoId sessionId, MongoId traderId, TraderAssort? assort)
    {
        if (assort?.Items is null) return;
        var rules = data.TraderEffectsOf(saves.FindPmc(sessionId), Id, traderId)
            .SelectMany(effect => effect["offers"]!.AsArray())
            .Select(offer => Read(offer!.AsObject()))
            .ToLookup(rule => rule.Item);
        if (rules.Count == 0) return;

        var withPlates = assort.Items
            .Where(i => i.SlotId?.EndsWith("_plate", StringComparison.OrdinalIgnoreCase) == true)
            .Select(i => i.ParentId?.ToString())
            .ToHashSet();
        var offers = assort.Items.Where(i => i.ParentId?.ToString() == "hideout" && rules.Contains(i.Template.ToString())).ToList();
        foreach (var offer in offers)
        {
            var cost = assort.BarterScheme?.GetValueOrDefault(offer.Id)?.FirstOrDefault();
            var barter = cost?.Any(c => !Cash.Is(c.Template)) == true;
            int? level = assort.LoyalLevelItems?.TryGetValue(offer.Id, out var needed) == true ? needed : null;
            var plates = withPlates.Contains(offer.Id.ToString());
            if (rules[offer.Template.ToString()].Any(rule => rule.Matches(barter, level, plates))) assort.RemoveItemFromAssort(offer.Id);
        }
    }
}
