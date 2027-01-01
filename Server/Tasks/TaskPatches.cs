using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Services.InRaid;

namespace SeasonalCharacter.Server;

/// <summary>A season's tasks are only for characters of that season.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonTaskPatch : AbstractPatch
{
    private static SeasonTasks _tasks = null!;
    public SeasonTaskPatch(SeasonTasks tasks) => _tasks = tasks;

    protected override MethodBase GetTargetMethod() => typeof(QuestHelper).GetMethod(nameof(QuestHelper.GetClientQuests))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, List<Quest> __result) => __result.RemoveAll(task => !_tasks.Shows(sessionId, task));
}

/// <summary>
/// The raid is over. SPT finishes some tasks at this point too, but then it replaces the experience with what the game sent, so
/// this comes after that.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class RaidTaskPatch : AbstractPatch
{
    private static TaskProgress _progress = null!;
    private static ISptLogger<RaidTaskPatch> _logger = null!;
    public RaidTaskPatch(TaskProgress progress, ISptLogger<RaidTaskPatch> logger) => (_progress, _logger) = (progress, logger);

    protected override MethodBase GetTargetMethod() =>
        typeof(LocationLifecycleService).GetMethod("HandlePostRaidPmc", BindingFlags.Instance | BindingFlags.NonPublic)!;

    [PatchPrefix]
    public static void Prefix(SptProfile fullServerProfile, out TaskProgress.Before __state) =>
        __state = TaskProgress.Before.Of(fullServerProfile.CharacterData?.PmcData);

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, SptProfile fullServerProfile, bool isDead, bool isTransfer, EndLocalRaidRequestData request,
        TaskProgress.Before __state)
    {
        try
        {
            if (fullServerProfile.CharacterData?.PmcData is { } pmc)
                _progress.AfterRaid(sessionId, pmc, __state, request.Results?.ExitName, isDead, isTransfer);
        }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't update the season's tasks after the raid: {e}"); }
    }
}
