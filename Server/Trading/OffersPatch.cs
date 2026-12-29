using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace SeasonalCharacter.Server;

/// <summary>The one place a player's offers come from: the trader's screen, the flea market and buying.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class OffersPatch : AbstractPatch
{
    private static Shortage _shortage = null!;
    private static Trades _trades = null!;
    private static Prices _prices = null!;
    private static ISptLogger<OffersPatch> _logger = null!;

    public OffersPatch(Shortage shortage, Trades trades, Prices prices, ISptLogger<OffersPatch> logger) =>
        (_shortage, _trades, _prices, _logger) = (shortage, trades, prices, logger);

    protected override MethodBase GetTargetMethod() => typeof(TraderAssortHelper).GetMethod(nameof(TraderAssortHelper.GetAssort))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, MongoId traderId, bool showLockedAssorts, TraderAssort __result)
    {
        try
        {
            // In this order, because a season's own trades may be for the armor that's missing otherwise, and cost more too.
            _shortage.Apply(sessionId, traderId, __result);
            _trades.Apply(sessionId, traderId, __result, showLockedAssorts);
            _prices.Apply(sessionId, traderId, __result);
        }
        catch (Exception e)
        {
            _logger.Error($"[Seasonal Character] couldn't fit a trader's offers to the character: {e}");
        }
    }
}
