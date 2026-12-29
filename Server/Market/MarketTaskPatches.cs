using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Quests;

namespace SeasonalCharacter.Server;

/// <summary>The game is starting. Days also pass while nobody plays.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketDaysPatch : AbstractPatch
{
    private static Market _market = null!;
    private static ISptLogger<MarketDaysPatch> _logger = null!;
    public MarketDaysPatch(Market market, ISptLogger<MarketDaysPatch> logger) => (_market, _logger) = (market, logger);

    protected override MethodBase GetTargetMethod() => typeof(GameController).GetMethod(nameof(GameController.GameStart))!;

    [PatchPrefix]
    public static void Prefix(MongoId sessionId)
    {
        try { _market.Check(sessionId); }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't check whether the flea market opens: {e}"); }
    }
}

/// <summary>The fuel task is only for characters with the modifier.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketTaskPatch : AbstractPatch
{
    private static Market _market = null!;
    public MarketTaskPatch(Market market) => _market = market;

    protected override MethodBase GetTargetMethod() => typeof(QuestHelper).GetMethod(nameof(QuestHelper.GetClientQuests))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, List<Quest> __result) => __result.RemoveAll(task => !_market.Shows(sessionId, task));
}

/// <summary>The task is done with enough liters in any mix, so the server finishes it. The game would wait for all of each item.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class MarketHandoverPatch : AbstractPatch
{
    private static Market _market = null!;
    private static QuestHelper _quests = null!;
    public MarketHandoverPatch(Market market, QuestHelper quests) => (_market, _quests) = (market, quests);

    protected override MethodBase GetTargetMethod() => typeof(QuestController).GetMethod(nameof(QuestController.HandoverQuest))!;

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, HandoverQuestRequestData request, MongoId sessionID, ref ItemEventRouterResponse __result)
    {
        if (__result.Warnings is { Count: > 0 } || !_market.OpenIfEnough(sessionID, pmcData, request.QuestId.ToString())) return;
        __result = _quests.CompleteQuest(pmcData, new CompleteQuestRequestData { QuestId = request.QuestId }, sessionID);
    }
}
