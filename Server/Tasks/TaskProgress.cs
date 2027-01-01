using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Quests;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>What happens to a season's tasks after a raid, where the game and SPT leave something open.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class TaskProgress(SeasonTasks tasks, TemplateTable templates, QuestHelper quests, QuestMessageHelper messages, ProfileHelper profiles,
    StoryProgressHelper starter, ICloner cloner)
{
    /// <summary>How things were before the raid: the character's items and the objectives that were done.</summary>
    public sealed record Before(HashSet<MongoId> Items, HashSet<string> Done)
    {
        public static Before Of(PmcData? pmc) =>
            new(ItemsOf(pmc), (pmc?.Quests ?? []).SelectMany(quest => quest.CompletedConditions ?? []).ToHashSet());
    }

    private static HashSet<MongoId> ItemsOf(PmcData? pmc) => pmc?.Inventory?.Items?.Select(item => item.Template).ToHashSet() ?? [];

    /// <param name="exit">The exit that was used, if any.</param>
    /// <param name="isTransfer">The character goes on to another map, so that it's still the same raid.</param>
    public void AfterRaid(MongoId sessionId, PmcData pmc, Before before, string? exit, bool isDead, bool isTransfer)
    {
        if (!isTransfer)
        {
            foreach (var (task, progress) in Running(pmc))
            {
                CheckExit(task, progress, pmc, before, exit);
                var undone = StartOver(task, progress, pmc);
                ReturnItems(task, progress, pmc, before.Items, undone);
            }
            if (!isDead) StartByItem(sessionId, pmc);
        }
        FinishDone(sessionId, pmc);
        StartNext(sessionId, pmc);
    }

    private List<(SeasonTask Task, QuestStatus Progress)> Running(PmcData pmc) =>
    [
        .. from progress in pmc.Quests ?? []
           where progress.Status is QuestStatusEnum.Started or QuestStatusEnum.AvailableForFinish
           let task = tasks.Find(progress.QId)
           where task is not null
           select (task, progress),
    ];

    /// <summary>The game counts every exit of the map for an objective that has several.</summary>
    private static void CheckExit(SeasonTask task, QuestStatus progress, PmcData pmc, Before before, string? exit)
    {
        foreach (var (objective, exits) in task.Exits)
        {
            if (before.Done.Contains(objective) || exits.Contains(exit)) continue;
            foreach (var condition in task.Quest.Conditions.AvailableForFinish!.Where(c => c.Id.ToString() == objective))
                ObjectiveRecords.Undo(condition, progress, pmc);
        }
    }

    /// <summary>
    /// What has to be done in one raid starts over if not all of it was done in this one, and what was found for it is gone. The game
    /// doesn't note down which items were found, so those objectives don't count here.
    /// </summary>
    /// <returns>The objectives that were done.</returns>
    private HashSet<string> StartOver(SeasonTask task, QuestStatus progress, PmcData pmc)
    {
        var objectives = task.Quest.Conditions.AvailableForFinish!.Where(c => task.OneRaid.Contains(c.Id.ToString())).ToList();
        var finds = objectives.Where(c => c.ConditionType == "FindItem").ToList();
        var needed = objectives.Except(finds).ToList();
        var done = needed.Where(objective => ObjectiveRecords.IsDone(objective, progress, pmc)).Select(c => c.Id.ToString()).ToHashSet();
        if (done.Count == needed.Count) return [];

        foreach (var objective in objectives) ObjectiveRecords.Undo(objective, progress, pmc);
        var found = finds.SelectMany(c => c.Target?.List ?? []).Select(item => new MongoId(item)).Where(IsTaskItem).ToHashSet();
        pmc.Inventory!.Items!.RemoveAll(item => found.Contains(item.Template));
        return done;
    }

    private bool IsTaskItem(MongoId item) => templates.Items[item].Properties?.QuestItem == true;

    /// <summary>The trader hands out a task item again if it was lost or its hiding place doesn't count.</summary>
    private void ReturnItems(SeasonTask task, QuestStatus progress, PmcData pmc, HashSet<MongoId> before, HashSet<string> undone)
    {
        var has = ItemsOf(pmc);
        var lost = new HashSet<MongoId>();
        foreach (var objective in task.Quest.Conditions.AvailableForFinish!.Where(c => c.ConditionType == "LeaveItemAtLocation"))
        {
            var id = objective.Id.ToString();
            if (ObjectiveRecords.IsDone(objective, progress, pmc)) continue;
            foreach (var item in objective.Target?.List?.Select(target => new MongoId(target)) ?? [])
            {
                var hadIt = before.Contains(item) || undone.Contains(id);
                if (hadIt && !has.Contains(item) && IsTaskItem(item)) lost.Add(item);
            }
        }
        var given = task.Quest.Rewards!["Started"].Where(reward => reward.Items?.Any(item => lost.Contains(item.Template)) == true);
        var items = given.SelectMany(reward => cloner.Clone(reward.Items)!.ReplaceIDs()).ToList();
        if (items.Count > 0) messages.SendQuestStartMessage(pmc, task.Quest, items);
    }

    private void StartByItem(MongoId sessionId, PmcData pmc)
    {
        var has = ItemsOf(pmc);
        foreach (var task in tasks.All.Where(t => t.StartItem is { } item && has.Contains(item) && tasks.IsFor(t, sessionId)))
            starter.StartStorylineQuest(pmc, task.Quest.Id);
    }

    /// <summary>Starts the tasks that don't need the trader for it.</summary>
    private void StartNext(MongoId sessionId, PmcData pmc)
    {
        foreach (var task in tasks.All.Where(t => t.StartsItself && tasks.IsFor(t, sessionId)))
        {
            var needed = task.Quest.Conditions.AvailableForStart!.Where(c => c.ConditionType == "Quest");
            if (needed.All(IsMet)) starter.StartStorylineQuest(pmc, task.Quest.Id);
        }

        bool IsMet(QuestCondition condition) =>
            pmc.Quests?.Any(q => q.QId.ToString() == condition.Target?.Item && condition.Status!.Contains(q.Status)) == true;
    }

    /// <summary>Finishes the tasks that don't have to be handed in, if the game hasn't done it.</summary>
    private void FinishDone(MongoId sessionId, PmcData pmc)
    {
        foreach (var (task, progress) in Running(pmc))
        {
            if (progress.Status != QuestStatusEnum.AvailableForFinish || !task.Quest.InstantComplete) continue;
            var before = pmc.Info!.Experience;
            quests.CompleteQuest(pmc, new CompleteQuestRequestData { Action = "QuestComplete", QuestId = task.Quest.Id }, sessionId);
            // SPT gives no rewards for the tasks of the BTR Driver and Lightkeeper, since the game does that in the raid.
            if (pmc.Info.Experience == before) GiveExperience(sessionId, pmc, task.Quest);
        }
    }

    private void GiveExperience(MongoId sessionId, PmcData pmc, Quest task)
    {
        var experience = task.Rewards!["Success"].Where(reward => reward.Type == RewardType.Experience).Sum(reward => reward.Value ?? 0);
        if (experience <= 0) return;
        profiles.AddExperienceToPmc(sessionId, (int)experience);
        pmc.Info!.Level = profiles.GetLevelFromExperience(pmc.Info.Experience!.Value);
    }
}
