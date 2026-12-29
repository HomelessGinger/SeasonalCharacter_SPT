using EFT;
using EFT.HandBook;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using EFT.UI.Ragfair;
using HarmonyLib;

namespace SeasonalCharacter;

[HarmonyPatch(typeof(PerkManager), nameof(PerkManager.BuildAggregateState))]
internal static class MarketOpenPatch
{
    private static void Postfix(PerkManager __instance)
    {
        // The server half says "blocked" if another modifier closes the flea market too.
        if (ServerInfo.Market is not { State: "open" }) return;
        if (__instance._runtimeState?.GetBoolValue(EPerkRuntimeStatId.RagfairTraderOffersOnly) is not { Value: true } closed) return;
        if (CustomEffects.Of(__instance, MoreEffects.Market).Any()) closed.Value = false;
    }
}

[HarmonyPatch(typeof(RagFair), nameof(RagFair.UpdateSettings))]
internal static class MarketRulesPatch
{
    private static void Prefix(RagFair __instance, RagfairSettings settings, Profile profile)
    {
        try
        {
            Market.Loaded(__instance, settings, profile);
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The flea market's rules couldn't be set: {e}");
        }
    }
}

/// <summary>It may have opened since the last look.</summary>
[HarmonyPatch(typeof(RagfairScreen), nameof(RagfairScreen.Show))]
internal static class MarketScreenPatch
{
    private static void Prefix(Profile profile)
    {
        try
        {
            if (Market.Of(profile) is not null) Market.Refresh(profile);
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Couldn't check whether the flea market is open: {e}");
        }
    }
}

/// <summary>
/// The server half finishes the fuel task when there's enough in any mix. The game only expects to finish a task itself, so it has
/// to be told.
/// </summary>
[HarmonyPatch(typeof(ProfileUpdatesHandler), "EFT.IProfileUpdatesHandler.UpdateProfile")]
internal static class MarketTaskPatch
{
    /// <summary>The task to finish on screen (see MarketTaskListPatch).</summary>
    internal static Quest? Done;
    private static ProfileUpdatesHandler? _handler;

    /// <summary>The days ran out while playing, with the task running.</summary>
    internal static void Finished()
    {
        if (ServerInfo.Market?.Task is not { } taskId) return;
        var task = _handler?._questController?.Quests?.GetConditional(taskId);
        if (task is { QuestStatus: EQuestStatus.Started or EQuestStatus.AvailableForFinish }) Done = task;
    }

    private static void Postfix(ProfileUpdatesHandler __instance, ProfileChanges changes)
    {
        _handler = __instance;
        if (ServerInfo.Market?.Task is not { } taskId || changes?.QuestsStatus is not { } statuses) return;
        if (statuses.Any(status => status?.Id == taskId && status.Status == EQuestStatus.Success))
            Done = __instance._questController?.Quests.GetConditional(taskId);
    }
}

/// <summary>
/// The game is still handing in when the reply arrives, and it can't do that with a finished task. So it's told in the next frame of
/// the task list.
/// </summary>
[HarmonyPatch(typeof(QuestsListView), nameof(QuestsListView.Update))]
internal static class MarketTaskListPatch
{
    private static void Prefix()
    {
        if (MarketTaskPatch.Done is not { } task) return;
        MarketTaskPatch.Done = null;
        try
        {
            if (task.QuestStatus != EQuestStatus.Success) task.SetStatus(EQuestStatus.Success, true, true);
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The fuel task couldn't be finished on screen. It's right again after a restart: {e}");
        }
    }
}

/// <summary>Only the kinds of money the flea market takes, when putting up an offer.</summary>
[HarmonyPatch(typeof(AddOfferWindow), nameof(AddOfferWindow.Show))]
internal static class MarketMoneyPatch
{
    private static void Postfix(AddOfferWindow __instance)
    {
        var accepted = Market.Money();
        foreach (var view in __instance._requirementViews)
        {
            var currency = CurrencyUtil.GetCurrencyId(view.CurrencyType).ToString();
            // Also switched on again, since the window is used for other characters too.
            view.gameObject.SetActive(accepted is null || accepted.Contains(currency));
            // A click on a usual price fills in this one.
            if (currency == (accepted?[0] ?? CurrencyUtil.ROUBLE_ID.ToString())) __instance._rubRequirementView = view;
        }
    }
}

/// <summary>The usual prices are in roubles.</summary>
[HarmonyPatch(typeof(AddOfferWindow), nameof(AddOfferWindow.PricesPanelOnOnPriceClick))]
internal static class MarketPricePatch
{
    private static void Prefix(AddOfferWindow __instance, ref float priceFloat)
    {
        if (Market.Money() is not { } accepted) return;
        var currency = accepted[0];
        if (currency == CurrencyUtil.ROUBLE_ID.ToString()) return;
        var roublesPerUnit = RoublesPerUnit(__instance._handbook, currency);
        if (roublesPerUnit > 0) priceFloat = MathF.Ceiling(priceFloat / roublesPerUnit);
    }

    private static float RoublesPerUnit(Handbook? handbook, string currency) => (float)(handbook?.GetBasePrice(new MongoID(currency)) ?? 0);
}
