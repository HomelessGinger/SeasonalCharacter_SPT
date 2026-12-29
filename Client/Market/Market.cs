using System.Text.Json.Nodes;
using EFT;
using EFT.UI.Ragfair;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

namespace SeasonalCharacter;

/// <summary>
/// flea_market_event: the server half decides when the flea market opens. The game closes it by itself, because the modifier has the
/// game's own effect for that. This switches that effect off again once it's open, and gives the game the rules for the player's own offers.
/// </summary>
internal static class Market
{
    /// <summary>What the game uses for every character that doesn't have the effect.</summary>
    private sealed record UsualRules(int Level, float ItemTax, float RequirementTax,
        Il2CppReferenceArray<RagfairSettings.OfferCount> Offers, bool ItemLevels);

    private static UsualRules? _usual;
    private static RagfairSettings? _settings;
    private static RagFair? _market;
    private static bool _loaded;
    private static Profile? _playing;

    /// <summary>The items that were changed, with what they had before.</summary>
    private static readonly Dictionary<string, bool> ChangedItems = [];

    /// <summary>Whether the modifier came after the start, so its task isn't there yet.</summary>
    public static bool TaskMissing { get; private set; }

    /// <summary>The settings of the character's effect, or null if it doesn't have it.</summary>
    public static JsonObject? Of(Profile? profile) => CustomEffects.Of(profile, MoreEffects.Market).FirstOrDefault();

    /// <summary>The kinds of money the flea market takes for the player's offers, or null for all.</summary>
    public static List<string>? Money() => (Of(_playing)?["currencies"] as JsonArray)?.Select(id => (string)id!).ToList();

    /// <summary>The game is loading a character.</summary>
    public static void Loaded(RagFair market, RagfairSettings settings, Profile profile)
    {
        _market = market;
        // Another character at the same start gets the settings that were changed for the one before.
        if (_settings?.Pointer != settings.Pointer)
        {
            _usual = new(settings.minUserLevel, settings.communityItemTax, settings.communityRequirementTax, settings.maxActiveOfferCount,
                settings.RagfairMinUserLevelByCategory);
            _settings = settings;
        }
        _loaded = false;
        Refresh(profile);
        _loaded = true;
    }

    /// <summary>After an edit. The game only gets its list of tasks at the start.</summary>
    public static void Edited(Profile? profile)
    {
        var before = ServerInfo.Market;
        Refresh(profile);
        var hasEffect = Of(profile) is not null;
        // A new deadline may have started.
        if (!hasEffect) ServerInfo.UpdateCharacter();
        if (before is null && hasEffect) TaskMissing = true;
    }

    /// <summary>Asks the server half how it stands. Also right after the character's modifiers have changed.</summary>
    public static void Refresh(Profile? profile)
    {
        _playing = profile;
        if (profile?.Perks is not { } perks) return;
        var effect = Of(profile);
        var stateBefore = ServerInfo.Market?.State;
        if (effect is not null) ServerInfo.UpdateCharacter();

        if (_settings is not null && _usual is not null)
        {
            SetRules(_settings, _usual, effect);
            SetSellableItems(effect is null ? null : ServerInfo.Market);
            // Whether the character has the level for it. While loading the game does this next by itself.
            if (_loaded) _market?.UpdateRagfairStatus();
        }

        if (effect is null || ServerInfo.Market?.State == stateBefore) return;
        perks.Refresh();
        if (ServerInfo.Market is not { State: "open" }) return;
        ShowPlayersOffers();
        MarketTaskPatch.Finished();
    }

    private static void SetRules(RagfairSettings settings, UsualRules usual, JsonObject? effect)
    {
        var fee = (float?)effect?["feePercent"];
        settings.minUserLevel = (int?)effect?["minLevel"] ?? usual.Level;
        settings.communityItemTax = fee ?? usual.ItemTax;
        settings.communityRequirementTax = fee ?? usual.RequirementTax;
        settings.maxActiveOfferCount = effect?["offers"] is JsonArray offers ? new([.. offers.Select(ReadOfferCount)]) : usual.Offers;
        var itemLevels = usual.ItemLevels;
        if (itemLevels && ServerInfo.Market is { State: "open" } && effect?["itemLevels"] is { } setting) itemLevels = (bool)setting;
        settings.RagfairMinUserLevelByCategory = itemLevels;
    }

    private static RagfairSettings.OfferCount ReadOfferCount(JsonNode? offer)
    {
        // It has no constructor to call.
        var step = new RagfairSettings.OfferCount(
            IL2CPP.il2cpp_object_new(Il2CppClassPointerStore<RagfairSettings.OfferCount>.NativeClassPtr));
        step.from = (float)offer!["from"]!;
        step.to = (float)offer["to"]!;
        step.count = (int)offer["count"]!;
        step.countForSpecialEditions = (int?)offer["countForSpecialEditions"] ?? step.count;
        return step;
    }

    /// <summary>
    /// Which items the game lets this character put up for sale. It's the same list for all characters, so it's put back for the
    /// next one.
    /// </summary>
    private static void SetSellableItems(MarketState? market)
    {
        if (Comfort.Common.Singleton<ItemFactory>.Instance?.ItemTemplates is not { } templates) return;
        foreach (var (id, before) in ChangedItems.ToList()) Set(id, before);
        ChangedItems.Clear();
        if (market is null) return;
        foreach (var id in market.Allowed) Set(id, true);
        foreach (var id in market.Never) Set(id, false);

        void Set(string id, bool canSell)
        {
            if (!templates.TryGetValue(new MongoID(id), out var item) || item is null) return;
            ChangedItems.TryAdd(id, item.CanSellOnRagfair);
            item.CanSellOnRagfair = canSell;
        }
    }

    /// <summary>While it's closed the game only looks for traders' offers, and it would go on doing that.</summary>
    private static void ShowPlayersOffers()
    {
        const int everyone = 0;
        const int traders = 1;
        if (_market is null) return;
        foreach (var rules in new[] { _market._defaultRules, _market._savedRules })
        {
            foreach (var list in Enum.GetValues<EViewListType>())
            {
                if (rules?.ContainsKey(list) != true || rules[list] is not { OfferOwnerType: traders } rule) continue;
                rule.OfferOwnerType = everyone;
                rules[list] = rule;
            }
        }
        if (_market.FilterRule is { OfferOwnerType: traders } current)
        {
            current.OfferOwnerType = everyone;
            _market._FilterRule_k__BackingField = current;
        }
        if (_market.CancellableFilters?[EFilterType.OfferOwnerType] is { } filter) _market.RemoveCancellableFilter(filter, true);
    }
}
