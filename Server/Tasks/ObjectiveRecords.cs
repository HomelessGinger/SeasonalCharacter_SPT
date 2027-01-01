using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace SeasonalCharacter.Server;

/// <summary>
/// Where a profile notes down which objectives are done. The list of completed ones isn't enough: at the end of a raid the game takes
/// placed items and destroyed targets off it, and counts them again from its lists of dropped items and statistics.
/// </summary>
internal static class ObjectiveRecords
{
    private const string Destroyed = "SearchAndDestroy";

    public static bool IsDone(QuestCondition objective, QuestStatus progress, PmcData pmc)
    {
        if (progress.CompletedConditions?.Contains(objective.Id.ToString()) == true) return true;
        return objective.ConditionType switch
        {
            "LeaveItemAtLocation" => Dropped(pmc).Count(item => IsFor(item, objective, progress.QId)) >= (objective.Value ?? 1),
            Destroyed => Statistics(pmc).Any(counter => IsFor(counter, objective, progress.QId) && counter.Value > 0),
            _ => false,
        };
    }

    public static void Undo(QuestCondition objective, QuestStatus progress, PmcData pmc)
    {
        var id = objective.Id.ToString();
        progress.CompletedConditions = [.. (progress.CompletedConditions ?? []).Where(done => done != id)];
        pmc.TaskConditionCounters?.Remove(objective.Id);
        if (pmc.Stats?.Eft is { DroppedItems: { } dropped } stats)
            stats.DroppedItems = [.. dropped.Where(item => !IsFor(item, objective, progress.QId))];
        pmc.Stats?.Eft?.OverallCounters?.Items?.RemoveAll(counter => IsFor(counter, objective, progress.QId));
        if (progress.Status == QuestStatusEnum.AvailableForFinish) progress.Status = QuestStatusEnum.Started;
    }

    private static IEnumerable<DroppedItem> Dropped(PmcData pmc) => pmc.Stats?.Eft?.DroppedItems ?? [];

    private static IEnumerable<CounterKeyValue> Statistics(PmcData pmc) => pmc.Stats?.Eft?.OverallCounters?.Items ?? [];

    private static bool IsFor(DroppedItem item, QuestCondition objective, MongoId task) =>
        objective.ConditionType == "LeaveItemAtLocation" && item.QuestId == task
        && objective.ZoneIds?.Contains(item.ZoneId ?? "") == true
        && objective.Target?.List?.Contains(item.ItemId.ToString() ?? "") == true;

    private static bool IsFor(CounterKeyValue counter, QuestCondition objective, MongoId task) =>
        objective.ConditionType == Destroyed && counter.Key is { } key && key.Contains(Destroyed) && key.Contains(task.ToString())
        && objective.Target?.List?.Any(key.Contains) == true;
}
