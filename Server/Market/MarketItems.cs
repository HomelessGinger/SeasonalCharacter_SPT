using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Generators.Ragfair;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Ragfair;

namespace SeasonalCharacter.Server;

/// <summary>Items an open flea market takes although they're banned, and items it doesn't take although it has no levels.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketItems(TemplateTable templates, RagfairConfig config, RagfairLevelService levels, RagfairAssortGenerator sellable,
    RagfairOfferGenerator offerMaker)
{
    /// <summary>The highest level a character can have. Items that ask for more are meant to be banned.</summary>
    public const int HighestLevel = 79;

    private readonly Dictionary<string, HashSet<MongoId>> _allowed = [];
    private readonly HashSet<MongoId> _extra = [];
    private HashSet<MongoId>? _unsellable;

    /// <summary>Notes the banned items that a modifier allows.</summary>
    public void Allow(string modifier, JsonArray items)
    {
        // Items the player's own SPT settings ban stay banned. Those that anyone can sell already need nothing.
        var banned = items.Select(i => new MongoId(i!.GetValue<string>()))
            .Where(i => templates.Items[i].Properties?.CanSellOnRagfair == false && !config.Dynamic.Blacklist.Custom.Contains(i))
            .ToHashSet();
        _allowed[modifier] = banned;
        _extra.UnionWith(banned);
    }

    public IReadOnlySet<MongoId> AllowedBy(string modifier) => _allowed.GetValueOrDefault(modifier) ?? [];

    /// <summary>
    /// Whether an item is banned for everyone but characters with a modifier that allows it. SPT wouldn't make offers with it on its own.
    /// </summary>
    public bool IsExtra(MongoId item) => _extra.Contains(item);

    public bool HasExtra => _extra.Count > 0;

    /// <summary>Items without a ban that nobody has the level for.</summary>
    public IReadOnlySet<MongoId> Unsellable => _unsellable ??= templates.Items
        .Where(i => i.Value.Properties?.CanSellOnRagfair == true && levels.Enabled && levels.IsTemplateLocked(i.Key, HighestLevel, out _))
        .Select(i => i.Key)
        .ToHashSet();

    /// <summary>Whether a flea market has no levels for its items.</summary>
    public static bool LiftsLevels(JsonObject? effect) => effect?["itemLevels"]?.GetValue<bool>() == false;

    /// <summary>Makes the first offers with the extra items. SPT replaces them itself when they run out.</summary>
    public void AddOffers()
    {
        if (!HasExtra) return;
        var createOffers = typeof(RagfairOfferGenerator)
            .GetMethod("CreateOffersFromAssort", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
        var extra = sellable.GenerateRagfairAssortItems().Where(i => IsExtra(i[0].Template)).ToList();
        foreach (var item in extra) createOffers.Invoke(offerMaker, [item, false, config.Dynamic]);
    }
}
