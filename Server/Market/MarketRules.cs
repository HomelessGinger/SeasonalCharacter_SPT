using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>flea_market_event's own rules for buying and selling: the money, the level and the fees.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketRules(Market market, GlobalTable globals, SaveServer saves, ModTexts texts)
{
    /// <summary>
    /// Why the character can't put this up for sale, or null. The game's own window doesn't offer it, so this is for anything that does.
    /// </summary>
    public string? Refuses(PmcData pmc, AddOfferRequestData offer)
    {
        var why = ReasonAgainst(pmc, offer);
        return why is not null && pmc.SessionId is { } sessionId ? texts.For(sessionId).Say(why) : why;
    }

    private string? ReasonAgainst(PmcData pmc, AddOfferRequestData offer)
    {
        if (market.EffectOf(pmc) is null) return null;
        if (market.OpenRules(pmc) is not { } rules) return "The Flea Market isn't open to this character yet.";
        if (rules["currencies"] is not JsonArray currencies) return null;
        var refused = offer.Requirements?.Any(r =>
            Cash.Is(r.Template) && currencies.All(c => c!.GetValue<string>() != r.Template.ToString())) == true;
        return refused ? "The Flea Market doesn't take this currency." : null;
    }

    /// <summary>
    /// Whether items keep the level some of them ask for. Not in an own flea market that lifts them, except for levels nobody can have.
    /// </summary>
    public bool KeepsLevel(PmcData? pmc, int level) =>
        level is < 0 or > MarketItems.HighestLevel || !MarketItems.LiftsLevels(market.EffectOf(pmc)?.Effect);

    /// <summary>The level this flea market asks for, or null if it's the usual one.</summary>
    public int? Level(PmcData? pmc) => market.EffectOf(pmc)?.Effect["minLevel"]?.GetValue<int>();

    /// <summary>
    /// The character to search for. Other mods can hide players' offers from everyone below the usual level, so in an open flea market that
    /// asks for less, this is a copy that has the usual one.
    /// </summary>
    public PmcData ForSearch(PmcData pmc)
    {
        var usual = (int)UsualLevel;
        if (pmc.Info is not { Level: { } level } info || level >= usual) return pmc;
        if (level < (Level(pmc) ?? usual) || market.OpenRules(pmc) is null) return pmc;
        return pmc with { Info = info with { Level = usual } };
    }

    /// <summary>The percentage of its fees, or null if it's the usual one.</summary>
    public double? Fee(PmcData? pmc) => market.EffectOf(pmc)?.Effect["feePercent"]?.GetValue<double>();

    public double UsualLevel => globals.Configuration.RagFair.MinUserLevel;

    /// <summary>Characters with offers that SPT doesn't sell, because it only does that for those with the usual level.</summary>
    public IEnumerable<MongoId> Overlooked() =>
        saves.GetProfiles().Where(p => IsOverlooked(p.Value.CharacterData?.PmcData)).Select(p => p.Key).ToList();

    private bool IsOverlooked(PmcData? pmc)
    {
        if (pmc is not { Info.Level: { } level, RagfairInfo.Offers.Count: > 0 }) return false;
        return level < UsualLevel && Level(pmc) <= level;
    }
}
